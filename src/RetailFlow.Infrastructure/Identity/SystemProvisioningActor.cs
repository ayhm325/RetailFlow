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

        var existing = await dbContext.Users
            .AsNoTracking()
            .Where(u => u.Id == UserId)
            .Select(u => new { u.IsActive, u.StoreId, u.PasswordHash })
            .SingleOrDefaultAsync(cancellationToken);

        if (existing is not null)
        {
            // Fail closed if the system actor row was tampered with to become interactive or store-bound.
            if (existing.IsActive || existing.StoreId.HasValue || existing.PasswordHash is not null)
            {
                throw new InvalidOperationException(
                    "SystemProvisioningActor invariant violated: row must remain inactive, passwordless, and platform-scoped.");
            }

            return;
        }

        var systemUser = new RetailFlowIdentityUser
        {
            Id = UserId,
            StoreId = null,
            UserName = UserName,
            NormalizedUserName = NormalizedUserName,
            Email = Email,
            NormalizedEmail = NormalizedEmail,
            DisplayName = DisplayName,
            IsActive = false,
            EmailConfirmed = false,
            PhoneNumberConfirmed = false,
            TwoFactorEnabled = false,
            LockoutEnabled = true,
            LockoutEnd = DateTimeOffset.MaxValue,
            PasswordHash = null,
            SecurityStamp = "00000000000000000000000000000000",
            ConcurrencyStamp = "00000000-0000-0000-0000-000000000001",
            MfaEnrollmentStatus = MfaEnrollmentStatus.NotEnrolled,
            CreatedAtUtc = nowUtc.ToUniversalTime()
        };

        dbContext.Users.Add(systemUser);
        try
        {
            await dbContext.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException ex) when (IsUniqueConstraintViolation(ex))
        {
            dbContext.Entry(systemUser).State = EntityState.Detached;
            var concurrent = await dbContext.Users
                .AsNoTracking()
                .Where(u => u.Id == UserId)
                .Select(u => new { u.IsActive, u.StoreId, u.PasswordHash })
                .SingleOrDefaultAsync(cancellationToken);

            if (concurrent is null || concurrent.IsActive || concurrent.StoreId.HasValue || concurrent.PasswordHash is not null)
            {
                throw new InvalidOperationException(
                    "SystemProvisioningActor could not be verified after concurrent creation.", ex);
            }
        }
    }

    private static bool IsUniqueConstraintViolation(DbUpdateException ex) =>
        ex.InnerException is SqlException sqlEx && (sqlEx.Number == 2601 || sqlEx.Number == 2627);
}
