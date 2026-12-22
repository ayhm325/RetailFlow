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
    public Task RequestPasswordResetAsync(
        string email,
        string? storeSlug,
        CancellationToken cancellationToken) =>
        RequestOutboxEmailAsync(email, EmailCooldownPurpose.PasswordReset, cancellationToken);

    public async Task<bool> ResetPasswordAsync(ResetPasswordCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);

        if (string.IsNullOrWhiteSpace(command.Email) ||
            string.IsNullOrWhiteSpace(command.Token) ||
            string.IsNullOrWhiteSpace(command.NewPassword) ||
            command.NewPassword.Length > RetailFlowPasswordHasher.MaxPasswordLength)
        {
            return false;
        }

        var user = await _userManager.FindByEmailAsync(command.Email.Trim());
        if (user is null || !user.IsActive)
        {
            return false;
        }

        await using var tx = await _dbContext.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted, cancellationToken);
        await UserSessionLockHelper.AcquireTransactionLockAsync(_dbContext, tx, user.Id, cancellationToken);

        await _dbContext.Entry(user).ReloadAsync(cancellationToken);
        if (!user.IsActive)
        {
            return false;
        }

        var result = await _userManager.ResetPasswordAsync(user, command.Token, command.NewPassword);
        if (!result.Succeeded)
        {
            if (HasPasswordScreeningUnavailable(result))
            {
                await tx.RollbackAsync(CancellationToken.None);
                throw new PasswordScreeningUnavailableException();
            }

            return false;
        }

        await _dbContext.SessionTickets
            .Where(t => t.UserId == user.Id)
            .ExecuteDeleteAsync(cancellationToken);

        await tx.CommitAsync(cancellationToken);

        try
        {
            await _emailSender.SendSecurityNotificationAsync(
                user.Email!,
                "RetailFlow Password Changed",
                "Your RetailFlow account password was recently reset. All active sessions have been revoked.",
                cancellationToken);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            _logger.LogError(ex, "Audit: PasswordResetNotificationDeliveryFailed");
        }

        _logger.LogInformation("Audit: PasswordResetCompleted");
        return true;
    }

    public Task RequestEmailConfirmationAsync(
        string email,
        string? storeSlug,
        CancellationToken cancellationToken) =>
        RequestOutboxEmailAsync(email, EmailCooldownPurpose.EmailConfirmation, cancellationToken);

    private async Task RequestOutboxEmailAsync(
        string email,
        EmailCooldownPurpose purpose,
        CancellationToken cancellationToken)
    {
        var startedAt = _timeProvider.GetTimestamp();
        try
        {
            if (string.IsNullOrWhiteSpace(email))
            {
                return;
            }

            var user = await _userManager.FindByEmailAsync(email.Trim());
            if (user is null ||
                !user.IsActive ||
                string.IsNullOrWhiteSpace(user.NormalizedEmail) ||
                (purpose == EmailCooldownPurpose.EmailConfirmation && user.EmailConfirmed))
            {
                return;
            }

            var securityStampHash = SHA256.HashData(
                System.Text.Encoding.UTF8.GetBytes(user.SecurityStamp ?? string.Empty));

            var outcome = await _emailCooldownStore.TryReserveAndEnqueueOutboxAsync(
                user.Id,
                user.NormalizedEmail,
                user.StoreId,
                purpose,
                securityStampHash,
                cancellationToken);

            if (outcome == EmailCooldownReservationOutcome.Reserved)
            {
                _logger.LogInformation(
                    "Audit: EmailOutboxEnqueued"
                );
            }
        }
        finally
        {
            await EnforceMinimumResponseDelayAsync(startedAt, cancellationToken);
        }
    }

    private async Task EnforceMinimumResponseDelayAsync(
        long startedAt,
        CancellationToken cancellationToken)
    {
        var floorMs = _emailOutboxOptions.MinimumResponseMilliseconds;
        if (floorMs <= 0 || cancellationToken.IsCancellationRequested)
        {
            return;
        }

        var floor = TimeSpan.FromMilliseconds(floorMs);
        var elapsed = _timeProvider.GetElapsedTime(startedAt);
        if (elapsed < floor)
        {
            await Task.Delay(floor - elapsed, _timeProvider, cancellationToken);
        }
    }

    public async Task<bool> ConfirmEmailAsync(ConfirmEmailCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);

        if (command.UserId == Guid.Empty || string.IsNullOrWhiteSpace(command.Token))
        {
            return false;
        }

        var user = await _userManager.FindByIdAsync(command.UserId.ToString());
        if (user is null || !user.IsActive || user.EmailConfirmed)
        {
            return false;
        }

        var result = await _userManager.ConfirmEmailAsync(user, command.Token);
        if (result.Succeeded)
        {
            _logger.LogInformation("Audit: EmailConfirmed");
        }

        return result.Succeeded;
    }
}
