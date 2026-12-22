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
    public async Task<TwoFactorSetupDto?> BeginTwoFactorSetupAsync(
        Guid userId,
        string issuer,
        BeginTwoFactorSetupCommand command,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);

        var user = await _userManager.FindByIdAsync(userId.ToString());
        if (user is null || !user.IsActive)
        {
            return null;
        }

        // Enrolled accounts must never receive their existing secret or re-enter initial setup.
        if (user.TwoFactorEnabled ||
            user.MfaEnrollmentStatus is MfaEnrollmentStatus.Enabled or MfaEnrollmentStatus.ReplacementPending)
        {
            return null;
        }

        if (string.IsNullOrEmpty(command.CurrentPassword) ||
            !await _userManager.CheckPasswordAsync(user, command.CurrentPassword))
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

        _logger.LogInformation("Audit: MfaSetupInitiated");
        return BuildSetupDto(rawSecret, issuer, user.Email ?? user.Id.ToString(), expiresAt);
    }

    public async Task<TwoFactorRecoveryCodesDto?> EnableTwoFactorAsync(
        Guid userId,
        EnableTwoFactorCommand command,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);

        var user = await _userManager.FindByIdAsync(userId.ToString());
        if (user is null ||
            !user.IsActive ||
            user.TwoFactorEnabled ||
            user.MfaEnrollmentStatus != MfaEnrollmentStatus.EnrollmentPending ||
            string.IsNullOrWhiteSpace(user.ProtectedPendingAuthenticatorKey))
        {
            return null;
        }

        var now = _timeProvider.GetUtcNow();
        if (!user.MfaPendingExpiresAtUtc.HasValue || user.MfaPendingExpiresAtUtc.Value <= now)
        {
            user.MfaEnrollmentStatus = MfaEnrollmentStatus.NotEnrolled;
            user.ProtectedPendingAuthenticatorKey = null;
            user.MfaPendingExpiresAtUtc = null;
            await _userManager.UpdateAsync(user);
            return null;
        }

        if (user.MfaLockoutEndUtc.HasValue && user.MfaLockoutEndUtc.Value > now)
        {
            return null;
        }

        var rawSecret = TotpCryptoHelper.UnprotectSecret(_dataProtectionProvider, user.ProtectedPendingAuthenticatorKey);
        if (!await VerifyTotpAgainstSecretWithReplayAndLockoutAsync(user, rawSecret, command.Code, now, cancellationToken))
        {
            return null;
        }

        await using var tx = await _dbContext.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted, cancellationToken);
        await UserSessionLockHelper.AcquireTransactionLockAsync(_dbContext, tx, user.Id, cancellationToken);

        var tokenResult = await _userManager.SetAuthenticationTokenAsync(user, InternalLoginProvider, AuthenticatorKeyTokenName, rawSecret);
        if (!tokenResult.Succeeded)
        {
            return null;
        }

        var enableResult = await _userManager.SetTwoFactorEnabledAsync(user, true);
        if (!enableResult.Succeeded)
        {
            return null;
        }

        user.MfaEnrollmentStatus = MfaEnrollmentStatus.Enabled;
        user.ProtectedPendingAuthenticatorKey = null;
        user.MfaPendingExpiresAtUtc = null;

        var updateResult = await _userManager.UpdateAsync(user);
        if (!updateResult.Succeeded)
        {
            return null;
        }

        var stampResult = await _userManager.UpdateSecurityStampAsync(user);
        if (!stampResult.Succeeded)
        {
            return null;
        }

        var recoveryCodes = await _userManager.GenerateNewTwoFactorRecoveryCodesAsync(user, 10);
        if (recoveryCodes is null)
        {
            return null;
        }

        await tx.CommitAsync(cancellationToken);

        if (_httpContextAccessor.HttpContext is not null)
        {
            await SignInSessionAsync(user, isPersistent: true, mfaVerifiedInSession: true, revokeOtherSessions: true);
        }

        _logger.LogInformation("Audit: MfaEnabled");
        return new TwoFactorRecoveryCodesDto([.. recoveryCodes]);
    }

    public async Task<bool> DisableTwoFactorAsync(
        Guid userId,
        DisableTwoFactorCommand command,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);

        var user = await _userManager.FindByIdAsync(userId.ToString());
        if (user is null || !user.IsActive || !user.TwoFactorEnabled)
        {
            return false;
        }

        if (!await VerifyStepUpCredentialsAsync(user, command.CurrentPassword, command.TwoFactorCode, command.RecoveryCode, cancellationToken))
        {
            return false;
        }

        await using var tx = await _dbContext.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted, cancellationToken);
        await UserSessionLockHelper.AcquireTransactionLockAsync(_dbContext, tx, user.Id, cancellationToken);

        var disableResult = await _userManager.SetTwoFactorEnabledAsync(user, false);
        if (!disableResult.Succeeded)
        {
            return false;
        }

        await _userManager.RemoveAuthenticationTokenAsync(user, InternalLoginProvider, AuthenticatorKeyTokenName);

        user.MfaEnrollmentStatus = MfaEnrollmentStatus.NotEnrolled;
        user.ProtectedPendingAuthenticatorKey = null;
        user.MfaPendingExpiresAtUtc = null;
        user.LastUsedTotpTimeStep = null;
        user.MfaFailedAttempts = 0;
        user.MfaLockoutEndUtc = null;

        var updateResult = await _userManager.UpdateAsync(user);
        if (!updateResult.Succeeded)
        {
            return false;
        }

        await _userManager.UpdateSecurityStampAsync(user);
        await _dbContext.SessionTickets
            .Where(t => t.UserId == user.Id)
            .ExecuteDeleteAsync(cancellationToken);

        await tx.CommitAsync(cancellationToken);

        if (_httpContextAccessor.HttpContext is not null)
        {
            await _signInManager.SignOutAsync();
        }

        _logger.LogInformation("Audit: MfaDisabled");
        return true;
    }

    public async Task<TwoFactorRecoveryCodesDto?> RegenerateRecoveryCodesAsync(
        Guid userId,
        RegenerateRecoveryCodesCommand command,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);

        var user = await _userManager.FindByIdAsync(userId.ToString());
        if (user is null || !user.IsActive || !user.TwoFactorEnabled)
        {
            return null;
        }

        var activeSecret = await _userManager.GetAuthenticatorKeyAsync(user);
        if (string.IsNullOrWhiteSpace(activeSecret))
        {
            return null;
        }

        var now = _timeProvider.GetUtcNow();
        if (!await VerifyTotpAgainstSecretWithReplayAndLockoutAsync(user, activeSecret, command.TwoFactorCode, now, cancellationToken))
        {
            return null;
        }

        var currentHadMfa = _httpContextAccessor.HttpContext?.User?.HasClaim("amr", "mfa") == true;
        await _userManager.UpdateSecurityStampAsync(user);
        var codes = await _userManager.GenerateNewTwoFactorRecoveryCodesAsync(user, 10);
        if (codes is null)
        {
            return null;
        }

        if (_httpContextAccessor.HttpContext is not null)
        {
            await SignInSessionAsync(user, isPersistent: true, mfaVerifiedInSession: currentHadMfa, revokeOtherSessions: true);
        }

        _logger.LogInformation("Audit: MfaRecoveryCodesRegenerated");
        return new TwoFactorRecoveryCodesDto([.. codes]);
    }

    private static TwoFactorSetupDto BuildSetupDto(
        string unformattedKey,
        string issuer,
        string accountEmail,
        DateTimeOffset expiresAt)
    {
        var formattedKey = TotpCryptoHelper.FormatSharedKey(unformattedKey);
        var encodedIssuer = UrlEncoder.Default.Encode(issuer);
        var encodedEmail = UrlEncoder.Default.Encode(accountEmail);
        var authenticatorUri = string.Format(
            CultureInfo.InvariantCulture,
            "otpauth://totp/{0}:{1}?secret={2}&issuer={0}&digits=6",
            encodedIssuer,
            encodedEmail,
            unformattedKey);

        return new TwoFactorSetupDto(formattedKey, authenticatorUri, expiresAt);
    }
}
