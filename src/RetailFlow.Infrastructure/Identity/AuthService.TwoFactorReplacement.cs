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
    public async Task<TwoFactorSetupDto?> BeginTwoFactorReplacementAsync(
        Guid userId,
        string issuer,
        BeginTwoFactorReplacementCommand command,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);

        var user = await _userManager.FindByIdAsync(userId.ToString());
        if (user is null || !user.IsActive || !user.TwoFactorEnabled)
        {
            return null;
        }

        if (!await VerifyStepUpCredentialsAsync(user, command.CurrentPassword, command.CurrentTwoFactorCode, command.RecoveryCode, cancellationToken))
        {
            return null;
        }

        var now = _timeProvider.GetUtcNow();
        var rawSecret = TotpCryptoHelper.GenerateBase32Secret();
        var expiresAt = now.Add(PendingMfaSetupLifetime);

        user.ProtectedPendingAuthenticatorKey = TotpCryptoHelper.ProtectSecret(_dataProtectionProvider, rawSecret);
        user.MfaEnrollmentStatus = MfaEnrollmentStatus.ReplacementPending;
        user.MfaPendingExpiresAtUtc = expiresAt;

        var updateResult = await _userManager.UpdateAsync(user);
        if (!updateResult.Succeeded)
        {
            return null;
        }

        _logger.LogInformation("Audit: MfaReplacementInitiated");
        return BuildSetupDto(rawSecret, issuer, user.Email ?? user.Id.ToString(), expiresAt);
    }

    public async Task<TwoFactorRecoveryCodesDto?> ConfirmTwoFactorReplacementAsync(
        Guid userId,
        ConfirmTwoFactorReplacementCommand command,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);

        var user = await _userManager.FindByIdAsync(userId.ToString());
        if (user is null ||
            !user.IsActive ||
            !user.TwoFactorEnabled ||
            user.MfaEnrollmentStatus != MfaEnrollmentStatus.ReplacementPending ||
            string.IsNullOrWhiteSpace(user.ProtectedPendingAuthenticatorKey))
        {
            return null;
        }

        var now = _timeProvider.GetUtcNow();
        if (!user.MfaPendingExpiresAtUtc.HasValue || user.MfaPendingExpiresAtUtc.Value <= now)
        {
            user.MfaEnrollmentStatus = MfaEnrollmentStatus.Enabled;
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
        if (!TotpCryptoHelper.VerifyCodeWithTimeStep(rawSecret, command.NewCode, now, out var newStep))
        {
            await RecordMfaFailureAsync(user, now, cancellationToken);
            return null;
        }

        await using var tx = await _dbContext.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted, cancellationToken);
        await UserSessionLockHelper.AcquireTransactionLockAsync(_dbContext, tx, user.Id, cancellationToken);

        var tokenResult = await _userManager.SetAuthenticationTokenAsync(user, InternalLoginProvider, AuthenticatorKeyTokenName, rawSecret);
        if (!tokenResult.Succeeded)
        {
            return null;
        }

        user.MfaEnrollmentStatus = MfaEnrollmentStatus.Enabled;
        user.ProtectedPendingAuthenticatorKey = null;
        user.MfaPendingExpiresAtUtc = null;
        user.LastUsedTotpTimeStep = newStep;
        user.MfaFailedAttempts = 0;
        user.MfaLockoutEndUtc = null;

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

        await _dbContext.SessionTickets
            .Where(t => t.UserId == user.Id)
            .ExecuteDeleteAsync(cancellationToken);

        await tx.CommitAsync(cancellationToken);

        if (_httpContextAccessor.HttpContext is not null)
        {
            await _signInManager.SignOutAsync();
        }

        _logger.LogInformation("Audit: MfaReplaced");
        return new TwoFactorRecoveryCodesDto([.. recoveryCodes]);
    }
}
