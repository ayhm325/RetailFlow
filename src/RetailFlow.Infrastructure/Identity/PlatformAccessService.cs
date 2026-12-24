using System.Data;
using Microsoft.EntityFrameworkCore;
using RetailFlow.Application.Identity;
using RetailFlow.Application.Stores;
using RetailFlow.Domain.Identity;
using RetailFlow.Domain.Stores;
using RetailFlow.Infrastructure.Persistence;

namespace RetailFlow.Infrastructure.Identity;

public sealed class PlatformAccessService : IPlatformAccessService
{
    private readonly RetailFlowDbContext _dbContext;
    private readonly IPlatformAuditLogService _auditLogService;

    public PlatformAccessService(
        RetailFlowDbContext dbContext,
        IPlatformAuditLogService auditLogService)
    {
        ArgumentNullException.ThrowIfNull(dbContext);
        ArgumentNullException.ThrowIfNull(auditLogService);
        _dbContext = dbContext;
        _auditLogService = auditLogService;
    }

    public async Task<IReadOnlyList<PlatformAdminAccountDto>> ListAdminsAsync(
        CancellationToken cancellationToken)
    {
        var platformRoleNames = IdentityRoleNames.PlatformScopedRoles
            .Append(IdentityRoleNames.PlatformAdmin)
            .Select(r => r.ToUpperInvariant())
            .ToArray();

        var rows = await (
            from u in _dbContext.Users.AsNoTracking()
            where u.StoreId == null
            join ur in _dbContext.UserRoles.AsNoTracking() on u.Id equals ur.UserId
            join r in _dbContext.Roles.AsNoTracking() on ur.RoleId equals r.Id
            where r.NormalizedName != null && platformRoleNames.Contains(r.NormalizedName)
            select new
            {
                u.Id,
                Email = u.Email ?? string.Empty,
                FullName = u.DisplayName,
                u.IsActive,
                MfaEnabled = u.TwoFactorEnabled,
                u.CreatedAtUtc,
                RoleName = r.Name ?? string.Empty
            })
            .ToListAsync(cancellationToken);

        return rows
            .GroupBy(x => x.Id)
            .Select(g =>
            {
                var first = g.First();
                var roles = g
                    .Select(x => x.RoleName)
                    .Where(n => !string.IsNullOrWhiteSpace(n))
                    .Distinct(StringComparer.OrdinalIgnoreCase)
                    .OrderBy(n => n, StringComparer.OrdinalIgnoreCase)
                    .ToList();
                return new PlatformAdminAccountDto(
                    first.Id,
                    first.Email,
                    first.FullName,
                    roles,
                    first.IsActive,
                    first.MfaEnabled,
                    first.CreatedAtUtc);
            })
            .OrderBy(a => a.Email, StringComparer.OrdinalIgnoreCase)
            .ToList();
    }

    public async Task<PlatformRoleUpdateStatus> UpdateAdminRolesAsync(
        Guid userId,
        IReadOnlyList<string> roles,
        PlatformAuditActor? actor,
        CancellationToken cancellationToken)
    {
        if (userId == Guid.Empty)
        {
            return PlatformRoleUpdateStatus.NotFound;
        }

        if (roles is null || roles.Count == 0)
        {
            return PlatformRoleUpdateStatus.InvalidRole;
        }

        var normalizedRequested = new List<string>();
        foreach (var raw in roles)
        {
            var trimmed = raw?.Trim() ?? string.Empty;
            var match = IdentityRoleNames.PlatformScopedRoles
                .FirstOrDefault(r => string.Equals(r, trimmed, StringComparison.OrdinalIgnoreCase));
            if (match is null)
            {
                return PlatformRoleUpdateStatus.InvalidRole;
            }
            if (!normalizedRequested.Contains(match, StringComparer.OrdinalIgnoreCase))
            {
                normalizedRequested.Add(match);
            }
        }

        await using var tx = await _dbContext.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted, cancellationToken);
        if (_dbContext.Database.IsSqlServer())
        {
            await _dbContext.Database.ExecuteSqlRawAsync(
                "EXEC sp_getapplock @Resource = N'RetailFlow:PlatformAdminRbac', @LockMode = N'Exclusive', @LockOwner = N'Transaction', @LockTimeout = 5000;",
                cancellationToken);
        }

        var user = await _dbContext.Users
            .AsNoTracking()
            .Where(u => u.Id == userId)
            .Select(u => new { u.Id, u.StoreId, u.IsActive })
            .SingleOrDefaultAsync(cancellationToken);

        if (user is null)
        {
            return PlatformRoleUpdateStatus.NotFound;
        }

        if (user.StoreId is not null)
        {
            return PlatformRoleUpdateStatus.NotPlatformAccount;
        }

        // Ensure all scoped platform role rows exist in AspNetRoles.
        var allRoles = await _dbContext.Roles.ToListAsync(cancellationToken);
        foreach (var scopedRole in IdentityRoleNames.PlatformScopedRoles)
        {
            var norm = scopedRole.ToUpperInvariant();
            if (!allRoles.Any(r => r.NormalizedName == norm))
            {
                var created = new RetailFlowIdentityRole
                {
                    Id = Guid.NewGuid(),
                    Name = scopedRole,
                    NormalizedName = norm,
                    ConcurrencyStamp = Guid.NewGuid().ToString()
                };
                _dbContext.Roles.Add(created);
                allRoles.Add(created);
            }
        }

        await _dbContext.SaveChangesAsync(cancellationToken);

        var scopedRoleIds = allRoles
            .Where(r => r.Name is not null && IdentityRoleNames.IsPlatformScopedRole(r.Name))
            .Select(r => r.Id)
            .ToHashSet();

        var superAdminRole = allRoles.First(r => r.NormalizedName == IdentityRoleNames.PlatformSuperAdmin.ToUpperInvariant());
        var legacyAdminRole = allRoles.FirstOrDefault(r => r.NormalizedName == IdentityRoleNames.PlatformAdmin.ToUpperInvariant());

        var removingSuperAdmin = !normalizedRequested.Contains(IdentityRoleNames.PlatformSuperAdmin, StringComparer.OrdinalIgnoreCase);
        if (removingSuperAdmin && user.IsActive)
        {
            var otherSuperAdminCount = await (
                from u in _dbContext.Users.AsNoTracking()
                join ur in _dbContext.UserRoles.AsNoTracking() on u.Id equals ur.UserId
                where u.Id != userId
                      && u.IsActive
                      && u.StoreId == null
                      && (ur.RoleId == superAdminRole.Id || (legacyAdminRole != null && ur.RoleId == legacyAdminRole.Id))
                select u.Id)
                .Distinct()
                .CountAsync(cancellationToken);

            if (otherSuperAdminCount == 0)
            {
                return PlatformRoleUpdateStatus.LastSuperAdminBlocked;
            }
        }

        // Replace only scoped platform roles; preserve base PlatformAdmin membership for MFA/policy envelope.
        var existingLinks = await _dbContext.UserRoles
            .Where(ur => ur.UserId == userId && scopedRoleIds.Contains(ur.RoleId))
            .ToListAsync(cancellationToken);
        _dbContext.UserRoles.RemoveRange(existingLinks);

        foreach (var roleName in normalizedRequested)
        {
            var roleEntity = allRoles.First(r => string.Equals(r.Name, roleName, StringComparison.OrdinalIgnoreCase));
            _dbContext.UserRoles.Add(new Microsoft.AspNetCore.Identity.IdentityUserRole<Guid>
            {
                UserId = userId,
                RoleId = roleEntity.Id
            });
        }

        await _dbContext.SaveChangesAsync(cancellationToken);

        await _auditLogService.RecordAsync(
            new RecordPlatformAuditLogCommand(
                Action: "PlatformAdminRolesUpdated",
                Summary: $"Updated platform roles for admin {userId}: {string.Join(", ", normalizedRequested)}.",
                ActorUserId: actor?.UserId,
                ActorEmail: actor?.Email,
                CorrelationId: actor?.CorrelationId,
                IpAddress: actor?.IpAddress,
                TargetType: PlatformAuditLog.TargetTypePlatformUser,
                TargetId: userId.ToString(),
                Outcome: PlatformAuditLog.OutcomeSucceeded),
            cancellationToken);

        await tx.CommitAsync(cancellationToken);
        return PlatformRoleUpdateStatus.Succeeded;
    }
}
