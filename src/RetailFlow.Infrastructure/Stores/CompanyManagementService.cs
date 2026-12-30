using System.Data;

using Microsoft.EntityFrameworkCore;

using RetailFlow.Application.Identity;
using RetailFlow.Application.Stores;
using RetailFlow.Domain.Identity;
using RetailFlow.Domain.Stores;
using RetailFlow.Infrastructure.Identity;
using RetailFlow.Infrastructure.Persistence;

namespace RetailFlow.Infrastructure.Stores;

/// <summary>
/// Company (MerchantAccount) Founding Owner management service:
/// - Rename company (when Active).
/// - Create new Store in PendingApproval status (activated only by PlatformAdmin.ApproveStoreAsync).
/// - Appoint or replace the single active StoreManager for a Store belonging to the account.
/// </summary>
public sealed class CompanyManagementService : ICompanyManagementService
{
    private readonly RetailFlowDbContext _dbContext;
    private readonly TimeProvider _timeProvider;
    private readonly ICurrentActorAccessor? _currentActorAccessor;

    public CompanyManagementService(
        RetailFlowDbContext dbContext,
        TimeProvider timeProvider,
        ICurrentActorAccessor? currentActorAccessor = null)
    {
        _dbContext = dbContext;
        _timeProvider = timeProvider;
        _currentActorAccessor = currentActorAccessor;
    }

    public async Task<CompanyOperationResult<CompanyAccountDto>> RenameAccountAsync(
        Guid merchantAccountId,
        string name,
        CancellationToken cancellationToken)
    {
        if (merchantAccountId == Guid.Empty)
        {
            return CompanyOperationResult<CompanyAccountDto>.Failure("InvalidArgument", "MerchantAccountId is required.");
        }

        var (actorUserId, actorError) = MerchantGovernanceAuthorization.ResolveInteractiveActor(_currentActorAccessor, Guid.Empty);
        if (actorError.HasValue || !actorUserId.HasValue)
        {
            return CompanyOperationResult<CompanyAccountDto>.Failure("Forbidden", actorError?.ErrorMessage ?? "Authenticated merchant actor required.");
        }

        var actorMembershipId = await _dbContext.MerchantAccountMemberships
            .AsNoTracking()
            .Where(m => m.MerchantAccountId == merchantAccountId && m.UserId == actorUserId.Value)
            .Select(m => (Guid?)m.Id)
            .SingleOrDefaultAsync(cancellationToken);
        if (!actorMembershipId.HasValue)
        {
            return CompanyOperationResult<CompanyAccountDto>.Failure("Forbidden", "Actor does not belong to this merchant account.");
        }

        await using var tx = await _dbContext.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted, cancellationToken);
        // Canonical lock order: L1 Exclusive -> L2 Shared -> L3 Shared.
        await AppLockResourceFactory.AcquireAsync(_dbContext, tx, AppLockResourceFactory.MerchantAccountLifecycle(merchantAccountId), AppLockMode.Exclusive, cancellationToken);
        await AppLockResourceFactory.AcquireAsync(_dbContext, tx, AppLockResourceFactory.MerchantAccountOwnerSet(merchantAccountId), AppLockMode.Shared, cancellationToken);
        await AppLockResourceFactory.AcquireAsync(_dbContext, tx, AppLockResourceFactory.MerchantAccountMembership(actorMembershipId.Value), AppLockMode.Shared, cancellationToken);

        var authzError = await MerchantGovernanceAuthorization.AuthorizeMerchantMembershipMutationAsync(
            _dbContext,
            merchantAccountId,
            actorUserId.Value,
            requiresFoundingOwner: true,
            cancellationToken);
        if (authzError.HasValue)
        {
            await tx.RollbackAsync(CancellationToken.None);
            return CompanyOperationResult<CompanyAccountDto>.Failure(authzError.Value.ErrorCode, authzError.Value.ErrorMessage);
        }

        var account = await _dbContext.MerchantAccounts
            .SingleOrDefaultAsync(a => a.Id == merchantAccountId, cancellationToken);
        if (account is null)
        {
            await tx.RollbackAsync(CancellationToken.None);
            return CompanyOperationResult<CompanyAccountDto>.Failure("NotFound", "Merchant account was not found.");
        }

        try
        {
            account.Rename(name);
            await _dbContext.SaveChangesAsync(cancellationToken);
        }
        catch (ArgumentException ex)
        {
            await tx.RollbackAsync(CancellationToken.None);
            return CompanyOperationResult<CompanyAccountDto>.Failure("InvalidArgument", ex.Message);
        }
        catch (InvalidOperationException ex)
        {
            await tx.RollbackAsync(CancellationToken.None);
            return CompanyOperationResult<CompanyAccountDto>.Failure("InvalidTransition", ex.Message);
        }

        await tx.CommitAsync(cancellationToken);
        return CompanyOperationResult<CompanyAccountDto>.Success(
            new CompanyAccountDto(account.Id, account.Name, account.Status, account.FoundingOwnerMembershipId));
    }

    public async Task<CompanyOperationResult<CompanyStoreDto>> CreatePendingStoreAsync(
        Guid merchantAccountId,
        CreateCompanyStoreCommand command,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);

        if (merchantAccountId == Guid.Empty)
        {
            return CompanyOperationResult<CompanyStoreDto>.Failure("InvalidArgument", "MerchantAccountId is required.");
        }

        var (actorUserId, actorError) = MerchantGovernanceAuthorization.ResolveInteractiveActor(_currentActorAccessor, Guid.Empty);
        if (actorError.HasValue || !actorUserId.HasValue)
        {
            return CompanyOperationResult<CompanyStoreDto>.Failure("Forbidden", actorError?.ErrorMessage ?? "Authenticated merchant actor required.");
        }

        var actorMembershipId = await _dbContext.MerchantAccountMemberships
            .AsNoTracking()
            .Where(m => m.MerchantAccountId == merchantAccountId && m.UserId == actorUserId.Value)
            .Select(m => (Guid?)m.Id)
            .SingleOrDefaultAsync(cancellationToken);
        if (!actorMembershipId.HasValue)
        {
            return CompanyOperationResult<CompanyStoreDto>.Failure("Forbidden", "Actor does not belong to this merchant account.");
        }

        await using var tx = await _dbContext.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted, cancellationToken);
        // Canonical lock order: L2 Shared -> L3 Shared.
        await AppLockResourceFactory.AcquireAsync(_dbContext, tx, AppLockResourceFactory.MerchantAccountOwnerSet(merchantAccountId), AppLockMode.Shared, cancellationToken);
        await AppLockResourceFactory.AcquireAsync(_dbContext, tx, AppLockResourceFactory.MerchantAccountMembership(actorMembershipId.Value), AppLockMode.Shared, cancellationToken);

        var authzError = await MerchantGovernanceAuthorization.AuthorizeMerchantMembershipMutationAsync(
            _dbContext,
            merchantAccountId,
            actorUserId.Value,
            requiresFoundingOwner: true,
            cancellationToken);
        if (authzError.HasValue)
        {
            await tx.RollbackAsync(CancellationToken.None);
            return CompanyOperationResult<CompanyStoreDto>.Failure(authzError.Value.ErrorCode, authzError.Value.ErrorMessage);
        }

        var normalizedSlug = command.Slug?.Trim().ToLowerInvariant() ?? string.Empty;
        var slugExists = await _dbContext.Stores
            .AsNoTracking()
            .AnyAsync(s => s.Slug == normalizedSlug, cancellationToken);
        if (slugExists)
        {
            await tx.RollbackAsync(CancellationToken.None);
            return CompanyOperationResult<CompanyStoreDto>.Failure("DuplicateSlug", "A store with this slug already exists.");
        }

        var currencyCode = string.IsNullOrWhiteSpace(command.CurrencyCode) ? "JOD" : command.CurrencyCode.Trim().ToUpperInvariant();
        var currency = await _dbContext.Currencies.SingleOrDefaultAsync(c => c.Code == currencyCode, cancellationToken);
        if (currency is null)
        {
            await tx.RollbackAsync(CancellationToken.None);
            return CompanyOperationResult<CompanyStoreDto>.Failure("InvalidCurrency", $"Currency '{currencyCode}' is not supported.");
        }

        var nowUtc = _timeProvider.GetUtcNow();
        Store store;
        StoreSettings settings;
        try
        {
            store = Store.Create(
                Guid.NewGuid(),
                merchantAccountId,
                command.Name,
                normalizedSlug,
                command.StoreType,
                StoreStatus.PendingApproval,
                nowUtc);
            settings = StoreSettings.Create(
                Guid.NewGuid(),
                store,
                currency,
                string.IsNullOrWhiteSpace(command.TimeZoneId) ? "Asia/Amman" : command.TimeZoneId.Trim(),
                command.DeliveryEnabled,
                command.PickupEnabled);
        }
        catch (ArgumentException ex)
        {
            await tx.RollbackAsync(CancellationToken.None);
            return CompanyOperationResult<CompanyStoreDto>.Failure("InvalidArgument", ex.Message);
        }
        catch (InvalidOperationException ex)
        {
            await tx.RollbackAsync(CancellationToken.None);
            return CompanyOperationResult<CompanyStoreDto>.Failure("InvalidArgument", ex.Message);
        }

        _dbContext.Stores.Add(store);
        _dbContext.StoreSettings.Add(settings);
        await _dbContext.SaveChangesAsync(cancellationToken);
        await tx.CommitAsync(cancellationToken);

        return CompanyOperationResult<CompanyStoreDto>.Success(
            new CompanyStoreDto(
                store.Id,
                store.MerchantAccountId,
                store.Name,
                store.Slug,
                store.StoreType,
                store.Status,
                store.CreatedAtUtc));
    }

    public async Task<CompanyOperationResult<CompanyStoreManagerDto>> AppointOrReplaceStoreManagerAsync(
        Guid merchantAccountId,
        Guid storeId,
        Guid targetMerchantAccountMembershipId,
        Guid? expectedPreviousStoreMembershipId,
        string reason,
        CancellationToken cancellationToken)
    {
        if (merchantAccountId == Guid.Empty || storeId == Guid.Empty || targetMerchantAccountMembershipId == Guid.Empty)
        {
            return CompanyOperationResult<CompanyStoreManagerDto>.Failure(
                "InvalidArgument",
                "MerchantAccountId, StoreId, and TargetMerchantAccountMembershipId are required.");
        }

        var (actorUserId, actorError) = MerchantGovernanceAuthorization.ResolveInteractiveActor(_currentActorAccessor, Guid.Empty);
        if (actorError.HasValue || !actorUserId.HasValue)
        {
            return CompanyOperationResult<CompanyStoreManagerDto>.Failure("Forbidden", actorError?.ErrorMessage ?? "Authenticated merchant actor required.");
        }

        var actorMembershipId = await _dbContext.MerchantAccountMemberships
            .AsNoTracking()
            .Where(m => m.MerchantAccountId == merchantAccountId && m.UserId == actorUserId.Value)
            .Select(m => (Guid?)m.Id)
            .SingleOrDefaultAsync(cancellationToken);
        if (!actorMembershipId.HasValue)
        {
            return CompanyOperationResult<CompanyStoreManagerDto>.Failure("Forbidden", "Actor does not belong to this merchant account.");
        }

        await using var tx = await _dbContext.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted, cancellationToken);
        // Canonical lock order: L2 Shared -> GUID-ordered L3 Shared -> L4 Exclusive -> GUID-ordered L5 Exclusive.
        await AppLockResourceFactory.AcquireAsync(_dbContext, tx, AppLockResourceFactory.MerchantAccountOwnerSet(merchantAccountId), AppLockMode.Shared, cancellationToken);

        var firstL3 = actorMembershipId.Value.CompareTo(targetMerchantAccountMembershipId) < 0
            ? actorMembershipId.Value
            : targetMerchantAccountMembershipId;
        var secondL3 = firstL3 == actorMembershipId.Value ? targetMerchantAccountMembershipId : actorMembershipId.Value;
        await AppLockResourceFactory.AcquireAsync(_dbContext, tx, AppLockResourceFactory.MerchantAccountMembership(firstL3), AppLockMode.Shared, cancellationToken);
        if (secondL3 != firstL3)
        {
            await AppLockResourceFactory.AcquireAsync(_dbContext, tx, AppLockResourceFactory.MerchantAccountMembership(secondL3), AppLockMode.Shared, cancellationToken);
        }

        await AppLockResourceFactory.AcquireAsync(_dbContext, tx, AppLockResourceFactory.StoreLifecycle(storeId), AppLockMode.Exclusive, cancellationToken);

        var authzError = await MerchantGovernanceAuthorization.AuthorizeMerchantMembershipMutationAsync(
            _dbContext,
            merchantAccountId,
            actorUserId.Value,
            requiresFoundingOwner: true,
            cancellationToken);
        if (authzError.HasValue)
        {
            await tx.RollbackAsync(CancellationToken.None);
            return CompanyOperationResult<CompanyStoreManagerDto>.Failure(authzError.Value.ErrorCode, authzError.Value.ErrorMessage);
        }

        var storeExists = await _dbContext.Stores
            .AsNoTracking()
            .AnyAsync(s => s.Id == storeId && s.MerchantAccountId == merchantAccountId, cancellationToken);
        if (!storeExists)
        {
            await tx.RollbackAsync(CancellationToken.None);
            return CompanyOperationResult<CompanyStoreManagerDto>.Failure("StoreNotFound", "Store was not found in this merchant account.");
        }

        var targetParent = await _dbContext.MerchantAccountMemberships
            .AsNoTracking()
            .Where(m => m.Id == targetMerchantAccountMembershipId && m.MerchantAccountId == merchantAccountId)
            .Select(m => new { m.Id, m.UserId, m.Status })
            .SingleOrDefaultAsync(cancellationToken);
        if (targetParent is null)
        {
            await tx.RollbackAsync(CancellationToken.None);
            return CompanyOperationResult<CompanyStoreManagerDto>.Failure("ParentMembershipNotFound", "Target merchant account membership was not found in this account.");
        }

        if (targetParent.Status != MembershipStatus.Active)
        {
            await tx.RollbackAsync(CancellationToken.None);
            return CompanyOperationResult<CompanyStoreManagerDto>.Failure("ParentMembershipNotActive", "Target merchant account membership must be active.");
        }

        var existingStoreMemberships = await _dbContext.StoreMemberships
            .Where(sm => sm.StoreId == storeId &&
                         ((sm.Role == StoreMembershipRole.StoreManager && sm.Status == MembershipStatus.Active) ||
                          sm.MerchantAccountMembershipId == targetMerchantAccountMembershipId))
            .OrderBy(sm => sm.Id)
            .ToListAsync(cancellationToken);

        foreach (var sm in existingStoreMemberships)
        {
            await AppLockResourceFactory.AcquireAsync(_dbContext, tx, AppLockResourceFactory.StoreMembership(sm.Id), AppLockMode.Exclusive, cancellationToken);
        }

        var currentActiveManager = existingStoreMemberships
            .FirstOrDefault(sm => sm.Role == StoreMembershipRole.StoreManager && sm.Status == MembershipStatus.Active);
        var targetExisting = existingStoreMemberships
            .FirstOrDefault(sm => sm.MerchantAccountMembershipId == targetMerchantAccountMembershipId);

        if (targetExisting is not null && targetExisting.Status == MembershipStatus.Revoked)
        {
            await tx.RollbackAsync(CancellationToken.None);
            return CompanyOperationResult<CompanyStoreManagerDto>.Failure(
                MerchantGovernanceErrors.MembershipRevoked,
                "A revoked store membership cannot be silently reactivated as StoreManager.");
        }

        var nowUtc = _timeProvider.GetUtcNow();
        Guid? replacedId = null;

        if (currentActiveManager is not null && currentActiveManager.MerchantAccountMembershipId != targetMerchantAccountMembershipId)
        {
            if (!expectedPreviousStoreMembershipId.HasValue || expectedPreviousStoreMembershipId.Value != currentActiveManager.Id)
            {
                await tx.RollbackAsync(CancellationToken.None);
                return CompanyOperationResult<CompanyStoreManagerDto>.Failure(
                    "StoreManagerAlreadyAssigned",
                    "This store already has an active StoreManager. Provide expectedPreviousStoreMembershipId to replace them atomically.");
            }

            var prevStatus = currentActiveManager.Status;
            currentActiveManager.Revoke(reason, nowUtc);
            replacedId = currentActiveManager.Id;

            _dbContext.MembershipAuditLogs.Add(MembershipAuditLog.Create(
                Guid.NewGuid(),
                merchantAccountId,
                storeId,
                currentActiveManager.MerchantAccountMembershipId,
                currentActiveManager.Id,
                actorUserId.Value,
                action: "StoreManagerReplaced",
                previousRole: (short)StoreMembershipRole.StoreManager,
                newRole: (short)StoreMembershipRole.StoreManager,
                previousStatus: prevStatus,
                newStatus: currentActiveManager.Status,
                reason: reason,
                createdAtUtc: nowUtc));
        }

        StoreMembership appointed;
        if (targetExisting is null)
        {
            appointed = StoreMembership.Create(
                Guid.NewGuid(),
                merchantAccountId,
                storeId,
                targetMerchantAccountMembershipId,
                StoreMembershipRole.StoreManager,
                nowUtc);
            _dbContext.StoreMemberships.Add(appointed);

            _dbContext.MembershipAuditLogs.Add(MembershipAuditLog.Create(
                Guid.NewGuid(),
                merchantAccountId,
                storeId,
                targetMerchantAccountMembershipId,
                appointed.Id,
                actorUserId.Value,
                action: "StoreManagerAppointed",
                previousRole: null,
                newRole: (short)StoreMembershipRole.StoreManager,
                previousStatus: null,
                newStatus: appointed.Status,
                reason: reason,
                createdAtUtc: nowUtc));
        }
        else
        {
            appointed = targetExisting;
            var prevRole = appointed.Role;
            var prevStatus = appointed.Status;
            if (appointed.Status == MembershipStatus.Suspended)
            {
                appointed.Reactivate(true, nowUtc, reason);
            }

            if (appointed.Role != StoreMembershipRole.StoreManager)
            {
                appointed.ChangeRole(StoreMembershipRole.StoreManager, nowUtc, reason);
            }

            if (prevRole != appointed.Role || prevStatus != appointed.Status)
            {
                _dbContext.MembershipAuditLogs.Add(MembershipAuditLog.Create(
                    Guid.NewGuid(),
                    merchantAccountId,
                    storeId,
                    targetMerchantAccountMembershipId,
                    appointed.Id,
                    actorUserId.Value,
                    action: "StoreManagerAppointed",
                    previousRole: (short)prevRole,
                    newRole: (short)appointed.Role,
                    previousStatus: prevStatus,
                    newStatus: appointed.Status,
                    reason: reason,
                    createdAtUtc: nowUtc));
            }
        }

        await _dbContext.SaveChangesAsync(cancellationToken);
        await tx.CommitAsync(cancellationToken);

        return CompanyOperationResult<CompanyStoreManagerDto>.Success(
            new CompanyStoreManagerDto(
                appointed.Id,
                appointed.StoreId,
                appointed.MerchantAccountMembershipId,
                targetParent.UserId,
                appointed.Role,
                appointed.Status,
                replacedId));
    }
}
