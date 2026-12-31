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

internal interface IStoreMembershipSystemProvisioning
{
    Task<MembershipOperationResult<StoreMembership>> AssignForSystemProvisioningAsync(
        Guid merchantAccountId,
        Guid storeId,
        Guid merchantAccountMembershipId,
        StoreMembershipRole role,
        Guid? candidateHumanActorUserId,
        string? reason,
        CancellationToken cancellationToken);

    Task<MembershipOperationResult<StoreMembership>> AssignForSystemProvisioningWithinLockedTransactionAsync(
        LockedStoreMembershipScope lockedScope,
        Guid merchantAccountId,
        Guid storeId,
        Guid merchantAccountMembershipId,
        StoreMembershipRole role,
        Guid? candidateHumanActorUserId,
        string? reason,
        CancellationToken cancellationToken);
}

public sealed class StoreMembershipService : IStoreMembershipService, IStoreMembershipLockedOperations, IStoreMembershipSystemProvisioning
{
    private readonly RetailFlowDbContext _dbContext;
    private readonly TimeProvider _timeProvider;
    private readonly ICurrentActorAccessor? _currentActorAccessor;

    public StoreMembershipService(
        RetailFlowDbContext dbContext,
        TimeProvider timeProvider,
        ICurrentActorAccessor? currentActorAccessor = null)
    {
        _dbContext = dbContext;
        _timeProvider = timeProvider;
        _currentActorAccessor = currentActorAccessor;
    }

    public Task<MembershipOperationResult<StoreMembership>> AssignAsync(
        Guid merchantAccountId,
        Guid storeId,
        Guid merchantAccountMembershipId,
        StoreMembershipRole role,
        Guid actorUserId,
        string? reason,
        CancellationToken cancellationToken)
    {
        var (resolvedActorId, actorError) = MerchantGovernanceAuthorization.ResolveInteractiveActor(
            _currentActorAccessor,
            actorUserId);
        if (actorError.HasValue)
        {
            return Task.FromResult(MembershipOperationResult<StoreMembership>.Failure(
                actorError.Value.ErrorCode,
                actorError.Value.ErrorMessage));
        }

        return AssignCoreAsync(
            merchantAccountId,
            storeId,
            merchantAccountMembershipId,
            role,
            resolvedActorId!.Value,
            reason,
            acquireLocks: true,
            enforceInteractiveActor: true,
            cancellationToken);
    }

    async Task<MembershipOperationResult<StoreMembership>> IStoreMembershipSystemProvisioning.AssignForSystemProvisioningAsync(
        Guid merchantAccountId,
        Guid storeId,
        Guid merchantAccountMembershipId,
        StoreMembershipRole role,
        Guid? candidateHumanActorUserId,
        string? reason,
        CancellationToken cancellationToken)
    {
        var nowUtc = _timeProvider.GetUtcNow();
        var (auditActorId, attributionReason) = await SystemProvisioningActor.ResolveAuditActorAsync(
            _dbContext,
            candidateHumanActorUserId,
            nowUtc,
            cancellationToken);

        return await AssignCoreAsync(
            merchantAccountId,
            storeId,
            merchantAccountMembershipId,
            role,
            auditActorId,
            reason ?? attributionReason,
            acquireLocks: true,
            enforceInteractiveActor: false,
            cancellationToken);
    }

    async Task<MembershipOperationResult<StoreMembership>> IStoreMembershipSystemProvisioning.AssignForSystemProvisioningWithinLockedTransactionAsync(
        LockedStoreMembershipScope lockedScope,
        Guid merchantAccountId,
        Guid storeId,
        Guid merchantAccountMembershipId,
        StoreMembershipRole role,
        Guid? candidateHumanActorUserId,
        string? reason,
        CancellationToken cancellationToken)
    {
        // Validate caller-owned transaction, scope, required Exclusive L4 + (L3 or Exclusive L2b)
        // app locks, parent membership ownership, and target store ownership BEFORE resolving or
        // creating SystemProvisioningActor so rejected calls have zero persistence side effects.
        var preflightError = await ValidateLockedAssignScopeAsync(
            lockedScope,
            merchantAccountId,
            storeId,
            merchantAccountMembershipId,
            requireExclusiveL4: true,
            requireExplicitParentScope: true,
            cancellationToken);
        if (preflightError is not null)
        {
            return preflightError;
        }

        var nowUtc = _timeProvider.GetUtcNow();
        var (auditActorId, attributionReason) = await SystemProvisioningActor.ResolveAuditActorAsync(
            _dbContext,
            candidateHumanActorUserId,
            nowUtc,
            cancellationToken);

        return await AssignCoreAsync(
            merchantAccountId,
            storeId,
            merchantAccountMembershipId,
            role,
            auditActorId,
            reason ?? attributionReason,
            acquireLocks: false,
            enforceInteractiveActor: false,
            cancellationToken,
            lockedScope: lockedScope,
            scopeAlreadyValidated: true);
    }

    private async Task<MembershipOperationResult<StoreMembership>?> ValidateLockedAssignScopeAsync(
        LockedStoreMembershipScope? lockedScope,
        Guid merchantAccountId,
        Guid storeId,
        Guid merchantAccountMembershipId,
        bool requireExclusiveL4,
        bool requireExplicitParentScope,
        CancellationToken cancellationToken)
    {
        var currentTx = _dbContext.Database.CurrentTransaction
            ?? throw new InvalidOperationException(
                "AssignWithinLockedTransactionAsync requires an active caller-owned transaction holding canonical locks.");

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

        if (requireExplicitParentScope && !lockedScope.Value.MerchantAccountMembershipId.HasValue)
        {
            throw new InvalidOperationException(
                "AssignForSystemProvisioningWithinLockedTransactionAsync requires an explicit MerchantAccountMembershipId in LockedStoreMembershipScope.");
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
            requireExclusive: requireExclusiveL4,
            requireExclusiveL4
                ? "AssignForSystemProvisioningWithinLockedTransactionAsync requires an Exclusive L4 StoreLifecycle app lock on the target Store."
                : "AssignWithinLockedTransactionAsync requires an L4 StoreLifecycle app lock on the target Store.",
            cancellationToken);

        var parentUserId = await _dbContext.MerchantAccountMemberships
            .AsNoTracking()
            .Where(m => m.Id == merchantAccountMembershipId && m.MerchantAccountId == merchantAccountId)
            .Select(m => (Guid?)m.UserId)
            .SingleOrDefaultAsync(cancellationToken);

        // Check L3 / L2b unconditionally — never skip lock verification when parent membership is absent.
        var hasL3 = await IsAppLockHeldAsync(
            currentTx,
            AppLockResourceFactory.MerchantAccountMembership(merchantAccountMembershipId),
            requireExclusive: false,
            cancellationToken);
        var hasL2b = !hasL3 && parentUserId.HasValue && await IsAppLockHeldAsync(
            currentTx,
            AppLockResourceFactory.MerchantAccountUser(merchantAccountId, parentUserId.Value),
            requireExclusive: true,
            cancellationToken);

        if (!hasL3 && !hasL2b)
        {
            throw new InvalidOperationException(
                "AssignWithinLockedTransactionAsync requires either an L3 MerchantAccountMembership app lock or an Exclusive L2b MerchantAccountUser app lock.");
        }

        if (!parentUserId.HasValue)
        {
            return MembershipOperationResult<StoreMembership>.Failure(
                "ParentMembershipNotFound",
                "Parent merchant account membership was not found for this account.");
        }

        var storeExists = await _dbContext.Stores
            .AsNoTracking()
            .AnyAsync(s => s.Id == storeId && s.MerchantAccountId == merchantAccountId, cancellationToken);

        if (!storeExists)
        {
            return MembershipOperationResult<StoreMembership>.Failure(
                "StoreNotFound",
                "Store was not found in the specified merchant account.");
        }

        return null;
    }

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
            enforceInteractiveActor: false,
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
        bool enforceInteractiveActor,
        CancellationToken cancellationToken,
        LockedStoreMembershipScope? lockedScope = null,
        bool scopeAlreadyValidated = false)
    {
        Guid? actorMembershipId = null;
        Guid? actorStoreMembershipId = null;
        if (enforceInteractiveActor)
        {
            actorMembershipId = await _dbContext.MerchantAccountMemberships
                .AsNoTracking()
                .Where(m => m.MerchantAccountId == merchantAccountId && m.UserId == actorUserId)
                .Select(m => (Guid?)m.Id)
                .SingleOrDefaultAsync(cancellationToken);

            if (!actorMembershipId.HasValue)
            {
                return MembershipOperationResult<StoreMembership>.Failure(
                    "Forbidden",
                    "Actor does not have active authority for this merchant account.");
            }

            actorStoreMembershipId = await _dbContext.StoreMemberships
                .AsNoTracking()
                .Where(sm =>
                    sm.StoreId == storeId &&
                    sm.MerchantAccountMembershipId == actorMembershipId.Value &&
                    sm.Role == StoreMembershipRole.StoreManager &&
                    sm.Status == MembershipStatus.Active)
                .Select(sm => (Guid?)sm.Id)
                .SingleOrDefaultAsync(cancellationToken);
        }
        var ownsTx = _dbContext.Database.CurrentTransaction is null;
        if (!acquireLocks && !scopeAlreadyValidated)
        {
            var preflightError = await ValidateLockedAssignScopeAsync(
                lockedScope,
                merchantAccountId,
                storeId,
                merchantAccountMembershipId,
                requireExclusiveL4: false,
                requireExplicitParentScope: false,
                cancellationToken);
            if (preflightError is not null)
            {
                return preflightError;
            }
        }

        await using var tx = ownsTx
            ? await _dbContext.Database.BeginTransactionAsync(cancellationToken)
            : null;
        var activeTx = tx ?? _dbContext.Database.CurrentTransaction!;

        try
        {
            if (acquireLocks)
            {
                if (enforceInteractiveActor)
                {
                    await AppLockResourceFactory.AcquireAsync(
                        _dbContext,
                        activeTx,
                        AppLockResourceFactory.MerchantAccountOwnerSet(merchantAccountId),
                        AppLockMode.Shared,
                        cancellationToken);

                    // Deterministic GUID-ordered L3 acquisition prevents L3<->L3 deadlocks.
                    await AcquireOrderedL3SharedAsync(activeTx, actorMembershipId!.Value, merchantAccountMembershipId, cancellationToken);
                }
                else
                {
                    // L3 Shared -> L4 Shared
                    await AppLockResourceFactory.AcquireAsync(
                        _dbContext,
                        activeTx,
                        AppLockResourceFactory.MerchantAccountMembership(merchantAccountMembershipId),
                        AppLockMode.Shared,
                        cancellationToken);
                }

                await AppLockResourceFactory.AcquireAsync(
                    _dbContext,
                    activeTx,
                    AppLockResourceFactory.StoreLifecycle(storeId),
                    AppLockMode.Shared,
                    cancellationToken);

                // H-03: Lock the acting StoreManager's L5 membership (after L4) to prevent
                // concurrent revocation/demotion TOCTOU during authorization revalidation.
                if (enforceInteractiveActor && actorStoreMembershipId.HasValue)
                {
                    await AppLockResourceFactory.AcquireAsync(
                        _dbContext,
                        activeTx,
                        AppLockResourceFactory.StoreMembership(actorStoreMembershipId.Value),
                        AppLockMode.Shared,
                        cancellationToken);
                }
            }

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

            if (enforceInteractiveActor)
            {
                // F02: Revalidate AspNetUsers.IsActive under lock for direct service-layer calls.
                var actorUserActive = await _dbContext.Users
                    .AsNoTracking()
                    .AnyAsync(u => u.Id == actorUserId && u.IsActive, cancellationToken);

                if (!actorUserActive)
                {
                    if (ownsTx)
                    {
                        await activeTx.RollbackAsync(cancellationToken);
                    }

                    return MembershipOperationResult<StoreMembership>.Failure(
                        "Forbidden",
                        "Inactive users cannot manage store memberships.");
                }

                var authzError = await MerchantGovernanceAuthorization.AuthorizeStoreMembershipMutationAsync(
                    _dbContext,
                    merchantAccountId,
                    storeId,
                    parent.UserId,
                    actorUserId,
                    role,
                    forbidSelfTarget: true,
                    cancellationToken,
                    existingTargetRole: null,
                    actorStoreManagerLockHeld: actorStoreMembershipId.HasValue);

                if (authzError.HasValue)
                {
                    if (ownsTx)
                    {
                        await activeTx.RollbackAsync(cancellationToken);
                    }

                    return MembershipOperationResult<StoreMembership>.Failure(
                        authzError.Value.ErrorCode,
                        authzError.Value.ErrorMessage);
                }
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

            var categoryCheck = await IdentityExclusivityGuard.EnsureUserMatchesStoreMembershipRoleAsync(
                _dbContext,
                parent.UserId,
                merchantAccountId,
                storeId,
                role,
                cancellationToken);

            if (!categoryCheck.Succeeded)
            {
                if (ownsTx)
                {
                    await activeTx.RollbackAsync(CancellationToken.None);
                }

                return MembershipOperationResult<StoreMembership>.Failure(
                    categoryCheck.ErrorCode ?? "IdentityCategoryMismatch",
                    categoryCheck.ErrorMessage ?? "User identity category does not match the requested store membership role.");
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
        CancellationToken cancellationToken)
    {
        var (resolvedActorId, actorError) = MerchantGovernanceAuthorization.ResolveInteractiveActor(
            _currentActorAccessor,
            actorUserId);
        if (actorError.HasValue)
        {
            return Task.FromResult(MembershipOperationResult<StoreMembership>.Failure(
                actorError.Value.ErrorCode,
                actorError.Value.ErrorMessage));
        }

        return ChangeRoleCoreAsync(
            storeMembershipId,
            newRole,
            resolvedActorId!.Value,
            reason,
            acquireLocks: true,
            enforceInteractiveActor: true,
            cancellationToken);
    }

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
            enforceInteractiveActor: false,
            cancellationToken,
            lockedScope: lockedScope);

    private async Task<MembershipOperationResult<StoreMembership>> ChangeRoleCoreAsync(
        Guid storeMembershipId,
        StoreMembershipRole newRole,
        Guid actorUserId,
        string? reason,
        bool acquireLocks,
        bool enforceInteractiveActor,
        CancellationToken cancellationToken,
        LockedStoreMembershipScope? lockedScope = null)
    {
        Guid? actorMembershipId = null;
        Guid? actorStoreMembershipId = null;
        Guid? metaAccountId = null;
        Guid? metaParentMembershipId = null;
        if (enforceInteractiveActor)
        {
            var meta = await _dbContext.StoreMemberships
                .AsNoTracking()
                .Where(sm => sm.Id == storeMembershipId)
                .Select(sm => new { sm.MerchantAccountId, sm.StoreId, sm.MerchantAccountMembershipId })
                .SingleOrDefaultAsync(cancellationToken);

            if (meta is null)
            {
                return MembershipOperationResult<StoreMembership>.Failure("NotFound", "Store membership was not found.");
            }

            actorMembershipId = await _dbContext.MerchantAccountMemberships
                .AsNoTracking()
                .Where(m => m.MerchantAccountId == meta.MerchantAccountId && m.UserId == actorUserId)
                .Select(m => (Guid?)m.Id)
                .SingleOrDefaultAsync(cancellationToken);

            if (!actorMembershipId.HasValue)
            {
                return MembershipOperationResult<StoreMembership>.Failure(
                    "Forbidden",
                    "Actor does not have active authority for this merchant account.");
            }

            actorStoreMembershipId = await _dbContext.StoreMemberships
                .AsNoTracking()
                .Where(sm =>
                    sm.StoreId == meta.StoreId &&
                    sm.MerchantAccountMembershipId == actorMembershipId.Value &&
                    sm.Role == StoreMembershipRole.StoreManager &&
                    sm.Status == MembershipStatus.Active)
                .Select(sm => (Guid?)sm.Id)
                .SingleOrDefaultAsync(cancellationToken);

            metaAccountId = meta.MerchantAccountId;
            metaParentMembershipId = meta.MerchantAccountMembershipId;
        }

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
            if (enforceInteractiveActor)
            {
                await AppLockResourceFactory.AcquireAsync(
                    _dbContext,
                    activeTx,
                    AppLockResourceFactory.MerchantAccountOwnerSet(metaAccountId!.Value),
                    AppLockMode.Shared,
                    cancellationToken);

                await AcquireOrderedL3SharedAsync(activeTx, actorMembershipId!.Value, metaParentMembershipId!.Value, cancellationToken);
            }

            // H-03: Deterministic GUID-ordered L5 acquisition prevents L5<->L5 deadlocks
            // and protects the acting StoreManager's membership during authorization revalidation.
            await AcquireOrderedL5Async(activeTx, actorStoreMembershipId, storeMembershipId, cancellationToken);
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

        if (enforceInteractiveActor)
        {
            var targetUserId = await _dbContext.MerchantAccountMemberships
                .AsNoTracking()
                .Where(m => m.Id == membership.MerchantAccountMembershipId)
                .Select(m => m.UserId)
                .SingleOrDefaultAsync(cancellationToken);

            var authzError = await MerchantGovernanceAuthorization.AuthorizeStoreMembershipMutationAsync(
                _dbContext,
                membership.MerchantAccountId,
                membership.StoreId,
                targetUserId,
                actorUserId,
                newRole,
                forbidSelfTarget: true,
                cancellationToken,
                existingTargetRole: membership.Role,
                actorStoreManagerLockHeld: actorStoreMembershipId.HasValue);
            if (authzError.HasValue)
            {
                if (ownsTx)
                {
                    await activeTx.RollbackAsync(cancellationToken);
                }

                return MembershipOperationResult<StoreMembership>.Failure(
                    authzError.Value.ErrorCode,
                    authzError.Value.ErrorMessage);
            }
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
        var (resolvedActorId, actorError) = MerchantGovernanceAuthorization.ResolveInteractiveActor(
            _currentActorAccessor,
            actorUserId);
        if (actorError.HasValue)
        {
            return MembershipOperationResult<StoreMembership>.Failure(
                actorError.Value.ErrorCode,
                actorError.Value.ErrorMessage);
        }

        actorUserId = resolvedActorId!.Value;

        var meta = await _dbContext.StoreMemberships
            .AsNoTracking()
            .Where(sm => sm.Id == storeMembershipId)
            .Select(sm => new { sm.MerchantAccountId, sm.StoreId, sm.MerchantAccountMembershipId })
            .SingleOrDefaultAsync(cancellationToken);

        if (meta is null)
        {
            return MembershipOperationResult<StoreMembership>.Failure("NotFound", "Store membership was not found.");
        }

        var actorMembershipId = await _dbContext.MerchantAccountMemberships
            .AsNoTracking()
            .Where(m => m.MerchantAccountId == meta.MerchantAccountId && m.UserId == actorUserId)
            .Select(m => (Guid?)m.Id)
            .SingleOrDefaultAsync(cancellationToken);

        if (!actorMembershipId.HasValue)
        {
            return MembershipOperationResult<StoreMembership>.Failure(
                "Forbidden",
                "Actor does not have active authority for this merchant account.");
        }

        var actorStoreMembershipId = await _dbContext.StoreMemberships
            .AsNoTracking()
            .Where(sm =>
                sm.StoreId == meta.StoreId &&
                sm.MerchantAccountMembershipId == actorMembershipId.Value &&
                sm.Role == StoreMembershipRole.StoreManager &&
                sm.Status == MembershipStatus.Active)
            .Select(sm => (Guid?)sm.Id)
            .SingleOrDefaultAsync(cancellationToken);

        var ownsTx = _dbContext.Database.CurrentTransaction is null;
        await using var tx = ownsTx
            ? await _dbContext.Database.BeginTransactionAsync(cancellationToken)
            : null;
        var activeTx = tx ?? _dbContext.Database.CurrentTransaction!;

        // L2 Shared -> GUID-ordered L3 Shared -> GUID-ordered L5 (strict canonical order).
        await AppLockResourceFactory.AcquireAsync(
            _dbContext,
            activeTx,
            AppLockResourceFactory.MerchantAccountOwnerSet(meta.MerchantAccountId),
            AppLockMode.Shared,
            cancellationToken);

        await AcquireOrderedL3SharedAsync(activeTx, actorMembershipId.Value, meta.MerchantAccountMembershipId, cancellationToken);

        await AcquireOrderedL5Async(activeTx, actorStoreMembershipId, storeMembershipId, cancellationToken);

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

        var targetUserId = await _dbContext.MerchantAccountMemberships
            .AsNoTracking()
            .Where(m => m.Id == membership.MerchantAccountMembershipId)
            .Select(m => m.UserId)
            .SingleOrDefaultAsync(cancellationToken);

        var authzError = await MerchantGovernanceAuthorization.AuthorizeStoreMembershipMutationAsync(
            _dbContext,
            membership.MerchantAccountId,
            membership.StoreId,
            targetUserId,
            actorUserId,
            targetRole: null,
            forbidSelfTarget: true,
            cancellationToken,
            existingTargetRole: membership.Role,
            actorStoreManagerLockHeld: actorStoreMembershipId.HasValue);
        if (authzError.HasValue)
        {
            if (ownsTx)
            {
                await activeTx.RollbackAsync(cancellationToken);
            }

            return MembershipOperationResult<StoreMembership>.Failure(
                authzError.Value.ErrorCode,
                authzError.Value.ErrorMessage);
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

    private async Task AcquireOrderedL3SharedAsync(
        Microsoft.EntityFrameworkCore.Storage.IDbContextTransaction activeTx,
        Guid actorMembershipId,
        Guid parentMembershipId,
        CancellationToken cancellationToken)
    {
        if (actorMembershipId == parentMembershipId)
        {
            await AppLockResourceFactory.AcquireAsync(
                _dbContext,
                activeTx,
                AppLockResourceFactory.MerchantAccountMembership(parentMembershipId),
                AppLockMode.Shared,
                cancellationToken);
            return;
        }

        var first = actorMembershipId.CompareTo(parentMembershipId) < 0 ? actorMembershipId : parentMembershipId;
        var second = first == actorMembershipId ? parentMembershipId : actorMembershipId;

        await AppLockResourceFactory.AcquireAsync(
            _dbContext,
            activeTx,
            AppLockResourceFactory.MerchantAccountMembership(first),
            AppLockMode.Shared,
            cancellationToken);

        await AppLockResourceFactory.AcquireAsync(
            _dbContext,
            activeTx,
            AppLockResourceFactory.MerchantAccountMembership(second),
            AppLockMode.Shared,
            cancellationToken);
    }

    private async Task AcquireOrderedL5Async(
        Microsoft.EntityFrameworkCore.Storage.IDbContextTransaction activeTx,
        Guid? actorStoreMembershipId,
        Guid targetStoreMembershipId,
        CancellationToken cancellationToken)
    {
        if (!actorStoreMembershipId.HasValue || actorStoreMembershipId.Value == targetStoreMembershipId)
        {
            await AppLockResourceFactory.AcquireAsync(
                _dbContext,
                activeTx,
                AppLockResourceFactory.StoreMembership(targetStoreMembershipId),
                AppLockMode.Exclusive,
                cancellationToken);
            return;
        }

        var actorId = actorStoreMembershipId.Value;
        var first = actorId.CompareTo(targetStoreMembershipId) < 0 ? actorId : targetStoreMembershipId;
        var second = first == actorId ? targetStoreMembershipId : actorId;

        await AppLockResourceFactory.AcquireAsync(
            _dbContext,
            activeTx,
            AppLockResourceFactory.StoreMembership(first),
            first == targetStoreMembershipId ? AppLockMode.Exclusive : AppLockMode.Shared,
            cancellationToken);

        await AppLockResourceFactory.AcquireAsync(
            _dbContext,
            activeTx,
            AppLockResourceFactory.StoreMembership(second),
            second == targetStoreMembershipId ? AppLockMode.Exclusive : AppLockMode.Shared,
            cancellationToken);
    }

    private static bool IsUniqueConstraintViolation(DbUpdateException ex) =>
        ex.InnerException is SqlException sqlEx && (sqlEx.Number is 2601 or 2627);
}
