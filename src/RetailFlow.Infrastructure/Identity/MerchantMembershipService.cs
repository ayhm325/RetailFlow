using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;

using RetailFlow.Application.Identity;
using RetailFlow.Domain.Identity;
using RetailFlow.Infrastructure.Persistence;

namespace RetailFlow.Infrastructure.Identity;

public sealed class MerchantMembershipService : IMerchantMembershipService
{
    private readonly RetailFlowDbContext _dbContext;
    private readonly TimeProvider _timeProvider;

    public MerchantMembershipService(
        RetailFlowDbContext dbContext,
        TimeProvider timeProvider)
    {
        _dbContext = dbContext;
        _timeProvider = timeProvider;
    }

    public async Task<MembershipOperationResult<MerchantAccountMembership>> CreateAsync(
        Guid merchantAccountId,
        Guid userId,
        MerchantAccountMembershipRole role,
        Guid actorUserId,
        string? reason,
        CancellationToken cancellationToken)
    {
        var ownsTx = _dbContext.Database.CurrentTransaction is null;
        await using var tx = ownsTx
            ? await _dbContext.Database.BeginTransactionAsync(cancellationToken)
            : null;
        var activeTx = tx ?? _dbContext.Database.CurrentTransaction!;

        try
        {
            if (role == MerchantAccountMembershipRole.Owner)
            {
                await AppLockResourceFactory.AcquireAsync(
                    _dbContext,
                    activeTx,
                    AppLockResourceFactory.MerchantAccountOwnerSet(merchantAccountId),
                    AppLockMode.Exclusive,
                    cancellationToken);
            }

            await AppLockResourceFactory.AcquireAsync(
                _dbContext,
                activeTx,
                AppLockResourceFactory.MerchantAccountUser(merchantAccountId, userId),
                AppLockMode.Exclusive,
                cancellationToken);

            var existing = await _dbContext.MerchantAccountMemberships
                .SingleOrDefaultAsync(
                    m => m.MerchantAccountId == merchantAccountId && m.UserId == userId,
                    cancellationToken);

            if (existing is not null)
            {
                if (ownsTx)
                {
                    await activeTx.RollbackAsync(cancellationToken);
                }

                return MembershipOperationResult<MerchantAccountMembership>.Failure(
                    "DuplicateMembership",
                    "A membership already exists for this user in the merchant account.");
            }

            var nowUtc = _timeProvider.GetUtcNow();
            var membership = MerchantAccountMembership.Create(
                Guid.NewGuid(),
                merchantAccountId,
                userId,
                role,
                nowUtc);

            _dbContext.MerchantAccountMemberships.Add(membership);
            _dbContext.MembershipAuditLogs.Add(MembershipAuditLog.Create(
                Guid.NewGuid(),
                merchantAccountId,
                storeId: null,
                merchantAccountMembershipId: membership.Id,
                storeMembershipId: null,
                actorUserId: actorUserId,
                action: "MerchantMembershipCreated",
                previousRole: null,
                newRole: (short)role,
                previousStatus: null,
                newStatus: membership.Status,
                reason: reason,
                createdAtUtc: nowUtc));

            await _dbContext.SaveChangesAsync(cancellationToken);
            if (ownsTx)
            {
                await activeTx.CommitAsync(cancellationToken);
            }

            return MembershipOperationResult<MerchantAccountMembership>.Success(membership);
        }
        catch (DbUpdateException ex) when (IsUniqueConstraintViolation(ex))
        {
            if (ownsTx)
            {
                await activeTx.RollbackAsync(cancellationToken);
            }

            return MembershipOperationResult<MerchantAccountMembership>.Failure(
                "DuplicateMembership",
                "A membership already exists for this user in the merchant account.");
        }
    }

    public async Task<MembershipOperationResult<MerchantAccountMembership>> ChangeRoleAsync(
        Guid merchantAccountMembershipId,
        MerchantAccountMembershipRole newRole,
        Guid actorUserId,
        string? reason,
        CancellationToken cancellationToken)
    {
        var forceOwnerSetLock = newRole == MerchantAccountMembershipRole.Owner;

        for (var attempt = 0; attempt < 2; attempt++)
        {
            var meta = await _dbContext.MerchantAccountMemberships
                .AsNoTracking()
                .Where(m => m.Id == merchantAccountMembershipId)
                .Select(m => new { m.MerchantAccountId, m.Role })
                .SingleOrDefaultAsync(cancellationToken);

            if (meta is null)
            {
                return MembershipOperationResult<MerchantAccountMembership>.Failure(
                    "NotFound",
                    "Merchant account membership was not found.");
            }

            var ownsTx = _dbContext.Database.CurrentTransaction is null;
            await using var tx = ownsTx
                ? await _dbContext.Database.BeginTransactionAsync(cancellationToken)
                : null;
            var activeTx = tx ?? _dbContext.Database.CurrentTransaction!;

            var heldOwnerSetLock = forceOwnerSetLock || meta.Role == MerchantAccountMembershipRole.Owner;
            if (heldOwnerSetLock)
            {
                await AppLockResourceFactory.AcquireAsync(
                    _dbContext,
                    activeTx,
                    AppLockResourceFactory.MerchantAccountOwnerSet(meta.MerchantAccountId),
                    AppLockMode.Exclusive,
                    cancellationToken);
            }

            await AppLockResourceFactory.AcquireAsync(
                _dbContext,
                activeTx,
                AppLockResourceFactory.MerchantAccountMembership(merchantAccountMembershipId),
                AppLockMode.Exclusive,
                cancellationToken);

            var membership = await _dbContext.MerchantAccountMemberships
                .SingleOrDefaultAsync(m => m.Id == merchantAccountMembershipId, cancellationToken);

            if (membership is null)
            {
                if (ownsTx)
                {
                    await activeTx.RollbackAsync(cancellationToken);
                }

                return MembershipOperationResult<MerchantAccountMembership>.Failure(
                    "NotFound",
                    "Merchant account membership was not found.");
            }

            // Close TOCTOU: if membership was promoted to Owner between meta read and L3 lock,
            // restart with L2 acquired before L3 so Owner-set invariants remain strictly serialized.
            if (!heldOwnerSetLock && membership.Role == MerchantAccountMembershipRole.Owner)
            {
                if (ownsTx)
                {
                    await activeTx.RollbackAsync(cancellationToken);
                    _dbContext.Entry(membership).State = EntityState.Detached;
                    forceOwnerSetLock = true;
                    continue;
                }

                return MembershipOperationResult<MerchantAccountMembership>.Failure(
                    "ConcurrencyConflict",
                    "Membership role changed concurrently to Owner. Retry the operation.");
            }

            var previousRole = membership.Role;
            var previousStatus = membership.Status;

            if (previousRole == MerchantAccountMembershipRole.Owner &&
                newRole != MerchantAccountMembershipRole.Owner)
            {
                var isFoundingOwner = await _dbContext.MerchantAccounts
                    .AsNoTracking()
                    .AnyAsync(
                        a => a.Id == membership.MerchantAccountId &&
                             a.FoundingOwnerMembershipId == membership.Id,
                        cancellationToken);

                if (isFoundingOwner)
                {
                    if (ownsTx)
                    {
                        await activeTx.RollbackAsync(cancellationToken);
                    }

                    return MembershipOperationResult<MerchantAccountMembership>.Failure(
                        MerchantGovernanceErrors.FoundingOwnerProtected,
                        "The designated Founding Owner membership cannot be demoted.");
                }
            }

            if (previousRole == MerchantAccountMembershipRole.Owner &&
                newRole != MerchantAccountMembershipRole.Owner &&
                previousStatus == MembershipStatus.Active)
            {
                var otherActiveOwners = await _dbContext.MerchantAccountMemberships
                    .CountAsync(
                        m => m.MerchantAccountId == membership.MerchantAccountId &&
                             m.Id != membership.Id &&
                             m.Role == MerchantAccountMembershipRole.Owner &&
                             m.Status == MembershipStatus.Active,
                        cancellationToken);

                if (otherActiveOwners == 0)
                {
                    if (ownsTx)
                    {
                        await activeTx.RollbackAsync(cancellationToken);
                    }

                    return MembershipOperationResult<MerchantAccountMembership>.Failure(
                        "LastActiveOwner",
                        "Cannot demote the last active owner of a merchant account.");
                }
            }

            var nowUtc = _timeProvider.GetUtcNow();
            bool changed;
            try
            {
                changed = membership.ChangeRole(newRole, nowUtc, reason);
            }
            catch (InvalidOperationException ex)
            {
                if (ownsTx)
                {
                    await activeTx.RollbackAsync(cancellationToken);
                }

                return MembershipOperationResult<MerchantAccountMembership>.Failure("InvalidTransition", ex.Message);
            }
            catch (ArgumentException ex)
            {
                if (ownsTx)
                {
                    await activeTx.RollbackAsync(cancellationToken);
                }

                return MembershipOperationResult<MerchantAccountMembership>.Failure("InvalidArgument", ex.Message);
            }

            if (changed)
            {
                _dbContext.MembershipAuditLogs.Add(MembershipAuditLog.Create(
                    Guid.NewGuid(),
                    membership.MerchantAccountId,
                    storeId: null,
                    merchantAccountMembershipId: membership.Id,
                    storeMembershipId: null,
                    actorUserId: actorUserId,
                    action: "MerchantMembershipRoleChanged",
                    previousRole: (short)previousRole,
                    newRole: (short)membership.Role,
                    previousStatus: previousStatus,
                    newStatus: membership.Status,
                    reason: reason,
                    createdAtUtc: nowUtc));

                // WP-02-05: Auto-revoke pending invitations if issuer lost authority via downgrade.
                if (previousRole < newRole)
                {
                    await AutoRevokeIssuedInvitationsAsync(
                        membership.MerchantAccountId,
                        membership.Id,
                        membership.UserId,
                        actorUserId,
                        newRole,
                        nowUtc,
                        cancellationToken);
                }

                try
                {
                    await _dbContext.SaveChangesAsync(cancellationToken);
                }
                catch (DbUpdateException ex) when (MerchantGovernanceAuthorization.TryMapGovernanceSqlError(ex, out var code, out var message))
                {
                    if (ownsTx)
                    {
                        await activeTx.RollbackAsync(cancellationToken);
                    }

                    return MembershipOperationResult<MerchantAccountMembership>.Failure(code, message);
                }
            }

            if (ownsTx)
            {
                await activeTx.CommitAsync(cancellationToken);
            }

            return MembershipOperationResult<MerchantAccountMembership>.Success(membership);
        }

        return MembershipOperationResult<MerchantAccountMembership>.Failure(
            "ConcurrencyConflict",
            "Membership role changed concurrently. Retry the operation.");
    }

    public Task<MembershipOperationResult<MerchantAccountMembership>> SuspendAsync(
        Guid merchantAccountMembershipId,
        Guid actorUserId,
        string reason,
        CancellationToken cancellationToken) =>
        TransitionStatusAsync(
            merchantAccountMembershipId,
            actorUserId,
            reason,
            MembershipStatus.Suspended,
            "MerchantMembershipSuspended",
            cascadeChildren: false,
            cancellationToken);

    public Task<MembershipOperationResult<MerchantAccountMembership>> RevokeAsync(
        Guid merchantAccountMembershipId,
        Guid actorUserId,
        string reason,
        CancellationToken cancellationToken) =>
        TransitionStatusAsync(
            merchantAccountMembershipId,
            actorUserId,
            reason,
            MembershipStatus.Revoked,
            "MerchantMembershipRevoked",
            cascadeChildren: true,
            cancellationToken);

    public Task<MembershipOperationResult<MerchantAccountMembership>> ReactivateAsync(
        Guid merchantAccountMembershipId,
        Guid actorUserId,
        string? reason,
        CancellationToken cancellationToken) =>
        TransitionStatusAsync(
            merchantAccountMembershipId,
            actorUserId,
            reason,
            MembershipStatus.Active,
            "MerchantMembershipReactivated",
            cascadeChildren: false,
            cancellationToken);

    private async Task<MembershipOperationResult<MerchantAccountMembership>> TransitionStatusAsync(
        Guid merchantAccountMembershipId,
        Guid actorUserId,
        string? reason,
        MembershipStatus targetStatus,
        string auditAction,
        bool cascadeChildren,
        CancellationToken cancellationToken)
    {
        var forceOwnerSetLock = false;

        for (var attempt = 0; attempt < 2; attempt++)
        {
            var meta = await _dbContext.MerchantAccountMemberships
                .AsNoTracking()
                .Where(m => m.Id == merchantAccountMembershipId)
                .Select(m => new { m.MerchantAccountId, m.Role })
                .SingleOrDefaultAsync(cancellationToken);

            if (meta is null)
            {
                return MembershipOperationResult<MerchantAccountMembership>.Failure(
                    "NotFound",
                    "Merchant account membership was not found.");
            }

            var ownsTx = _dbContext.Database.CurrentTransaction is null;
            await using var tx = ownsTx
                ? await _dbContext.Database.BeginTransactionAsync(cancellationToken)
                : null;
            var activeTx = tx ?? _dbContext.Database.CurrentTransaction!;

            // L2 before L3 (strict canonical order)
            var heldOwnerSetLock = forceOwnerSetLock || meta.Role == MerchantAccountMembershipRole.Owner;
            if (heldOwnerSetLock)
            {
                await AppLockResourceFactory.AcquireAsync(
                    _dbContext,
                    activeTx,
                    AppLockResourceFactory.MerchantAccountOwnerSet(meta.MerchantAccountId),
                    AppLockMode.Exclusive,
                    cancellationToken);
            }

            await AppLockResourceFactory.AcquireAsync(
                _dbContext,
                activeTx,
                AppLockResourceFactory.MerchantAccountMembership(merchantAccountMembershipId),
                AppLockMode.Exclusive,
                cancellationToken);

            var membership = await _dbContext.MerchantAccountMemberships
                .SingleOrDefaultAsync(m => m.Id == merchantAccountMembershipId, cancellationToken);

            if (membership is null)
            {
                if (ownsTx)
                {
                    await activeTx.RollbackAsync(cancellationToken);
                }

                return MembershipOperationResult<MerchantAccountMembership>.Failure(
                    "NotFound",
                    "Merchant account membership was not found.");
            }

            // Close TOCTOU: if membership was promoted to Owner between meta read and L3 lock,
            // restart with L2 acquired before L3 so Owner-set invariants remain strictly serialized.
            if (!heldOwnerSetLock && membership.Role == MerchantAccountMembershipRole.Owner)
            {
                if (ownsTx)
                {
                    await activeTx.RollbackAsync(cancellationToken);
                    _dbContext.Entry(membership).State = EntityState.Detached;
                    forceOwnerSetLock = true;
                    continue;
                }

                return MembershipOperationResult<MerchantAccountMembership>.Failure(
                    "ConcurrencyConflict",
                    "Membership role changed concurrently to Owner. Retry the operation.");
            }

            var previousStatus = membership.Status;

            if (targetStatus is MembershipStatus.Suspended or MembershipStatus.Revoked &&
                membership.Role == MerchantAccountMembershipRole.Owner)
            {
                var isFoundingOwner = await _dbContext.MerchantAccounts
                    .AsNoTracking()
                    .AnyAsync(
                        a => a.Id == membership.MerchantAccountId &&
                             a.FoundingOwnerMembershipId == membership.Id,
                        cancellationToken);

                if (isFoundingOwner)
                {
                    if (ownsTx)
                    {
                        await activeTx.RollbackAsync(cancellationToken);
                    }

                    return MembershipOperationResult<MerchantAccountMembership>.Failure(
                        MerchantGovernanceErrors.FoundingOwnerProtected,
                        "The designated Founding Owner membership cannot be suspended or revoked.");
                }
            }

            if (targetStatus is MembershipStatus.Suspended or MembershipStatus.Revoked &&
                membership.Role == MerchantAccountMembershipRole.Owner &&
                previousStatus == MembershipStatus.Active)
            {
                var otherActiveOwners = await _dbContext.MerchantAccountMemberships
                    .CountAsync(
                        m => m.MerchantAccountId == membership.MerchantAccountId &&
                             m.Id != membership.Id &&
                             m.Role == MerchantAccountMembershipRole.Owner &&
                             m.Status == MembershipStatus.Active,
                        cancellationToken);

                if (otherActiveOwners == 0)
                {
                    if (ownsTx)
                    {
                        await activeTx.RollbackAsync(cancellationToken);
                    }

                    return MembershipOperationResult<MerchantAccountMembership>.Failure(
                        "LastActiveOwner",
                        "Cannot remove or suspend the last active owner of a merchant account.");
                }
            }

            var nowUtc = _timeProvider.GetUtcNow();
            bool changed;
            try
            {
                changed = targetStatus switch
                {
                    MembershipStatus.Suspended => membership.Suspend(reason ?? string.Empty, nowUtc),
                    MembershipStatus.Revoked => membership.Revoke(reason ?? string.Empty, nowUtc),
                    MembershipStatus.Active => membership.Reactivate(nowUtc, reason),
                    _ => throw new ArgumentOutOfRangeException(nameof(targetStatus))
                };
            }
            catch (InvalidOperationException ex)
            {
                if (ownsTx)
                {
                    await activeTx.RollbackAsync(cancellationToken);
                }

                return MembershipOperationResult<MerchantAccountMembership>.Failure("InvalidTransition", ex.Message);
            }
            catch (ArgumentException ex)
            {
                if (ownsTx)
                {
                    await activeTx.RollbackAsync(cancellationToken);
                }

                return MembershipOperationResult<MerchantAccountMembership>.Failure("InvalidArgument", ex.Message);
            }

            if (changed)
            {
                _dbContext.MembershipAuditLogs.Add(MembershipAuditLog.Create(
                    Guid.NewGuid(),
                    membership.MerchantAccountId,
                    storeId: null,
                    merchantAccountMembershipId: membership.Id,
                    storeMembershipId: null,
                    actorUserId: actorUserId,
                    action: auditAction,
                    previousRole: (short)membership.Role,
                    newRole: (short)membership.Role,
                    previousStatus: previousStatus,
                    newStatus: membership.Status,
                    reason: reason,
                    createdAtUtc: nowUtc));

                // WP-02-05: Auto-revoke pending invitations when issuer loses authority (Suspended / Revoked).
                if (targetStatus is MembershipStatus.Suspended or MembershipStatus.Revoked)
                {
                    await AutoRevokeIssuedInvitationsAsync(
                        membership.MerchantAccountId,
                        membership.Id,
                        membership.UserId,
                        actorUserId,
                        newRole: null,
                        nowUtc,
                        cancellationToken);
                }

                if (cascadeChildren)
                {
                    var children = await _dbContext.StoreMemberships
                        .Where(sm =>
                            sm.MerchantAccountMembershipId == membership.Id &&
                            sm.Status != MembershipStatus.Revoked)
                        .OrderBy(sm => sm.Id)
                        .ToListAsync(cancellationToken);

                    foreach (var child in children)
                    {
                        await AppLockResourceFactory.AcquireAsync(
                            _dbContext,
                            activeTx,
                            AppLockResourceFactory.StoreMembership(child.Id),
                            AppLockMode.Exclusive,
                            cancellationToken);

                        var childPrevStatus = child.Status;
                        if (child.RevokeByParent(nowUtc))
                        {
                            _dbContext.MembershipAuditLogs.Add(MembershipAuditLog.Create(
                                Guid.NewGuid(),
                                child.MerchantAccountId,
                                storeId: child.StoreId,
                                merchantAccountMembershipId: membership.Id,
                                storeMembershipId: child.Id,
                                actorUserId: actorUserId,
                                action: "StoreMembershipRevokedByParent",
                                previousRole: (short)child.Role,
                                newRole: (short)child.Role,
                                previousStatus: childPrevStatus,
                                newStatus: child.Status,
                                reason: StoreMembership.ParentMembershipRevokedReason,
                                createdAtUtc: nowUtc));
                        }
                    }
                }

                try
                {
                    await _dbContext.SaveChangesAsync(cancellationToken);
                }
                catch (DbUpdateException ex) when (MerchantGovernanceAuthorization.TryMapGovernanceSqlError(ex, out var code, out var message))
                {
                    if (ownsTx)
                    {
                        await activeTx.RollbackAsync(cancellationToken);
                    }

                    return MembershipOperationResult<MerchantAccountMembership>.Failure(code, message);
                }
            }

            if (ownsTx)
            {
                await activeTx.CommitAsync(cancellationToken);
            }

            return MembershipOperationResult<MerchantAccountMembership>.Success(membership);
        }

        return MembershipOperationResult<MerchantAccountMembership>.Failure(
            "ConcurrencyConflict",
            "Membership role changed concurrently. Retry the operation.");
    }

    private async Task AutoRevokeIssuedInvitationsAsync(
        Guid merchantAccountId,
        Guid merchantAccountMembershipId,
        Guid issuerUserId,
        Guid actorUserId,
        MerchantAccountMembershipRole? newRole,
        DateTimeOffset nowUtc,
        CancellationToken cancellationToken)
    {
        if (newRole == MerchantAccountMembershipRole.Owner)
        {
            return;
        }

        var accountStoreIds = await _dbContext.Stores
            .AsNoTracking()
            .Where(s => s.MerchantAccountId == merchantAccountId)
            .Select(s => s.Id)
            .ToListAsync(cancellationToken);

        var query = _dbContext.MerchantInvitations
            .Where(i =>
                i.InvitedByUserId == issuerUserId &&
                i.Status == MerchantInvitationStatus.Pending &&
                (i.TargetMerchantAccountId == merchantAccountId ||
                 (i.StoreId.HasValue && accountStoreIds.Contains(i.StoreId.Value))));

        if (newRole == MerchantAccountMembershipRole.Admin)
        {
            // Downgraded from Owner -> Admin: revoke pending invitations that would grant Owner.
            query = query.Where(i => i.MerchantAccountRole == MerchantAccountMembershipRole.Owner);
        }

        var pendingInvitations = await query.ToListAsync(cancellationToken);
        foreach (var inv in pendingInvitations)
        {
            inv.Revoke(nowUtc);
            _dbContext.MembershipAuditLogs.Add(MembershipAuditLog.Create(
                Guid.NewGuid(),
                merchantAccountId,
                storeId: inv.StoreId,
                merchantAccountMembershipId: merchantAccountMembershipId,
                storeMembershipId: null,
                actorUserId: actorUserId,
                action: "InvitationAutoRevoked",
                previousRole: inv.MerchantAccountRole.HasValue ? (short)inv.MerchantAccountRole.Value : null,
                newRole: null,
                previousStatus: null,
                newStatus: null,
                reason: "IssuerAuthorityLost",
                createdAtUtc: nowUtc));
        }
    }

    private static bool IsUniqueConstraintViolation(DbUpdateException ex) =>
        ex.InnerException is SqlException sqlEx && (sqlEx.Number is 2601 or 2627);
}
