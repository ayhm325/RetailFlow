using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;

using RetailFlow.Application.Identity;
using RetailFlow.Domain.Identity;
using RetailFlow.Infrastructure.Persistence;

namespace RetailFlow.Infrastructure.Identity;

internal interface IMerchantMembershipSystemProvisioning
{
    Task<MembershipOperationResult<MerchantAccountMembership>> CreateForSystemProvisioningAsync(
        Guid merchantAccountId,
        Guid userId,
        MerchantAccountMembershipRole role,
        Guid? candidateHumanActorUserId,
        string? reason,
        CancellationToken cancellationToken);

    Task<MembershipOperationResult<MerchantAccountMembership>> CreateForSystemProvisioningWithinLockedTransactionAsync(
        Guid transactionId,
        Guid merchantAccountId,
        Guid userId,
        MerchantAccountMembershipRole role,
        Guid? candidateHumanActorUserId,
        string? reason,
        CancellationToken cancellationToken);

    Task<MembershipOperationResult<MerchantAccountMembership>> ProvisionInitialFoundingOwnerWithinLockedTransactionAsync(
        Guid transactionId,
        Guid merchantAccountId,
        Guid userId,
        Guid? candidateHumanActorUserId,
        string? reason,
        CancellationToken cancellationToken);

    Task RevokeDependentStateWithinLockedTransactionAsync(
        Guid transactionId,
        Guid merchantAccountId,
        Guid merchantAccountMembershipId,
        Guid memberUserId,
        Guid actorUserId,
        DateTimeOffset nowUtc,
        CancellationToken cancellationToken);
}

public sealed class MerchantMembershipService : IMerchantMembershipService, IMerchantMembershipSystemProvisioning
{
    private readonly RetailFlowDbContext _dbContext;
    private readonly TimeProvider _timeProvider;
    private readonly ICurrentActorAccessor? _currentActorAccessor;

    public MerchantMembershipService(
        RetailFlowDbContext dbContext,
        TimeProvider timeProvider,
        ICurrentActorAccessor? currentActorAccessor = null)
    {
        _dbContext = dbContext;
        _timeProvider = timeProvider;
        _currentActorAccessor = currentActorAccessor;
    }

    public Task<MembershipOperationResult<MerchantAccountMembership>> CreateAsync(
        Guid merchantAccountId,
        Guid userId,
        MerchantAccountMembershipRole role,
        Guid actorUserId,
        string? reason,
        CancellationToken cancellationToken)
    {
        if (role == MerchantAccountMembershipRole.Owner)
        {
            return Task.FromResult(MembershipOperationResult<MerchantAccountMembership>.Failure(
                "AdditionalOwnerDisabled",
                "Additional Owner memberships cannot be created. Use the Founding Owner governance workflow."));
        }

        var (resolvedActorId, actorError) = MerchantGovernanceAuthorization.ResolveInteractiveActor(
            _currentActorAccessor,
            actorUserId);
        if (actorError.HasValue)
        {
            return Task.FromResult(MembershipOperationResult<MerchantAccountMembership>.Failure(
                actorError.Value.ErrorCode,
                actorError.Value.ErrorMessage));
        }

        return CreateCoreAsync(
            merchantAccountId,
            userId,
            role,
            resolvedActorId!.Value,
            reason,
            acquireLocks: true,
            enforceInteractiveActor: true,
            cancellationToken);
    }

    async Task<MembershipOperationResult<MerchantAccountMembership>> IMerchantMembershipSystemProvisioning.CreateForSystemProvisioningAsync(
        Guid merchantAccountId,
        Guid userId,
        MerchantAccountMembershipRole role,
        Guid? candidateHumanActorUserId,
        string? reason,
        CancellationToken cancellationToken)
    {
        if (role == MerchantAccountMembershipRole.Owner)
        {
            return MembershipOperationResult<MerchantAccountMembership>.Failure(
                "AdditionalOwnerDisabled",
                "Additional Owner memberships cannot be created via generic system provisioning. Use ProvisionInitialFoundingOwnerWithinLockedTransactionAsync.");
        }

        var nowUtc = _timeProvider.GetUtcNow();
        var (auditActorId, attributionReason) = await SystemProvisioningActor.ResolveAuditActorAsync(
            _dbContext,
            candidateHumanActorUserId,
            nowUtc,
            cancellationToken);

        return await CreateCoreAsync(
            merchantAccountId,
            userId,
            role,
            auditActorId,
            reason ?? attributionReason,
            acquireLocks: true,
            enforceInteractiveActor: false,
            cancellationToken);
    }

    async Task<MembershipOperationResult<MerchantAccountMembership>> IMerchantMembershipSystemProvisioning.CreateForSystemProvisioningWithinLockedTransactionAsync(
        Guid transactionId,
        Guid merchantAccountId,
        Guid userId,
        MerchantAccountMembershipRole role,
        Guid? candidateHumanActorUserId,
        string? reason,
        CancellationToken cancellationToken)
    {
        if (role == MerchantAccountMembershipRole.Owner)
        {
            return MembershipOperationResult<MerchantAccountMembership>.Failure(
                "AdditionalOwnerDisabled",
                "Additional Owner memberships cannot be created via generic system provisioning. Use ProvisionInitialFoundingOwnerWithinLockedTransactionAsync.");
        }

        var currentTx = _dbContext.Database.CurrentTransaction
            ?? throw new InvalidOperationException(
                "CreateForSystemProvisioningWithinLockedTransactionAsync requires an active caller-owned transaction holding canonical locks.");

        if (currentTx.TransactionId != transactionId)
        {
            throw new InvalidOperationException(
                "CreateForSystemProvisioningWithinLockedTransactionAsync requires a transaction ID matching the active transaction.");
        }

        // ADR-024 (v4.3.1 Fail-Closed L0): Verify BEFORE ResolveAuditActorAsync (zero side effects)
        // that the caller-owned transaction holds the Exclusive L0 IdentityEmail lock for the
        // target user's EXACT NormalizedEmail, acquired strictly before L1..L6 via TransactionLockCoordinator.
        var targetNormalizedEmail = await _dbContext.Users
            .AsNoTracking()
            .Where(u => u.Id == userId)
            .Select(u => u.NormalizedEmail)
            .SingleOrDefaultAsync(cancellationToken);

        if (_dbContext.Database.IsSqlServer() && !string.IsNullOrWhiteSpace(targetNormalizedEmail))
        {
            TransactionLockCoordinator.EnsureIdentityEmailLocked(currentTx.GetDbTransaction(), targetNormalizedEmail);
            if (!await AppLockResourceFactory.IsTransactionLockHeldAsync(
                    _dbContext,
                    currentTx,
                    AppLockResourceFactory.IdentityEmail(targetNormalizedEmail),
                    requireExclusive: true,
                    cancellationToken))
            {
                throw new InvalidOperationException(
                    "CreateForSystemProvisioningWithinLockedTransactionAsync requires an Exclusive L0 IdentityEmail app lock for the target user's email.");
            }
        }

        if (role == MerchantAccountMembershipRole.Owner &&
            !await IsAppLockHeldAsync(
                currentTx,
                AppLockResourceFactory.MerchantAccountOwnerSet(merchantAccountId),
                requireExclusive: true,
                cancellationToken))
        {
            throw new InvalidOperationException(
                "CreateForSystemProvisioningWithinLockedTransactionAsync requires an Exclusive L2 MerchantAccountOwnerSet app lock when creating an Owner membership.");
        }

        if (!await IsAppLockHeldAsync(
                currentTx,
                AppLockResourceFactory.MerchantAccountUser(merchantAccountId, userId),
                requireExclusive: true,
                cancellationToken))
        {
            throw new InvalidOperationException(
                "CreateForSystemProvisioningWithinLockedTransactionAsync requires an Exclusive L2b MerchantAccountUser app lock.");
        }

        var nowUtc = _timeProvider.GetUtcNow();
        var (auditActorId, attributionReason) = await SystemProvisioningActor.ResolveAuditActorAsync(
            _dbContext,
            candidateHumanActorUserId,
            nowUtc,
            cancellationToken);

        return await CreateCoreAsync(
            merchantAccountId,
            userId,
            role,
            auditActorId,
            reason ?? attributionReason,
            acquireLocks: false,
            enforceInteractiveActor: false,
            cancellationToken);
    }

    async Task<MembershipOperationResult<MerchantAccountMembership>> IMerchantMembershipSystemProvisioning.ProvisionInitialFoundingOwnerWithinLockedTransactionAsync(
        Guid transactionId,
        Guid merchantAccountId,
        Guid userId,
        Guid? candidateHumanActorUserId,
        string? reason,
        CancellationToken cancellationToken)
    {
        var currentTx = _dbContext.Database.CurrentTransaction
            ?? throw new InvalidOperationException(
                "ProvisionInitialFoundingOwnerWithinLockedTransactionAsync requires an active caller-owned transaction holding canonical locks.");

        if (currentTx.TransactionId != transactionId)
        {
            throw new InvalidOperationException(
                "ProvisionInitialFoundingOwnerWithinLockedTransactionAsync requires a transaction ID matching the active transaction.");
        }

        // B-13: Self-contained validation inside the provisioning method (never trust caller alone).
        var targetUser = await _dbContext.Users
            .AsNoTracking()
            .Where(u => u.Id == userId)
            .Select(u => new
            {
                u.Id,
                u.IsActive,
                u.StoreId,
                u.EmailConfirmed,
                u.NormalizedEmail,
                u.IdentityCategory
            })
            .SingleOrDefaultAsync(cancellationToken);

        if (targetUser is null ||
            !targetUser.IsActive ||
            targetUser.StoreId.HasValue ||
            !targetUser.EmailConfirmed ||
            targetUser.IdentityCategory != IdentityCategory.FoundingOwner ||
            string.IsNullOrWhiteSpace(targetUser.NormalizedEmail))
        {
            return MembershipOperationResult<MerchantAccountMembership>.Failure(
                "IneligibleFoundingOwner",
                "Target user must be an active, email-confirmed, platform-free FoundingOwner identity.");
        }

        if (_dbContext.Database.IsSqlServer())
        {
            TransactionLockCoordinator.EnsureIdentityEmailLocked(currentTx.GetDbTransaction(), targetUser.NormalizedEmail);
            if (!await AppLockResourceFactory.IsTransactionLockHeldAsync(
                    _dbContext,
                    currentTx,
                    AppLockResourceFactory.IdentityEmail(targetUser.NormalizedEmail),
                    requireExclusive: true,
                    cancellationToken))
            {
                throw new InvalidOperationException(
                    "ProvisionInitialFoundingOwnerWithinLockedTransactionAsync requires an Exclusive L0 IdentityEmail app lock for the target user's email.");
            }
        }

        if (!await IsAppLockHeldAsync(
                currentTx,
                AppLockResourceFactory.MerchantAccountOwnerSet(merchantAccountId),
                requireExclusive: true,
                cancellationToken))
        {
            throw new InvalidOperationException(
                "ProvisionInitialFoundingOwnerWithinLockedTransactionAsync requires an Exclusive L2 MerchantAccountOwnerSet app lock.");
        }

        if (!await IsAppLockHeldAsync(
                currentTx,
                AppLockResourceFactory.MerchantAccountUser(merchantAccountId, userId),
                requireExclusive: true,
                cancellationToken))
        {
            throw new InvalidOperationException(
                "ProvisionInitialFoundingOwnerWithinLockedTransactionAsync requires an Exclusive L2b MerchantAccountUser app lock.");
        }

        // Re-read email after lock check to guarantee stability under L0.
        var lockedNormalizedEmail = await _dbContext.Users
            .AsNoTracking()
            .Where(u => u.Id == userId)
            .Select(u => u.NormalizedEmail)
            .SingleOrDefaultAsync(cancellationToken);

        if (!string.Equals(lockedNormalizedEmail, targetUser.NormalizedEmail, StringComparison.Ordinal))
        {
            return MembershipOperationResult<MerchantAccountMembership>.Failure(
                "ConcurrencyConflict",
                "Target user's email changed concurrently. Retry the operation.");
        }

        var exclusivity = await IdentityExclusivityGuard.EnsureExistingUserMatchesMerchantMembershipAsync(
            _dbContext,
            userId,
            merchantAccountId,
            lockedNormalizedEmail: lockedNormalizedEmail,
            expectedCategory: IdentityCategory.FoundingOwner,
            requireNullStoreId: true,
            requireEmailConfirmed: true,
            cancellationToken);

        if (!exclusivity.Succeeded)
        {
            return MembershipOperationResult<MerchantAccountMembership>.Failure(
                exclusivity.ErrorCode ?? "CrossCompanyIdentityConflict",
                exclusivity.ErrorMessage ?? "Target user is not eligible for a Founding Owner membership in this merchant account.");
        }

        var account = await _dbContext.MerchantAccounts
            .SingleOrDefaultAsync(a => a.Id == merchantAccountId, cancellationToken);
        if (account is null)
        {
            return MembershipOperationResult<MerchantAccountMembership>.Failure(
                "NotFound",
                "Merchant account was not found.");
        }

        if (account.FoundingOwnerMembershipId.HasValue)
        {
            return MembershipOperationResult<MerchantAccountMembership>.Failure(
                "AdditionalOwnerDisabled",
                "A Founding Owner is already designated for this merchant account.");
        }

        var existingForUser = await _dbContext.MerchantAccountMemberships
            .AsNoTracking()
            .AnyAsync(m => m.MerchantAccountId == merchantAccountId && m.UserId == userId, cancellationToken);
        if (existingForUser)
        {
            return MembershipOperationResult<MerchantAccountMembership>.Failure(
                "Conflict",
                "User already has a membership in this merchant account. Explicit governance reconciliation is required.");
        }

        var hasActiveOwner = await _dbContext.MerchantAccountMemberships
            .AsNoTracking()
            .AnyAsync(
                m => m.MerchantAccountId == merchantAccountId &&
                     m.Role == MerchantAccountMembershipRole.Owner &&
                     m.Status == MembershipStatus.Active,
                cancellationToken);
        if (hasActiveOwner)
        {
            return MembershipOperationResult<MerchantAccountMembership>.Failure(
                "AdditionalOwnerDisabled",
                "An active Owner membership already exists for this merchant account.");
        }

        var nowUtc = _timeProvider.GetUtcNow();
        var (auditActorId, attributionReason) = await SystemProvisioningActor.ResolveAuditActorAsync(
            _dbContext,
            candidateHumanActorUserId,
            nowUtc,
            cancellationToken);

        var membership = MerchantAccountMembership.CreateInitialFoundingOwner(
            Guid.NewGuid(),
            merchantAccountId,
            userId,
            nowUtc);

        _dbContext.MerchantAccountMemberships.Add(membership);
        _dbContext.MembershipAuditLogs.Add(MembershipAuditLog.Create(
            Guid.NewGuid(),
            merchantAccountId,
            storeId: null,
            merchantAccountMembershipId: membership.Id,
            storeMembershipId: null,
            actorUserId: auditActorId,
            action: "InitialFoundingOwnerProvisioned",
            previousRole: null,
            newRole: (short)MerchantAccountMembershipRole.Owner,
            previousStatus: null,
            newStatus: membership.Status,
            reason: reason ?? attributionReason,
            createdAtUtc: nowUtc));

        try
        {
            // Persist membership first so Trigger 52120 sees the active Owner row, then designate in the same tx.
            await _dbContext.SaveChangesAsync(cancellationToken);

            account.DesignateInitialFoundingOwner(membership);
            _dbContext.MembershipAuditLogs.Add(MembershipAuditLog.Create(
                Guid.NewGuid(),
                merchantAccountId,
                storeId: null,
                merchantAccountMembershipId: membership.Id,
                storeMembershipId: null,
                actorUserId: auditActorId,
                action: "InitialFoundingOwnerDesignated",
                previousRole: null,
                newRole: (short)MerchantAccountMembershipRole.Owner,
                previousStatus: null,
                newStatus: membership.Status,
                reason: reason ?? attributionReason,
                createdAtUtc: nowUtc));

            await _dbContext.SaveChangesAsync(cancellationToken);
            return MembershipOperationResult<MerchantAccountMembership>.Success(membership);
        }
        catch (DbUpdateException ex) when (MerchantGovernanceAuthorization.TryMapGovernanceSqlError(ex, out var code, out var message))
        {
            return MembershipOperationResult<MerchantAccountMembership>.Failure(code, message);
        }
    }

    async Task IMerchantMembershipSystemProvisioning.RevokeDependentStateWithinLockedTransactionAsync(
        Guid transactionId,
        Guid merchantAccountId,
        Guid merchantAccountMembershipId,
        Guid memberUserId,
        Guid actorUserId,
        DateTimeOffset nowUtc,
        CancellationToken cancellationToken)
    {
        var currentTx = _dbContext.Database.CurrentTransaction
            ?? throw new InvalidOperationException(
                "RevokeDependentStateWithinLockedTransactionAsync requires an active caller-owned transaction.");

        if (currentTx.TransactionId != transactionId)
        {
            throw new InvalidOperationException(
                "RevokeDependentStateWithinLockedTransactionAsync requires a transaction ID matching the active transaction.");
        }

        await AutoRevokeIssuedInvitationsAsync(
            merchantAccountId,
            merchantAccountMembershipId,
            memberUserId,
            actorUserId,
            newRole: null,
            nowUtc,
            cancellationToken);

        var childIds = await _dbContext.StoreMemberships
            .AsNoTracking()
            .Where(sm =>
                sm.MerchantAccountMembershipId == merchantAccountMembershipId &&
                sm.Status != MembershipStatus.Revoked)
            .OrderBy(sm => sm.Id)
            .Select(sm => sm.Id)
            .ToListAsync(cancellationToken);

        foreach (var childId in childIds)
        {
            await AppLockResourceFactory.AcquireAsync(
                _dbContext,
                currentTx,
                AppLockResourceFactory.StoreMembership(childId),
                AppLockMode.Exclusive,
                cancellationToken);

            // Re-read child status under L5 Exclusive before revoking.
            var child = await _dbContext.StoreMemberships
                .SingleOrDefaultAsync(sm => sm.Id == childId, cancellationToken);
            if (child is null || child.Status == MembershipStatus.Revoked)
            {
                continue;
            }

            var childPrevStatus = child.Status;
            if (child.RevokeByParent(nowUtc))
            {
                _dbContext.MembershipAuditLogs.Add(MembershipAuditLog.Create(
                    Guid.NewGuid(),
                    child.MerchantAccountId,
                    storeId: child.StoreId,
                    merchantAccountMembershipId: merchantAccountMembershipId,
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

    private async Task<MembershipOperationResult<MerchantAccountMembership>> CreateCoreAsync(
        Guid merchantAccountId,
        Guid userId,
        MerchantAccountMembershipRole role,
        Guid actorUserId,
        string? reason,
        bool acquireLocks,
        bool enforceInteractiveActor,
        CancellationToken cancellationToken)
    {
        Guid? actorMembershipId = null;
        if (enforceInteractiveActor)
        {
            actorMembershipId = await _dbContext.MerchantAccountMemberships
                .AsNoTracking()
                .Where(m => m.MerchantAccountId == merchantAccountId && m.UserId == actorUserId)
                .Select(m => (Guid?)m.Id)
                .SingleOrDefaultAsync(cancellationToken);

            if (!actorMembershipId.HasValue)
            {
                return MembershipOperationResult<MerchantAccountMembership>.Failure(
                    "Forbidden",
                    "Actor does not have active authority for this merchant account.");
            }
        }

        var ownsTx = _dbContext.Database.CurrentTransaction is null;
        await using var tx = ownsTx
            ? await _dbContext.Database.BeginTransactionAsync(cancellationToken)
            : null;
        var activeTx = tx ?? _dbContext.Database.CurrentTransaction!;

        var preReadEmail = await _dbContext.Users
            .AsNoTracking()
            .Where(u => u.Id == userId)
            .Select(u => u.NormalizedEmail)
            .SingleOrDefaultAsync(cancellationToken);

        try
        {
            if (!ownsTx && !string.IsNullOrWhiteSpace(preReadEmail))
            {
                // Caller owns the transaction: enforce that L0 was acquired via TransactionLockCoordinator
                // strictly before any L1..L6 lock. Never roll back a caller-owned transaction here.
                if (_dbContext.Database.IsSqlServer())
                {
                    TransactionLockCoordinator.EnsureIdentityEmailLocked(activeTx.GetDbTransaction(), preReadEmail);
                    if (!await AppLockResourceFactory.IsTransactionLockHeldAsync(
                            _dbContext,
                            activeTx,
                            AppLockResourceFactory.IdentityEmail(preReadEmail),
                            requireExclusive: true,
                            cancellationToken))
                    {
                        throw new InvalidOperationException(
                            "Missing required Exclusive L0 IdentityEmail app lock on caller-owned transaction.");
                    }
                }
            }

            if (acquireLocks)
            {
                // Canonical lock order: L0 IdentityEmail (Exclusive) -> L2 -> L2b.
                if (ownsTx && !string.IsNullOrWhiteSpace(preReadEmail))
                {
                    await AppLockResourceFactory.AcquireAsync(
                        _dbContext,
                        activeTx,
                        AppLockResourceFactory.IdentityEmail(preReadEmail),
                        AppLockMode.Exclusive,
                        cancellationToken);
                }

                if (role == MerchantAccountMembershipRole.Owner)
                {
                    await AppLockResourceFactory.AcquireAsync(
                        _dbContext,
                        activeTx,
                        AppLockResourceFactory.MerchantAccountOwnerSet(merchantAccountId),
                        AppLockMode.Exclusive,
                        cancellationToken);
                }
                else if (enforceInteractiveActor)
                {
                    await AppLockResourceFactory.AcquireAsync(
                        _dbContext,
                        activeTx,
                        AppLockResourceFactory.MerchantAccountOwnerSet(merchantAccountId),
                        AppLockMode.Shared,
                        cancellationToken);
                }

                await AppLockResourceFactory.AcquireAsync(
                    _dbContext,
                    activeTx,
                    AppLockResourceFactory.MerchantAccountUser(merchantAccountId, userId),
                    AppLockMode.Exclusive,
                    cancellationToken);
            }

            // ADR-024 Single-Company Exclusivity guard on every merchant membership creation.
            var exclusivity = await IdentityExclusivityGuard.EnsureExistingUserMatchesMerchantMembershipAsync(
                _dbContext,
                userId,
                merchantAccountId,
                lockedNormalizedEmail: ownsTx ? preReadEmail : null,
                expectedCategory: null,
                requireNullStoreId: false,
                requireEmailConfirmed: false,
                cancellationToken);

            if (!exclusivity.Succeeded)
            {
                if (ownsTx)
                {
                    await activeTx.RollbackAsync(CancellationToken.None);
                }

                return MembershipOperationResult<MerchantAccountMembership>.Failure(
                    exclusivity.ErrorCode ?? "CrossCompanyIdentityConflict",
                    exclusivity.ErrorMessage ?? "User is not eligible for a membership in this merchant account.");
            }

            if (enforceInteractiveActor)
            {
                await AppLockResourceFactory.AcquireAsync(
                    _dbContext,
                    activeTx,
                    AppLockResourceFactory.MerchantAccountMembership(actorMembershipId!.Value),
                    AppLockMode.Shared,
                    cancellationToken);

                var authzError = await MerchantGovernanceAuthorization.AuthorizeMerchantMembershipMutationAsync(
                    _dbContext,
                    merchantAccountId,
                    actorUserId,
                    requiresFoundingOwner: role == MerchantAccountMembershipRole.Owner,
                    cancellationToken);

                if (authzError.HasValue)
                {
                    if (ownsTx)
                    {
                        await activeTx.RollbackAsync(cancellationToken);
                    }

                    return MembershipOperationResult<MerchantAccountMembership>.Failure(
                        authzError.Value.ErrorCode,
                        authzError.Value.ErrorMessage);
                }
            }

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
        if (newRole == MerchantAccountMembershipRole.Owner)
        {
            return MembershipOperationResult<MerchantAccountMembership>.Failure(
                "AdditionalOwnerDisabled",
                "Promoting a membership to Owner is disabled. Use the Founding Owner replacement workflow.");
        }

        var (resolvedActorId, actorError) = MerchantGovernanceAuthorization.ResolveInteractiveActor(
            _currentActorAccessor,
            actorUserId);
        if (actorError.HasValue)
        {
            return MembershipOperationResult<MerchantAccountMembership>.Failure(
                actorError.Value.ErrorCode,
                actorError.Value.ErrorMessage);
        }

        actorUserId = resolvedActorId!.Value;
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

            if (meta.Role == MerchantAccountMembershipRole.Owner)
            {
                return MembershipOperationResult<MerchantAccountMembership>.Failure(
                    "AdditionalOwnerDisabled",
                    "Changing the role of an Owner membership is disabled outside the Founding Owner replacement workflow.");
            }

            var actorMembershipId = await _dbContext.MerchantAccountMemberships
                .AsNoTracking()
                .Where(m => m.MerchantAccountId == meta.MerchantAccountId && m.UserId == actorUserId)
                .Select(m => (Guid?)m.Id)
                .SingleOrDefaultAsync(cancellationToken);

            if (!actorMembershipId.HasValue)
            {
                return MembershipOperationResult<MerchantAccountMembership>.Failure(
                    "Forbidden",
                    "Actor does not have active authority for this merchant account.");
            }

            var ownsTx = _dbContext.Database.CurrentTransaction is null;
            await using var tx = ownsTx
                ? await _dbContext.Database.BeginTransactionAsync(cancellationToken)
                : null;
            var activeTx = tx ?? _dbContext.Database.CurrentTransaction!;

            var heldOwnerSetLock = forceOwnerSetLock || meta.Role == MerchantAccountMembershipRole.Owner;
            await AppLockResourceFactory.AcquireAsync(
                _dbContext,
                activeTx,
                AppLockResourceFactory.MerchantAccountOwnerSet(meta.MerchantAccountId),
                heldOwnerSetLock ? AppLockMode.Exclusive : AppLockMode.Shared,
                cancellationToken);

            await AcquireOrderedL3Async(activeTx, actorMembershipId.Value, merchantAccountMembershipId, cancellationToken);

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

            var requiresFoundingOwner =
                membership.Role == MerchantAccountMembershipRole.Owner ||
                newRole == MerchantAccountMembershipRole.Owner;
            var authzError = await MerchantGovernanceAuthorization.AuthorizeMerchantMembershipMutationAsync(
                _dbContext,
                membership.MerchantAccountId,
                actorUserId,
                requiresFoundingOwner,
                cancellationToken);
            if (authzError.HasValue)
            {
                if (ownsTx)
                {
                    await activeTx.RollbackAsync(cancellationToken);
                }

                return MembershipOperationResult<MerchantAccountMembership>.Failure(
                    authzError.Value.ErrorCode,
                    authzError.Value.ErrorMessage);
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
        var (resolvedActorId, actorError) = MerchantGovernanceAuthorization.ResolveInteractiveActor(
            _currentActorAccessor,
            actorUserId);
        if (actorError.HasValue)
        {
            return MembershipOperationResult<MerchantAccountMembership>.Failure(
                actorError.Value.ErrorCode,
                actorError.Value.ErrorMessage);
        }

        actorUserId = resolvedActorId!.Value;
        var forceOwnerSetLock = false;

        for (var attempt = 0; attempt < 2; attempt++)
        {
            var meta = await _dbContext.MerchantAccountMemberships
                .AsNoTracking()
                .Where(m => m.Id == merchantAccountMembershipId)
                .Select(m => new { m.MerchantAccountId, m.UserId, m.Role })
                .SingleOrDefaultAsync(cancellationToken);

            if (meta is null)
            {
                return MembershipOperationResult<MerchantAccountMembership>.Failure(
                    "NotFound",
                    "Merchant account membership was not found.");
            }

            if (targetStatus == MembershipStatus.Active && meta.Role == MerchantAccountMembershipRole.Owner)
            {
                return MembershipOperationResult<MerchantAccountMembership>.Failure(
                    "AdditionalOwnerDisabled",
                    "Owner memberships cannot be reactivated outside the Founding Owner governance workflow.");
            }

            var preReadTargetEmail = await _dbContext.Users
                .AsNoTracking()
                .Where(u => u.Id == meta.UserId)
                .Select(u => u.NormalizedEmail)
                .SingleOrDefaultAsync(cancellationToken);

            var actorMembershipId = await _dbContext.MerchantAccountMemberships
                .AsNoTracking()
                .Where(m => m.MerchantAccountId == meta.MerchantAccountId && m.UserId == actorUserId)
                .Select(m => (Guid?)m.Id)
                .SingleOrDefaultAsync(cancellationToken);

            if (!actorMembershipId.HasValue)
            {
                return MembershipOperationResult<MerchantAccountMembership>.Failure(
                    "Forbidden",
                    "Actor does not have active authority for this merchant account.");
            }

            var ownsTx = _dbContext.Database.CurrentTransaction is null;
            await using var tx = ownsTx
                ? await _dbContext.Database.BeginTransactionAsync(cancellationToken)
                : null;
            var activeTx = tx ?? _dbContext.Database.CurrentTransaction!;

            // Canonical lock order: L0 IdentityEmail (Exclusive) -> L2 -> L3.
            // Revoke/Suspend/Reactivate govern company exclusivity, so they MUST serialize on L0
            // with invitation acceptance and membership creation.
            if (!string.IsNullOrWhiteSpace(preReadTargetEmail))
            {
                if (ownsTx)
                {
                    try
                    {
                        await AppLockResourceFactory.AcquireAsync(
                            _dbContext,
                            activeTx,
                            AppLockResourceFactory.IdentityEmail(preReadTargetEmail),
                            AppLockMode.Exclusive,
                            cancellationToken);
                    }
                    catch (AppLockAcquisitionException ex)
                    {
                        await activeTx.RollbackAsync(CancellationToken.None);
                        return MembershipOperationResult<MerchantAccountMembership>.Failure(
                            ex.IsTimeout ? "IdentityLockTimeout" : "ConcurrencyConflict",
                            "Could not acquire identity lock. Please retry.");
                    }
                }
                else if (_dbContext.Database.IsSqlServer())
                {
                    // Never roll back a caller-owned transaction; fail explicitly if L0 was not acquired first.
                    TransactionLockCoordinator.EnsureIdentityEmailLocked(activeTx.GetDbTransaction(), preReadTargetEmail);
                    if (!await AppLockResourceFactory.IsTransactionLockHeldAsync(
                            _dbContext,
                            activeTx,
                            AppLockResourceFactory.IdentityEmail(preReadTargetEmail),
                            requireExclusive: true,
                            cancellationToken))
                    {
                        throw new InvalidOperationException(
                            "Missing required Exclusive L0 IdentityEmail app lock on caller-owned transaction.");
                    }
                }
            }

            // Re-read target user's NormalizedEmail after L0 lock to detect concurrent email changes.
            var lockedTargetEmail = await _dbContext.Users
                .AsNoTracking()
                .Where(u => u.Id == meta.UserId)
                .Select(u => u.NormalizedEmail)
                .SingleOrDefaultAsync(cancellationToken);

            if (!string.Equals(lockedTargetEmail, preReadTargetEmail, StringComparison.Ordinal))
            {
                if (ownsTx)
                {
                    await activeTx.RollbackAsync(CancellationToken.None);
                    continue;
                }

                return MembershipOperationResult<MerchantAccountMembership>.Failure(
                    "ConcurrencyConflict",
                    "Target user's email changed concurrently. Retry the operation.");
            }

            // L2 before L3 (strict canonical order; L3 locks sorted by GUID to prevent L3<->L3 deadlocks).
            var heldOwnerSetLock = forceOwnerSetLock || meta.Role == MerchantAccountMembershipRole.Owner;
            await AppLockResourceFactory.AcquireAsync(
                _dbContext,
                activeTx,
                AppLockResourceFactory.MerchantAccountOwnerSet(meta.MerchantAccountId),
                heldOwnerSetLock ? AppLockMode.Exclusive : AppLockMode.Shared,
                cancellationToken);

            await AcquireOrderedL3Async(activeTx, actorMembershipId.Value, merchantAccountMembershipId, cancellationToken);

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

            var authzError = await MerchantGovernanceAuthorization.AuthorizeMerchantMembershipMutationAsync(
                _dbContext,
                membership.MerchantAccountId,
                actorUserId,
                requiresFoundingOwner: membership.Role == MerchantAccountMembershipRole.Owner,
                cancellationToken);
            if (authzError.HasValue)
            {
                if (ownsTx)
                {
                    await activeTx.RollbackAsync(cancellationToken);
                }

                return MembershipOperationResult<MerchantAccountMembership>.Failure(
                    authzError.Value.ErrorCode,
                    authzError.Value.ErrorMessage);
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

    private async Task AcquireOrderedL3Async(
        IDbContextTransaction activeTx,
        Guid actorMembershipId,
        Guid targetMembershipId,
        CancellationToken cancellationToken)
    {
        if (actorMembershipId == targetMembershipId)
        {
            await AppLockResourceFactory.AcquireAsync(
                _dbContext,
                activeTx,
                AppLockResourceFactory.MerchantAccountMembership(targetMembershipId),
                AppLockMode.Exclusive,
                cancellationToken);
            return;
        }

        var first = actorMembershipId.CompareTo(targetMembershipId) < 0 ? actorMembershipId : targetMembershipId;
        var second = first == actorMembershipId ? targetMembershipId : actorMembershipId;

        await AppLockResourceFactory.AcquireAsync(
            _dbContext,
            activeTx,
            AppLockResourceFactory.MerchantAccountMembership(first),
            first == targetMembershipId ? AppLockMode.Exclusive : AppLockMode.Shared,
            cancellationToken);

        await AppLockResourceFactory.AcquireAsync(
            _dbContext,
            activeTx,
            AppLockResourceFactory.MerchantAccountMembership(second),
            second == targetMembershipId ? AppLockMode.Exclusive : AppLockMode.Shared,
            cancellationToken);
    }

    private async Task<bool> IsAppLockHeldAsync(
        IDbContextTransaction transaction,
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
        cmd.Transaction = transaction.GetDbTransaction();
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
