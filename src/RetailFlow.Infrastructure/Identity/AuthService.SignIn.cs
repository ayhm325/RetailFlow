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
    public async Task<AuthSignInResult> SignInStoreUserAsync(
        Guid storeId,
        LoginCommand command,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);

        if (string.IsNullOrWhiteSpace(command.Email) ||
            string.IsNullOrEmpty(command.Password) ||
            command.Password.Length > RetailFlowPasswordHasher.MaxPasswordLength)
        {
            return new AuthSignInResult(AuthSignInOutcome.Failed);
        }

        EnsureScopeMatches(IdentityLookupScope.ForStore(storeId));

        var normalizedEmail = command.Email.Trim().ToUpperInvariant();
        var user = await _dbContext.Users
            .FirstOrDefaultAsync(u =>
                u.StoreId == storeId &&
                u.NormalizedEmail == normalizedEmail &&
                u.IdentityCategory == IdentityCategory.Customer,
                cancellationToken);
        if (user is null || !user.IsActive || user.StoreId != storeId || user.IdentityCategory != IdentityCategory.Customer)
        {
            VerifyDummyPassword(command.Password);
            return new AuthSignInResult(AuthSignInOutcome.Failed);
        }

        if (!await _userManager.IsInRoleAsync(user, IdentityRoleNames.Customer) ||
            await _userManager.IsInRoleAsync(user, IdentityRoleNames.MerchantOwner) ||
            await _userManager.IsInRoleAsync(user, IdentityRoleNames.PlatformAdmin))
        {
            VerifyDummyPassword(command.Password);
            return new AuthSignInResult(AuthSignInOutcome.Failed);
        }

        return await VerifyPasswordAndSignInAsync(user, AppRole.Customer, command, cancellationToken);
    }

    public async Task<AuthSignInResult> SignInStoreTeamUserAsync(
        Guid storeId,
        LoginCommand command,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);

        if (string.IsNullOrWhiteSpace(command.Email) ||
            string.IsNullOrEmpty(command.Password) ||
            command.Password.Length > RetailFlowPasswordHasher.MaxPasswordLength)
        {
            return new AuthSignInResult(AuthSignInOutcome.Failed);
        }

        EnsureScopeMatches(IdentityLookupScope.ForStore(storeId));

        var normalizedTeamEmail = command.Email.Trim().ToUpperInvariant();
        var user = await _dbContext.Users
            .FirstOrDefaultAsync(u =>
                u.StoreId == storeId &&
                u.NormalizedEmail == normalizedTeamEmail &&
                (u.IdentityCategory == IdentityCategory.StoreManager ||
                 u.IdentityCategory == IdentityCategory.StoreStaff),
                cancellationToken);
        if (user is null ||
            !user.IsActive ||
            user.StoreId != storeId ||
            user.IdentityCategory is not (IdentityCategory.StoreManager or IdentityCategory.StoreStaff))
        {
            VerifyDummyPassword(command.Password);
            return new AuthSignInResult(AuthSignInOutcome.Failed);
        }

        if (!await _userManager.IsInRoleAsync(user, IdentityRoleNames.MerchantOwner) ||
            await _userManager.IsInRoleAsync(user, IdentityRoleNames.PlatformAdmin))
        {
            VerifyDummyPassword(command.Password);
            return new AuthSignInResult(AuthSignInOutcome.Failed);
        }

        return await VerifyPasswordAndSignInAsync(user, AppRole.MerchantOwner, command, cancellationToken);
    }

    public async Task<AuthSignInResult> SignInCompanyFoundingOwnerAsync(
        Guid merchantAccountId,
        LoginCommand command,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);

        if (merchantAccountId == Guid.Empty ||
            string.IsNullOrWhiteSpace(command.Email) ||
            string.IsNullOrEmpty(command.Password) ||
            command.Password.Length > RetailFlowPasswordHasher.MaxPasswordLength)
        {
            return new AuthSignInResult(AuthSignInOutcome.Failed);
        }

        EnsureScopeMatches(IdentityLookupScope.ForCompany(merchantAccountId));

        var normalizedCompanyEmail = command.Email.Trim().ToUpperInvariant();
        var user = await (
            from u in _dbContext.Users
            join mam in _dbContext.MerchantAccountMemberships.AsNoTracking() on u.Id equals mam.UserId
            join ma in _dbContext.MerchantAccounts.AsNoTracking() on mam.MerchantAccountId equals ma.Id
            where u.NormalizedEmail == normalizedCompanyEmail
                  && u.StoreId == null
                  && u.IdentityCategory == IdentityCategory.FoundingOwner
                  && ma.Id == merchantAccountId
                  && ma.Status == MerchantAccountStatus.Active
                  && ma.FoundingOwnerMembershipId == mam.Id
                  && mam.MerchantAccountId == merchantAccountId
                  && mam.Role == MerchantAccountMembershipRole.Owner
                  && mam.Status == MembershipStatus.Active
            select u)
            .SingleOrDefaultAsync(cancellationToken);

        if (user is null ||
            !user.IsActive ||
            !user.EmailConfirmed ||
            user.StoreId is not null ||
            user.IdentityCategory != IdentityCategory.FoundingOwner)
        {
            VerifyDummyPassword(command.Password);
            return new AuthSignInResult(AuthSignInOutcome.Failed);
        }

        if (await _userManager.IsInRoleAsync(user, IdentityRoleNames.PlatformAdmin) ||
            !await _userManager.IsInRoleAsync(user, IdentityRoleNames.MerchantOwner))
        {
            VerifyDummyPassword(command.Password);
            return new AuthSignInResult(AuthSignInOutcome.Failed);
        }

        return await VerifyPasswordAndSignInAsync(user, AppRole.MerchantOwner, command, cancellationToken);
    }

    public async Task<AuthSignInResult> SignInPlatformAdminAsync(
        LoginCommand command,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);

        if (string.IsNullOrWhiteSpace(command.Email) ||
            string.IsNullOrEmpty(command.Password) ||
            command.Password.Length > RetailFlowPasswordHasher.MaxPasswordLength)
        {
            return new AuthSignInResult(AuthSignInOutcome.Failed);
        }

        EnsureScopeMatches(IdentityLookupScope.ForPlatform());

        var normalizedPlatformEmail = command.Email.Trim().ToUpperInvariant();
        var user = await _dbContext.Users
            .SingleOrDefaultAsync(u =>
                u.StoreId == null &&
                u.IdentityCategory == IdentityCategory.PlatformAdmin &&
                u.NormalizedEmail == normalizedPlatformEmail,
                cancellationToken);
        if (user is null || !user.IsActive || user.StoreId is not null)
        {
            VerifyDummyPassword(command.Password);
            return new AuthSignInResult(AuthSignInOutcome.Failed);
        }

        if (!await _userManager.IsInRoleAsync(user, IdentityRoleNames.PlatformAdmin))
        {
            VerifyDummyPassword(command.Password);
            return new AuthSignInResult(AuthSignInOutcome.Failed);
        }

        return await VerifyPasswordAndSignInAsync(user, AppRole.PlatformAdmin, command, cancellationToken);
    }

    public Task SignOutAsync(CancellationToken cancellationToken) =>
        _signInManager.SignOutAsync();

    private async Task<AuthSignInResult> VerifyPasswordAndSignInAsync(
        RetailFlowIdentityUser user,
        AppRole role,
        LoginCommand command,
        CancellationToken cancellationToken)
    {
        var wasAlreadyLockedOut = await _userManager.IsLockedOutAsync(user);
        var wasTrackedBeforeCheck = _dbContext.Entry(user).State != EntityState.Detached;
        var storedHash = user.PasswordHash ?? string.Empty;
        var checkResult = await _signInManager.CheckPasswordSignInAsync(user, command.Password, lockoutOnFailure: true);

        if (!checkResult.Succeeded && !checkResult.IsLockedOut && !checkResult.IsNotAllowed)
        {
            var latestHash = await _dbContext.Users
                .AsNoTracking()
                .Where(u => u.Id == user.Id)
                .Select(u => u.PasswordHash)
                .SingleOrDefaultAsync(cancellationToken);

            if (!string.Equals(latestHash, storedHash, StringComparison.Ordinal))
            {
                var freshUser = await _userManager.FindByIdAsync(user.Id.ToString());
                if (freshUser is not null)
                {
                    user = freshUser;
                    wasTrackedBeforeCheck = _dbContext.Entry(user).State != EntityState.Detached;
                    storedHash = user.PasswordHash ?? string.Empty;
                    checkResult = await _signInManager.CheckPasswordSignInAsync(user, command.Password, lockoutOnFailure: true);
                }
            }
        }

        if (checkResult.IsLockedOut)
        {
            if (wasAlreadyLockedOut)
            {
                VerifyDummyPassword(command.Password);
            }

            return new AuthSignInResult(AuthSignInOutcome.LockedOut);
        }

        if (checkResult.IsNotAllowed)
        {
            VerifyDummyPassword(command.Password);
            return new AuthSignInResult(AuthSignInOutcome.NotAllowed);
        }

        if (!checkResult.Succeeded)
        {
            return new AuthSignInResult(AuthSignInOutcome.Failed);
        }

        // ScopedUserStore.UpdateAsync detaches the user when an internal Identity save (such as
        // transparent rehash inside CheckPasswordSignInAsync) fails concurrency validation.
        // Perform a single bounded reload + revalidation against the current persisted state.
        if (wasTrackedBeforeCheck && _dbContext.Entry(user).State == EntityState.Detached)
        {
            _logger.LogWarning(
                "Audit: DetachedUserAfterPasswordCheckAttemptingBoundedRevalidation"
            );

            var reloadedUser = await _userManager.FindByIdAsync(user.Id.ToString());
            if (reloadedUser is null || !reloadedUser.IsActive || reloadedUser.StoreId != user.StoreId)
            {
                return new AuthSignInResult(AuthSignInOutcome.Failed);
            }

            if (role == AppRole.PlatformAdmin)
            {
                if (reloadedUser.StoreId is not null ||
                    !await _userManager.IsInRoleAsync(reloadedUser, IdentityRoleNames.PlatformAdmin))
                {
                    return new AuthSignInResult(AuthSignInOutcome.Failed);
                }
            }
            else if (ResolveSingleStoreRole(await _userManager.GetRolesAsync(reloadedUser)) != role)
            {
                return new AuthSignInResult(AuthSignInOutcome.Failed);
            }

            user = reloadedUser;
            wasAlreadyLockedOut = await _userManager.IsLockedOutAsync(user);
            checkResult = await _signInManager.CheckPasswordSignInAsync(user, command.Password, lockoutOnFailure: true);

            if (checkResult.IsLockedOut)
            {
                if (wasAlreadyLockedOut)
                {
                    VerifyDummyPassword(command.Password);
                }

                return new AuthSignInResult(AuthSignInOutcome.LockedOut);
            }

            if (checkResult.IsNotAllowed)
            {
                VerifyDummyPassword(command.Password);
                return new AuthSignInResult(AuthSignInOutcome.NotAllowed);
            }

            if (!checkResult.Succeeded || _dbContext.Entry(user).State == EntityState.Detached)
            {
                return new AuthSignInResult(AuthSignInOutcome.Failed);
            }
        }

        var currentHash = user.PasswordHash ?? string.Empty;
        if (!await PersistTransparentRehashIfNeededAsync(user, currentHash, command.Password, cancellationToken))
        {
            return new AuthSignInResult(AuthSignInOutcome.Failed);
        }

        var mfaRequired =
            (role == AppRole.PlatformAdmin && _platformSecurityOptions.RequireAdminMfa) ||
            (role == AppRole.MerchantOwner && _platformSecurityOptions.RequireMerchantMfa);
        var mfaVerifiedInSession = false;

        if (user.TwoFactorEnabled)
        {
            var now = _timeProvider.GetUtcNow();
            if (user.MfaLockoutEndUtc.HasValue && user.MfaLockoutEndUtc.Value > now)
            {
                return new AuthSignInResult(AuthSignInOutcome.LockedOut);
            }

            if (string.IsNullOrWhiteSpace(command.TwoFactorCode) && string.IsNullOrWhiteSpace(command.RecoveryCode))
            {
                if (role == AppRole.MerchantOwner && _platformSecurityOptions.RequireMerchantMfa && user.StoreId.HasValue)
                {
                    var challenge = await CreateMfaChallengeAsync(
                        user.Id,
                        user.StoreId.Value,
                        MfaChallenge.PurposeVerification,
                        now,
                        cancellationToken);
                    _logger.LogInformation(
                        "Audit: MerchantMfaChallengeIssued"
                    );
                    return new AuthSignInResult(AuthSignInOutcome.RequiresTwoFactor, MfaChallenge: challenge);
                }

                return new AuthSignInResult(AuthSignInOutcome.RequiresTwoFactor);
            }

            var twoFactorPassed = false;
            if (!string.IsNullOrWhiteSpace(command.TwoFactorCode))
            {
                var activeSecret = await _userManager.GetAuthenticatorKeyAsync(user);
                if (!string.IsNullOrWhiteSpace(activeSecret))
                {
                    twoFactorPassed = await VerifyTotpAgainstSecretWithReplayAndLockoutAsync(
                        user,
                        activeSecret,
                        command.TwoFactorCode,
                        now,
                        cancellationToken);
                }

                if (twoFactorPassed)
                {
                    _logger.LogInformation("Audit: MfaVerificationSucceeded Method=Totp");
                }
                else
                {
                    _logger.LogWarning("Audit: MfaVerificationFailed Method=Totp");
                }
            }
            else if (!string.IsNullOrWhiteSpace(command.RecoveryCode))
            {
                var redeemResult = await _userManager.RedeemTwoFactorRecoveryCodeAsync(
                    user,
                    command.RecoveryCode.Replace(" ", string.Empty, StringComparison.Ordinal));
                twoFactorPassed = redeemResult.Succeeded;

                if (twoFactorPassed)
                {
                    _logger.LogInformation("Audit: MfaRecoveryCodeUsed");
                }
                else
                {
                    await RecordMfaFailureAsync(user, now, cancellationToken);
                    _logger.LogWarning("Audit: MfaVerificationFailed Method=RecoveryCode");
                }
            }

            if (!twoFactorPassed)
            {
                var lockedAfterFailure = user.MfaLockoutEndUtc.HasValue && user.MfaLockoutEndUtc.Value > now;
                return new AuthSignInResult(lockedAfterFailure ? AuthSignInOutcome.LockedOut : AuthSignInOutcome.RequiresTwoFactor);
            }

            mfaVerifiedInSession = true;
        }
        else if (mfaRequired)
        {
            if (role == AppRole.MerchantOwner && user.StoreId.HasValue)
            {
                var challenge = await CreateMfaChallengeAsync(
                    user.Id,
                    user.StoreId.Value,
                    MfaChallenge.PurposeEnrollment,
                    _timeProvider.GetUtcNow(),
                    cancellationToken);
                _logger.LogInformation(
                    "Audit: MerchantMfaChallengeIssued"
                );
                return new AuthSignInResult(
                    AuthSignInOutcome.MfaEnrollmentRequired,
                    MfaChallenge: challenge);
            }

            // PlatformAdmin without MFA receives a restricted enrollment-only session.
            if (_httpContextAccessor.HttpContext is not null)
            {
                await SignInSessionAsync(user, isPersistent: false, mfaVerifiedInSession: false);
            }

            return new AuthSignInResult(
                AuthSignInOutcome.MfaEnrollmentRequired,
                new AuthenticatedUserDto(user.Id, user.StoreId, user.Email!, user.DisplayName, role, MfaRequiredForPlatformAccess: true));
        }

        if (_httpContextAccessor.HttpContext is not null)
        {
            await SignInSessionAsync(user, isPersistent: true, mfaVerifiedInSession);
        }

        return new AuthSignInResult(
            AuthSignInOutcome.Succeeded,
            new AuthenticatedUserDto(user.Id, user.StoreId, user.Email!, user.DisplayName, role));
    }
}
