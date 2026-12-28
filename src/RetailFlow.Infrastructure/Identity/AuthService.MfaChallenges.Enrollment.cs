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
    public async Task<TwoFactorSetupDto?> BeginMerchantMfaSetupFromChallengeAsync(
        Guid challengeId,
        byte[] tokenHash,
        Guid storeId,
        string issuer,
        CancellationToken cancellationToken)
    {
        var (challenge, user) = await ResolveValidMerchantChallengeAsync(
            challengeId,
            tokenHash,
            storeId,
            MfaChallenge.PurposeEnrollment,
            cancellationToken);

        if (challenge is null || user is null)
        {
            return null;
        }

        if (user.TwoFactorEnabled ||
            user.MfaEnrollmentStatus is MfaEnrollmentStatus.Enabled or MfaEnrollmentStatus.ReplacementPending)
        {
            return null;
        }

        var now = _timeProvider.GetUtcNow();
        var rawSecret = TotpCryptoHelper.GenerateBase32Secret();
        var expiresAt = now.Add(PendingMfaSetupLifetime);

        user.ProtectedPendingAuthenticatorKey = TotpCryptoHelper.ProtectSecret(_dataProtectionProvider, rawSecret);
        user.MfaEnrollmentStatus = MfaEnrollmentStatus.EnrollmentPending;
        user.MfaPendingExpiresAtUtc = expiresAt;

        var updateResult = await _userManager.UpdateAsync(user);
        if (!updateResult.Succeeded)
        {
            return null;
        }

        _logger.LogInformation("Audit: MerchantMfaSetupInitiated");
        return BuildSetupDto(rawSecret, issuer, user.Email ?? user.Id.ToString(), expiresAt);
    }

    public async Task<(MfaEnrollmentCompletionDto? Result, string? ErrorCode)> CompleteMerchantMfaEnrollmentFromChallengeAsync(
        Guid challengeId,
        byte[] tokenHash,
        Guid storeId,
        string code,
        CancellationToken cancellationToken)
    {
        var (challenge, user) = await ResolveValidMerchantChallengeAsync(
            challengeId,
            tokenHash,
            storeId,
            MfaChallenge.PurposeEnrollment,
            cancellationToken);

        if (challenge is null || user is null)
        {
            return (null, "MFA_CHALLENGE_INVALID");
        }

        if (user.TwoFactorEnabled ||
            user.MfaEnrollmentStatus != MfaEnrollmentStatus.EnrollmentPending ||
            string.IsNullOrWhiteSpace(user.ProtectedPendingAuthenticatorKey))
        {
            return (null, "MFA_SETUP_REQUIRED");
        }

        var now = _timeProvider.GetUtcNow();
        if (!user.MfaPendingExpiresAtUtc.HasValue || user.MfaPendingExpiresAtUtc.Value <= now)
        {
            user.MfaEnrollmentStatus = MfaEnrollmentStatus.NotEnrolled;
            user.ProtectedPendingAuthenticatorKey = null;
            user.MfaPendingExpiresAtUtc = null;
            await _userManager.UpdateAsync(user);
            return (null, "MFA_SETUP_EXPIRED");
        }

        if (user.MfaLockoutEndUtc.HasValue && user.MfaLockoutEndUtc.Value > now)
        {
            return (null, "MFA_LOCKED_OUT");
        }

        var rawSecret = TotpCryptoHelper.UnprotectSecret(_dataProtectionProvider, user.ProtectedPendingAuthenticatorKey);
        if (!await VerifyTotpAgainstSecretWithReplayAndLockoutAsync(user, rawSecret, code, now, cancellationToken))
        {
            var locked = user.MfaLockoutEndUtc.HasValue && user.MfaLockoutEndUtc.Value > now;
            return (null, locked ? "MFA_LOCKED_OUT" : "MFA_INVALID_CODE");
        }

        await using var tx = await _dbContext.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted, cancellationToken);
        await UserSessionLockHelper.AcquireTransactionLockAsync(_dbContext, tx, user.Id, cancellationToken);

        var consumedRows = await _dbContext.MfaChallenges
            .Where(c => c.Id == challenge.Id && c.StoreId == storeId && c.ConsumedAtUtc == null && c.ExpiresAtUtc > now)
            .ExecuteUpdateAsync(s => s.SetProperty(c => c.ConsumedAtUtc, now), cancellationToken);
        if (consumedRows != 1)
        {
            await tx.RollbackAsync(CancellationToken.None);
            return (null, "MFA_CHALLENGE_INVALID");
        }

        var tokenResult = await _userManager.SetAuthenticationTokenAsync(user, InternalLoginProvider, AuthenticatorKeyTokenName, rawSecret);
        if (!tokenResult.Succeeded)
        {
            await tx.RollbackAsync(CancellationToken.None);
            return (null, "MFA_ENROLLMENT_FAILED");
        }

        var enableResult = await _userManager.SetTwoFactorEnabledAsync(user, true);
        if (!enableResult.Succeeded)
        {
            await tx.RollbackAsync(CancellationToken.None);
            return (null, "MFA_ENROLLMENT_FAILED");
        }

        user.MfaEnrollmentStatus = MfaEnrollmentStatus.Enabled;
        user.ProtectedPendingAuthenticatorKey = null;
        user.MfaPendingExpiresAtUtc = null;

        var updateResult = await _userManager.UpdateAsync(user);
        if (!updateResult.Succeeded)
        {
            await tx.RollbackAsync(CancellationToken.None);
            return (null, "MFA_ENROLLMENT_FAILED");
        }

        var stampResult = await _userManager.UpdateSecurityStampAsync(user);
        if (!stampResult.Succeeded)
        {
            await tx.RollbackAsync(CancellationToken.None);
            return (null, "MFA_ENROLLMENT_FAILED");
        }

        var recoveryCodes = await _userManager.GenerateNewTwoFactorRecoveryCodesAsync(user, 10);
        if (recoveryCodes is null)
        {
            await tx.RollbackAsync(CancellationToken.None);
            return (null, "MFA_ENROLLMENT_FAILED");
        }

        await tx.CommitAsync(cancellationToken);

        if (_httpContextAccessor.HttpContext is not null)
        {
            await SignInSessionAsync(user, isPersistent: true, mfaVerifiedInSession: true, revokeOtherSessions: true);
        }

        _logger.LogInformation("Audit: MerchantMfaEnabled");
        var dto = new AuthenticatedUserDto(user.Id, user.StoreId, user.Email!, user.DisplayName, AppRole.MerchantOwner);
        return (new MfaEnrollmentCompletionDto(dto, [.. recoveryCodes]), null);
    }

    public async Task<(AuthSignInResult Result, string? ErrorCode)> VerifyMerchantMfaChallengeAsync(
        Guid challengeId,
        byte[] tokenHash,
        Guid storeId,
        VerifyMfaChallengeCommand command,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);

        var (challenge, user) = await ResolveValidMerchantChallengeAsync(
            challengeId,
            tokenHash,
            storeId,
            MfaChallenge.PurposeVerification,
            cancellationToken);

        if (challenge is null || user is null)
        {
            return (new AuthSignInResult(AuthSignInOutcome.Failed), "MFA_CHALLENGE_INVALID");
        }

        if (!user.TwoFactorEnabled)
        {
            return (new AuthSignInResult(AuthSignInOutcome.MfaEnrollmentRequired), "MFA_SETUP_REQUIRED");
        }

        var now = _timeProvider.GetUtcNow();
        if (user.MfaLockoutEndUtc.HasValue && user.MfaLockoutEndUtc.Value > now)
        {
            return (new AuthSignInResult(AuthSignInOutcome.LockedOut), "MFA_LOCKED_OUT");
        }

        var passed = false;
        if (!string.IsNullOrWhiteSpace(command.TwoFactorCode))
        {
            var activeSecret = await _userManager.GetAuthenticatorKeyAsync(user);
            if (!string.IsNullOrWhiteSpace(activeSecret))
            {
                passed = await VerifyTotpAgainstSecretWithReplayAndLockoutAsync(
                    user,
                    activeSecret,
                    command.TwoFactorCode,
                    now,
                    cancellationToken);
            }
        }
        else if (!string.IsNullOrWhiteSpace(command.RecoveryCode))
        {
            var redeemResult = await _userManager.RedeemTwoFactorRecoveryCodeAsync(
                user,
                command.RecoveryCode.Replace(" ", string.Empty, StringComparison.Ordinal));
            passed = redeemResult.Succeeded;

            if (passed)
            {
                _logger.LogInformation("Audit: MerchantMfaRecoveryCodeUsed");
            }
            else
            {
                await RecordMfaFailureAsync(user, now, cancellationToken);
            }
        }

        if (!passed)
        {
            _logger.LogWarning("Audit: MerchantMfaVerificationFailed");
            var locked = user.MfaLockoutEndUtc.HasValue && user.MfaLockoutEndUtc.Value > now;
            return (new AuthSignInResult(locked ? AuthSignInOutcome.LockedOut : AuthSignInOutcome.RequiresTwoFactor),
                locked ? "MFA_LOCKED_OUT" : "MFA_INVALID_CODE");
        }

        var consumedRows = await _dbContext.MfaChallenges
            .Where(c => c.Id == challenge.Id && c.StoreId == storeId && c.ConsumedAtUtc == null && c.ExpiresAtUtc > now)
            .ExecuteUpdateAsync(s => s.SetProperty(c => c.ConsumedAtUtc, now), cancellationToken);

        if (consumedRows != 1)
        {
            return (new AuthSignInResult(AuthSignInOutcome.Failed), "MFA_CHALLENGE_INVALID");
        }

        if (_httpContextAccessor.HttpContext is not null)
        {
            await SignInSessionAsync(user, isPersistent: true, mfaVerifiedInSession: true);
        }

        _logger.LogInformation("Audit: MerchantMfaVerificationSucceeded");
        return (new AuthSignInResult(
            AuthSignInOutcome.Succeeded,
            new AuthenticatedUserDto(user.Id, user.StoreId, user.Email!, user.DisplayName, AppRole.MerchantOwner)), null);
    }
}
