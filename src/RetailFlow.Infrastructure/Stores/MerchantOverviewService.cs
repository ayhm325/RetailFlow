using Microsoft.EntityFrameworkCore;
using RetailFlow.Application.Orders;
using RetailFlow.Application.Stores;
using RetailFlow.Domain.Catalog;
using RetailFlow.Domain.Finance;
using RetailFlow.Domain.Inventory;
using RetailFlow.Domain.Orders;
using RetailFlow.Domain.Stores;
using RetailFlow.Infrastructure.Persistence;

namespace RetailFlow.Infrastructure.Stores;

public sealed class MerchantOverviewService : IMerchantOverviewService
{
    private static readonly TimeSpan PrepDelayedThreshold = TimeSpan.FromHours(24);
    private static readonly TimeSpan TransitDelayedThreshold = TimeSpan.FromHours(48);

    private readonly RetailFlowDbContext _dbContext;
    private readonly IOrderService _orderService;
    private readonly IMerchantStoreService _storeService;
    private readonly TimeProvider _timeProvider;

    public MerchantOverviewService(
        RetailFlowDbContext dbContext,
        IOrderService orderService,
        IMerchantStoreService storeService,
        TimeProvider timeProvider)
    {
        _dbContext = dbContext;
        _orderService = orderService;
        _storeService = storeService;
        _timeProvider = timeProvider;
    }

    public Task<MerchantOverviewSummaryDto> GetOverviewSummaryAsync(
        Guid storeId,
        int days = 30,
        CancellationToken cancellationToken = default)
    {
        var preset = days switch
        {
            7 => "last7",
            90 => "last90",
            _ => "last30"
        };

        return GetOverviewSummaryAsync(storeId, new MerchantOverviewQuery(Preset: preset), cancellationToken);
    }

    public async Task<MerchantOverviewSummaryDto> GetOverviewSummaryAsync(
        Guid storeId,
        MerchantOverviewQuery query,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(query);

        var settings = await _dbContext.StoreSettings
            .AsNoTracking()
            .Where(ss => ss.StoreId == storeId)
            .Select(ss => new
            {
                ss.CurrencyCode,
                ss.TimeZoneId,
                ss.LowStockThreshold,
                ss.DeliveryEnabled,
                ss.PublicAddress,
                CurrencyMinorUnit = ss.Currency == null ? (int?)null : ss.Currency.MinorUnit,
                StoreType = _dbContext.Stores
                    .Where(s => s.Id == ss.StoreId)
                    .Select(s => s.StoreType)
                    .FirstOrDefault(),
                TotalCategoriesCount = _dbContext.Categories.Count(c => c.StoreId == ss.StoreId),
                ActiveCategoriesCount = _dbContext.Categories.Count(c => c.StoreId == ss.StoreId && c.IsActive),
                ActiveBrandsCount = _dbContext.Brands.Count(b => b.StoreId == ss.StoreId && b.IsActive),
                TotalDeliveryZonesCount = _dbContext.DeliveryZones.Count(z => z.StoreId == ss.StoreId),
                EnabledDeliveryZonesCount = _dbContext.DeliveryZones.Count(z => z.StoreId == ss.StoreId && z.IsEnabled)
            })
            .SingleOrDefaultAsync(cancellationToken)
            ?? throw new InvalidOperationException($"StoreSettings not found for store '{storeId}'.");

        int minorUnit = settings.CurrencyMinorUnit ?? 2;
        var timeZone = ResolveTimeZone(settings.TimeZoneId);
        var nowUtc = _timeProvider.GetUtcNow();
        var nowLocal = TimeZoneInfo.ConvertTime(nowUtc, timeZone);
        var todayLocal = DateOnly.FromDateTime(nowLocal.DateTime);

        var resolved = ResolveDateRange(query, todayLocal, timeZone);
        var comparePrevious = !string.Equals(query.Compare, "none", StringComparison.OrdinalIgnoreCase);

        // 1. Store-wide Order Pipeline, Operational Snapshot & COD Snapshot (single SQL GroupBy)
        var orderStatusCounts = await _dbContext.Orders
            .AsNoTracking()
            .Where(o => o.StoreId == storeId)
            .GroupBy(o => new { o.OrderStatus, o.FulfillmentStatus, o.PaymentStatus })
            .Select(g => new
            {
                g.Key.OrderStatus,
                g.Key.FulfillmentStatus,
                g.Key.PaymentStatus,
                Count = g.Count(),
                TotalSum = g.Sum(x => x.Total)
            })
            .ToListAsync(cancellationToken);

        var (operational, orderPipeline, codSnapshot) = BuildOrderSnapshots(orderStatusCounts.Select(x =>
            (x.OrderStatus, x.FulfillmentStatus, x.PaymentStatus, x.Count, x.TotalSum)));

        var periodCodEntries = await _dbContext.CodCollectionLedgerEntries
            .AsNoTracking()
            .Where(e => e.StoreId == storeId
                && e.OccurredAtUtc >= resolved.StartUtc
                && e.OccurredAtUtc < resolved.EndUtcExclusive)
            .GroupBy(_ => 1)
            .Select(g => new
            {
                OrderCount = g.Where(e => e.EntryType == CodLedgerEntryType.Collection)
                    .Select(e => e.OrderId)
                    .Distinct()
                    .Count(),
                Total = g.Sum(e => e.CollectedAmount)
            })
            .SingleOrDefaultAsync(cancellationToken);

        if (periodCodEntries is not null)
        {
            codSnapshot = codSnapshot with
            {
                PeriodCollectedOrderCount = periodCodEntries.OrderCount,
                PeriodCollectedTotal = periodCodEntries.Total
            };
        }

        // 2. Inventory & Catalog Snapshot (using store's configurable LowStockThreshold)
        int lowStockThreshold = settings.LowStockThreshold;
        var inventoryGroups = await _dbContext.Products
            .AsNoTracking()
            .Where(p => p.StoreId == storeId)
            .Select(p => new
            {
                p.Status,
                OnHand = p.HasVariants
                    ? p.InventoryItems.Where(i => i.VariantId != null).Sum(i => (int?)i.OnHand) ?? 0
                    : p.InventoryItems.Where(i => i.VariantId == null).Select(i => (int?)i.OnHand).FirstOrDefault() ?? 0,
                Reserved = p.HasVariants
                    ? p.InventoryItems.Where(i => i.VariantId != null).Sum(i => (int?)i.Reserved) ?? 0
                    : p.InventoryItems.Where(i => i.VariantId == null).Select(i => (int?)i.Reserved).FirstOrDefault() ?? 0,
                SellableAvailable = p.HasVariants
                    ? p.Variants.Where(v => v.IsActive && v.InventoryItem != null).Sum(v => (int?)(v.InventoryItem!.OnHand - v.InventoryItem.Reserved)) ?? 0
                    : p.InventoryItems.Where(i => i.VariantId == null).Select(i => (int?)(i.OnHand - i.Reserved)).FirstOrDefault() ?? 0,
                HasSellableStock = p.HasVariants
                    ? p.Variants.Any(v => v.IsActive && v.InventoryItem != null && v.InventoryItem.OnHand > v.InventoryItem.Reserved)
                    : p.InventoryItems.Any(i => i.VariantId == null && i.OnHand > i.Reserved),
                HasLowStockVariant = p.HasVariants
                    ? p.Variants.Any(v => v.IsActive && v.InventoryItem != null && v.InventoryItem.OnHand > v.InventoryItem.Reserved && v.InventoryItem.OnHand - v.InventoryItem.Reserved <= lowStockThreshold)
                    : p.InventoryItems.Any(i => i.VariantId == null && i.OnHand > i.Reserved && i.OnHand - i.Reserved <= lowStockThreshold)
            })
            .GroupBy(p => p.Status)
            .Select(g => new
            {
                Status = g.Key,
                ProductCount = g.Count(),
                TotalOnHand = g.Sum(p => p.OnHand),
                TotalReserved = g.Sum(p => p.Reserved),
                TotalAvailable = g.Sum(p => p.SellableAvailable),
                OutOfStockCount = g.Sum(p => p.HasSellableStock ? 0 : 1),
                LowStockCount = g.Sum(p => p.HasSellableStock && p.HasLowStockVariant ? 1 : 0)
            })
            .ToListAsync(cancellationToken);

        var publishedInventory = inventoryGroups.SingleOrDefault(g => g.Status == ProductStatus.Published);
        int totalProducts = inventoryGroups.Sum(g => g.ProductCount);
        int publishedProducts = publishedInventory?.ProductCount ?? 0;
        int draftProducts = inventoryGroups.Where(g => g.Status == ProductStatus.Draft).Sum(g => g.ProductCount);
        int archivedProducts = inventoryGroups.Where(g => g.Status == ProductStatus.Archived).Sum(g => g.ProductCount);
        int outOfStockCount = inventoryGroups.Where(g => g.Status != ProductStatus.Archived).Sum(g => g.OutOfStockCount);
        int lowStockCount = inventoryGroups.Where(g => g.Status != ProductStatus.Archived).Sum(g => g.LowStockCount);
        int totalReservedUnits = inventoryGroups.Sum(g => g.TotalReserved);
        int totalOnHandUnits = inventoryGroups.Sum(g => g.TotalOnHand);
        int totalAvailableUnits = inventoryGroups.Sum(g => g.TotalAvailable);
        int publishedOutOfStockCount = publishedInventory?.OutOfStockCount ?? 0;
        int publishedLowStockCount = publishedInventory?.LowStockCount ?? 0;
        int publishedHealthyCount = Math.Max(0, publishedProducts - publishedOutOfStockCount - publishedLowStockCount);

        var inventory = new MerchantInventorySnapshotDto(
            totalProducts,
            publishedProducts,
            draftProducts,
            archivedProducts,
            outOfStockCount,
            lowStockCount,
            totalReservedUnits,
            totalOnHandUnits,
            totalAvailableUnits,
            lowStockThreshold,
            publishedOutOfStockCount,
            publishedLowStockCount,
            publishedHealthyCount);

        // 3. Directory counts are projected as scalar subqueries in the store-context query above.
        var registeredCustomersCount = await _storeService.GetRegisteredCustomerCountAsync(storeId, cancellationToken);

        var directory = new MerchantStoreDirectorySnapshotDto(
            settings.ActiveCategoriesCount,
            settings.TotalCategoriesCount,
            settings.ActiveBrandsCount,
            settings.EnabledDeliveryZonesCount,
            settings.TotalDeliveryZonesCount,
            registeredCustomersCount);

        // 4. Period Sales KPIs & Sales Series. Convert UTC timestamps to the store's local date and
        // aggregate in SQL so the application receives at most one row per calendar day.
        var queryStartUtc = comparePrevious ? resolved.PreviousStartUtc : resolved.StartUtc;
        var sqlTimeZoneId = ResolveSqlServerTimeZoneId(timeZone);
        var confirmedDailyRows = await _dbContext.Orders
            .AsNoTracking()
            .Where(o => o.StoreId == storeId
                && o.CreatedAtUtc >= queryStartUtc
                && o.CreatedAtUtc < resolved.EndUtcExclusive
                && (o.OrderStatus == OrderStatus.Confirmed || o.OrderStatus == OrderStatus.Completed))
            .Select(o => new
            {
                LocalDate = EF.Functions.AtTimeZone(o.CreatedAtUtc, sqlTimeZoneId).Date,
                ProductSales = o.Items.Sum(i => i.UnitPrice * i.Quantity),
                Units = o.Items.Sum(i => i.Quantity)
            })
            .GroupBy(row => row.LocalDate)
            .Select(group => new
            {
                LocalDate = group.Key,
                ProductSales = group.Sum(row => row.ProductSales),
                Units = group.Sum(row => row.Units),
                Orders = group.Count()
            })
            .OrderBy(row => row.LocalDate)
            .ToListAsync(cancellationToken);

        var (salesKpis, periodMetrics, salesSeries, previousSalesSeries) = BuildSalesAnalyticsFromLocalDates(
            confirmedDailyRows.Select(row => (
                DateOnly.FromDateTime(row.LocalDate),
                row.ProductSales,
                row.Units,
                row.Orders)),
            resolved,
            comparePrevious,
            minorUnit,
            codSnapshot.ConfirmedUnpaidCodExposure);

        // 5. Period-aware Top Selling Products (same Confirmed | Completed population & date range)
        var sortByValue = string.Equals(query.TopProductsSort, "value", StringComparison.OrdinalIgnoreCase);
        var topProductBaseQuery = _dbContext.Orders
            .AsNoTracking()
            .Where(o => o.StoreId == storeId
                && o.CreatedAtUtc >= resolved.StartUtc
                && o.CreatedAtUtc < resolved.EndUtcExclusive
                && (o.OrderStatus == OrderStatus.Confirmed || o.OrderStatus == OrderStatus.Completed))
            .SelectMany(o => o.Items)
            .GroupBy(i => i.ProductId)
            .Select(g => new
            {
                ProductId = g.Key,
                UnitsSold = g.Sum(x => x.Quantity),
                Revenue = g.Sum(x => x.UnitPrice * x.Quantity)
            });

        var topProductAggs = await (sortByValue
                ? topProductBaseQuery.OrderByDescending(x => x.Revenue).ThenByDescending(x => x.UnitsSold)
                : topProductBaseQuery.OrderByDescending(x => x.UnitsSold).ThenByDescending(x => x.Revenue))
            .Take(5)
            .ToListAsync(cancellationToken);

        var topProductIds = topProductAggs.Select(x => x.ProductId).Distinct().ToList();
        var productImages = topProductIds.Count == 0
            ? new Dictionary<Guid, string?>()
            : await _dbContext.ProductImages
                .AsNoTracking()
                .Where(pi => pi.StoreId == storeId && topProductIds.Contains(pi.ProductId))
                .OrderBy(pi => pi.SortOrder)
                .GroupBy(pi => pi.ProductId)
                .Select(g => new { ProductId = g.Key, ImageUrl = g.Select(x => x.ImageUrl).FirstOrDefault() })
                .ToDictionaryAsync(x => x.ProductId, x => (string?)x.ImageUrl, cancellationToken);

        var productStockInfo = topProductIds.Count == 0
            ? new Dictionary<Guid, (int Available, bool IsArchived, string Name, string? Sku)>()
            : await _dbContext.Products
                .AsNoTracking()
                .Where(p => p.StoreId == storeId && topProductIds.Contains(p.Id))
                .Select(p => new
                {
                    p.Id,
                    p.Name,
                    p.Sku,
                    IsArchived = p.Status == ProductStatus.Archived,
                    Available = p.HasVariants
                        ? p.Variants.Where(v => v.IsActive && v.InventoryItem != null).Sum(v => (int?)(v.InventoryItem!.OnHand - v.InventoryItem.Reserved)) ?? 0
                        : p.InventoryItems.Where(i => i.VariantId == null).Select(i => (int?)(i.OnHand - i.Reserved)).FirstOrDefault() ?? 0
                })
                .ToDictionaryAsync(x => x.Id, x => (x.Available, x.IsArchived, x.Name, x.Sku), cancellationToken);

        var topProducts = topProductAggs
            .Select(x =>
            {
                var foundStock = productStockInfo.TryGetValue(x.ProductId, out var stock);
                return new TopSellingProductDto(
                    x.ProductId,
                    foundStock ? stock.Name : "Unknown Product",
                    foundStock ? stock.Sku : null,
                    x.UnitsSold,
                    x.Revenue,
                    productImages.GetValueOrDefault(x.ProductId),
                    foundStock ? stock.Available : 0,
                    !foundStock || stock.IsArchived);
            })
            .ToList();

        // 6. Action Center (store-wide, prioritized, oldest unresolved first)
        var actionCenter = await BuildActionCenterAsync(
            storeId,
            nowUtc,
            operational,
            codSnapshot,
            inventory,
            settings.EnabledDeliveryZonesCount,
            settings.DeliveryEnabled,
            settings.StoreType,
            settings.PublicAddress,
            cancellationToken);

        // 7. Recent 5 Physical Stock Movements (from InventoryAdjustments)
        var recentStockMovements = await _dbContext.InventoryAdjustments
            .AsNoTracking()
            .Where(ia => ia.StoreId == storeId)
            .OrderByDescending(ia => ia.OccurredAtUtc)
            .ThenByDescending(ia => ia.Id)
            .Take(5)
            .Select(ia => new MerchantStockMovementSummaryDto(
                ia.Id,
                ia.ProductId,
                _dbContext.Products
                    .Where(p => p.StoreId == storeId && p.Id == ia.ProductId)
                    .Select(p => p.Name)
                    .FirstOrDefault() ?? "Unknown Product",
                _dbContext.Products
                    .Where(p => p.StoreId == storeId && p.Id == ia.ProductId)
                    .Select(p => p.Sku)
                    .FirstOrDefault(),
                (int)ia.OperationType,
                ia.OnHandDelta,
                ia.ReservedDelta,
                (int?)ia.ReasonCode,
                ia.Note,
                ia.OrderId,
                ia.OrderId != null
                    ? _dbContext.Orders
                        .Where(o => o.StoreId == storeId && o.Id == ia.OrderId)
                        .Select(o => o.OrderNumber)
                        .FirstOrDefault()
                    : null,
                ia.OccurredAtUtc,
                ia.VariantId,
                ia.VariantId.HasValue
                    ? _dbContext.ProductVariants
                        .Where(v => v.StoreId == storeId && v.ProductId == ia.ProductId && v.Id == ia.VariantId.Value)
                        .Select(v => v.Sku)
                        .FirstOrDefault()
                    : null,
                ia.VariantId.HasValue
                    ? _dbContext.ProductVariants
                        .Where(v => v.StoreId == storeId && v.ProductId == ia.ProductId && v.Id == ia.VariantId.Value)
                        .Select(v => v.OptionSummary)
                        .FirstOrDefault()
                    : null))
            .ToListAsync(cancellationToken);

        // 8. Recent 5 orders
        var recentOrdersPage = await _orderService.GetMerchantOrdersAsync(storeId, 1, 5, cancellationToken);

        var periodMetadata = new MerchantPeriodMetadataDto(
            resolved.Preset,
            resolved.FromDate,
            resolved.ToDate,
            resolved.TotalDays,
            resolved.StartUtc,
            resolved.EndUtcExclusive,
            comparePrevious ? "previous_period" : "none",
            comparePrevious ? resolved.PreviousFromDate : null,
            comparePrevious ? resolved.PreviousToDate : null,
            resolved.ChartInterval);

        return new MerchantOverviewSummaryDto(
            settings.CurrencyCode,
            settings.TimeZoneId,
            resolved.TotalDays,
            nowUtc,
            operational,
            inventory,
            directory,
            periodMetrics,
            salesSeries,
            topProducts,
            recentOrdersPage.Items,
            periodMetadata,
            salesKpis,
            comparePrevious ? previousSalesSeries : null,
            orderPipeline,
            codSnapshot,
            actionCenter,
            recentStockMovements);
    }

    private async Task<IReadOnlyList<MerchantActionCenterItemDto>> BuildActionCenterAsync(
        Guid storeId,
        DateTimeOffset nowUtc,
        MerchantOperationalSnapshotDto operational,
        MerchantCodOperationalSnapshotDto codSnapshot,
        MerchantInventorySnapshotDto inventory,
        int enabledDeliveryZonesCount,
        bool deliveryEnabled,
        StoreType storeType,
        string? publicAddress,
        CancellationToken cancellationToken)
    {
        var items = new List<MerchantActionCenterItemDto>();

        // 1. Critical: Failed Deliveries
        if (operational.FailedDeliveryCount > 0)
        {
            var oldestFailed = await _dbContext.Orders
                .AsNoTracking()
                .Where(o => o.StoreId == storeId
                    && o.OrderStatus == OrderStatus.Confirmed
                    && o.FulfillmentStatus == FulfillmentStatus.Failed)
                .Select(o => new
                {
                    o.Id,
                    o.OrderNumber,
                    o.CreatedAtUtc,
                    FailedAtUtc = o.FulfillmentAttempts
                        .Where(a => a.Status == FulfillmentAttemptStatus.Failed)
                        .OrderByDescending(a => a.AttemptNumber)
                        .Select(a => a.FailedAtUtc)
                        .FirstOrDefault(),
                    FailureReason = o.FulfillmentAttempts
                        .Where(a => a.Status == FulfillmentAttemptStatus.Failed)
                        .OrderByDescending(a => a.AttemptNumber)
                        .Select(a => a.FailureReasonCode)
                        .FirstOrDefault(),
                    RequiresCorrection = o.FulfillmentAttempts
                        .Where(a => a.Status == FulfillmentAttemptStatus.Failed)
                        .OrderByDescending(a => a.AttemptNumber)
                        .Select(a => a.FailureCategory == DeliveryFailureCategory.RequiresCorrection && a.ResolvedAtUtc == null)
                        .FirstOrDefault(),
                    AttemptsUsed = o.FulfillmentAttempts.Count(a => a.AttemptNumber != null)
                })
                .OrderBy(x => x.FailedAtUtc ?? x.CreatedAtUtc)
                .FirstOrDefaultAsync(cancellationToken);

            var occurredAt = oldestFailed?.FailedAtUtc ?? oldestFailed?.CreatedAtUtc;
            items.Add(new MerchantActionCenterItemDto(
                Id: "failed-deliveries",
                QueueType: "failed_delivery",
                Severity: "critical",
                PriorityRank: 1,
                AffectedCount: operational.FailedDeliveryCount,
                OldestOccurredAtUtc: occurredAt,
                OldestAgeMinutes: occurredAt.HasValue ? Math.Max(0, (int)(nowUtc - occurredAt.Value).TotalMinutes) : null,
                OldestOrderNumber: oldestFailed?.OrderNumber,
                OldestOrderId: oldestFailed?.Id,
                Reason: oldestFailed?.FailureReason?.ToString(),
                OutstandingAmount: null,
                RequiresAddressCorrection: oldestFailed?.RequiresCorrection,
                AttemptsUsed: oldestFailed?.AttemptsUsed,
                MaxAttempts: 3,
                ReservationExpiresAtUtc: null,
                TargetRoute: "orders?fulfillmentStatus=7"));
        }

        // 2. Critical: Pending Inventory Disposition (failed/cancelled fulfillment attempts)
        var pendingDispositionQuery = _dbContext.FulfillmentAttempts
            .AsNoTracking()
            .Where(a => a.StoreId == storeId
                && (a.Status == FulfillmentAttemptStatus.Failed || a.Status == FulfillmentAttemptStatus.Cancelled)
                && a.Items.Any(i => i.ReturnDisposition == ReturnDisposition.Pending))
            .Select(a => new
            {
                a.OrderId,
                OccurredAt = a.FailedAtUtc ?? a.CancelledAtUtc ?? a.PreparedAtUtc,
                OrderNumber = _dbContext.Orders
                    .Where(o => o.StoreId == storeId && o.Id == a.OrderId)
                    .Select(o => o.OrderNumber)
                    .FirstOrDefault()
            });

        var pendingDispositionCount = await pendingDispositionQuery.CountAsync(cancellationToken);
        if (pendingDispositionCount > 0)
        {
            var oldestDisp = await pendingDispositionQuery
                .OrderBy(x => x.OccurredAt)
                .ThenBy(x => x.OrderId)
                .FirstAsync(cancellationToken);
            var dispTargetRoute = "orders?hasPendingDisposition=true";
            items.Add(new MerchantActionCenterItemDto(
                Id: "pending-disposition",
                QueueType: "pending_disposition",
                Severity: "critical",
                PriorityRank: 2,
                AffectedCount: pendingDispositionCount,
                OldestOccurredAtUtc: oldestDisp.OccurredAt,
                OldestAgeMinutes: Math.Max(0, (int)(nowUtc - oldestDisp.OccurredAt).TotalMinutes),
                OldestOrderNumber: oldestDisp.OrderNumber,
                OldestOrderId: oldestDisp.OrderId,
                Reason: "ReturnPending",
                OutstandingAmount: null,
                RequiresAddressCorrection: null,
                AttemptsUsed: null,
                MaxAttempts: null,
                ReservationExpiresAtUtc: null,
                TargetRoute: dispTargetRoute));
        }

        // 3. High: Delayed Fulfillment (Confirmed orders in Unfulfilled/Preparing > 24h or OutForDelivery/ReadyForPickup > 48h)
        var inFlightOrders = _dbContext.Orders
            .AsNoTracking()
            .Where(o => o.StoreId == storeId
                && o.OrderStatus == OrderStatus.Confirmed
                && (o.FulfillmentStatus == FulfillmentStatus.Unfulfilled
                    || o.FulfillmentStatus == FulfillmentStatus.Preparing
                    || o.FulfillmentStatus == FulfillmentStatus.OutForDelivery
                    || o.FulfillmentStatus == FulfillmentStatus.ReadyForPickup))
            .Select(o => new
            {
                o.Id,
                o.OrderNumber,
                o.FulfillmentStatus,
                StageEnteredAtUtc = o.FulfillmentStatus == FulfillmentStatus.OutForDelivery
                    ? (o.FulfillmentAttempts.Where(a => a.IsActive).Select(a => a.DispatchedAtUtc).FirstOrDefault() ?? o.CreatedAtUtc)
                    : o.FulfillmentStatus == FulfillmentStatus.Preparing
                        ? (o.FulfillmentAttempts.Where(a => a.IsActive).Select(a => (DateTimeOffset?)a.PreparedAtUtc).FirstOrDefault() ?? o.CreatedAtUtc)
                        : (o.History
                            .OrderByDescending(h => h.OccurredAtUtc)
                            .Select(h => (DateTimeOffset?)h.OccurredAtUtc)
                            .FirstOrDefault() ?? o.CreatedAtUtc)
            });

        var prepDelayedCutoffUtc = nowUtc - PrepDelayedThreshold;
        var transitDelayedCutoffUtc = nowUtc - TransitDelayedThreshold;
        var delayedOrders = inFlightOrders.Where(o =>
            (o.FulfillmentStatus == FulfillmentStatus.OutForDelivery
                || o.FulfillmentStatus == FulfillmentStatus.ReadyForPickup)
                ? o.StageEnteredAtUtc < transitDelayedCutoffUtc
                : o.StageEnteredAtUtc < prepDelayedCutoffUtc);

        var delayedOrderCount = await delayedOrders.CountAsync(cancellationToken);
        if (delayedOrderCount > 0)
        {
            var oldestDelayed = await delayedOrders
                .OrderBy(o => o.StageEnteredAtUtc)
                .ThenBy(o => o.Id)
                .FirstAsync(cancellationToken);
            items.Add(new MerchantActionCenterItemDto(
                Id: "delayed-fulfillment",
                QueueType: "delayed_fulfillment",
                Severity: "high",
                PriorityRank: 3,
                AffectedCount: delayedOrderCount,
                OldestOccurredAtUtc: oldestDelayed.StageEnteredAtUtc,
                OldestAgeMinutes: Math.Max(0, (int)(nowUtc - oldestDelayed.StageEnteredAtUtc).TotalMinutes),
                OldestOrderNumber: oldestDelayed.OrderNumber,
                OldestOrderId: oldestDelayed.Id,
                Reason: oldestDelayed.FulfillmentStatus.ToString(),
                OutstandingAmount: null,
                RequiresAddressCorrection: null,
                AttemptsUsed: null,
                MaxAttempts: null,
                ReservationExpiresAtUtc: null,
                TargetRoute: "orders?orderStatus=2"));
        }

        // 4. High: Delivered / PickedUp Awaiting COD Collection
        if (codSnapshot.AwaitingCodOrderCount > 0)
        {
            var oldestCod = await _dbContext.Orders
                .AsNoTracking()
                .Where(o => o.StoreId == storeId
                    && o.OrderStatus == OrderStatus.Confirmed
                    && o.PaymentStatus == PaymentStatus.Pending
                    && (o.FulfillmentStatus == FulfillmentStatus.Delivered || o.FulfillmentStatus == FulfillmentStatus.PickedUp))
                .Select(o => new
                {
                    o.Id,
                    o.OrderNumber,
                    EventAtUtc = o.FulfillmentAttempts
                        .Where(a => a.Status == FulfillmentAttemptStatus.Delivered)
                        .OrderByDescending(a => a.DeliveredAtUtc)
                        .Select(a => a.DeliveredAtUtc)
                        .FirstOrDefault()
                        ?? o.History
                            .OrderByDescending(h => h.OccurredAtUtc)
                            .Select(h => (DateTimeOffset?)h.OccurredAtUtc)
                            .FirstOrDefault()
                        ?? o.CreatedAtUtc
                })
                .OrderBy(x => x.EventAtUtc)
                .ThenBy(x => x.Id)
                .FirstOrDefaultAsync(cancellationToken);
            items.Add(new MerchantActionCenterItemDto(
                Id: "awaiting-cod",
                QueueType: "awaiting_cod",
                Severity: "high",
                PriorityRank: 4,
                AffectedCount: codSnapshot.AwaitingCodOrderCount,
                OldestOccurredAtUtc: oldestCod?.EventAtUtc,
                OldestAgeMinutes: oldestCod is not null ? Math.Max(0, (int)(nowUtc - oldestCod.EventAtUtc).TotalMinutes) : null,
                OldestOrderNumber: oldestCod?.OrderNumber,
                OldestOrderId: oldestCod?.Id,
                Reason: "CODPendingCollection",
                OutstandingAmount: codSnapshot.AwaitingCodOrderTotal,
                RequiresAddressCorrection: null,
                AttemptsUsed: null,
                MaxAttempts: null,
                ReservationExpiresAtUtc: null,
                TargetRoute: "orders?orderStatus=2&paymentStatus=1"));
        }

        // 5. Warning: Pending Confirmation
        if (operational.PendingCount > 0)
        {
            var oldestPending = await _dbContext.Orders
                .AsNoTracking()
                .Where(o => o.StoreId == storeId && o.OrderStatus == OrderStatus.Pending)
                .OrderBy(o => o.CreatedAtUtc)
                .Select(o => new
                {
                    o.Id,
                    o.OrderNumber,
                    o.CreatedAtUtc,
                    o.ReservationExpiresAtUtc
                })
                .FirstOrDefaultAsync(cancellationToken);

            items.Add(new MerchantActionCenterItemDto(
                Id: "pending-orders",
                QueueType: "pending_confirmation",
                Severity: "warning",
                PriorityRank: 5,
                AffectedCount: operational.PendingCount,
                OldestOccurredAtUtc: oldestPending?.CreatedAtUtc,
                OldestAgeMinutes: oldestPending is not null ? Math.Max(0, (int)(nowUtc - oldestPending.CreatedAtUtc).TotalMinutes) : null,
                OldestOrderNumber: oldestPending?.OrderNumber,
                OldestOrderId: oldestPending?.Id,
                Reason: "AwaitingConfirmation",
                OutstandingAmount: null,
                RequiresAddressCorrection: null,
                AttemptsUsed: null,
                MaxAttempts: null,
                ReservationExpiresAtUtc: oldestPending?.ReservationExpiresAtUtc,
                TargetRoute: "orders?orderStatus=1"));
        }

        // 6. Warning: Published Inventory Alerts (Out of Stock & Low Stock separated)
        if (inventory.PublishedOutOfStockCount > 0)
        {
            items.Add(new MerchantActionCenterItemDto(
                Id: "published-out-of-stock",
                QueueType: "out_of_stock",
                Severity: "warning",
                PriorityRank: 6,
                AffectedCount: inventory.PublishedOutOfStockCount,
                OldestOccurredAtUtc: null,
                OldestAgeMinutes: null,
                OldestOrderNumber: null,
                OldestOrderId: null,
                Reason: "AvailableZero",
                OutstandingAmount: null,
                RequiresAddressCorrection: null,
                AttemptsUsed: null,
                MaxAttempts: null,
                ReservationExpiresAtUtc: null,
                TargetRoute: "products?status=2&availabilityStatus=2"));
        }

        if (inventory.PublishedLowStockCount > 0)
        {
            items.Add(new MerchantActionCenterItemDto(
                Id: "published-low-stock",
                QueueType: "low_stock",
                Severity: "warning",
                PriorityRank: 7,
                AffectedCount: inventory.PublishedLowStockCount,
                OldestOccurredAtUtc: null,
                OldestAgeMinutes: null,
                OldestOrderNumber: null,
                OldestOrderId: null,
                Reason: $"BelowOrEqualThreshold:{inventory.LowStockThreshold}",
                OutstandingAmount: null,
                RequiresAddressCorrection: null,
                AttemptsUsed: null,
                MaxAttempts: null,
                ReservationExpiresAtUtc: null,
                TargetRoute: "products?status=2&availabilityStatus=3"));
        }

        // 7. Information: Store Setup Warnings (secondary)
        if (deliveryEnabled && enabledDeliveryZonesCount == 0)
        {
            items.Add(new MerchantActionCenterItemDto(
                Id: "setup-no-zones",
                QueueType: "store_setup",
                Severity: "info",
                PriorityRank: 8,
                AffectedCount: 1,
                OldestOccurredAtUtc: null,
                OldestAgeMinutes: null,
                OldestOrderNumber: null,
                OldestOrderId: null,
                Reason: "DeliveryWithoutActiveZones",
                OutstandingAmount: null,
                RequiresAddressCorrection: null,
                AttemptsUsed: null,
                MaxAttempts: null,
                ReservationExpiresAtUtc: null,
                TargetRoute: "zones"));
        }

        if (inventory.PublishedProducts == 0)
        {
            items.Add(new MerchantActionCenterItemDto(
                Id: "setup-no-published-products",
                QueueType: "store_setup",
                Severity: "info",
                PriorityRank: 9,
                AffectedCount: 1,
                OldestOccurredAtUtc: null,
                OldestAgeMinutes: null,
                OldestOrderNumber: null,
                OldestOrderId: null,
                Reason: "NoPublishedProducts",
                OutstandingAmount: null,
                RequiresAddressCorrection: null,
                AttemptsUsed: null,
                MaxAttempts: null,
                ReservationExpiresAtUtc: null,
                TargetRoute: "products"));
        }

        if (storeType == StoreType.Physical && string.IsNullOrWhiteSpace(publicAddress))
        {
            items.Add(new MerchantActionCenterItemDto(
                Id: "setup-missing-public-address",
                QueueType: "store_setup",
                Severity: "info",
                PriorityRank: 10,
                AffectedCount: 1,
                OldestOccurredAtUtc: null,
                OldestAgeMinutes: null,
                OldestOrderNumber: null,
                OldestOrderId: null,
                Reason: "MissingPublicAddress",
                OutstandingAmount: null,
                RequiresAddressCorrection: null,
                AttemptsUsed: null,
                MaxAttempts: null,
                ReservationExpiresAtUtc: null,
                TargetRoute: "settings"));
        }

        return items
            .OrderBy(i => i.PriorityRank)
            .ThenBy(i => i.OldestOccurredAtUtc ?? DateTimeOffset.MaxValue)
            .ToList();
    }

    internal static (
        MerchantOperationalSnapshotDto Operational,
        MerchantOrderPipelineDto Pipeline,
        MerchantCodOperationalSnapshotDto Cod) BuildOrderSnapshots(
        IEnumerable<(OrderStatus OrderStatus, FulfillmentStatus FulfillmentStatus, PaymentStatus PaymentStatus, int Count, decimal TotalSum)> rows)
    {
        int totalOrders = 0;
        int pendingCount = 0;
        int confirmedCount = 0;
        int confirmedUnfulfilledCount = 0;
        int preparingCount = 0;
        int outForDeliveryCount = 0;
        int readyForPickupCount = 0;
        int deliveredAwaitingCodCount = 0;
        int pickedUpAwaitingCodCount = 0;
        int failedDeliveryCount = 0;
        int completedCount = 0;
        int cancelledCount = 0;
        int rejectedCount = 0;
        decimal confirmedUnpaidCodExposure = 0m;
        int awaitingCodOrderCount = 0;
        decimal awaitingCodOrderTotal = 0m;
        int collectedOrderCount = 0;
        decimal collectedTotal = 0m;

        int fUnfulfilled = 0, fPreparing = 0, fOutForDelivery = 0, fReadyForPickup = 0;
        int fDelivered = 0, fPickedUp = 0, fFailed = 0, fCancelled = 0;
        int pPending = 0, pCollected = 0, pVoided = 0;

        foreach (var row in rows)
        {
            totalOrders += row.Count;

            switch (row.OrderStatus)
            {
                case OrderStatus.Pending:
                    pendingCount += row.Count;
                    break;
                case OrderStatus.Confirmed:
                    confirmedCount += row.Count;
                    if (row.PaymentStatus == PaymentStatus.Pending)
                    {
                        confirmedUnpaidCodExposure += row.TotalSum;
                    }

                    switch (row.FulfillmentStatus)
                    {
                        case FulfillmentStatus.Unfulfilled:
                            confirmedUnfulfilledCount += row.Count;
                            break;
                        case FulfillmentStatus.Preparing:
                            preparingCount += row.Count;
                            break;
                        case FulfillmentStatus.OutForDelivery:
                            outForDeliveryCount += row.Count;
                            break;
                        case FulfillmentStatus.ReadyForPickup:
                            readyForPickupCount += row.Count;
                            break;
                        case FulfillmentStatus.Delivered:
                            deliveredAwaitingCodCount += row.Count;
                            if (row.PaymentStatus == PaymentStatus.Pending)
                            {
                                awaitingCodOrderCount += row.Count;
                                awaitingCodOrderTotal += row.TotalSum;
                            }
                            break;
                        case FulfillmentStatus.PickedUp:
                            pickedUpAwaitingCodCount += row.Count;
                            if (row.PaymentStatus == PaymentStatus.Pending)
                            {
                                awaitingCodOrderCount += row.Count;
                                awaitingCodOrderTotal += row.TotalSum;
                            }
                            break;
                        case FulfillmentStatus.Failed:
                            failedDeliveryCount += row.Count;
                            break;
                    }
                    break;
                case OrderStatus.Completed:
                    completedCount += row.Count;
                    break;
                case OrderStatus.Cancelled:
                    cancelledCount += row.Count;
                    break;
                case OrderStatus.Rejected:
                    rejectedCount += row.Count;
                    break;
            }

            switch (row.FulfillmentStatus)
            {
                case FulfillmentStatus.Unfulfilled: fUnfulfilled += row.Count; break;
                case FulfillmentStatus.Preparing: fPreparing += row.Count; break;
                case FulfillmentStatus.OutForDelivery: fOutForDelivery += row.Count; break;
                case FulfillmentStatus.ReadyForPickup: fReadyForPickup += row.Count; break;
                case FulfillmentStatus.Delivered: fDelivered += row.Count; break;
                case FulfillmentStatus.PickedUp: fPickedUp += row.Count; break;
                case FulfillmentStatus.Failed: fFailed += row.Count; break;
                case FulfillmentStatus.Cancelled: fCancelled += row.Count; break;
            }

            switch (row.PaymentStatus)
            {
                case PaymentStatus.Pending:
                    pPending += row.Count;
                    break;
                case PaymentStatus.Collected:
                    pCollected += row.Count;
                    collectedOrderCount += row.Count;
                    collectedTotal += row.TotalSum;
                    break;
                case PaymentStatus.Voided:
                    pVoided += row.Count;
                    break;
            }
        }

        var operational = new MerchantOperationalSnapshotDto(
            totalOrders,
            pendingCount,
            confirmedUnfulfilledCount,
            preparingCount,
            outForDeliveryCount,
            readyForPickupCount,
            deliveredAwaitingCodCount,
            pickedUpAwaitingCodCount,
            failedDeliveryCount,
            completedCount,
            cancelledCount,
            rejectedCount);

        var pipeline = new MerchantOrderPipelineDto(
            new CommercialOrderLifecycleCountsDto(pendingCount, confirmedCount, completedCount, rejectedCount, cancelledCount),
            new FulfillmentPipelineCountsDto(fUnfulfilled, fPreparing, fOutForDelivery, fReadyForPickup, fDelivered, fPickedUp, fFailed, fCancelled),
            new PaymentCollectionCountsDto(pPending, pCollected, pVoided));

        var cod = new MerchantCodOperationalSnapshotDto(
            confirmedUnpaidCodExposure,
            awaitingCodOrderCount,
            awaitingCodOrderTotal,
            collectedOrderCount,
            collectedTotal);

        return (operational, pipeline, cod);
    }

    internal static (
        MerchantSalesKpisDto Kpis,
        MerchantPeriodMetricsDto LegacyPeriodMetrics,
        IReadOnlyList<DailySalesPointDto> CurrentSeries,
        IReadOnlyList<DailySalesPointDto> PreviousSeries) BuildSalesAnalytics(
        IEnumerable<(DateTimeOffset CreatedAtUtc, decimal ProductSales, int Units)> rows,
        ResolvedDateRange range,
        bool comparePrevious,
        TimeZoneInfo timeZone,
        int minorUnit,
        decimal confirmedUnpaidCodExposure)
    {
        return BuildSalesAnalyticsFromLocalDates(
            rows.Select(row => (
                DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(row.CreatedAtUtc, timeZone).DateTime),
                row.ProductSales,
                row.Units,
                1)),
            range,
            comparePrevious,
            minorUnit,
            confirmedUnpaidCodExposure);
    }

    internal static (
        MerchantSalesKpisDto Kpis,
        MerchantPeriodMetricsDto LegacyPeriodMetrics,
        IReadOnlyList<DailySalesPointDto> CurrentSeries,
        IReadOnlyList<DailySalesPointDto> PreviousSeries) BuildSalesAnalyticsFromLocalDates(
        IEnumerable<(DateOnly LocalDate, decimal ProductSales, int Units, int Orders)> rows,
        ResolvedDateRange range,
        bool comparePrevious,
        int minorUnit,
        decimal confirmedUnpaidCodExposure)
    {
        var currentBuckets = BuildIntervalBuckets(range.FromDate, range.ToDate, range.ChartInterval);
        var previousBuckets = comparePrevious
            ? BuildIntervalBuckets(range.PreviousFromDate, range.PreviousToDate, range.ChartInterval)
            : [];

        var currentMap = currentBuckets.ToDictionary(b => b, _ => (Sales: 0m, Orders: 0));
        var previousMap = previousBuckets.ToDictionary(b => b, _ => (Sales: 0m, Orders: 0));

        decimal currentSales = 0m;
        int currentOrders = 0;
        int currentUnits = 0;

        decimal previousSales = 0m;
        int previousOrders = 0;
        int previousUnits = 0;

        foreach (var row in rows)
        {
            if (row.LocalDate >= range.FromDate && row.LocalDate <= range.ToDate)
            {
                currentSales += row.ProductSales;
                currentOrders += row.Orders;
                currentUnits += row.Units;

                var key = GetBucketKey(row.LocalDate, range.FromDate, range.ChartInterval);
                if (currentMap.TryGetValue(key, out var b))
                {
                    currentMap[key] = (
                        b.Sales + row.ProductSales,
                        b.Orders + row.Orders);
                }
            }
            else if (comparePrevious
                     && row.LocalDate >= range.PreviousFromDate
                     && row.LocalDate <= range.PreviousToDate)
            {
                previousSales += row.ProductSales;
                previousOrders += row.Orders;
                previousUnits += row.Units;

                var key = GetBucketKey(row.LocalDate, range.PreviousFromDate, range.ChartInterval);
                if (previousMap.TryGetValue(key, out var b))
                {
                    previousMap[key] = (
                        b.Sales + row.ProductSales,
                        b.Orders + row.Orders);
                }
            }
        }

        decimal aov = currentOrders > 0
            ? Math.Round(currentSales / currentOrders, minorUnit, MidpointRounding.AwayFromZero)
            : 0m;
        decimal? prevAov = comparePrevious
            ? (previousOrders > 0 ? Math.Round(previousSales / previousOrders, minorUnit, MidpointRounding.AwayFromZero) : 0m)
            : null;

        var salesTrend = comparePrevious ? ComputeTrendPercent(currentSales, previousSales) : null;
        var ordersTrend = comparePrevious ? ComputeTrendPercent(currentOrders, previousOrders) : null;
        var aovTrend = comparePrevious && prevAov.HasValue ? ComputeTrendPercent(aov, prevAov.Value) : null;
        var unitsTrend = comparePrevious ? ComputeTrendPercent(currentUnits, previousUnits) : null;

        var kpis = new MerchantSalesKpisDto(
            currentSales,
            comparePrevious ? previousSales : null,
            salesTrend,
            comparePrevious && previousSales > 0m,
            currentOrders,
            comparePrevious ? previousOrders : null,
            ordersTrend,
            comparePrevious && previousOrders > 0,
            aov,
            prevAov,
            aovTrend,
            comparePrevious && prevAov.GetValueOrDefault() > 0m,
            currentUnits,
            comparePrevious ? previousUnits : null,
            unitsTrend,
            comparePrevious && previousUnits > 0,
            minorUnit);

        var legacy = new MerchantPeriodMetricsDto(
            currentSales,
            comparePrevious ? previousSales : 0m,
            salesTrend,
            currentOrders,
            comparePrevious ? previousOrders : 0,
            ordersTrend,
            confirmedUnpaidCodExposure);

        var currentSeries = currentBuckets
            .Select(k => new DailySalesPointDto(k.ToString("yyyy-MM-dd"), currentMap[k].Sales, currentMap[k].Orders))
            .ToList();

        var previousSeries = previousBuckets
            .Select(k => new DailySalesPointDto(k.ToString("yyyy-MM-dd"), previousMap[k].Sales, previousMap[k].Orders))
            .ToList();

        return (kpis, legacy, currentSeries, previousSeries);
    }

    private static string ResolveSqlServerTimeZoneId(TimeZoneInfo timeZone)
    {
        if (TimeZoneInfo.TryConvertIanaIdToWindowsId(timeZone.Id, out var windowsId)
            && !string.IsNullOrWhiteSpace(windowsId))
        {
            return windowsId;
        }

        return timeZone.Id;
    }

    internal static ResolvedDateRange ResolveDateRange(
        MerchantOverviewQuery query,
        DateOnly todayLocal,
        TimeZoneInfo timeZone)
    {
        var preset = (query.Preset ?? "last30").Trim().ToLowerInvariant();
        DateOnly fromDate;
        DateOnly toDate;

        switch (preset)
        {
            case "today":
                fromDate = todayLocal;
                toDate = todayLocal;
                break;
            case "yesterday":
                fromDate = todayLocal.AddDays(-1);
                toDate = todayLocal.AddDays(-1);
                break;
            case "last7":
                fromDate = todayLocal.AddDays(-6);
                toDate = todayLocal;
                break;
            case "last90":
                fromDate = todayLocal.AddDays(-89);
                toDate = todayLocal;
                break;
            case "custom":
                fromDate = query.FromDate ?? todayLocal.AddDays(-29);
                toDate = query.ToDate ?? todayLocal;
                if (fromDate > toDate)
                {
                    (fromDate, toDate) = (toDate, fromDate);
                }
                break;
            default:
                preset = "last30";
                fromDate = todayLocal.AddDays(-29);
                toDate = todayLocal;
                break;
        }

        int totalDays = toDate.DayNumber - fromDate.DayNumber + 1;
        if (totalDays > 1095)
        {
            fromDate = toDate.AddDays(-1094);
            totalDays = 1095;
        }

        var prevToDate = fromDate.AddDays(-1);
        var prevFromDate = prevToDate.AddDays(-(totalDays - 1));

        string chartInterval = totalDays <= 90
            ? "daily"
            : totalDays <= 365
                ? "weekly"
                : "monthly";

        return new ResolvedDateRange(
            preset,
            fromDate,
            toDate,
            totalDays,
            ToUtcStartOfDay(fromDate, timeZone),
            ToUtcStartOfDay(toDate.AddDays(1), timeZone),
            prevFromDate,
            prevToDate,
            ToUtcStartOfDay(prevFromDate, timeZone),
            chartInterval);
    }

    private static List<DateOnly> BuildIntervalBuckets(DateOnly fromDate, DateOnly toDate, string chartInterval)
    {
        var buckets = new List<DateOnly>();
        if (chartInterval == "monthly")
        {
            var cursor = new DateOnly(fromDate.Year, fromDate.Month, 1);
            var endMonth = new DateOnly(toDate.Year, toDate.Month, 1);
            while (cursor <= endMonth)
            {
                buckets.Add(cursor);
                cursor = cursor.AddMonths(1);
            }
            return buckets;
        }

        if (chartInterval == "weekly")
        {
            var cursor = fromDate;
            while (cursor <= toDate)
            {
                buckets.Add(cursor);
                cursor = cursor.AddDays(7);
            }
            return buckets;
        }

        for (var d = fromDate; d <= toDate; d = d.AddDays(1))
        {
            buckets.Add(d);
        }
        return buckets;
    }

    private static DateOnly GetBucketKey(DateOnly localDate, DateOnly periodStart, string chartInterval)
    {
        if (chartInterval == "monthly")
        {
            return new DateOnly(localDate.Year, localDate.Month, 1);
        }

        if (chartInterval == "weekly")
        {
            var weekIndex = (localDate.DayNumber - periodStart.DayNumber) / 7;
            return periodStart.AddDays(weekIndex * 7);
        }

        return localDate;
    }

    internal static TimeZoneInfo ResolveTimeZone(string timeZoneId)
    {
        if (string.IsNullOrWhiteSpace(timeZoneId))
        {
            return TimeZoneInfo.Utc;
        }

        try
        {
            return TimeZoneInfo.FindSystemTimeZoneById(timeZoneId);
        }
        catch (TimeZoneNotFoundException)
        {
            return TimeZoneInfo.Utc;
        }
        catch (InvalidTimeZoneException)
        {
            return TimeZoneInfo.Utc;
        }
    }

    internal static DateTimeOffset ToUtcStartOfDay(DateOnly date, TimeZoneInfo timeZone)
    {
        var local = date.ToDateTime(TimeOnly.MinValue);
        if (timeZone.IsInvalidTime(local))
        {
            local = local.AddHours(1);
        }

        TimeSpan offset;
        if (timeZone.IsAmbiguousTime(local))
        {
            var offsets = timeZone.GetAmbiguousTimeOffsets(local);
            offset = offsets.Max(); // Earlier UTC instant for deterministic boundary
        }
        else
        {
            offset = timeZone.GetUtcOffset(local);
        }

        return new DateTimeOffset(local, offset).ToUniversalTime();
    }

    private static decimal? ComputeTrendPercent(decimal current, decimal previous)
    {
        if (previous <= 0m)
        {
            return null;
        }

        return Math.Round(((current - previous) / previous) * 100m, 1, MidpointRounding.AwayFromZero);
    }

    internal sealed record ResolvedDateRange(
        string Preset,
        DateOnly FromDate,
        DateOnly ToDate,
        int TotalDays,
        DateTimeOffset StartUtc,
        DateTimeOffset EndUtcExclusive,
        DateOnly PreviousFromDate,
        DateOnly PreviousToDate,
        DateTimeOffset PreviousStartUtc,
        string ChartInterval);
}
