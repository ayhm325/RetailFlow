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
    public async Task<bool> ChangePasswordAsync(
        Guid userId,
        ChangePasswordCommand command,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);

        if (string.IsNullOrEmpty(command.CurrentPassword) || string.IsNullOrEmpty(command.NewPassword))
        {
            return false;
        }

        await using var tx = await _dbContext.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted, cancellationToken);
        await UserSessionLockHelper.AcquireTransactionLockAsync(_dbContext, tx, userId, cancellationToken);

        var user = await _userManager.FindByIdAsync(userId.ToString());
        if (user is null || !user.IsActive)
        {
            return false;
        }

        var result = await _userManager.ChangePasswordAsync(user, command.CurrentPassword, command.NewPassword);
        if (!result.Succeeded)
        {
            if (HasPasswordScreeningUnavailable(result))
            {
                await tx.RollbackAsync(CancellationToken.None);
                throw new PasswordScreeningUnavailableException();
            }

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

        _logger.LogInformation("Audit: PasswordChanged");
        return true;
    }

    public async Task<IReadOnlyList<UserSessionDto>> GetActiveSessionsAsync(
        Guid userId,
        CancellationToken cancellationToken)
    {
        var now = _timeProvider.GetUtcNow();
        var tickets = await _dbContext.SessionTickets
            .AsNoTracking()
            .Where(t => t.UserId == userId && t.ExpiresAtUtc > now)
            .OrderByDescending(t => t.LastSeenAtUtc)
            .Select(t => new { t.Key, t.StoreId, t.CreatedAtUtc, t.LastSeenAtUtc, t.ExpiresAtUtc })
            .ToListAsync(cancellationToken);

        return tickets
            .Select(t => new UserSessionDto(
                Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(t.Key)))[..16],
                t.StoreId,
                t.CreatedAtUtc,
                t.LastSeenAtUtc,
                t.ExpiresAtUtc))
            .ToList();
    }

    public async Task<RevokeSessionsResult> RevokeAllSessionsAsync(
        Guid userId,
        CancellationToken cancellationToken)
    {
        await using var tx = await _dbContext.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted, cancellationToken);
        await UserSessionLockHelper.AcquireTransactionLockAsync(_dbContext, tx, userId, cancellationToken);

        var user = await _userManager.FindByIdAsync(userId.ToString());
        if (user is null)
        {
            return new RevokeSessionsResult(0);
        }

        await _userManager.UpdateSecurityStampAsync(user);
        var deleted = await _dbContext.SessionTickets
            .Where(t => t.UserId == user.Id)
            .ExecuteDeleteAsync(cancellationToken);

        await tx.CommitAsync(cancellationToken);

        if (_httpContextAccessor.HttpContext is not null)
        {
            await _signInManager.SignOutAsync();
        }

        _logger.LogInformation("Audit: AllSessionsRevoked Count={Count}", deleted);
        return new RevokeSessionsResult(deleted);
    }

    private Task SignInSessionAsync(
        RetailFlowIdentityUser user,
        bool isPersistent,
        bool mfaVerifiedInSession,
        bool revokeOtherSessions = false)
    {
        var props = new AuthenticationProperties { IsPersistent = isPersistent };
        if (revokeOtherSessions)
        {
            props.Items["rf_revoke_other_sessions"] = "true";
        }

        return mfaVerifiedInSession
            ? _signInManager.SignInWithClaimsAsync(user, props, [new Claim("amr", "mfa")])
            : _signInManager.SignInAsync(user, props);
    }
}
