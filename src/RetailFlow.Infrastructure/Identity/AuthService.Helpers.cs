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
    public async Task<FreshTotpVerificationStatus> VerifyFreshTotpForMerchantOperationAsync(
        Guid storeId,
        Guid actorUserId,
        string? twoFactorCode,
        CancellationToken cancellationToken)
    {
        if (storeId == Guid.Empty || actorUserId == Guid.Empty)
        {
            return FreshTotpVerificationStatus.Forbidden;
        }

        // Persist TOTP replay/failure state independently of any outer business transaction.
        using var suppressScope = new System.Transactions.TransactionScope(
            System.Transactions.TransactionScopeOption.Suppress,
            System.Transactions.TransactionScopeAsyncFlowOption.Enabled);

        var previousScope = _scopeAccessor.Current;
        _scopeAccessor.SetCurrent(IdentityLookupScope.ForStore(storeId));
        try
        {
            var user = await _userManager.FindByIdAsync(actorUserId.ToString());
            if (user is null || !user.IsActive || user.StoreId != storeId)
            {
                return FreshTotpVerificationStatus.Forbidden;
            }

            if (!await _userManager.IsInRoleAsync(user, IdentityRoleNames.MerchantOwner))
            {
                return FreshTotpVerificationStatus.Forbidden;
            }

            if (!user.TwoFactorEnabled)
            {
                return FreshTotpVerificationStatus.MfaNotEnrolled;
            }

            var now = _timeProvider.GetUtcNow();
            if (user.MfaLockoutEndUtc.HasValue && user.MfaLockoutEndUtc.Value > now)
            {
                return FreshTotpVerificationStatus.LockedOut;
            }

            if (string.IsNullOrWhiteSpace(twoFactorCode))
            {
                return FreshTotpVerificationStatus.InvalidCode;
            }

            var activeSecret = await _userManager.GetAuthenticatorKeyAsync(user);
            if (string.IsNullOrWhiteSpace(activeSecret))
            {
                return FreshTotpVerificationStatus.MfaNotEnrolled;
            }

            if (!TotpCryptoHelper.VerifyCodeWithTimeStep(activeSecret, twoFactorCode, now, out var matchedTimeStep))
            {
                await RecordMfaFailureAsync(user, now, cancellationToken);
                return FreshTotpVerificationStatus.InvalidCode;
            }

            if (user.LastUsedTotpTimeStep.HasValue && matchedTimeStep <= user.LastUsedTotpTimeStep.Value)
            {
                _logger.LogWarning("Audit: MerchantStepUpTotpReplayRejected StoreId={StoreId}", storeId);
                return FreshTotpVerificationStatus.Replayed;
            }

            var expectedStamp = user.ConcurrencyStamp;
            var newStamp = Guid.NewGuid().ToString();
            var affected = await _dbContext.Users
                .Where(u => u.Id == user.Id &&
                            u.ConcurrencyStamp == expectedStamp &&
                            (u.LastUsedTotpTimeStep == null || u.LastUsedTotpTimeStep < matchedTimeStep))
                .ExecuteUpdateAsync(
                    setters => setters
                        .SetProperty(u => u.LastUsedTotpTimeStep, matchedTimeStep)
                        .SetProperty(u => u.MfaFailedAttempts, 0)
                        .SetProperty(u => u.MfaLockoutEndUtc, (DateTimeOffset?)null)
                        .SetProperty(u => u.ConcurrencyStamp, newStamp),
                    cancellationToken);

            if (affected != 1)
            {
                _logger.LogWarning("Audit: MerchantStepUpConcurrentTotpReplayRejected StoreId={StoreId}", storeId);
                return FreshTotpVerificationStatus.Replayed;
            }

            SyncTrackedProperty(user, u => u.LastUsedTotpTimeStep, (long?)matchedTimeStep);
            SyncTrackedProperty(user, u => u.MfaFailedAttempts, 0);
            SyncTrackedProperty(user, u => u.MfaLockoutEndUtc, (DateTimeOffset?)null);
            SyncTrackedProperty(user, u => u.ConcurrencyStamp, (string?)newStamp);

            suppressScope.Complete();
            return FreshTotpVerificationStatus.Succeeded;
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

    public async Task<FreshTotpVerificationStatus> VerifyFreshTotpForPlatformOperationAsync(
        Guid actorUserId,
        string? twoFactorCode,
        CancellationToken cancellationToken)
    {
        if (actorUserId == Guid.Empty)
        {
            return FreshTotpVerificationStatus.Forbidden;
        }

        // Persist TOTP replay/failure state independently of any outer governance transaction.
        using var suppressScope = new System.Transactions.TransactionScope(
            System.Transactions.TransactionScopeOption.Suppress,
            System.Transactions.TransactionScopeAsyncFlowOption.Enabled);

        var previousScope = _scopeAccessor.Current;
        _scopeAccessor.SetCurrent(IdentityLookupScope.ForPlatform());
        try
        {
            var user = await _userManager.FindByIdAsync(actorUserId.ToString());
            if (user is null ||
                !user.IsActive ||
                user.StoreId.HasValue ||
                user.IdentityCategory != IdentityCategory.PlatformAdmin)
            {
                return FreshTotpVerificationStatus.Forbidden;
            }

            if (!await _userManager.IsInRoleAsync(user, IdentityRoleNames.PlatformAdmin))
            {
                return FreshTotpVerificationStatus.Forbidden;
            }

            if (!user.TwoFactorEnabled)
            {
                return FreshTotpVerificationStatus.MfaNotEnrolled;
            }

            var now = _timeProvider.GetUtcNow();
            if (user.MfaLockoutEndUtc.HasValue && user.MfaLockoutEndUtc.Value > now)
            {
                return FreshTotpVerificationStatus.LockedOut;
            }

            if (string.IsNullOrWhiteSpace(twoFactorCode))
            {
                return FreshTotpVerificationStatus.InvalidCode;
            }

            var activeSecret = await _userManager.GetAuthenticatorKeyAsync(user);
            if (string.IsNullOrWhiteSpace(activeSecret))
            {
                return FreshTotpVerificationStatus.MfaNotEnrolled;
            }

            if (!TotpCryptoHelper.VerifyCodeWithTimeStep(activeSecret, twoFactorCode, now, out var matchedTimeStep))
            {
                await RecordMfaFailureAsync(user, now, cancellationToken);
                return FreshTotpVerificationStatus.InvalidCode;
            }

            if (user.LastUsedTotpTimeStep.HasValue && matchedTimeStep <= user.LastUsedTotpTimeStep.Value)
            {
                _logger.LogWarning("Audit: PlatformStepUpTotpReplayRejected ActorUserId={ActorUserId}", actorUserId);
                return FreshTotpVerificationStatus.Replayed;
            }

            var expectedStamp = user.ConcurrencyStamp;
            var newStamp = Guid.NewGuid().ToString();
            var affected = await _dbContext.Users
                .Where(u => u.Id == user.Id &&
                            u.ConcurrencyStamp == expectedStamp &&
                            (u.LastUsedTotpTimeStep == null || u.LastUsedTotpTimeStep < matchedTimeStep))
                .ExecuteUpdateAsync(
                    setters => setters
                        .SetProperty(u => u.LastUsedTotpTimeStep, matchedTimeStep)
                        .SetProperty(u => u.MfaFailedAttempts, 0)
                        .SetProperty(u => u.MfaLockoutEndUtc, (DateTimeOffset?)null)
                        .SetProperty(u => u.ConcurrencyStamp, newStamp),
                    cancellationToken);

            if (affected != 1)
            {
                _logger.LogWarning("Audit: PlatformStepUpConcurrentTotpReplayRejected ActorUserId={ActorUserId}", actorUserId);
                return FreshTotpVerificationStatus.Replayed;
            }

            SyncTrackedProperty(user, u => u.LastUsedTotpTimeStep, (long?)matchedTimeStep);
            SyncTrackedProperty(user, u => u.MfaFailedAttempts, 0);
            SyncTrackedProperty(user, u => u.MfaLockoutEndUtc, (DateTimeOffset?)null);
            SyncTrackedProperty(user, u => u.ConcurrencyStamp, (string?)newStamp);

            suppressScope.Complete();
            return FreshTotpVerificationStatus.Succeeded;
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

    private async Task<bool> VerifyStepUpCredentialsAsync(
        RetailFlowIdentityUser user,
        string? currentPassword,
        string? twoFactorCode,
        string? recoveryCode,
        CancellationToken cancellationToken)
    {
        if (string.IsNullOrEmpty(currentPassword) ||
            !await _userManager.CheckPasswordAsync(user, currentPassword))
        {
            return false;
        }

        if (!user.TwoFactorEnabled)
        {
            return true;
        }

        var now = _timeProvider.GetUtcNow();
        if (user.MfaLockoutEndUtc.HasValue && user.MfaLockoutEndUtc.Value > now)
        {
            return false;
        }

        if (!string.IsNullOrWhiteSpace(twoFactorCode))
        {
            var activeSecret = await _userManager.GetAuthenticatorKeyAsync(user);
            if (!string.IsNullOrWhiteSpace(activeSecret) &&
                await VerifyTotpAgainstSecretWithReplayAndLockoutAsync(user, activeSecret, twoFactorCode, now, cancellationToken))
            {
                return true;
            }

            return false;
        }

        if (!string.IsNullOrWhiteSpace(recoveryCode))
        {
            var redeem = await _userManager.RedeemTwoFactorRecoveryCodeAsync(
                user,
                recoveryCode.Replace(" ", string.Empty, StringComparison.Ordinal));
            if (redeem.Succeeded)
            {
                return true;
            }

            await RecordMfaFailureAsync(user, now, cancellationToken);
        }

        return false;
    }

    private async Task<bool> VerifyTotpAgainstSecretWithReplayAndLockoutAsync(
        RetailFlowIdentityUser user,
        string base32Secret,
        string? providedCode,
        DateTimeOffset now,
        CancellationToken cancellationToken)
    {
        if (user.MfaLockoutEndUtc.HasValue && user.MfaLockoutEndUtc.Value > now)
        {
            return false;
        }

        if (!TotpCryptoHelper.VerifyCodeWithTimeStep(base32Secret, providedCode, now, out var matchedTimeStep))
        {
            await RecordMfaFailureAsync(user, now, cancellationToken);
            return false;
        }

        if (user.LastUsedTotpTimeStep.HasValue && matchedTimeStep <= user.LastUsedTotpTimeStep.Value)
        {
            _logger.LogWarning("Audit: TotpReplayRejected");
            return false;
        }

        // Atomically claim the time-step, reset MFA failure state, and rotate ConcurrencyStamp
        // to prevent concurrent TOTP replay and stale UserManager overwrites.
        var expectedStamp = user.ConcurrencyStamp;
        var newStamp = Guid.NewGuid().ToString();
        var affected = await _dbContext.Users
            .Where(u => u.Id == user.Id &&
                        u.ConcurrencyStamp == expectedStamp &&
                        (u.LastUsedTotpTimeStep == null || u.LastUsedTotpTimeStep < matchedTimeStep))
            .ExecuteUpdateAsync(
                setters => setters
                    .SetProperty(u => u.LastUsedTotpTimeStep, matchedTimeStep)
                    .SetProperty(u => u.MfaFailedAttempts, 0)
                    .SetProperty(u => u.MfaLockoutEndUtc, (DateTimeOffset?)null)
                    .SetProperty(u => u.ConcurrencyStamp, newStamp),
                cancellationToken);

        if (affected != 1)
        {
            _logger.LogWarning("Audit: ConcurrentTotpReplayOrConcurrencyRejected");
            return false;
        }

        SyncTrackedProperty(user, u => u.LastUsedTotpTimeStep, (long?)matchedTimeStep);
        SyncTrackedProperty(user, u => u.MfaFailedAttempts, 0);
        SyncTrackedProperty(user, u => u.MfaLockoutEndUtc, (DateTimeOffset?)null);
        SyncTrackedProperty(user, u => u.ConcurrencyStamp, (string?)newStamp);
        return true;
    }

    private async Task RecordMfaFailureAsync(
        RetailFlowIdentityUser user,
        DateTimeOffset now,
        CancellationToken cancellationToken)
    {
        const int maxConcurrencyRetries = 5;
        var lockoutUntil = now.Add(MfaLockoutDuration);
        var expectedStamp = user.ConcurrencyStamp;

        for (var attempt = 1; attempt <= maxConcurrencyRetries; attempt++)
        {
            var newStamp = Guid.NewGuid().ToString();
            var affected = await _dbContext.Users
                .Where(u => u.Id == user.Id && u.ConcurrencyStamp == expectedStamp)
                .ExecuteUpdateAsync(
                    setters => setters
                        .SetProperty(u => u.MfaFailedAttempts, u => u.MfaFailedAttempts + 1)
                        .SetProperty(
                            u => u.MfaLockoutEndUtc,
                            u => u.MfaFailedAttempts + 1 >= MaxMfaFailedAttempts ? lockoutUntil : u.MfaLockoutEndUtc)
                        .SetProperty(u => u.ConcurrencyStamp, newStamp),
                    cancellationToken);

            if (affected == 1)
            {
                var updated = await _dbContext.Users
                    .AsNoTracking()
                    .Where(u => u.Id == user.Id)
                    .Select(u => new { u.MfaFailedAttempts, u.MfaLockoutEndUtc })
                    .SingleOrDefaultAsync(cancellationToken);

                if (updated is not null)
                {
                    SyncTrackedProperty(user, u => u.MfaFailedAttempts, updated.MfaFailedAttempts);
                    SyncTrackedProperty(user, u => u.MfaLockoutEndUtc, updated.MfaLockoutEndUtc);
                }

                SyncTrackedProperty(user, u => u.ConcurrencyStamp, (string?)newStamp);

                _logger.LogWarning(
                    "Audit: MfaVerificationFailed FailedAttempts={FailedAttempts}",
                    user.MfaFailedAttempts
                );
                return;
            }

            if (attempt < maxConcurrencyRetries)
            {
                expectedStamp = await _dbContext.Users
                    .AsNoTracking()
                    .Where(u => u.Id == user.Id)
                    .Select(u => u.ConcurrencyStamp)
                    .SingleOrDefaultAsync(cancellationToken);
            }
        }

        throw new DbUpdateConcurrencyException(
            "Failed to record MFA failure due to concurrent ConcurrencyStamp updates.");
    }

    private async Task<bool> PersistTransparentRehashIfNeededAsync(
        RetailFlowIdentityUser user,
        string previousHash,
        string password,
        CancellationToken cancellationToken)
    {
        var verifyResult = _passwordHasher.VerifyHashedPassword(user, previousHash, password);
        if (verifyResult != PasswordVerificationResult.SuccessRehashNeeded)
        {
            return true;
        }

        try
        {
            var upgradedHash = _passwordHasher.HashPassword(user, password);
            var expectedStamp = user.ConcurrencyStamp;
            var newStamp = Guid.NewGuid().ToString();

            var rowsAffected = await _dbContext.Users
                .Where(u => u.Id == user.Id &&
                            u.PasswordHash == previousHash &&
                            u.ConcurrencyStamp == expectedStamp)
                .ExecuteUpdateAsync(
                    setters => setters
                        .SetProperty(u => u.PasswordHash, upgradedHash)
                        .SetProperty(u => u.ConcurrencyStamp, newStamp),
                    cancellationToken);

            if (rowsAffected == 1)
            {
                SyncTrackedProperty(user, u => u.PasswordHash, upgradedHash);
                SyncTrackedProperty(user, u => u.ConcurrencyStamp, (string?)newStamp);
                return true;
            }

            _logger.LogWarning(
                "Audit: ConcurrentPasswordRehashRejected RowsAffected={RowsAffected}",
                rowsAffected
            );
            return false;
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Failed to persist transparent password rehash.");
            return true;
        }
    }

    /// <summary>
    /// Synchronizes an in-memory property and its EF Core Change Tracker snapshot after an
    /// ExecuteUpdateAsync call so subsequent SaveChangesAsync/UserManager calls do not treat
    /// the already-persisted value as a dirty modification against a stale OriginalValue.
    /// </summary>
    private void SyncTrackedProperty<TProperty>(
        RetailFlowIdentityUser user,
        Expression<Func<RetailFlowIdentityUser, TProperty>> propertyExpression,
        TProperty newValue)
    {
        var entry = _dbContext.Entry(user);
        var property = entry.Property(propertyExpression);
        property.CurrentValue = newValue;
        if (entry.State != EntityState.Detached)
        {
            property.OriginalValue = newValue;
            property.IsModified = false;
        }
    }

    private async Task EnsureSystemRolesSeededAsync()
    {
        foreach (var role in new[] { AppRole.Customer, AppRole.MerchantOwner, AppRole.PlatformAdmin })
        {
            var roleName = IdentityRoleNames.FromAppRole(role);
            if (!await _roleManager.RoleExistsAsync(roleName))
            {
                var identityRole = new RetailFlowIdentityRole
                {
                    Id = RetailFlowIdentityRole.GetSystemRoleId(role),
                    Name = roleName,
                    NormalizedName = roleName.ToUpperInvariant()
                };

                var result = await _roleManager.CreateAsync(identityRole);
                if (!result.Succeeded && !await _roleManager.RoleExistsAsync(roleName))
                {
                    throw new InvalidOperationException(BuildSafeIdentityError(result));
                }
            }
        }
    }

    private void EnsureScopeMatches(IdentityLookupScope expected)
    {
        var current = _scopeAccessor.Current;
        if (current is null || current != expected)
        {
            _scopeAccessor.SetCurrent(expected);
        }
    }

    private static AppRole? ResolveSingleStoreRole(IList<string> roles)
    {
        if (roles.Contains(IdentityRoleNames.PlatformAdmin, StringComparer.OrdinalIgnoreCase))
        {
            return null;
        }

        if (roles.Contains(IdentityRoleNames.MerchantOwner, StringComparer.OrdinalIgnoreCase))
        {
            return AppRole.MerchantOwner;
        }

        if (roles.Contains(IdentityRoleNames.Customer, StringComparer.OrdinalIgnoreCase))
        {
            return AppRole.Customer;
        }

        return null;
    }

    private void VerifyDummyPassword(string providedPassword)
    {
        var hash = Volatile.Read(ref _dummyPasswordHash);
        if (hash is null)
        {
            var generated = _passwordHasher.HashPassword(
                DummyPasswordUser,
                Convert.ToBase64String(RandomNumberGenerator.GetBytes(32)));
            hash = Interlocked.CompareExchange(ref _dummyPasswordHash, generated, null) ?? generated;
        }

        _ = _passwordHasher.VerifyHashedPassword(DummyPasswordUser, hash, providedPassword);
    }

    private static bool HasPasswordScreeningUnavailable(IdentityResult result) =>
        result.Errors.Any(e => string.Equals(e.Code, "PasswordScreeningUnavailable", StringComparison.Ordinal));

    private static string BuildSafeIdentityError(IdentityResult result) =>
        string.Join("; ", result.Errors.Select(e => e.Description));

    private static IdentityOperationException BuildIdentityOperationException(IdentityResult result)
    {
        var isConflict = result.Errors.Any(e =>
            string.Equals(e.Code, "DuplicateEmail", StringComparison.OrdinalIgnoreCase) ||
            string.Equals(e.Code, "DuplicateUserName", StringComparison.OrdinalIgnoreCase));
        return new IdentityOperationException(BuildSafeIdentityError(result), isConflict);
    }
}
