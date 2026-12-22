using System.Data;
using System.Globalization;
using System.Linq.Expressions;
using System.Security.Claims;
using System.Security.Cryptography;
using System.Text.Encodings.Web;

using Microsoft.AspNetCore.Authentication;

using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Identity;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

using RetailFlow.Application.Identity;
using RetailFlow.Domain.Identity;
using RetailFlow.Domain.Stores;
using RetailFlow.Infrastructure.Persistence;

namespace RetailFlow.Infrastructure.Identity;

public sealed partial class AuthService
{
    public async Task<Guid?> EnsurePlatformAdminAsync(
        string email,
        string displayName,
        string password,
        CancellationToken cancellationToken)
    {
        if (string.IsNullOrEmpty(password) || password.Length > RetailFlowPasswordHasher.MaxPasswordLength)
        {
            throw new ArgumentException("PlatformAdmin bootstrap password length is invalid.", nameof(password));
        }

        var previousScope = _scopeAccessor.Current;
        _scopeAccessor.SetCurrent(IdentityLookupScope.ForSystemProvisioning());

        try
        {
            await using var tx = await _dbContext.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted, cancellationToken);
            try
            {
                if (_dbContext.Database.IsSqlServer())
                {
                    await _dbContext.Database.ExecuteSqlRawAsync(
                        "EXEC sp_getapplock @Resource = N'RetailFlow:PlatformBootstrap', @LockMode = N'Exclusive', @LockOwner = N'Transaction', @LockTimeout = 5000;",
                        cancellationToken);
                }

                await EnsureSystemRolesSeededAsync();

                var hasPlatformAdmin = await (
                    from userRole in _dbContext.UserRoles.AsNoTracking()
                    join role in _dbContext.Roles.AsNoTracking() on userRole.RoleId equals role.Id
                    where role.NormalizedName == IdentityRoleNames.PlatformAdmin.ToUpperInvariant()
                    select userRole.UserId)
                    .AnyAsync(cancellationToken);

                if (hasPlatformAdmin)
                {
                    await tx.CommitAsync(cancellationToken);
                    return null;
                }

                var adminId = Guid.NewGuid();
                var admin = new RetailFlowIdentityUser
                {
                    Id = adminId,
                    UserName = adminId.ToString("N"),
                    Email = email.Trim(),
                    DisplayName = displayName.Trim(),
                    StoreId = null,
                    IsActive = true,
                    EmailConfirmed = false,
                    CreatedAtUtc = _timeProvider.GetUtcNow(),
                    MfaEnrollmentStatus = MfaEnrollmentStatus.NotEnrolled
                };

                var createResult = await _userManager.CreateAsync(admin, password);
                if (!createResult.Succeeded)
                {
                    if (HasPasswordScreeningUnavailable(createResult))
                    {
                        await tx.RollbackAsync(CancellationToken.None);
                        throw new PasswordScreeningUnavailableException();
                    }

                    throw new InvalidOperationException(BuildSafeIdentityError(createResult));
                }

                var roleResult = await _userManager.AddToRoleAsync(admin, IdentityRoleNames.PlatformAdmin);
                if (!roleResult.Succeeded)
                {
                    throw new InvalidOperationException(BuildSafeIdentityError(roleResult));
                }

                await tx.CommitAsync(cancellationToken);
                return admin.Id;
            }
            catch (DbUpdateException ex) when (ex.InnerException is SqlException sqlEx && (sqlEx.Number == 2601 || sqlEx.Number == 2627))
            {
                _logger.LogInformation("PlatformAdmin already provisioned concurrently; skipping bootstrap.");
                await tx.RollbackAsync(cancellationToken);
                return null;
            }
        }
        finally
        {
            if (previousScope is not null)
            {
                _scopeAccessor.SetCurrent(previousScope);
            }
            else
            {
                _scopeAccessor.Clear();
            }
        }
    }

    public async Task<bool> DeactivateUserAsync(Guid userId, CancellationToken cancellationToken)
    {
        await using var tx = await _dbContext.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted, cancellationToken);
        await UserSessionLockHelper.AcquireTransactionLockAsync(_dbContext, tx, userId, cancellationToken);

        var user = await _userManager.FindByIdAsync(userId.ToString());
        if (user is null)
        {
            return false;
        }

        user.IsActive = false;
        var updateResult = await _userManager.UpdateAsync(user);
        if (!updateResult.Succeeded)
        {
            return false;
        }

        var stampResult = await _userManager.UpdateSecurityStampAsync(user);
        if (!stampResult.Succeeded)
        {
            return false;
        }

        await _dbContext.SessionTickets
            .Where(t => t.UserId == user.Id)
            .ExecuteDeleteAsync(cancellationToken);

        await tx.CommitAsync(cancellationToken);
        return true;
    }

    public async Task<AuthenticatedUserDto> AcceptMerchantInvitationAsync(
        Guid storeId,
        AcceptMerchantInvitationCommand command,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);

        if (storeId == Guid.Empty)
        {
            throw new ArgumentException("StoreId is required.", nameof(storeId));
        }

        var rawToken = command.Token?.Trim() ?? string.Empty;
        if (string.IsNullOrWhiteSpace(rawToken) || rawToken.Length > 512)
        {
            throw new IdentityOperationException("Invalid or expired invitation token.");
        }

        var displayName = command.DisplayName?.Trim() ?? string.Empty;
        if (string.IsNullOrWhiteSpace(displayName) || displayName.Length > 150)
        {
            throw new IdentityOperationException("DisplayName is required and cannot exceed 150 characters.");
        }

        if (string.IsNullOrWhiteSpace(command.Password) ||
            command.Password.Length > RetailFlowPasswordHasher.MaxPasswordLength)
        {
            throw new IdentityOperationException("Password length is invalid.");
        }

        var store = await _dbContext.Stores
            .AsNoTracking()
            .Where(s => s.Id == storeId)
            .Select(s => new { s.Id, s.Status })
            .SingleOrDefaultAsync(cancellationToken);

        if (store is null)
        {
            throw new IdentityOperationException("Invalid or expired invitation token.");
        }

        if (store.Status != StoreStatus.Active)
        {
            throw new IdentityOperationException(
                "Invitations cannot be accepted while the store is not Active.",
                isConflict: true);
        }

        var tokenHash = SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(rawToken));
        var invitation = await _dbContext.MerchantInvitations
            .SingleOrDefaultAsync(
                i => i.StoreId == storeId && i.TokenHash == tokenHash,
                cancellationToken);

        if (invitation is null || !CryptographicOperations.FixedTimeEquals(invitation.TokenHash, tokenHash))
        {
            throw new IdentityOperationException("Invalid or expired invitation token.");
        }

        if (invitation.Status != MerchantInvitationStatus.Pending)
        {
            throw new IdentityOperationException(
                "This invitation has already been used or revoked.",
                isConflict: true);
        }

        var nowUtc = _timeProvider.GetUtcNow();
        if (invitation.ExpiresAtUtc <= nowUtc)
        {
            invitation.MarkExpired();
            await _dbContext.SaveChangesAsync(cancellationToken);
            throw new IdentityOperationException("This invitation has expired.");
        }

        var previousScope = _scopeAccessor.Current;
        _scopeAccessor.SetCurrent(IdentityLookupScope.ForStore(storeId));

        try
        {
            await EnsureSystemRolesSeededAsync();

            var existingInStore = await _dbContext.Users
                .AsNoTracking()
                .AnyAsync(
                    u => u.StoreId == storeId && u.NormalizedEmail == invitation.NormalizedEmail,
                    cancellationToken);

            if (existingInStore)
            {
                throw new IdentityOperationException(
                    "An account with this email already exists in this store.",
                    isConflict: true);
            }

            var userId = Guid.NewGuid();
            var user = new RetailFlowIdentityUser
            {
                Id = userId,
                UserName = userId.ToString("N"),
                Email = invitation.IntendedEmail,
                DisplayName = displayName,
                StoreId = storeId,
                IsActive = true,
                EmailConfirmed = true,
                CreatedAtUtc = nowUtc,
                MfaEnrollmentStatus = MfaEnrollmentStatus.NotEnrolled
            };

            await using var tx = await _dbContext.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted, cancellationToken);
            var createResult = await _userManager.CreateAsync(user, command.Password);
            if (!createResult.Succeeded)
            {
                await tx.RollbackAsync(CancellationToken.None);
                if (HasPasswordScreeningUnavailable(createResult))
                {
                    throw new PasswordScreeningUnavailableException();
                }

                throw BuildIdentityOperationException(createResult);
            }

            var roleResult = await _userManager.AddToRoleAsync(user, IdentityRoleNames.MerchantOwner);
            if (!roleResult.Succeeded)
            {
                await tx.RollbackAsync(CancellationToken.None);
                throw BuildIdentityOperationException(roleResult);
            }

            invitation.Accept(user.Id, nowUtc);
            try
            {
                await _dbContext.SaveChangesAsync(cancellationToken);
            }
            catch (DbUpdateConcurrencyException)
            {
                await tx.RollbackAsync(CancellationToken.None);
                throw new IdentityOperationException(
                    "This invitation has already been accepted or modified concurrently.",
                    isConflict: true);
            }

            await tx.CommitAsync(cancellationToken);

            return new AuthenticatedUserDto(
                user.Id,
                user.StoreId,
                user.Email!,
                user.DisplayName,
                AppRole.MerchantOwner);
        }
        finally
        {
            if (previousScope is not null)
            {
                _scopeAccessor.SetCurrent(previousScope);
            }
        }
    }

    private static readonly TimeSpan MfaChallengeLifetime = TimeSpan.FromMinutes(10);
}
