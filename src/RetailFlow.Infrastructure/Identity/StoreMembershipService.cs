using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;

using RetailFlow.Application.Identity;
using RetailFlow.Domain.Identity;
using RetailFlow.Infrastructure.Persistence;

namespace RetailFlow.Infrastructure.Identity;

internal readonly record struct LockedStoreMembershipScope(
    Guid? MerchantAccountMembershipId,
    Guid StoreId,
    Guid? StoreMembershipId,
    Guid TransactionId);

internal interface IStoreMembershipLockedOperations
{
    Task<MembershipOperationResult<StoreMembership>> AssignWithinLockedTransactionAsync(
        LockedStoreMembershipScope lockedScope,
        Guid merchantAccountId,
        Guid storeId,
        Guid merchantAccountMembershipId,
        StoreMembershipRole role,
        Guid actorUserId,
        string? reason,
        CancellationToken cancellationToken);

    Task<MembershipOperationResult<StoreMembership>> ChangeRoleWithinLockedTransactionAsync(
        LockedStoreMembershipScope lockedScope,
        Guid storeMembershipId,
        StoreMembershipRole newRole,
        Guid actorUserId,
        string? reason,
        CancellationToken cancellationToken);
}

public sealed class StoreMembershipService : IStoreMembershipService, IStoreMembershipLockedOperations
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

    public Task<MembershipOperationResult<StoreMembership>> AssignAsync(
        Guid merchantAccountId,
        Guid storeId,
        Guid merchantAccountMembershipId,
        StoreMembershipRole role,
        Guid actorUserId,
        string? reason,
        CancellationToken cancellationToken) =>
        AssignCoreAsync(
            merchantAccountId,
            storeId,
            merchantAccountMembershipId,
            role,
            actorUserId,
            reason,
            acquireLocks: true,
            cancellationToken);

    Task<MembershipOperationResult<StoreMembership>> IStoreMembershipLockedOperations.AssignWithinLockedTransactionAsync(
        LockedStoreMembershipScope lockedScope,
        Guid merchantAccountId,
        Guid storeId,
        Guid merchantAccountMembershipId,
        StoreMembershipRole role,
        Guid actorUserId,
        string? reason,
        CancellationToken cancellationToken) =>
        AssignCoreAsync(
            merchantAccountId,
            storeId,
            merchantAccountMembershipId,
            role,
            actorUserId,
            reason,
            acquireLocks: false,
            cancellationToken,
            lockedScope: lockedScope);

    private async Task<MembershipOperationResult<StoreMembership>> AssignCoreAsync(
        Guid merchantAccountId,
        Guid storeId,
        Guid merchantAccountMembershipId,
        StoreMembershipRole role,
        Guid actorUserId,
        string? reason,
        bool acquireLocks,
        CancellationToken cancellationToken,
        LockedStoreMembershipScope? lockedScope = null)
    {
        var ownsTx = _dbContext.Database.CurrentTransaction is null;
        if (!acquireLocks)
        {
            if (ownsTx)
            {
                throw new InvalidOperationException(
                    "AssignWithinLockedTransactionAsync requires an active caller-owned transaction holding canonical locks.");
            }

            var currentTx = _dbContext.Database.CurrentTransaction!;
            if (!lockedScope.HasValue || lockedScope.Value.TransactionId != currentTx.TransactionId)
            {
                throw new InvalidOperationException(
                    "AssignWithinLockedTransactionAsync requires a LockedStoreMembershipScope matching the active transaction.");
            }

            if (lockedScope.Value.StoreId != storeId)
            {
                throw new InvalidOperationException(
                    "AssignWithinLockedTransactionAsync requires the locked L4 StoreLifecycle scope to match the target StoreId.");
            }

            if (lockedScope.Value.MerchantAccountMembershipId.HasValue &&
                lockedScope.Value.MerchantAccountMembershipId.Value != merchantAccountMembershipId)
            {
                throw new InvalidOperationException(
                    "AssignWithinLockedTransactionAsync requires the locked L3 MerchantAccountMembership scope to match the target MerchantAccountMembershipId.");
            }

            await EnsureAppLockHeldAsync(
                currentTx,
                AppLockResourceFactory.StoreLifecycle(storeId),
                requireExclusive: false,
                "AssignWithinLockedTransactionAsync requires an L4 StoreLifecycle app lock on the target Store.",
                cancellationToken);
        }

        await using var tx = ownsTx
            ? await _dbContext.Database.BeginTransactionAsync(cancellationToken)
            : null;
        var activeTx = tx ?? _dbContext.Database.CurrentTransaction!;

        try
        {
            if (acquireLocks)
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
            }

            var parent = await _dbContext.MerchantAccountMemberships
                .AsNoTracking()
                .SingleOrDefaultAsync(
                    m => m.Id == merchantAccountMembershipId && m.MerchantAccountId == merchantAccountId,
                    cancellationToken);

            if (!acquireLocks && parent is not null)
            {
                var hasL3 = await IsAppLockHeldAsync(
                    activeTx,
                    AppLockResourceFactory.MerchantAccountMembership(merchantAccountMembershipId),
                    requireExclusive: false,
                    cancellationToken);
                var hasL2b = !hasL3 && await IsAppLockHeldAsync(
                    activeTx,
                    AppLockResourceFactory.MerchantAccountUser(merchantAccountId, parent.UserId),
                    requireExclusive: true,
                    cancellationToken);
                if (!hasL3 && !hasL2b)
                {
                    throw new InvalidOperationException(
                        "AssignWithinLockedTransactionAsync requires either an L3 MerchantAccountMembership app lock or an Exclusive L2b MerchantAccountUser app lock.");
                }
            }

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

    public Task<MembershipOperationResult<StoreMembership>> SelfGrantOwnerStoreManagerAsync(
        Guid merchantAccountId,
        Guid storeId,
        Guid actorUserId,
        CancellationToken cancellationToken) =>
        Task.FromResult(MembershipOperationResult<StoreMembership>.Failure(
            "SelfGrantForbidden",
            "Ordinary self-grant or self-reactivation of StoreManager is disabled; Store access requires an authorized grant or controlled onboarding/transfer provisioning."));

    public Task<MembershipOperationResult<StoreMembership>> ChangeRoleAsync(
        Guid storeMembershipId,
        StoreMembershipRole newRole,
        Guid actorUserId,
        string? reason,
        CancellationToken cancellationToken) =>
        ChangeRoleCoreAsync(storeMembershipId, newRole, actorUserId, reason, acquireLocks: true, cancellationToken);

    Task<MembershipOperationResult<StoreMembership>> IStoreMembershipLockedOperations.ChangeRoleWithinLockedTransactionAsync(
        LockedStoreMembershipScope lockedScope,
        Guid storeMembershipId,
        StoreMembershipRole newRole,
        Guid actorUserId,
        string? reason,
        CancellationToken cancellationToken) =>
        ChangeRoleCoreAsync(
            storeMembershipId,
            newRole,
            actorUserId,
            reason,
            acquireLocks: false,
            cancellationToken,
            lockedScope: lockedScope);

    private async Task<MembershipOperationResult<StoreMembership>> ChangeRoleCoreAsync(
        Guid storeMembershipId,
        StoreMembershipRole newRole,
        Guid actorUserId,
        string? reason,
        bool acquireLocks,
        CancellationToken cancellationToken,
        LockedStoreMembershipScope? lockedScope = null)
    {
        var ownsTx = _dbContext.Database.CurrentTransaction is null;
        if (!acquireLocks)
        {
            if (ownsTx)
            {
                throw new InvalidOperationException(
                    "ChangeRoleWithinLockedTransactionAsync requires an active caller-owned transaction holding canonical locks.");
            }

            var currentTx = _dbContext.Database.CurrentTransaction!;
            if (!lockedScope.HasValue || lockedScope.Value.TransactionId != currentTx.TransactionId)
            {
                throw new InvalidOperationException(
                    "ChangeRoleWithinLockedTransactionAsync requires a LockedStoreMembershipScope matching the active transaction.");
            }

            if (!lockedScope.Value.StoreMembershipId.HasValue || lockedScope.Value.StoreMembershipId.Value != storeMembershipId)
            {
                throw new InvalidOperationException(
                    "ChangeRoleWithinLockedTransactionAsync requires the locked L5 StoreMembership scope to match the target StoreMembershipId.");
            }

            await EnsureAppLockHeldAsync(
                currentTx,
                AppLockResourceFactory.StoreMembership(storeMembershipId),
                requireExclusive: true,
                "ChangeRoleWithinLockedTransactionAsync requires an Exclusive L5 StoreMembership app lock on the target StoreMembership.",
                cancellationToken);
        }

        await using var tx = ownsTx
            ? await _dbContext.Database.BeginTransactionAsync(cancellationToken)
            : null;
        var activeTx = tx ?? _dbContext.Database.CurrentTransaction!;

        if (acquireLocks)
        {
            await AppLockResourceFactory.AcquireAsync(
                _dbContext,
                activeTx,
                AppLockResourceFactory.StoreMembership(storeMembershipId),
                AppLockMode.Exclusive,
                cancellationToken);
        }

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

    private async Task EnsureAppLockHeldAsync(
        Microsoft.EntityFrameworkCore.Storage.IDbContextTransaction transaction,
        string resource,
        bool requireExclusive,
        string errorMessage,
        CancellationToken cancellationToken)
    {
        if (!await IsAppLockHeldAsync(transaction, resource, requireExclusive, cancellationToken))
        {
            throw new InvalidOperationException(errorMessage);
        }
    }

    private async Task<bool> IsAppLockHeldAsync(
        Microsoft.EntityFrameworkCore.Storage.IDbContextTransaction transaction,
        string resource,
        bool requireExclusive,
        CancellationToken cancellationToken)
    {
        if (!_dbContext.Database.IsSqlServer())
        {
            return true;
        }

        var connection = _dbContext.Database.GetDbConnection();
        await using var cmd = connection.CreateCommand();
        cmd.Transaction = Microsoft.EntityFrameworkCore.Storage.DbContextTransactionExtensions.GetDbTransaction(transaction);
        cmd.CommandText = "SELECT APPLOCK_MODE('public', @Resource, 'Transaction');";
        var param = cmd.CreateParameter();
        param.ParameterName = "@Resource";
        param.DbType = System.Data.DbType.String;
        param.Size = AppLockResourceFactory.MaxResourceLength;
        param.Value = resource;
        cmd.Parameters.Add(param);

        var mode = await cmd.ExecuteScalarAsync(cancellationToken) as string;
        return requireExclusive
            ? string.Equals(mode, "Exclusive", StringComparison.OrdinalIgnoreCase)
            : !string.IsNullOrEmpty(mode) && !string.Equals(mode, "NoLock", StringComparison.OrdinalIgnoreCase);
    }

    private static bool IsUniqueConstraintViolation(DbUpdateException ex) =>
        ex.InnerException is SqlException sqlEx && (sqlEx.Number is 2601 or 2627);
}
