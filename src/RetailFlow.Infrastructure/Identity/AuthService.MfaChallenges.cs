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
    private async Task<MfaChallengeTicket> CreateMfaChallengeAsync(
        Guid userId,
        Guid storeId,
        string purpose,
        DateTimeOffset now,
        CancellationToken cancellationToken)
    {
        // Invalidate any prior unconsumed challenges for this user + store.
        await _dbContext.MfaChallenges
            .Where(c => c.UserId == userId && c.StoreId == storeId && c.ConsumedAtUtc == null)
            .ExecuteUpdateAsync(s => s.SetProperty(c => c.ConsumedAtUtc, now), cancellationToken);

        var rawBytes = RandomNumberGenerator.GetBytes(32);
        var rawToken = Convert.ToBase64String(rawBytes);
        var tokenHash = SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(rawToken));
        var expiresAt = now.Add(MfaChallengeLifetime);
        var challengeId = Guid.NewGuid();

        _dbContext.MfaChallenges.Add(new MfaChallenge
        {
            Id = challengeId,
            TokenHash = tokenHash,
            UserId = userId,
            StoreId = storeId,
            Purpose = purpose,
            CreatedAtUtc = now,
            ExpiresAtUtc = expiresAt,
        });
        await _dbContext.SaveChangesAsync(cancellationToken);

        return new MfaChallengeTicket(challengeId, rawToken, userId, storeId, purpose, expiresAt);
    }

    private async Task<(MfaChallenge? Challenge, RetailFlowIdentityUser? User)> ResolveValidMerchantChallengeAsync(
        Guid challengeId,
        byte[] tokenHash,
        Guid storeId,
        string? expectedPurpose,
        CancellationToken cancellationToken)
    {
        if (challengeId == Guid.Empty || tokenHash.Length != 32 || storeId == Guid.Empty)
        {
            return (null, null);
        }

        var now = _timeProvider.GetUtcNow();
        var challenge = await _dbContext.MfaChallenges
            .SingleOrDefaultAsync(
                c => c.Id == challengeId &&
                     c.StoreId == storeId &&
                     c.ConsumedAtUtc == null &&
                     c.ExpiresAtUtc > now,
                cancellationToken);

        if (challenge is null || !CryptographicOperations.FixedTimeEquals(challenge.TokenHash, tokenHash))
        {
            return (null, null);
        }

        if (expectedPurpose is not null && !string.Equals(challenge.Purpose, expectedPurpose, StringComparison.Ordinal))
        {
            return (null, null);
        }

        var previousScope = _scopeAccessor.Current;
        _scopeAccessor.SetCurrent(IdentityLookupScope.ForStore(storeId));
        try
        {
            var user = await _userManager.FindByIdAsync(challenge.UserId.ToString());
            if (user is null || !user.IsActive || user.StoreId != storeId)
            {
                return (null, null);
            }

            if (!await _userManager.IsInRoleAsync(user, IdentityRoleNames.MerchantOwner))
            {
                return (null, null);
            }

            return (challenge, user);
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

    public async Task<MfaChallengeStatusDto> ValidateMfaChallengeAsync(
        Guid challengeId,
        byte[] tokenHash,
        Guid storeId,
        CancellationToken cancellationToken)
    {
        var (challenge, user) = await ResolveValidMerchantChallengeAsync(
            challengeId,
            tokenHash,
            storeId,
            expectedPurpose: null,
            cancellationToken);

        if (challenge is null || user is null)
        {
            return new MfaChallengeStatusDto(false, null, null);
        }

        var challengeType = string.Equals(challenge.Purpose, MfaChallenge.PurposeEnrollment, StringComparison.Ordinal)
            ? "enrollment"
            : "verification";

        return new MfaChallengeStatusDto(true, challengeType, challenge.ExpiresAtUtc);
    }

    public async Task CancelMfaChallengeAsync(
        Guid challengeId,
        byte[] tokenHash,
        Guid storeId,
        CancellationToken cancellationToken)
    {
        var (challenge, _) = await ResolveValidMerchantChallengeAsync(
            challengeId,
            tokenHash,
            storeId,
            expectedPurpose: null,
            cancellationToken);

        if (challenge is not null)
        {
            var now = _timeProvider.GetUtcNow();
            await _dbContext.MfaChallenges
                .Where(c => c.Id == challenge.Id && c.StoreId == storeId && c.ConsumedAtUtc == null)
                .ExecuteUpdateAsync(s => s.SetProperty(c => c.ConsumedAtUtc, now), cancellationToken);
        }
    }
}
