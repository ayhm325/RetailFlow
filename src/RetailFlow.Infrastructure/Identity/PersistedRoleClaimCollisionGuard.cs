using Microsoft.EntityFrameworkCore;

using RetailFlow.Infrastructure.Persistence;

namespace RetailFlow.Infrastructure.Identity;

/// <summary>
/// Checks persisted user claims and assigned role claims for reserved RoleClaimType collisions
/// using narrow existence queries without loading full claim or role entities.
/// </summary>
public static class PersistedRoleClaimCollisionGuard
{
    public static async Task<string?> FindCollisionSourceAsync(
        RetailFlowDbContext db,
        Guid userId,
        string roleClaimType,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(db);
        ArgumentException.ThrowIfNullOrWhiteSpace(roleClaimType);

        if (await db.UserClaims
            .AsNoTracking()
            .AnyAsync(uc => uc.UserId == userId && uc.ClaimType == roleClaimType, cancellationToken))
        {
            return "user_claims";
        }

        if (await db.RoleClaims
            .AsNoTracking()
            .AnyAsync(
                rc => rc.ClaimType == roleClaimType &&
                      db.UserRoles.Any(ur => ur.UserId == userId && ur.RoleId == rc.RoleId),
                cancellationToken))
        {
            return "role_claims";
        }

        return null;
    }
}
