using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;

using RetailFlow.Domain.Identity;
using RetailFlow.Infrastructure.Persistence;

namespace RetailFlow.Infrastructure.Identity;

/// <summary>
/// Explicit, persisted, non-loginable platform-scoped system actor used exclusively for
/// membership audit attribution when a provisioning operation has no persisted human actor
/// (eliminating misleading self-attribution to the newly created target user).
/// </summary>
public static class SystemProvisioningActor
{
    public static readonly Guid UserId = Guid.Parse("11111111-1111-1111-1111-111111111199");
    public const string UserName = "system-provisioning-actor";
    public const string NormalizedUserName = "SYSTEM-PROVISIONING-ACTOR";
    public const string Email = "system-provisioning@internal.invalid";
    public const string NormalizedEmail = "SYSTEM-PROVISIONING@INTERNAL.INVALID";
    public const string DisplayName = "System Provisioning Actor";
    public const string FallbackReason = "SystemProvisioning:NoPersistedActor";

    /// <summary>
    /// Resolves a valid persisted <c>MembershipAuditLogs.ActorUserId</c>.
    /// Uses <paramref name="candidateActorUserId"/> when it exists in <c>AspNetUsers</c>;
    /// otherwise ensures the explicit non-loginable <see cref="UserId"/> exists and returns it
    /// with <see cref="FallbackReason"/>.
    /// </summary>
    public static async Task<(Guid ActorUserId, string? AttributionReason)> ResolveAuditActorAsync(
        RetailFlowDbContext dbContext,
        Guid? candidateActorUserId,
        DateTimeOffset nowUtc,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(dbContext);

        if (candidateActorUserId is { } candidate && candidate != Guid.Empty)
        {
            var exists = await dbContext.Users
                .AsNoTracking()
                .AnyAsync(u => u.Id == candidate, cancellationToken);
            if (exists)
            {
                return (candidate, null);
            }
        }

        await EnsureExistsAsync(dbContext, nowUtc, cancellationToken);
        return (UserId, FallbackReason);
    }

    public static async Task EnsureExistsAsync(
        RetailFlowDbContext dbContext,
        DateTimeOffset nowUtc,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(dbContext);

        if (await TryVerifyExistingAsync(dbContext, cancellationToken))
        {
            return;
        }

        // Insert via parameterized SQL instead of SaveChangesAsync so unrelated tracked
        // entities in the caller's DbContext are never prematurely flushed, while still
        // participating in the caller's active database transaction if one exists.
        var createdAtUtc = nowUtc.ToUniversalTime();
        var securityStamp = "00000000000000000000000000000000";
        var concurrencyStamp = "00000000-0000-0000-0000-000000000001";
        var lockoutEnd = DateTimeOffset.MaxValue;
        var mfaNotEnrolled = (int)MfaEnrollmentStatus.NotEnrolled;

        try
        {
            await dbContext.Database.ExecuteSqlInterpolatedAsync($"""
                INSERT INTO dbo.[AspNetUsers] (
                    [Id], [AccessFailedCount], [ConcurrencyStamp], [CreatedAtUtc],
                    [DisplayName], [Email], [EmailConfirmed], [IsActive],
                    [LastUsedTotpTimeStep], [LockoutEnabled], [LockoutEnd],
                    [MfaEnrollmentStatus], [MfaFailedAttempts], [MfaLockoutEndUtc],
                    [MfaPendingExpiresAtUtc], [NormalizedEmail], [NormalizedUserName],
                    [PasswordHash], [PhoneNumber], [PhoneNumberConfirmed],
                    [ProtectedPendingAuthenticatorKey], [SecurityStamp], [StoreId],
                    [TwoFactorEnabled], [UserName])
                VALUES (
                    {UserId}, {0}, {concurrencyStamp}, {createdAtUtc},
                    {DisplayName}, {Email}, {false}, {false},
                    {(long?)null}, {true}, {lockoutEnd},
                    {mfaNotEnrolled}, {0}, {(DateTimeOffset?)null},
                    {(DateTimeOffset?)null}, {NormalizedEmail}, {NormalizedUserName},
                    {(string?)null}, {(string?)null}, {false},
                    {(string?)null}, {securityStamp}, {(Guid?)null},
                    {false}, {UserName});
                """, cancellationToken);
        }
        catch (SqlException sqlEx) when (sqlEx.Number == 2601 || sqlEx.Number == 2627)
        {
            if (!await TryVerifyExistingAsync(dbContext, cancellationToken))
            {
                throw new InvalidOperationException(
                    "SystemProvisioningActor could not be verified after concurrent creation.", sqlEx);
            }
        }
    }

    private static async Task<bool> TryVerifyExistingAsync(
        RetailFlowDbContext dbContext,
        CancellationToken cancellationToken)
    {
        var existing = await dbContext.Users
            .AsNoTracking()
            .Where(u => u.Id == UserId)
            .Select(u => new
            {
                u.IsActive,
                u.StoreId,
                u.PasswordHash,
                u.LockoutEnabled,
                u.LockoutEnd,
                u.TwoFactorEnabled,
                u.MfaEnrollmentStatus,
                u.EmailConfirmed,
                u.PhoneNumberConfirmed
            })
            .SingleOrDefaultAsync(cancellationToken);

        if (existing is null)
        {
            return false;
        }

        // Fail closed if the system actor row was tampered with to become interactive,
        // store-bound, unlocked, MFA-enabled, assigned any identity role, or given a merchant membership.
        var hasRoles = await dbContext.UserRoles
            .AsNoTracking()
            .AnyAsync(ur => ur.UserId == UserId, cancellationToken);

        var hasMemberships = await dbContext.MerchantAccountMemberships
            .AsNoTracking()
            .AnyAsync(m => m.UserId == UserId, cancellationToken);

        var isPermanentlyLocked = existing.LockoutEnd.HasValue
            && existing.LockoutEnd.Value.UtcDateTime.Year >= 9999;

        if (existing.IsActive
            || existing.StoreId.HasValue
            || existing.PasswordHash is not null
            || !existing.LockoutEnabled
            || !isPermanentlyLocked
            || existing.TwoFactorEnabled
            || existing.MfaEnrollmentStatus != MfaEnrollmentStatus.NotEnrolled
            || existing.EmailConfirmed
            || existing.PhoneNumberConfirmed
            || hasRoles
            || hasMemberships)
        {
            throw new InvalidOperationException(
                "SystemProvisioningActor invariant violated: row must remain inactive, passwordless, permanently locked out, MFA-free, roleless, membershipless, and platform-scoped.");
        }

        return true;
    }
}
