using Microsoft.EntityFrameworkCore;
using RetailFlow.Application.Orders;
using RetailFlow.Application.Stores;
using RetailFlow.Domain.Catalog;
using RetailFlow.Domain.Finance;
using RetailFlow.Domain.Orders;
using RetailFlow.Infrastructure.Persistence;

namespace RetailFlow.Infrastructure.Stores;

public sealed partial class MerchantOverviewService : IMerchantOverviewService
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
}
