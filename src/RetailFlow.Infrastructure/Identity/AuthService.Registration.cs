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
    public async Task<AuthenticatedUserDto?> RegisterCustomerAsync(
        Guid storeId,
        RegisterCustomerCommand command,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);

        if (string.IsNullOrWhiteSpace(command.Email))
        {
            throw new IdentityOperationException("Email is required.");
        }

        if (string.IsNullOrWhiteSpace(command.DisplayName))
        {
            throw new IdentityOperationException("DisplayName is required.");
        }

        if (string.IsNullOrWhiteSpace(command.Password) ||
            command.Password.Length > RetailFlowPasswordHasher.MaxPasswordLength)
        {
            throw new IdentityOperationException("Password length is invalid.");
        }

        EnsureScopeMatches(IdentityLookupScope.ForStore(storeId));
        await EnsureSystemRolesSeededAsync();

        var trimmedEmail = command.Email.Trim();
        var userId = Guid.NewGuid();
        var user = new RetailFlowIdentityUser
        {
            Id = userId,
            UserName = userId.ToString("N"),
            Email = trimmedEmail,
            DisplayName = command.DisplayName.Trim(),
            StoreId = storeId,
            IdentityCategory = IdentityCategory.Customer,
            IsActive = true,
            EmailConfirmed = false,
            CreatedAtUtc = _timeProvider.GetUtcNow(),
            MfaEnrollmentStatus = MfaEnrollmentStatus.NotEnrolled
        };

        foreach (var validator in _userManager.PasswordValidators)
        {
            var passwordValidation = await validator.ValidateAsync(_userManager, user, command.Password);
            if (!passwordValidation.Succeeded)
            {
                if (HasPasswordScreeningUnavailable(passwordValidation))
                {
                    throw new PasswordScreeningUnavailableException();
                }

                throw BuildIdentityOperationException(passwordValidation);
            }
        }

        // Multiple Scoped Identities (ADR-024): block duplicate Customer in the same store
        // and strictly block PlatformAdmin email reuse across categories.
        var normalizedEmail = trimmedEmail.ToUpperInvariant();
        var conflicts = await _dbContext.Users
            .AsNoTracking()
            .AnyAsync(u =>
                (u.StoreId == storeId &&
                 u.IdentityCategory == IdentityCategory.Customer &&
                 u.NormalizedEmail == normalizedEmail) ||
                (u.IdentityCategory == IdentityCategory.PlatformAdmin &&
                 u.NormalizedEmail == normalizedEmail),
                cancellationToken);
        if (conflicts)
        {
            return null;
        }

        await using var tx = await _dbContext.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted, cancellationToken);
        IdentityResult createResult;
        try
        {
            createResult = await _userManager.CreateAsync(user, command.Password);
        }
        catch (DbUpdateException)
        {
            await tx.RollbackAsync(CancellationToken.None);
            return null;
        }

        if (!createResult.Succeeded)
        {
            if (createResult.Errors.Any(e =>
                    string.Equals(e.Code, "DuplicateEmail", StringComparison.Ordinal) ||
                    string.Equals(e.Code, "DuplicateUserName", StringComparison.Ordinal)))
            {
                await tx.RollbackAsync(CancellationToken.None);
                return null;
            }

            throw BuildIdentityOperationException(createResult);
        }

        var roleResult = await _userManager.AddToRoleAsync(user, IdentityRoleNames.Customer);
        if (!roleResult.Succeeded)
        {
            throw BuildIdentityOperationException(roleResult);
        }

        await tx.CommitAsync(cancellationToken);

        if (!string.IsNullOrWhiteSpace(user.NormalizedEmail))
        {
            var securityStampHash = SHA256.HashData(
                System.Text.Encoding.UTF8.GetBytes(user.SecurityStamp ?? string.Empty));
            await _emailCooldownStore.TryReserveAndEnqueueOutboxAsync(
                user.Id,
                user.NormalizedEmail,
                user.StoreId,
                EmailCooldownPurpose.EmailConfirmation,
                securityStampHash,
                cancellationToken);
        }

        return new AuthenticatedUserDto(user.Id, user.StoreId, user.Email!, user.DisplayName, AppRole.Customer);
    }

    public Task<AuthenticatedUserDto> CreateMerchantOwnerAsync(
        Guid storeId,
        CreateMerchantUserCommand command,
        CancellationToken cancellationToken) =>
        CreateMerchantOwnerAsync(storeId, command, actor: null, cancellationToken);

    public async Task<AuthenticatedUserDto> CreateMerchantOwnerAsync(
        Guid storeId,
        CreateMerchantUserCommand command,
        RetailFlow.Application.Stores.PlatformAuditActor? actor,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);

        if (storeId == Guid.Empty)
        {
            throw new ArgumentException("StoreId is required.", nameof(storeId));
        }

        if (string.IsNullOrWhiteSpace(command.Password) ||
            command.Password.Length > RetailFlowPasswordHasher.MaxPasswordLength)
        {
            throw new IdentityOperationException("Password length is invalid.");
        }

        var previousScope = _scopeAccessor.Current;
        _scopeAccessor.SetCurrent(IdentityLookupScope.ForStore(storeId));

        try
        {
            await EnsureSystemRolesSeededAsync();

            var userId = Guid.NewGuid();
            var user = new RetailFlowIdentityUser
            {
                Id = userId,
                UserName = userId.ToString("N"),
                Email = command.Email?.Trim() ?? string.Empty,
                DisplayName = command.DisplayName?.Trim() ?? string.Empty,
                StoreId = storeId,
                IdentityCategory = IdentityCategory.StoreManager,
                IsActive = true,
                EmailConfirmed = false,
                CreatedAtUtc = _timeProvider.GetUtcNow(),
                MfaEnrollmentStatus = MfaEnrollmentStatus.NotEnrolled
            };

            await using var tx = await _dbContext.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted, cancellationToken);
            var createResult = await _userManager.CreateAsync(user, command.Password);
            if (!createResult.Succeeded)
            {
                if (HasPasswordScreeningUnavailable(createResult))
                {
                    await tx.RollbackAsync(CancellationToken.None);
                    throw new PasswordScreeningUnavailableException();
                }

                throw BuildIdentityOperationException(createResult);
            }

            var roleResult = await _userManager.AddToRoleAsync(user, IdentityRoleNames.MerchantOwner);
            if (!roleResult.Succeeded)
            {
                throw BuildIdentityOperationException(roleResult);
            }

            var createdAtUtc = user.CreatedAtUtc;
            var merchantAccountId = await _dbContext.Stores
                .AsNoTracking()
                .Where(s => s.Id == storeId)
                .Select(s => (Guid?)s.MerchantAccountId)
                .SingleOrDefaultAsync(cancellationToken)
                ?? throw new InvalidOperationException($"Store '{storeId}' was not found.");

            // F-01: Provision via explicit internal system provisioning contracts (zero bypass flags).
            var accountMembershipResult = await _merchantMembershipProvisioning.CreateForSystemProvisioningAsync(
                merchantAccountId,
                user.Id,
                MerchantAccountMembershipRole.Owner,
                actor?.UserId,
                reason: null,
                cancellationToken);
            if (!accountMembershipResult.Succeeded)
            {
                await tx.RollbackAsync(CancellationToken.None);
                throw new InvalidOperationException(
                    $"Failed to provision MerchantAccountMembership ({accountMembershipResult.ErrorCode}): {accountMembershipResult.ErrorMessage}");
            }

            var storeMembershipResult = await _storeMembershipProvisioning.AssignForSystemProvisioningAsync(
                merchantAccountId,
                storeId,
                accountMembershipResult.Value!.Id,
                StoreMembershipRole.StoreManager,
                actor?.UserId,
                reason: null,
                cancellationToken);
            if (!storeMembershipResult.Succeeded)
            {
                await tx.RollbackAsync(CancellationToken.None);
                throw new InvalidOperationException(
                    $"Failed to provision StoreMembership ({storeMembershipResult.ErrorCode}): {storeMembershipResult.ErrorMessage}");
            }

            if (_auditLogService is not null)
            {
                await _auditLogService.RecordAsync(
                    new RetailFlow.Application.Stores.RecordPlatformAuditLogCommand(
                        Action: "LegacyMerchantOwnerCreated",
                        Summary: $"Created legacy merchant owner {user.Id} for store {storeId}.",
                        ActorUserId: actor?.UserId,
                        ActorEmail: actor?.Email,
                        TargetStoreId: storeId,
                        TargetStoreSlug: null,
                        CorrelationId: actor?.CorrelationId,
                        IpAddress: actor?.IpAddress,
                        TargetType: RetailFlow.Domain.Stores.PlatformAuditLog.TargetTypeMerchantUser,
                        TargetId: storeId.ToString(),
                        Outcome: RetailFlow.Domain.Stores.PlatformAuditLog.OutcomeSucceeded),
                    cancellationToken);
            }

            await tx.CommitAsync(cancellationToken);

            return new AuthenticatedUserDto(user.Id, user.StoreId, user.Email!, user.DisplayName, AppRole.MerchantOwner);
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
}
