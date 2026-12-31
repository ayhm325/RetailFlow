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

        // Multiple Scoped Identities (ADR-024): acquire L0 IdentityEmail lock inside transaction
        // and enforce two-way PlatformAdmin exclusivity + per-store Customer uniqueness.
        var normalizedEmail = trimmedEmail.ToUpperInvariant();

        await using var tx = await _dbContext.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted, cancellationToken);
        try
        {
            await AppLockResourceFactory.AcquireAsync(
                _dbContext,
                tx,
                AppLockResourceFactory.IdentityEmail(normalizedEmail),
                AppLockMode.Exclusive,
                cancellationToken);
        }
        catch (AppLockAcquisitionException ex)
        {
            await tx.RollbackAsync(CancellationToken.None);
            throw new IdentityOperationException(
                ex.IsTimeout
                    ? "Could not acquire identity lock in time. Please retry."
                    : "Concurrent identity update detected. Please retry.",
                isConflict: true);
        }

        var exclusivity = await IdentityExclusivityGuard.EnsureEmailAvailableForCustomerAsync(
            _dbContext,
            storeId,
            normalizedEmail,
            cancellationToken);
        if (!exclusivity.Succeeded)
        {
            await tx.RollbackAsync(CancellationToken.None);
            return null;
        }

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
}
