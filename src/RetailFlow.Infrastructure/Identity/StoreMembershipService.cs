using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;

using RetailFlow.Application.Identity;
using RetailFlow.Domain.Identity;
using RetailFlow.Infrastructure.Persistence;

namespace RetailFlow.Infrastructure.Identity;

public sealed class StoreMembershipService : IStoreMembershipService
{
    private readonly RetailFlowDbContext _dbContext;
    private readonly TimeProvider _timeProvider;

    public StoreMembershipService(
        RetailFlowDbContext dbContext,
        TimeProvider timeProvider)
    {
        _dbContext = dbContext;
        _timeProvider = timeProvider;
    }

    public async Task<MembershipOperationResult<StoreMembership>> AssignAsync(
        Guid merchantAccountId,
        Guid storeId,
        Guid merchantAccountMembershipId,
        StoreMembershipRole role,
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
            // L3 Shared -> L4 Shared
            await AppLockResourceFactory.AcquireAsync(
                _dbContext,
                activeTx,
                AppLockResourceFactory.MerchantAccountMembership(merchantAccountMembershipId),
                AppLockMode.Shared,
                cancellationToken);

            await AppLockResourceFactory.AcquireAsync(
                _dbContext,
                activeTx,
                AppLockResourceFactory.StoreLifecycle(storeId),
                AppLockMode.Shared,
                cancellationToken);

            var parent = await _dbContext.MerchantAccountMemberships
                .AsNoTracking()
                .SingleOrDefaultAsync(
                    m => m.Id == merchantAccountMembershipId && m.MerchantAccountId == merchantAccountId,
                    cancellationToken);

            if (parent is null)
            {
                if (ownsTx)
                {
                    await activeTx.RollbackAsync(cancellationToken);
                }

                return MembershipOperationResult<StoreMembership>.Failure(
                    "ParentMembershipNotFound",
                    "Parent merchant account membership was not found for this account.");
            }

            if (parent.Status != MembershipStatus.Active)
            {
                if (ownsTx)
                {
                    await activeTx.RollbackAsync(cancellationToken);
                }

                return MembershipOperationResult<StoreMembership>.Failure(
                    "ParentMembershipNotActive",
                    "Cannot assign a store membership while the parent account membership is not active.");
            }

            var storeExists = await _dbContext.Stores
                .AsNoTracking()
                .AnyAsync(s => s.Id == storeId && s.MerchantAccountId == merchantAccountId, cancellationToken);

            if (!storeExists)
            {
                if (ownsTx)
                {
                    await activeTx.RollbackAsync(cancellationToken);
                }

                return MembershipOperationResult<StoreMembership>.Failure(
                    "StoreNotFound",
                    "Store was not found in the specified merchant account.");
            }

            var nowUtc = _timeProvider.GetUtcNow();
            var membership = StoreMembership.Create(
                Guid.NewGuid(),
                merchantAccountId,
                storeId,
                merchantAccountMembershipId,
                role,
                nowUtc);

            _dbContext.StoreMemberships.Add(membership);
            _dbContext.MembershipAuditLogs.Add(MembershipAuditLog.Create(
                Guid.NewGuid(),
                merchantAccountId,
                storeId: storeId,
                merchantAccountMembershipId: merchantAccountMembershipId,
                storeMembershipId: membership.Id,
                actorUserId: actorUserId,
                action: "StoreMembershipCreated",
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

            return MembershipOperationResult<StoreMembership>.Success(membership);
        }
        catch (DbUpdateException ex) when (IsUniqueConstraintViolation(ex))
        {
            if (ownsTx)
            {
                await activeTx.RollbackAsync(cancellationToken);
            }

            return MembershipOperationResult<StoreMembership>.Failure(
                "DuplicateStoreMembership",
                "A store membership already exists for this user in this store.");
        }
    }

    public async Task<MembershipOperationResult<StoreMembership>> SelfGrantOwnerStoreManagerAsync(
        Guid merchantAccountId,
        Guid storeId,
        Guid actorUserId,
        CancellationToken cancellationToken)
    {
        var ownerMembership = await _dbContext.MerchantAccountMemberships
            .AsNoTracking()
            .SingleOrDefaultAsync(
                m => m.MerchantAccountId == merchantAccountId &&
                     m.UserId == actorUserId &&
                     m.Role == MerchantAccountMembershipRole.Owner &&
                     m.Status == MembershipStatus.Active,
                cancellationToken);

        if (ownerMembership is null)
        {
            return MembershipOperationResult<StoreMembership>.Failure(
                "Forbidden",
                "Caller must be an active Owner of the merchant account to self-grant StoreManager.");
        }

        var existing = await _dbContext.StoreMemberships
            .SingleOrDefaultAsync(
                sm => sm.StoreId == storeId && sm.MerchantAccountMembershipId == ownerMembership.Id,
                cancellationToken);

        if (existing is null)
        {
            return await AssignAsync(
                merchantAccountId,
                storeId,
                ownerMembership.Id,
                StoreMembershipRole.StoreManager,
                actorUserId,
                "OwnerSelfGrantStoreManager",
                cancellationToken);
        }

        if (existing.Status == MembershipStatus.Active && existing.Role == StoreMembershipRole.StoreManager)
        {
            return MembershipOperationResult<StoreMembership>.Success(existing);
        }

        var ownsTx = _dbContext.Database.CurrentTransaction is null;
        await using var tx = ownsTx
            ? await _dbContext.Database.BeginTransactionAsync(cancellationToken)
            : null;
        var activeTx = tx ?? _dbContext.Database.CurrentTransaction!;

        await AppLockResourceFactory.AcquireAsync(
            _dbContext,
            activeTx,
            AppLockResourceFactory.MerchantAccountMembership(ownerMembership.Id),
            AppLockMode.Shared,
            cancellationToken);

        await AppLockResourceFactory.AcquireAsync(
            _dbContext,
            activeTx,
            AppLockResourceFactory.StoreMembership(existing.Id),
            AppLockMode.Exclusive,
            cancellationToken);

        var parentActive = await _dbContext.MerchantAccountMemberships
            .AsNoTracking()
            .AnyAsync(
                m => m.Id == ownerMembership.Id &&
                     m.Role == MerchantAccountMembershipRole.Owner &&
                     m.Status == MembershipStatus.Active,
                cancellationToken);

        if (!parentActive)
        {
            if (ownsTx)
            {
                await activeTx.RollbackAsync(cancellationToken);
            }

            return MembershipOperationResult<StoreMembership>.Failure(
                "ParentMembershipNotActive",
                "Owner account membership is no longer active.");
        }

        var nowUtc = _timeProvider.GetUtcNow();
        var prevRole = existing.Role;
        var prevStatus = existing.Status;

        var changed = false;
        if (existing.Status != MembershipStatus.Active)
        {
            changed |= existing.Reactivate(true, nowUtc, "OwnerSelfGrantStoreManager");
        }

        if (existing.Role != StoreMembershipRole.StoreManager)
        {
            changed |= existing.ChangeRole(StoreMembershipRole.StoreManager, nowUtc, "OwnerSelfGrantStoreManager");
        }

        if (changed)
        {
            _dbContext.MembershipAuditLogs.Add(MembershipAuditLog.Create(
                Guid.NewGuid(),
                existing.MerchantAccountId,
                storeId: existing.StoreId,
                merchantAccountMembershipId: existing.MerchantAccountMembershipId,
                storeMembershipId: existing.Id,
                actorUserId: actorUserId,
                action: "OwnerSelfGrantedStoreManager",
                previousRole: (short)prevRole,
                newRole: (short)existing.Role,
                previousStatus: prevStatus,
                newStatus: existing.Status,
                reason: "OwnerSelfGrantStoreManager",
                createdAtUtc: nowUtc));

            await _dbContext.SaveChangesAsync(cancellationToken);
        }

        if (ownsTx)
        {
            await activeTx.CommitAsync(cancellationToken);
        }

        return MembershipOperationResult<StoreMembership>.Success(existing);
    }

    public async Task<MembershipOperationResult<StoreMembership>> ChangeRoleAsync(
        Guid storeMembershipId,
        StoreMembershipRole newRole,
        Guid actorUserId,
        string? reason,
        CancellationToken cancellationToken)
    {
        var ownsTx = _dbContext.Database.CurrentTransaction is null;
        await using var tx = ownsTx
            ? await _dbContext.Database.BeginTransactionAsync(cancellationToken)
            : null;
        var activeTx = tx ?? _dbContext.Database.CurrentTransaction!;

        await AppLockResourceFactory.AcquireAsync(
            _dbContext,
            activeTx,
            AppLockResourceFactory.StoreMembership(storeMembershipId),
            AppLockMode.Exclusive,
            cancellationToken);

        var membership = await _dbContext.StoreMemberships
            .SingleOrDefaultAsync(sm => sm.Id == storeMembershipId, cancellationToken);

        if (membership is null)
        {
            if (ownsTx)
            {
                await activeTx.RollbackAsync(cancellationToken);
            }

            return MembershipOperationResult<StoreMembership>.Failure("NotFound", "Store membership was not found.");
        }

        var prevRole = membership.Role;
        var prevStatus = membership.Status;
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

            return MembershipOperationResult<StoreMembership>.Failure("InvalidTransition", ex.Message);
        }
        catch (ArgumentException ex)
        {
            if (ownsTx)
            {
                await activeTx.RollbackAsync(cancellationToken);
            }

            return MembershipOperationResult<StoreMembership>.Failure("InvalidArgument", ex.Message);
        }

        if (changed)
        {
            _dbContext.MembershipAuditLogs.Add(MembershipAuditLog.Create(
                Guid.NewGuid(),
                membership.MerchantAccountId,
                storeId: membership.StoreId,
                merchantAccountMembershipId: membership.MerchantAccountMembershipId,
                storeMembershipId: membership.Id,
                actorUserId: actorUserId,
                action: "StoreMembershipRoleChanged",
                previousRole: (short)prevRole,
                newRole: (short)membership.Role,
                previousStatus: prevStatus,
                newStatus: membership.Status,
                reason: reason,
                createdAtUtc: nowUtc));

            await _dbContext.SaveChangesAsync(cancellationToken);
        }

        if (ownsTx)
        {
            await activeTx.CommitAsync(cancellationToken);
        }

        return MembershipOperationResult<StoreMembership>.Success(membership);
    }

    public Task<MembershipOperationResult<StoreMembership>> SuspendAsync(
        Guid storeMembershipId,
        Guid actorUserId,
        string reason,
        CancellationToken cancellationToken) =>
        TransitionStatusAsync(
            storeMembershipId,
            actorUserId,
            reason,
            MembershipStatus.Suspended,
            "StoreMembershipSuspended",
            cancellationToken);

    public Task<MembershipOperationResult<StoreMembership>> RevokeAsync(
        Guid storeMembershipId,
        Guid actorUserId,
        string reason,
        CancellationToken cancellationToken) =>
        TransitionStatusAsync(
            storeMembershipId,
            actorUserId,
            reason,
            MembershipStatus.Revoked,
            "StoreMembershipRevoked",
            cancellationToken);

    public Task<MembershipOperationResult<StoreMembership>> ReactivateAsync(
        Guid storeMembershipId,
        Guid actorUserId,
        string? reason,
        CancellationToken cancellationToken) =>
        TransitionStatusAsync(
            storeMembershipId,
            actorUserId,
            reason,
            MembershipStatus.Active,
            "StoreMembershipReactivated",
            cancellationToken);

    private async Task<MembershipOperationResult<StoreMembership>> TransitionStatusAsync(
        Guid storeMembershipId,
        Guid actorUserId,
        string? reason,
        MembershipStatus targetStatus,
        string auditAction,
        CancellationToken cancellationToken)
    {
        var meta = await _dbContext.StoreMemberships
            .AsNoTracking()
            .Where(sm => sm.Id == storeMembershipId)
            .Select(sm => new { sm.MerchantAccountMembershipId })
            .SingleOrDefaultAsync(cancellationToken);

        if (meta is null)
        {
            return MembershipOperationResult<StoreMembership>.Failure("NotFound", "Store membership was not found.");
        }

        var ownsTx = _dbContext.Database.CurrentTransaction is null;
        await using var tx = ownsTx
            ? await _dbContext.Database.BeginTransactionAsync(cancellationToken)
            : null;
        var activeTx = tx ?? _dbContext.Database.CurrentTransaction!;

        // L3 Shared before L5 Exclusive (strict canonical order)
        await AppLockResourceFactory.AcquireAsync(
            _dbContext,
            activeTx,
            AppLockResourceFactory.MerchantAccountMembership(meta.MerchantAccountMembershipId),
            AppLockMode.Shared,
            cancellationToken);

        await AppLockResourceFactory.AcquireAsync(
            _dbContext,
            activeTx,
            AppLockResourceFactory.StoreMembership(storeMembershipId),
            AppLockMode.Exclusive,
            cancellationToken);

        var membership = await _dbContext.StoreMemberships
            .SingleOrDefaultAsync(sm => sm.Id == storeMembershipId, cancellationToken);

        if (membership is null)
        {
            if (ownsTx)
            {
                await activeTx.RollbackAsync(cancellationToken);
            }

            return MembershipOperationResult<StoreMembership>.Failure("NotFound", "Store membership was not found.");
        }

        var isParentActive = await _dbContext.MerchantAccountMemberships
            .AsNoTracking()
            .AnyAsync(
                m => m.Id == membership.MerchantAccountMembershipId && m.Status == MembershipStatus.Active,
                cancellationToken);

        if (targetStatus == MembershipStatus.Active && !isParentActive)
        {
            if (ownsTx)
            {
                await activeTx.RollbackAsync(cancellationToken);
            }

            return MembershipOperationResult<StoreMembership>.Failure(
                "ParentMembershipNotActive",
                "Cannot reactivate a store membership while its parent merchant account membership is not active.");
        }

        var prevStatus = membership.Status;
        var nowUtc = _timeProvider.GetUtcNow();
        bool changed;
        try
        {
            changed = targetStatus switch
            {
                MembershipStatus.Suspended => membership.Suspend(reason ?? string.Empty, nowUtc),
                MembershipStatus.Revoked => membership.Revoke(reason ?? string.Empty, nowUtc),
                MembershipStatus.Active => membership.Reactivate(isParentActive, nowUtc, reason),
                _ => throw new ArgumentOutOfRangeException(nameof(targetStatus))
            };
        }
        catch (InvalidOperationException ex)
        {
            if (ownsTx)
            {
                await activeTx.RollbackAsync(cancellationToken);
            }

            return MembershipOperationResult<StoreMembership>.Failure("InvalidTransition", ex.Message);
        }
        catch (ArgumentException ex)
        {
            if (ownsTx)
            {
                await activeTx.RollbackAsync(cancellationToken);
            }

            return MembershipOperationResult<StoreMembership>.Failure("InvalidArgument", ex.Message);
        }

        if (changed)
        {
            _dbContext.MembershipAuditLogs.Add(MembershipAuditLog.Create(
                Guid.NewGuid(),
                membership.MerchantAccountId,
                storeId: membership.StoreId,
                merchantAccountMembershipId: membership.MerchantAccountMembershipId,
                storeMembershipId: membership.Id,
                actorUserId: actorUserId,
                action: auditAction,
                previousRole: (short)membership.Role,
                newRole: (short)membership.Role,
                previousStatus: prevStatus,
                newStatus: membership.Status,
                reason: reason,
                createdAtUtc: nowUtc));

            await _dbContext.SaveChangesAsync(cancellationToken);
        }

        if (ownsTx)
        {
            await activeTx.CommitAsync(cancellationToken);
        }

        return MembershipOperationResult<StoreMembership>.Success(membership);
    }

    private static bool IsUniqueConstraintViolation(DbUpdateException ex) =>
        ex.InnerException is SqlException sqlEx && (sqlEx.Number is 2601 or 2627);
}
