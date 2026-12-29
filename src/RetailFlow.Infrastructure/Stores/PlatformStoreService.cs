using System.Data;
using System.Net.Mail;
using System.Security.Cryptography;

using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.WebUtilities;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;

using RetailFlow.Application.Stores;
using RetailFlow.Domain.Currencies;
using RetailFlow.Domain.Identity;
using RetailFlow.Domain.Stores;
using RetailFlow.Infrastructure.Identity;
using RetailFlow.Infrastructure.Persistence;

namespace RetailFlow.Infrastructure.Stores;

public sealed class PlatformStoreService : IPlatformStoreService
{
    public const int MaxPageSize = 50;
    public static readonly TimeSpan DefaultInvitationLifetime = TimeSpan.FromHours(72);
    internal const string OutboxTokenProtectorPurpose = "RetailFlow.MerchantInvitation.Outbox.v1";

    private readonly RetailFlowDbContext _dbContext;
    private readonly IDataProtectionProvider _dataProtectionProvider;
    private readonly IPlatformAuditLogService? _auditLogService;
    private readonly TimeProvider _timeProvider;

    public PlatformStoreService(
        RetailFlowDbContext dbContext,
        IDataProtectionProvider dataProtectionProvider,
        TimeProvider? timeProvider = null,
        IPlatformAuditLogService? auditLogService = null)
    {
        _dbContext = dbContext;
        _dataProtectionProvider = dataProtectionProvider;
        _timeProvider = timeProvider ?? TimeProvider.System;
        _auditLogService = auditLogService;
    }

    public async Task<PlatformOverviewDto> GetOverviewAsync(CancellationToken cancellationToken)
    {
        var nowUtc = _timeProvider.GetUtcNow();

        var statusCounts = await _dbContext.Stores
            .AsNoTracking()
            .GroupBy(s => s.Status)
            .Select(g => new { Status = g.Key, Count = g.Count() })
            .ToListAsync(cancellationToken);

        var totalStores = statusCounts.Sum(x => x.Count);
        var activeStores = statusCounts.FirstOrDefault(x => x.Status == StoreStatus.Active)?.Count ?? 0;
        var pendingStores = statusCounts.FirstOrDefault(x => x.Status == StoreStatus.PendingApproval)?.Count ?? 0;
        var suspendedStores = statusCounts.FirstOrDefault(x => x.Status == StoreStatus.Suspended)?.Count ?? 0;
        var rejectedStores = statusCounts.FirstOrDefault(x => x.Status == StoreStatus.Rejected)?.Count ?? 0;

        var totalProducts = await _dbContext.Products
            .AsNoTracking()
            .CountAsync(cancellationToken);

        var storesWithoutActiveMerchant = await _dbContext.Stores
            .AsNoTracking()
            .Where(s => s.Status != StoreStatus.Rejected)
            .CountAsync(
                s => !(from u in _dbContext.Users
                       join ur in _dbContext.UserRoles on u.Id equals ur.UserId
                       join r in _dbContext.Roles on ur.RoleId equals r.Id
                       where u.StoreId == s.Id && u.IsActive && r.Name == IdentityRoleNames.MerchantOwner
                       select u.Id).Any(),
                cancellationToken);

        var pendingInvitations = await _dbContext.MerchantInvitations
            .AsNoTracking()
            .CountAsync(
                i => i.Status == MerchantInvitationStatus.Pending && i.ExpiresAtUtc > nowUtc,
                cancellationToken);

        return new PlatformOverviewDto(
            totalStores,
            activeStores,
            pendingStores,
            suspendedStores,
            rejectedStores,
            totalProducts,
            storesWithoutActiveMerchant,
            pendingInvitations);
    }

    public async Task<PagedPlatformStoresDto> ListStoresAsync(
        PlatformStoreListQuery query,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);

        if (query.Page < 1)
        {
            throw new StoreOperationException("Page must be greater than or equal to 1.");
        }

        if (query.PageSize < 1 || query.PageSize > MaxPageSize)
        {
            throw new StoreOperationException($"PageSize must be between 1 and {MaxPageSize}.");
        }

        var sort = string.IsNullOrWhiteSpace(query.Sort)
            ? "created_desc"
            : query.Sort.Trim().ToLowerInvariant();

        if (sort is not ("created_desc" or "created_asc" or "name_asc" or "name_desc" or "status_asc"))
        {
            throw new StoreOperationException($"Unsupported sort option '{query.Sort}'.");
        }

        var nowUtc = _timeProvider.GetUtcNow();
        var storesQuery = _dbContext.Stores.AsNoTracking();

        if (query.Status.HasValue)
        {
            if (!Enum.IsDefined(query.Status.Value))
            {
                throw new StoreOperationException("Invalid store status filter.");
            }
            storesQuery = storesQuery.Where(s => s.Status == query.Status.Value);
        }

        if (query.StoreType.HasValue)
        {
            if (!Enum.IsDefined(query.StoreType.Value))
            {
                throw new StoreOperationException("Invalid store type filter.");
            }
            storesQuery = storesQuery.Where(s => s.StoreType == query.StoreType.Value);
        }

        if (!string.IsNullOrWhiteSpace(query.Search))
        {
            var term = query.Search.Trim();
            var normalizedTerm = term.ToUpperInvariant();
            var hasGuid = Guid.TryParse(term, out var parsedStoreId);

            storesQuery = storesQuery.Where(s =>
                (hasGuid && s.Id == parsedStoreId) ||
                s.Name.Contains(term) ||
                s.Slug.Contains(term.ToLower()) ||
                (from u in _dbContext.Users
                 join ur in _dbContext.UserRoles on u.Id equals ur.UserId
                 join r in _dbContext.Roles on ur.RoleId equals r.Id
                 where u.StoreId == s.Id
                       && r.Name == IdentityRoleNames.MerchantOwner
                       && u.NormalizedEmail != null
                       && u.NormalizedEmail.Contains(normalizedTerm)
                 select u.Id).Any());
        }

        var totalCount = await storesQuery.CountAsync(cancellationToken);

        IOrderedQueryable<Store> ordered = sort switch
        {
            "created_asc" => storesQuery.OrderBy(s => s.CreatedAtUtc).ThenBy(s => s.Id),
            "name_asc" => storesQuery.OrderBy(s => s.Name).ThenBy(s => s.Id),
            "name_desc" => storesQuery.OrderByDescending(s => s.Name).ThenBy(s => s.Id),
            "status_asc" => storesQuery.OrderBy(s => s.Status).ThenByDescending(s => s.CreatedAtUtc).ThenBy(s => s.Id),
            _ => storesQuery.OrderByDescending(s => s.CreatedAtUtc).ThenBy(s => s.Id)
        };

        var items = await ordered
            .Skip((query.Page - 1) * query.PageSize)
            .Take(query.PageSize)
            .Select(s => new PlatformStoreListItemDto(
                s.Id,
                s.Name,
                s.Slug,
                s.StoreType,
                s.Status,
                s.Settings != null ? s.Settings.CurrencyCode : string.Empty,
                _dbContext.Products.Count(p => p.StoreId == s.Id),
                _dbContext.Categories.Count(c => c.StoreId == s.Id),
                (from u in _dbContext.Users
                 join ur in _dbContext.UserRoles on u.Id equals ur.UserId
                 join r in _dbContext.Roles on ur.RoleId equals r.Id
                 where u.StoreId == s.Id && r.Name == IdentityRoleNames.MerchantOwner
                 orderby u.IsActive descending, u.CreatedAtUtc ascending
                 select u.Email).FirstOrDefault(),
                (from u in _dbContext.Users
                 join ur in _dbContext.UserRoles on u.Id equals ur.UserId
                 join r in _dbContext.Roles on ur.RoleId equals r.Id
                 where u.StoreId == s.Id && u.IsActive && r.Name == IdentityRoleNames.MerchantOwner
                 select u.Id).Count(),
                _dbContext.MerchantInvitations.Count(
                    i => i.StoreId == s.Id && i.Status == MerchantInvitationStatus.Pending && i.ExpiresAtUtc > nowUtc),
                s.CreatedAtUtc,
                s.StatusReason,
                s.StatusChangedAtUtc,
                s.SuspensionKind))
            .ToListAsync(cancellationToken);

        return new PagedPlatformStoresDto(items, totalCount, query.Page, query.PageSize);
    }

    public async Task<PlatformStoreDetailsDto?> GetStoreDetailsAsync(
        Guid storeId,
        CancellationToken cancellationToken)
    {
        if (storeId == Guid.Empty)
        {
            return null;
        }

        var store = await _dbContext.Stores
            .AsNoTracking()
            .Where(s => s.Id == storeId)
            .Select(s => new
            {
                s.Id,
                s.Name,
                s.Slug,
                s.StoreType,
                s.Status,
                s.LogoUrl,
                s.PrimaryColor,
                s.ContactEmail,
                s.ContactPhone,
                s.CreatedAtUtc,
                s.StatusReason,
                s.StatusChangedAtUtc,
                s.SuspensionKind,
                CurrencyCode = s.Settings != null ? s.Settings.CurrencyCode : string.Empty,
                TimeZoneId = s.Settings != null ? s.Settings.TimeZoneId : string.Empty,
                DeliveryEnabled = s.Settings != null && s.Settings.DeliveryEnabled,
                PickupEnabled = s.Settings != null && s.Settings.PickupEnabled,
                PublicAddress = s.Settings != null ? s.Settings.PublicAddress : null,
                FulfillmentAddress = s.Settings != null ? s.Settings.FulfillmentAddress : null,
                CategoryCount = _dbContext.Categories.Count(c => c.StoreId == s.Id),
                ProductCount = _dbContext.Products.Count(p => p.StoreId == s.Id)
            })
            .SingleOrDefaultAsync(cancellationToken);

        if (store is null)
        {
            return null;
        }

        var merchants = await QueryStoreMerchantsAsync(storeId, cancellationToken);
        var invitations = await QueryStoreInvitationsAsync(storeId, cancellationToken);

        return new PlatformStoreDetailsDto(
            store.Id,
            store.Name,
            store.Slug,
            store.StoreType,
            store.Status,
            store.CurrencyCode,
            store.TimeZoneId,
            store.DeliveryEnabled,
            store.PickupEnabled,
            store.PublicAddress,
            store.FulfillmentAddress,
            store.LogoUrl,
            store.PrimaryColor,
            store.ContactEmail,
            store.ContactPhone,
            store.CategoryCount,
            store.ProductCount,
            store.CreatedAtUtc,
            merchants,
            invitations,
            store.StatusReason,
            store.StatusChangedAtUtc,
            store.SuspensionKind);
    }

    public async Task<IReadOnlyList<PlatformMerchantAccountDto>?> ListStoreMerchantsAsync(
        Guid storeId,
        CancellationToken cancellationToken)
    {
        if (storeId == Guid.Empty)
        {
            return null;
        }

        var exists = await _dbContext.Stores
            .AsNoTracking()
            .AnyAsync(s => s.Id == storeId, cancellationToken);
        if (!exists)
        {
            return null;
        }

        return await QueryStoreMerchantsAsync(storeId, cancellationToken);
    }

    public async Task<IReadOnlyList<PlatformMerchantInvitationDto>?> ListStoreInvitationsAsync(
        Guid storeId,
        CancellationToken cancellationToken)
    {
        if (storeId == Guid.Empty)
        {
            return null;
        }

        var exists = await _dbContext.Stores
            .AsNoTracking()
            .AnyAsync(s => s.Id == storeId, cancellationToken);
        if (!exists)
        {
            return null;
        }

        return await QueryStoreInvitationsAsync(storeId, cancellationToken);
    }

    public Task<PlatformStoreDto> CreateStoreAsync(
        CreateStoreCommand command,
        CancellationToken cancellationToken) =>
        CreateStoreAsync(command, actor: null, cancellationToken);

    public async Task<PlatformStoreDto> CreateStoreAsync(
        CreateStoreCommand command,
        PlatformAuditActor? actor,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);

        var normalizedCurrencyCode = Currency.NormalizeCode(command.CurrencyCode);
        var currency = await _dbContext.Currencies
            .AsNoTracking()
            .SingleOrDefaultAsync(c => c.Code == normalizedCurrencyCode, cancellationToken)
            ?? throw new StoreOperationException($"Currency '{normalizedCurrencyCode}' does not exist.");

        var createdAtUtc = _timeProvider.GetUtcNow();
        var merchantAccount = MerchantAccount.Create(
            Guid.NewGuid(),
            command.Name,
            createdAtUtc);

        var store = Store.Create(
            Guid.NewGuid(),
            merchantAccount.Id,
            command.Name,
            command.Slug,
            command.StoreType,
            StoreStatus.PendingApproval,
            createdAtUtc);

        var settings = StoreSettings.Create(
            Guid.NewGuid(),
            store,
            currency,
            command.TimeZoneId,
            command.DeliveryEnabled,
            command.PickupEnabled,
            command.PublicAddress,
            command.FulfillmentAddress);

        await using var tx = await _dbContext.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted, cancellationToken);

        _dbContext.MerchantAccounts.Add(merchantAccount);
        _dbContext.Stores.Add(store);
        _dbContext.StoreSettings.Add(settings);
        try
        {
            await _dbContext.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException ex) when (ex.InnerException is SqlException sqlEx && (sqlEx.Number == 2601 || sqlEx.Number == 2627))
        {
            await tx.RollbackAsync(CancellationToken.None);
            _dbContext.Entry(settings).State = EntityState.Detached;
            _dbContext.Entry(store).State = EntityState.Detached;
            _dbContext.Entry(merchantAccount).State = EntityState.Detached;
            throw new StoreOperationException("A store with this slug already exists.", isConflict: true);
        }

        if (_auditLogService is not null)
        {
            await _auditLogService.RecordAsync(
                new RecordPlatformAuditLogCommand(
                    Action: "StoreCreated",
                    Summary: $"Created store '{store.Slug}'.",
                    ActorUserId: actor?.UserId,
                    ActorEmail: actor?.Email,
                    TargetStoreId: store.Id,
                    TargetStoreSlug: store.Slug,
                    CorrelationId: actor?.CorrelationId,
                    IpAddress: actor?.IpAddress,
                    TargetType: PlatformAuditLog.TargetTypeStore,
                    TargetId: store.Id.ToString(),
                    Outcome: PlatformAuditLog.OutcomeSucceeded),
                cancellationToken);
        }

        await tx.CommitAsync(cancellationToken);

        return new PlatformStoreDto(
            store.Id,
            store.Name,
            store.Slug,
            store.StoreType,
            store.Status,
            settings.CurrencyCode,
            store.CreatedAtUtc);
    }

    public Task<PlatformStoreDetailsDto?> UpdateStoreAsync(
        Guid storeId,
        UpdatePlatformStoreCommand command,
        CancellationToken cancellationToken) =>
        UpdateStoreAsync(storeId, command, actor: null, cancellationToken);

    public async Task<PlatformStoreDetailsDto?> UpdateStoreAsync(
        Guid storeId,
        UpdatePlatformStoreCommand command,
        PlatformAuditActor? actor,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);

        if (storeId == Guid.Empty)
        {
            return null;
        }

        if (!Enum.IsDefined(command.StoreType))
        {
            throw new StoreOperationException("Invalid store type.");
        }

        await using var tx = await _dbContext.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted, cancellationToken);

        var store = await _dbContext.Stores
            .Include(s => s.Settings)
            .SingleOrDefaultAsync(s => s.Id == storeId, cancellationToken);

        if (store is null)
        {
            return null;
        }

        store.ChangeStoreType(command.StoreType);

        if (store.Settings is not null)
        {
            store.Settings.ApplyStoreTypeInvariants(command.StoreType);
            var nextDelivery = command.DeliveryEnabled ?? store.Settings.DeliveryEnabled;
            var nextPickup = command.StoreType == StoreType.OnlineOnly
                ? false
                : (command.PickupEnabled ?? store.Settings.PickupEnabled);
            store.Settings.UpdateFulfillmentOptions(store, nextDelivery, nextPickup);
        }

        await _dbContext.SaveChangesAsync(cancellationToken);

        if (_auditLogService is not null)
        {
            await _auditLogService.RecordAsync(
                new RecordPlatformAuditLogCommand(
                    Action: "StoreUpdated",
                    Summary: $"Updated store '{store.Slug}' type to {store.StoreType}.",
                    ActorUserId: actor?.UserId,
                    ActorEmail: actor?.Email,
                    TargetStoreId: store.Id,
                    TargetStoreSlug: store.Slug,
                    CorrelationId: actor?.CorrelationId,
                    IpAddress: actor?.IpAddress,
                    TargetType: PlatformAuditLog.TargetTypeStore,
                    TargetId: store.Id.ToString(),
                    Outcome: PlatformAuditLog.OutcomeSucceeded),
                cancellationToken);
        }

        await tx.CommitAsync(cancellationToken);
        return await GetStoreDetailsAsync(storeId, cancellationToken);
    }

    public Task<bool> ApproveStoreAsync(
        Guid storeId,
        CancellationToken cancellationToken) =>
        ApproveStoreAsync(storeId, actor: null, cancellationToken);

    public async Task<bool> ApproveStoreAsync(
        Guid storeId,
        PlatformAuditActor? actor,
        CancellationToken cancellationToken)
    {
        await using var tx = await _dbContext.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted, cancellationToken);
        await StoreLifecycleLockHelper.AcquireTransactionLockAsync(_dbContext, tx, storeId, cancellationToken);

        var store = await _dbContext.Stores
            .SingleOrDefaultAsync(s => s.Id == storeId, cancellationToken);

        if (store is null)
        {
            return false;
        }

        var nowUtc = _timeProvider.GetUtcNow();
        store.Approve(nowUtc);
        await _dbContext.SaveChangesAsync(cancellationToken);

        if (_auditLogService is not null)
        {
            await _auditLogService.RecordAsync(
                new RecordPlatformAuditLogCommand(
                    Action: "StoreApproved",
                    Summary: $"Approved store {store.Id}.",
                    ActorUserId: actor?.UserId,
                    ActorEmail: actor?.Email,
                    TargetStoreId: store.Id,
                    TargetStoreSlug: store.Slug,
                    CorrelationId: actor?.CorrelationId,
                    IpAddress: actor?.IpAddress,
                    TargetType: PlatformAuditLog.TargetTypeStore,
                    TargetId: store.Id.ToString(),
                    Outcome: PlatformAuditLog.OutcomeSucceeded),
                cancellationToken);
        }

        await tx.CommitAsync(cancellationToken);
        return true;
    }

    public Task<bool> ReactivateStoreAsync(
        Guid storeId,
        CancellationToken cancellationToken) =>
        ReactivateStoreAsync(storeId, actor: null, reason: null, cancellationToken);

    public Task<bool> ReactivateStoreAsync(
        Guid storeId,
        PlatformAuditActor? actor,
        CancellationToken cancellationToken) =>
        ReactivateStoreAsync(storeId, actor, reason: null, cancellationToken);

    public async Task<bool> ReactivateStoreAsync(
        Guid storeId,
        PlatformAuditActor? actor,
        string? reason,
        CancellationToken cancellationToken)
    {
        await using var tx = await _dbContext.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted, cancellationToken);
        await StoreLifecycleLockHelper.AcquireTransactionLockAsync(_dbContext, tx, storeId, cancellationToken);

        var store = await _dbContext.Stores
            .SingleOrDefaultAsync(s => s.Id == storeId, cancellationToken);

        if (store is null)
        {
            return false;
        }

        var nowUtc = _timeProvider.GetUtcNow();
        store.Reactivate(nowUtc);
        await _dbContext.SaveChangesAsync(cancellationToken);

        if (_auditLogService is not null)
        {
            await _auditLogService.RecordAsync(
                new RecordPlatformAuditLogCommand(
                    Action: "StoreReactivated",
                    Summary: $"Reactivated store {store.Id}.",
                    ActorUserId: actor?.UserId,
                    ActorEmail: actor?.Email,
                    TargetStoreId: store.Id,
                    TargetStoreSlug: store.Slug,
                    Reason: reason,
                    CorrelationId: actor?.CorrelationId,
                    IpAddress: actor?.IpAddress,
                    TargetType: PlatformAuditLog.TargetTypeStore,
                    TargetId: store.Id.ToString(),
                    Outcome: PlatformAuditLog.OutcomeSucceeded),
                cancellationToken);
        }

        await tx.CommitAsync(cancellationToken);
        return true;
    }

    public Task<bool> RejectStoreAsync(
        Guid storeId,
        CancellationToken cancellationToken) =>
        RejectStoreAsync(storeId, actor: null, reason: "Rejected by platform admin.", cancellationToken);

    public Task<bool> RejectStoreAsync(
        Guid storeId,
        PlatformAuditActor? actor,
        CancellationToken cancellationToken) =>
        RejectStoreAsync(storeId, actor, reason: "Rejected by platform admin.", cancellationToken);

    public async Task<bool> RejectStoreAsync(
        Guid storeId,
        PlatformAuditActor? actor,
        string reason,
        CancellationToken cancellationToken)
    {
        await using var tx = await _dbContext.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted, cancellationToken);
        await StoreLifecycleLockHelper.AcquireTransactionLockAsync(_dbContext, tx, storeId, cancellationToken);

        var store = await _dbContext.Stores
            .SingleOrDefaultAsync(s => s.Id == storeId, cancellationToken);

        if (store is null)
        {
            return false;
        }

        var nowUtc = _timeProvider.GetUtcNow();
        store.Reject(reason, nowUtc);

        var pendingInvitations = await _dbContext.MerchantInvitations
            .Where(i => i.StoreId == storeId && i.Status == MerchantInvitationStatus.Pending)
            .ToListAsync(cancellationToken);
        foreach (var invitation in pendingInvitations)
        {
            invitation.Revoke(nowUtc);
        }

        await _dbContext.SaveChangesAsync(cancellationToken);

        if (_auditLogService is not null)
        {
            await _auditLogService.RecordAsync(
                new RecordPlatformAuditLogCommand(
                    Action: "StoreRejected",
                    Summary: $"Rejected store {store.Id}.",
                    ActorUserId: actor?.UserId,
                    ActorEmail: actor?.Email,
                    TargetStoreId: store.Id,
                    TargetStoreSlug: store.Slug,
                    Reason: store.StatusReason,
                    CorrelationId: actor?.CorrelationId,
                    IpAddress: actor?.IpAddress,
                    TargetType: PlatformAuditLog.TargetTypeStore,
                    TargetId: store.Id.ToString(),
                    Outcome: PlatformAuditLog.OutcomeSucceeded),
                cancellationToken);
        }

        await tx.CommitAsync(cancellationToken);
        return true;
    }

    public Task<bool> SuspendStoreAsync(
        Guid storeId,
        CancellationToken cancellationToken) =>
        SuspendStoreAsync(storeId, actor: null, reason: "Suspended by platform admin.", cancellationToken);

    public Task<bool> SuspendStoreAsync(
        Guid storeId,
        PlatformAuditActor? actor,
        CancellationToken cancellationToken) =>
        SuspendStoreAsync(storeId, actor, reason: "Suspended by platform admin.", cancellationToken);

    public Task<bool> SuspendStoreAsync(
        Guid storeId,
        PlatformAuditActor? actor,
        string reason,
        CancellationToken cancellationToken) =>
        SuspendStoreAsync(storeId, actor, reason, StoreSuspensionKind.Temporary, cancellationToken);

    public async Task<bool> SuspendStoreAsync(
        Guid storeId,
        PlatformAuditActor? actor,
        string reason,
        StoreSuspensionKind suspensionKind,
        CancellationToken cancellationToken)
    {
        if (suspensionKind is not (StoreSuspensionKind.Temporary or StoreSuspensionKind.Security))
        {
            throw new StoreOperationException(
                "SuspensionKind must explicitly be Temporary or Security.");
        }

        await using var tx = await _dbContext.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted, cancellationToken);
        await StoreLifecycleLockHelper.AcquireTransactionLockAsync(_dbContext, tx, storeId, cancellationToken);

        var store = await _dbContext.Stores
            .SingleOrDefaultAsync(s => s.Id == storeId, cancellationToken);

        if (store is null)
        {
            return false;
        }

        var nowUtc = _timeProvider.GetUtcNow();
        store.Suspend(reason, suspensionKind, nowUtc);

        // Rotate SecurityStamp and revoke active SessionTickets for active store membership holders.
        var merchantUsers = await (
            from sm in _dbContext.StoreMemberships
            join mam in _dbContext.MerchantAccountMemberships on sm.MerchantAccountMembershipId equals mam.Id
            join u in _dbContext.Users on mam.UserId equals u.Id
            where sm.StoreId == storeId
                  && sm.Status == MembershipStatus.Active
                  && mam.Status == MembershipStatus.Active
            select u)
            .Distinct()
            .ToListAsync(cancellationToken);

        foreach (var merchant in merchantUsers)
        {
            merchant.SecurityStamp = Convert.ToBase64String(RandomNumberGenerator.GetBytes(32));
        }

        var revokedInvitationCount = 0;
        if (suspensionKind == StoreSuspensionKind.Security)
        {
            // ADR-021 D-03: Security suspension revokes all pending invitations (preserving history).
            var pendingInvitations = await _dbContext.MerchantInvitations
                .Where(i => i.StoreId == storeId && i.Status == MerchantInvitationStatus.Pending)
                .ToListAsync(cancellationToken);

            foreach (var inv in pendingInvitations)
            {
                inv.Revoke(nowUtc);
                revokedInvitationCount++;
            }
        }

        await _dbContext.SaveChangesAsync(cancellationToken);

        var deletedTickets = 0;
        if (suspensionKind == StoreSuspensionKind.Security)
        {
            // ADR-021 D-03: Security suspension deletes ALL store-scoped SessionTickets (merchants + customers).
            // Platform tickets have StoreId == NULL and are never affected.
            deletedTickets = await _dbContext.SessionTickets
                .Where(t => t.StoreId == storeId)
                .ExecuteDeleteAsync(cancellationToken);
        }
        else
        {
            // ADR-021 D-03: Temporary suspension preserves customer SessionTickets and pending invitations.
            var merchantIds = merchantUsers.Select(u => u.Id).ToList();
            if (merchantIds.Count > 0)
            {
                deletedTickets = await _dbContext.SessionTickets
                    .Where(t => merchantIds.Contains(t.UserId) && t.StoreId == storeId)
                    .ExecuteDeleteAsync(cancellationToken);
            }
        }

        if (_auditLogService is not null)
        {
            var action = suspensionKind == StoreSuspensionKind.Security
                ? "StoreSecuritySuspended"
                : "StoreTemporarilySuspended";
            await _auditLogService.RecordAsync(
                new RecordPlatformAuditLogCommand(
                    Action: action,
                    Summary: $"{suspensionKind} suspended store {store.Id} (revokedInvitations={revokedInvitationCount}, deletedTickets={deletedTickets}).",
                    ActorUserId: actor?.UserId,
                    ActorEmail: actor?.Email,
                    TargetStoreId: store.Id,
                    TargetStoreSlug: store.Slug,
                    Reason: store.StatusReason,
                    CorrelationId: actor?.CorrelationId,
                    IpAddress: actor?.IpAddress,
                    TargetType: PlatformAuditLog.TargetTypeStore,
                    TargetId: store.Id.ToString(),
                    Outcome: PlatformAuditLog.OutcomeSucceeded),
                cancellationToken);
        }

        await tx.CommitAsync(cancellationToken);
        return true;
    }

    public Task<PlatformMerchantInvitationDto?> CreateMerchantInvitationAsync(
        Guid storeId,
        Guid invitedByUserId,
        CreateMerchantInvitationCommand command,
        CancellationToken cancellationToken) =>
        CreateMerchantInvitationAsync(storeId, invitedByUserId, command, actor: null, cancellationToken);

    public async Task<PlatformMerchantInvitationDto?> CreateMerchantInvitationAsync(
        Guid storeId,
        Guid invitedByUserId,
        CreateMerchantInvitationCommand command,
        PlatformAuditActor? actor,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);

        if (storeId == Guid.Empty)
        {
            return null;
        }

        if (invitedByUserId == Guid.Empty)
        {
            throw new StoreOperationException("Inviting principal is required.");
        }

        var email = ValidateEmail(command.Email);
        var normalizedEmail = email.ToUpperInvariant();
        var nowUtc = _timeProvider.GetUtcNow();

        var store = await _dbContext.Stores
            .AsNoTracking()
            .Where(s => s.Id == storeId)
            .Select(s => new { s.Id, s.Status })
            .SingleOrDefaultAsync(cancellationToken);

        if (store is null)
        {
            return null;
        }

        if (store.Status != StoreStatus.Active)
        {
            throw new StoreOperationException(
                "Merchant invitations can only be issued when the store is Active.",
                isConflict: true);
        }

        var existingUserInStore = await _dbContext.Users
            .AsNoTracking()
            .AnyAsync(
                u => u.StoreId == storeId && u.NormalizedEmail == normalizedEmail,
                cancellationToken);

        if (existingUserInStore)
        {
            throw new StoreOperationException(
                "An account with this email already exists in this store.",
                isConflict: true);
        }

        var existingPending = await _dbContext.MerchantInvitations
            .Where(i => i.StoreId == storeId && i.NormalizedEmail == normalizedEmail && i.Status == MerchantInvitationStatus.Pending)
            .ToListAsync(cancellationToken);

        foreach (var pending in existingPending)
        {
            if (pending.ExpiresAtUtc <= nowUtc)
            {
                pending.MarkExpired();
            }
            else
            {
                throw new StoreOperationException(
                    "An active pending invitation already exists for this email in this store.",
                    isConflict: true);
            }
        }

        var (tokenHash, protectedDeliveryToken) = GenerateProtectedInvitationToken();
        var invitation = MerchantInvitation.Create(
            Guid.NewGuid(),
            storeId,
            email,
            invitedByUserId,
            tokenHash,
            protectedDeliveryToken,
            nowUtc,
            nowUtc.Add(DefaultInvitationLifetime));

        var outboxStampHash = SHA256.HashData(tokenHash);
        var outbox = EmailOutboxMessage.CreatePending(
            Guid.NewGuid(),
            invitation.Id,
            storeId,
            EmailCooldownPurpose.MerchantInvitation,
            outboxStampHash,
            nowUtc);

        await using var tx = await _dbContext.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted, cancellationToken);
        // Serialize invitation creation against concurrent security suspension.
        await StoreLifecycleLockHelper.AcquireTransactionLockAsync(_dbContext, tx, storeId, cancellationToken);

        var lockedStoreStatus = await _dbContext.Stores
            .AsNoTracking()
            .Where(s => s.Id == storeId)
            .Select(s => (StoreStatus?)s.Status)
            .SingleOrDefaultAsync(cancellationToken);

        if (lockedStoreStatus != StoreStatus.Active)
        {
            throw new StoreOperationException(
                "Merchant invitations can only be issued when the store is Active.",
                isConflict: true);
        }

        _dbContext.MerchantInvitations.Add(invitation);
        _dbContext.EmailOutboxMessages.Add(outbox);

        try
        {
            await _dbContext.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException ex) when (ex.InnerException is SqlException sqlEx && (sqlEx.Number == 2601 || sqlEx.Number == 2627))
        {
            await tx.RollbackAsync(CancellationToken.None);
            _dbContext.Entry(outbox).State = EntityState.Detached;
            _dbContext.Entry(invitation).State = EntityState.Detached;
            throw new StoreOperationException(
                "An active pending invitation already exists for this email in this store.",
                isConflict: true);
        }

        if (_auditLogService is not null)
        {
            await _auditLogService.RecordAsync(
                new RecordPlatformAuditLogCommand(
                    Action: "MerchantInvitationCreated",
                    Summary: $"Created merchant invitation {invitation.Id} for store {storeId}.",
                    ActorUserId: actor?.UserId,
                    ActorEmail: actor?.Email,
                    TargetStoreId: storeId,
                    TargetStoreSlug: null,
                    CorrelationId: actor?.CorrelationId,
                    IpAddress: actor?.IpAddress,
                    TargetType: PlatformAuditLog.TargetTypeInvitation,
                    TargetId: storeId.ToString(),
                    Outcome: PlatformAuditLog.OutcomeSucceeded),
                cancellationToken);
        }

        await tx.CommitAsync(cancellationToken);

        return MapInvitation(invitation, nowUtc);
    }

    public Task<PlatformMerchantInvitationDto?> ResendMerchantInvitationAsync(
        Guid storeId,
        Guid invitationId,
        CancellationToken cancellationToken) =>
        ResendMerchantInvitationAsync(storeId, invitationId, actor: null, cancellationToken);

    public async Task<PlatformMerchantInvitationDto?> ResendMerchantInvitationAsync(
        Guid storeId,
        Guid invitationId,
        PlatformAuditActor? actor,
        CancellationToken cancellationToken)
    {
        if (storeId == Guid.Empty || invitationId == Guid.Empty)
        {
            return null;
        }

        var store = await _dbContext.Stores
            .AsNoTracking()
            .Where(s => s.Id == storeId)
            .Select(s => new { s.Id, s.Status })
            .SingleOrDefaultAsync(cancellationToken);

        if (store is null)
        {
            return null;
        }

        await using var tx = await _dbContext.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted, cancellationToken);
        await StoreLifecycleLockHelper.AcquireTransactionLockAsync(_dbContext, tx, storeId, cancellationToken);

        var lockedStoreStatus = await _dbContext.Stores
            .AsNoTracking()
            .Where(s => s.Id == storeId)
            .Select(s => (StoreStatus?)s.Status)
            .SingleOrDefaultAsync(cancellationToken);

        if (lockedStoreStatus is null)
        {
            return null;
        }

        var invitation = await _dbContext.MerchantInvitations
            .SingleOrDefaultAsync(i => i.Id == invitationId && i.StoreId == storeId, cancellationToken);

        if (invitation is null)
        {
            return null;
        }

        if (lockedStoreStatus != StoreStatus.Active)
        {
            throw new StoreOperationException(
                "Merchant invitations can only be resent when the store is Active.",
                isConflict: true);
        }

        var nowUtc = _timeProvider.GetUtcNow();
        if (invitation.Status != MerchantInvitationStatus.Pending)
        {
            throw new StoreOperationException(
                $"Cannot resend invitation in status '{invitation.Status}'.",
                isConflict: true);
        }

        if (invitation.ExpiresAtUtc <= nowUtc)
        {
            invitation.MarkExpired();
            await _dbContext.SaveChangesAsync(cancellationToken);
            await tx.CommitAsync(cancellationToken);
            throw new StoreOperationException(
                "Invitation has expired. Create a new invitation instead.",
                isConflict: true);
        }

        var (tokenHash, protectedDeliveryToken) = GenerateProtectedInvitationToken();
        invitation.RefreshForResend(
            tokenHash,
            protectedDeliveryToken,
            nowUtc,
            nowUtc.Add(DefaultInvitationLifetime));

        var outboxStampHash = SHA256.HashData(tokenHash);
        var outbox = EmailOutboxMessage.CreatePending(
            Guid.NewGuid(),
            invitation.Id,
            storeId,
            EmailCooldownPurpose.MerchantInvitation,
            outboxStampHash,
            nowUtc);

        _dbContext.EmailOutboxMessages.Add(outbox);
        await _dbContext.SaveChangesAsync(cancellationToken);

        if (_auditLogService is not null)
        {
            await _auditLogService.RecordAsync(
                new RecordPlatformAuditLogCommand(
                    Action: "MerchantInvitationResent",
                    Summary: $"Resent merchant invitation {invitationId} for store {storeId}.",
                    ActorUserId: actor?.UserId,
                    ActorEmail: actor?.Email,
                    TargetStoreId: storeId,
                    TargetStoreSlug: null,
                    CorrelationId: actor?.CorrelationId,
                    IpAddress: actor?.IpAddress,
                    TargetType: PlatformAuditLog.TargetTypeInvitation,
                    TargetId: storeId.ToString(),
                    Outcome: PlatformAuditLog.OutcomeSucceeded),
                cancellationToken);
        }

        await tx.CommitAsync(cancellationToken);

        return MapInvitation(invitation, nowUtc);
    }

    public Task<bool> RevokeMerchantInvitationAsync(
        Guid storeId,
        Guid invitationId,
        CancellationToken cancellationToken) =>
        RevokeMerchantInvitationAsync(storeId, invitationId, actor: null, cancellationToken);

    public async Task<bool> RevokeMerchantInvitationAsync(
        Guid storeId,
        Guid invitationId,
        PlatformAuditActor? actor,
        CancellationToken cancellationToken)
    {
        if (storeId == Guid.Empty || invitationId == Guid.Empty)
        {
            return false;
        }

        await using var tx = await _dbContext.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted, cancellationToken);
        await StoreLifecycleLockHelper.AcquireTransactionLockAsync(_dbContext, tx, storeId, cancellationToken);

        var invitation = await _dbContext.MerchantInvitations
            .SingleOrDefaultAsync(i => i.Id == invitationId && i.StoreId == storeId, cancellationToken);

        if (invitation is null)
        {
            return false;
        }

        if (invitation.Status != MerchantInvitationStatus.Pending)
        {
            throw new StoreOperationException(
                $"Cannot revoke invitation in status '{invitation.Status}'.",
                isConflict: true);
        }

        invitation.Revoke(_timeProvider.GetUtcNow());
        await _dbContext.SaveChangesAsync(cancellationToken);

        if (_auditLogService is not null)
        {
            await _auditLogService.RecordAsync(
                new RecordPlatformAuditLogCommand(
                    Action: "MerchantInvitationRevoked",
                    Summary: $"Revoked merchant invitation {invitationId} for store {storeId}.",
                    ActorUserId: actor?.UserId,
                    ActorEmail: actor?.Email,
                    TargetStoreId: storeId,
                    TargetStoreSlug: null,
                    CorrelationId: actor?.CorrelationId,
                    IpAddress: actor?.IpAddress,
                    TargetType: PlatformAuditLog.TargetTypeInvitation,
                    TargetId: storeId.ToString(),
                    Outcome: PlatformAuditLog.OutcomeSucceeded),
                cancellationToken);
        }

        await tx.CommitAsync(cancellationToken);
        return true;
    }

    private async Task<IReadOnlyList<PlatformMerchantAccountDto>> QueryStoreMerchantsAsync(
        Guid storeId,
        CancellationToken cancellationToken)
    {
        var rows = await (
            from u in _dbContext.Users.AsNoTracking()
            join ur in _dbContext.UserRoles.AsNoTracking() on u.Id equals ur.UserId
            join r in _dbContext.Roles.AsNoTracking() on ur.RoleId equals r.Id
            where u.StoreId == storeId && r.Name == IdentityRoleNames.MerchantOwner
            orderby u.CreatedAtUtc ascending
            select new
            {
                u.Id,
                u.DisplayName,
                Email = u.Email ?? string.Empty,
                Role = r.Name ?? IdentityRoleNames.MerchantOwner,
                u.IsActive,
                u.EmailConfirmed,
                u.MfaEnrollmentStatus,
                u.CreatedAtUtc
            })
            .ToListAsync(cancellationToken);

        return rows
            .Select(x => new PlatformMerchantAccountDto(
                x.Id,
                x.DisplayName,
                x.Email,
                x.Role,
                x.IsActive,
                x.EmailConfirmed,
                x.MfaEnrollmentStatus.ToString(),
                x.CreatedAtUtc))
            .ToList();
    }

    private async Task<IReadOnlyList<PlatformMerchantInvitationDto>> QueryStoreInvitationsAsync(
        Guid storeId,
        CancellationToken cancellationToken)
    {
        var nowUtc = _timeProvider.GetUtcNow();
        var rows = await _dbContext.MerchantInvitations
            .AsNoTracking()
            .Where(i => i.StoreId == storeId)
            .OrderByDescending(i => i.CreatedAtUtc)
            .Take(50)
            .ToListAsync(cancellationToken);

        return rows.Select(i => MapInvitation(i, nowUtc)).ToList();
    }

    private static PlatformMerchantInvitationDto MapInvitation(
        MerchantInvitation invitation,
        DateTimeOffset nowUtc)
    {
        var effectiveStatus = invitation.Status == MerchantInvitationStatus.Pending && invitation.ExpiresAtUtc <= nowUtc
            ? MerchantInvitationStatus.Expired
            : invitation.Status;

        return new PlatformMerchantInvitationDto(
            invitation.Id,
            invitation.StoreId ?? throw new InvalidOperationException(
                $"Store invitation '{invitation.Id}' is missing StoreId."),
            invitation.IntendedEmail,
            invitation.Role.ToString(),
            effectiveStatus.ToString(),
            invitation.InvitedByUserId,
            invitation.CreatedAtUtc,
            invitation.ExpiresAtUtc,
            invitation.AcceptedAtUtc,
            invitation.RevokedAtUtc);
    }

    private (byte[] TokenHash, string ProtectedDeliveryToken) GenerateProtectedInvitationToken()
    {
        var rawToken = WebEncoders.Base64UrlEncode(RandomNumberGenerator.GetBytes(32));
        var tokenHash = SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(rawToken));
        var protector = _dataProtectionProvider.CreateProtector(OutboxTokenProtectorPurpose);
        var protectedToken = protector.Protect(rawToken);
        return (tokenHash, protectedToken);
    }

    private static string ValidateEmail(string? rawEmail)
    {
        if (string.IsNullOrWhiteSpace(rawEmail))
        {
            throw new StoreOperationException("Email address is required.");
        }

        var trimmed = rawEmail.Trim();
        if (trimmed.Length > 256)
        {
            throw new StoreOperationException("Email address cannot exceed 256 characters.");
        }

        try
        {
            var addr = new MailAddress(trimmed);
            if (!string.Equals(addr.Address, trimmed, StringComparison.Ordinal))
            {
                throw new StoreOperationException("A valid email address is required.");
            }
        }
        catch (FormatException)
        {
            throw new StoreOperationException("A valid email address is required.");
        }

        return trimmed;
    }
}
