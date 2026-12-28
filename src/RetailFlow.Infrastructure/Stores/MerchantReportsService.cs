using System.Globalization;
using Microsoft.EntityFrameworkCore;
using RetailFlow.Application.Stores;
using RetailFlow.Domain.Catalog;
using RetailFlow.Domain.Orders;
using RetailFlow.Infrastructure.Persistence;

namespace RetailFlow.Infrastructure.Stores;

public sealed class MerchantReportsService : IMerchantReportsService
{
    public const int MaxCustomRangeDays = 366;

    private readonly RetailFlowDbContext _dbContext;
    private readonly TimeProvider _timeProvider;

    public MerchantReportsService(RetailFlowDbContext dbContext, TimeProvider timeProvider)
    {
        _dbContext = dbContext;
        _timeProvider = timeProvider;
    }

    public async Task<MerchantSalesReportDto> GetSalesReportAsync(
        Guid storeId,
        MerchantReportQuery query,
        CancellationToken cancellationToken = default)
    {
        var (currencyCode, minorUnit, timeZone, range, comparePrevious) =
            await LoadStoreContextAndResolveRangeAsync(storeId, query, cancellationToken);

        var queryStartUtc = comparePrevious ? range.PreviousStartUtc : range.StartUtc;
        var sqlTimeZoneId = ResolveSqlServerTimeZoneId(timeZone);
        var confirmedDailyRows = await _dbContext.Orders
            .AsNoTracking()
            .Where(o => o.StoreId == storeId
                        && o.CreatedAtUtc >= queryStartUtc
                        && o.CreatedAtUtc < range.EndUtcExclusive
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

        decimal currentSales = 0m;
        int currentOrdersCount = 0;
        int currentUnits = 0;
        decimal prevSales = 0m;
        int prevOrdersCount = 0;
        int prevUnits = 0;

        var dailyMap = new Dictionary<DateOnly, (decimal Sales, int Orders, int Units)>();
        for (var d = range.FromDate; d <= range.ToDate; d = d.AddDays(1))
        {
            dailyMap[d] = (0m, 0, 0);
        }

        foreach (var row in confirmedDailyRows)
        {
            var localDate = DateOnly.FromDateTime(row.LocalDate);
            if (localDate >= range.FromDate && localDate <= range.ToDate)
            {
                currentSales += row.ProductSales;
                currentOrdersCount += row.Orders;
                currentUnits += row.Units;

                if (dailyMap.TryGetValue(localDate, out var cur))
                {
                    dailyMap[localDate] = (
                        cur.Sales + row.ProductSales,
                        cur.Orders + row.Orders,
                        cur.Units + row.Units);
                }
            }
            else if (comparePrevious
                     && localDate >= range.PreviousFromDate
                     && localDate <= range.PreviousToDate)
            {
                prevSales += row.ProductSales;
                prevOrdersCount += row.Orders;
                prevUnits += row.Units;
            }
        }

        var currentAov = currentOrdersCount > 0 ? Math.Round(currentSales / currentOrdersCount, minorUnit, MidpointRounding.AwayFromZero) : 0m;
        decimal? prevAov = comparePrevious
            ? (prevOrdersCount > 0 ? Math.Round(prevSales / prevOrdersCount, minorUnit, MidpointRounding.AwayFromZero) : 0m)
            : null;

        var dailySeries = dailyMap
            .OrderBy(kv => kv.Key)
            .Select(kv => new DailySalesPointDto(
                kv.Key.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
                kv.Value.Sales,
                kv.Value.Orders,
                kv.Value.Units))
            .ToList();

        // Category breakdown via server-side SQL GroupBy
        var byCategory = await (
            from oi in _dbContext.OrderItems.AsNoTracking()
            join o in _dbContext.Orders.AsNoTracking() on oi.OrderId equals o.Id
            join p in _dbContext.Products.AsNoTracking() on oi.ProductId equals p.Id
            join c in _dbContext.Categories.AsNoTracking() on p.CategoryId equals c.Id
            where o.StoreId == storeId
                  && o.CreatedAtUtc >= range.StartUtc
                  && o.CreatedAtUtc < range.EndUtcExclusive
                  && (o.OrderStatus == OrderStatus.Confirmed || o.OrderStatus == OrderStatus.Completed)
            group new { oi, o.Id } by new { c.Id, c.Name } into g
            orderby g.Sum(x => x.oi.UnitPrice * x.oi.Quantity) descending
            select new MerchantSalesByCategoryRowDto(
                g.Key.Id,
                g.Key.Name,
                g.Select(x => x.Id).Distinct().Count(),
                g.Sum(x => x.oi.Quantity),
                g.Sum(x => x.oi.UnitPrice * x.oi.Quantity)))
            .Take(20)
            .ToListAsync(cancellationToken);

        // Top products via server-side SQL GroupBy
        var topProducts = await (
            from oi in _dbContext.OrderItems.AsNoTracking()
            join o in _dbContext.Orders.AsNoTracking() on oi.OrderId equals o.Id
            join p in _dbContext.Products.AsNoTracking() on oi.ProductId equals p.Id into pj
            from p in pj.DefaultIfEmpty()
            where o.StoreId == storeId
                  && o.CreatedAtUtc >= range.StartUtc
                  && o.CreatedAtUtc < range.EndUtcExclusive
                  && (o.OrderStatus == OrderStatus.Confirmed || o.OrderStatus == OrderStatus.Completed)
            group oi by new { oi.ProductId, Name = p != null ? p.Name : oi.ProductId.ToString(), Sku = p != null ? p.Sku : null } into g
            orderby g.Sum(x => x.UnitPrice * x.Quantity) descending
            select new MerchantSalesByProductRowDto(
                g.Key.ProductId,
                g.Key.Name,
                g.Key.Sku,
                g.Sum(x => x.Quantity),
                g.Sum(x => x.UnitPrice * x.Quantity)))
            .Take(20)
            .ToListAsync(cancellationToken);

        return new MerchantSalesReportDto(
            currencyCode,
            minorUnit,
            timeZone.Id,
            range.Preset,
            range.FromDate.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
            range.ToDate.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
            comparePrevious ? range.PreviousFromDate.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture) : null,
            comparePrevious ? range.PreviousToDate.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture) : null,
            currentSales,
            comparePrevious ? prevSales : null,
            currentOrdersCount,
            comparePrevious ? prevOrdersCount : null,
            currentUnits,
            comparePrevious ? prevUnits : null,
            currentAov,
            prevAov,
            dailySeries,
            byCategory,
            topProducts);
    }

    public async Task<MerchantOrdersBreakdownReportDto> GetOrdersReportAsync(
        Guid storeId,
        MerchantReportQuery query,
        CancellationToken cancellationToken = default)
    {
        var (currencyCode, minorUnit, timeZone, range, _) =
            await LoadStoreContextAndResolveRangeAsync(storeId, query, cancellationToken);

        var grouped = await _dbContext.Orders
            .AsNoTracking()
            .Where(o => o.StoreId == storeId
                        && o.CreatedAtUtc >= range.StartUtc
                        && o.CreatedAtUtc < range.EndUtcExclusive)
            .GroupBy(o => new { o.OrderStatus, o.FulfillmentStatus, o.PaymentStatus, o.FulfillmentMode })
            .Select(g => new
            {
                g.Key.OrderStatus,
                g.Key.FulfillmentStatus,
                g.Key.PaymentStatus,
                g.Key.FulfillmentMode,
                Count = g.Count(),
                TotalSum = g.Sum(x => x.Total)
            })
            .ToListAsync(cancellationToken);

        var totalOrders = grouped.Sum(g => g.Count);
        var codCollected = grouped
            .Where(g => g.PaymentStatus == PaymentStatus.Collected)
            .Sum(g => g.TotalSum);
        var confirmedUnpaidCod = grouped
            .Where(g => g.OrderStatus == OrderStatus.Confirmed && g.PaymentStatus == PaymentStatus.Pending)
            .Sum(g => g.TotalSum);
        var pendingAwaitingCod = grouped
            .Where(g => g.OrderStatus == OrderStatus.Pending && g.PaymentStatus == PaymentStatus.Pending)
            .Sum(g => g.TotalSum);

        var byOrderStatus = grouped
            .GroupBy(g => g.OrderStatus)
            .Select(g => new MerchantOrderStatusCountDto(g.Key, g.Sum(x => x.Count), g.Sum(x => x.TotalSum)))
            .OrderBy(x => (int)x.OrderStatus)
            .ToList();

        var byFulfillmentStatus = grouped
            .GroupBy(g => g.FulfillmentStatus)
            .Select(g => new MerchantFulfillmentStatusCountDto(g.Key, g.Sum(x => x.Count)))
            .OrderBy(x => (int)x.FulfillmentStatus)
            .ToList();

        var byPaymentStatus = grouped
            .GroupBy(g => g.PaymentStatus)
            .Select(g => new MerchantPaymentStatusCountDto(g.Key, g.Sum(x => x.Count), g.Sum(x => x.TotalSum)))
            .OrderBy(x => (int)x.PaymentStatus)
            .ToList();

        var byFulfillmentMode = grouped
            .GroupBy(g => g.FulfillmentMode)
            .Select(g => new MerchantFulfillmentModeCountDto(g.Key, g.Sum(x => x.Count), g.Sum(x => x.TotalSum)))
            .OrderBy(x => (int)x.FulfillmentMode)
            .ToList();

        return new MerchantOrdersBreakdownReportDto(
            currencyCode,
            minorUnit,
            timeZone.Id,
            range.Preset,
            range.FromDate.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
            range.ToDate.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
            totalOrders,
            codCollected,
            confirmedUnpaidCod,
            pendingAwaitingCod,
            byOrderStatus,
            byFulfillmentStatus,
            byPaymentStatus,
            byFulfillmentMode);
    }

    public async Task<MerchantInventoryReportDto> GetInventoryReportAsync(
        Guid storeId,
        MerchantReportQuery query,
        CancellationToken cancellationToken = default)
    {
        var (_, _, timeZone, range, _) =
            await LoadStoreContextAndResolveRangeAsync(storeId, query, cancellationToken);

        var settings = await _dbContext.StoreSettings
            .AsNoTracking()
            .SingleAsync(ss => ss.StoreId == storeId, cancellationToken);

        var lowStockThreshold = settings.LowStockThreshold;

        var inventoryProductsQuery = _dbContext.Products
            .AsNoTracking()
            .Where(p => p.StoreId == storeId)
            .Select(p => new
            {
                p.Id,
                p.Name,
                p.Sku,
                p.Status,
                OnHand = p.HasVariants
                    ? p.InventoryItems.Where(i => i.VariantId != null).Sum(i => (int?)i.OnHand) ?? 0
                    : p.InventoryItems.Where(i => i.VariantId == null).Select(i => (int?)i.OnHand).FirstOrDefault() ?? 0,
                Reserved = p.HasVariants
                    ? p.InventoryItems.Where(i => i.VariantId != null).Sum(i => (int?)i.Reserved) ?? 0
                    : p.InventoryItems.Where(i => i.VariantId == null).Select(i => (int?)i.Reserved).FirstOrDefault() ?? 0,
                SellableAvailable = p.HasVariants
                    ? p.Variants.Where(v => v.IsActive && v.InventoryItem != null).Sum(v => (int?)(v.InventoryItem!.OnHand - v.InventoryItem.Reserved)) ?? 0
                    : p.InventoryItems.Where(i => i.VariantId == null).Select(i => (int?)(i.OnHand - i.Reserved)).FirstOrDefault() ?? 0
            });

        // Aggregate by the real status key in SQL; at most three status rows return to the application.
        var inventoryGroups = await inventoryProductsQuery
            .GroupBy(p => p.Status)
            .Select(g => new
            {
                Status = g.Key,
                ProductCount = g.Count(),
                TotalReserved = g.Sum(p => p.Reserved),
                TotalOnHand = g.Sum(p => p.OnHand),
                TotalAvailable = g.Sum(p => p.SellableAvailable > 0 ? p.SellableAvailable : 0),
                OutOfStockCount = g.Count(p => p.SellableAvailable <= 0),
                LowStockCount = g.Count(p => p.SellableAvailable > 0 && p.SellableAvailable <= lowStockThreshold)
            })
            .ToListAsync(cancellationToken);

        var publishedGroup = inventoryGroups.SingleOrDefault(g => g.Status == ProductStatus.Published);
        int totalProducts = inventoryGroups.Sum(g => g.ProductCount);
        int published = publishedGroup?.ProductCount ?? 0;
        int draft = inventoryGroups.Where(g => g.Status == ProductStatus.Draft).Sum(g => g.ProductCount);
        int archived = inventoryGroups.Where(g => g.Status == ProductStatus.Archived).Sum(g => g.ProductCount);
        int outOfStock = inventoryGroups.Where(g => g.Status != ProductStatus.Archived).Sum(g => g.OutOfStockCount);
        int lowStock = inventoryGroups.Where(g => g.Status != ProductStatus.Archived).Sum(g => g.LowStockCount);
        int totalReserved = inventoryGroups.Sum(g => g.TotalReserved);
        int totalOnHand = inventoryGroups.Sum(g => g.TotalOnHand);
        int totalAvailable = inventoryGroups.Sum(g => g.TotalAvailable);
        int pubOut = publishedGroup?.OutOfStockCount ?? 0;
        int pubLow = publishedGroup?.LowStockCount ?? 0;
        int pubHealthy = Math.Max(0, published - pubOut - pubLow);

        var attentionProducts = await inventoryProductsQuery
            .Where(p => p.Status == ProductStatus.Published
                && (p.SellableAvailable <= 0 || p.SellableAvailable <= lowStockThreshold))
            .Select(p => new
            {
                p.Id,
                p.Name,
                p.Sku,
                p.OnHand,
                p.Reserved,
                Available = p.SellableAvailable > 0 ? p.SellableAvailable : 0
            })
            .OrderBy(p => p.Available)
            .ThenBy(p => p.Name)
            .Take(25)
            .Select(p => new MerchantLowStockProductRowDto(
                p.Id,
                p.Name,
                p.Sku,
                p.OnHand,
                p.Reserved,
                p.Available))
            .ToListAsync(cancellationToken);

        var snapshot = new MerchantInventorySnapshotDto(
            totalProducts,
            published,
            draft,
            archived,
            outOfStock,
            lowStock,
            totalReserved,
            totalOnHand,
            totalAvailable,
            lowStockThreshold,
            pubOut,
            pubLow,
            pubHealthy);

        var movementRows = await _dbContext.InventoryAdjustments
            .AsNoTracking()
            .Where(m => m.StoreId == storeId
                        && m.OccurredAtUtc >= range.StartUtc
                        && m.OccurredAtUtc < range.EndUtcExclusive)
            .GroupBy(m => m.OperationType)
            .Select(g => new
            {
                OperationType = g.Key,
                EventCount = g.Count(),
                NetQuantityDelta = g.Sum(x => x.OnHandDelta)
            })
            .OrderBy(x => x.OperationType)
            .ToListAsync(cancellationToken);

        var movementSummary = movementRows
            .Select(m => new MerchantInventoryMovementSummaryRowDto(
                m.OperationType,
                m.EventCount,
                m.NetQuantityDelta))
            .ToList();

        var topAttention = attentionProducts
            .OrderBy(p => p.Available)
            .ThenBy(p => p.Name)
            .Take(25)
            .ToList();

        return new MerchantInventoryReportDto(
            timeZone.Id,
            range.Preset,
            range.FromDate.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
            range.ToDate.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
            snapshot,
            movementSummary,
            topAttention);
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

    private sealed record ResolvedReportRange(
        string Preset,
        DateOnly FromDate,
        DateOnly ToDate,
        DateTimeOffset StartUtc,
        DateTimeOffset EndUtcExclusive,
        DateOnly PreviousFromDate,
        DateOnly PreviousToDate,
        DateTimeOffset PreviousStartUtc);

    private async Task<(
        string CurrencyCode,
        int MinorUnit,
        TimeZoneInfo TimeZone,
        ResolvedReportRange Range,
        bool ComparePrevious)> LoadStoreContextAndResolveRangeAsync(
        Guid storeId,
        MerchantReportQuery query,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);

        var settings = await _dbContext.StoreSettings
            .AsNoTracking()
            .Include(ss => ss.Currency)
            .SingleOrDefaultAsync(ss => ss.StoreId == storeId, cancellationToken)
            ?? throw new InvalidOperationException($"StoreSettings not found for store '{storeId}'.");

        var timeZone = ResolveTimeZone(settings.TimeZoneId);
        var nowLocal = TimeZoneInfo.ConvertTime(_timeProvider.GetUtcNow(), timeZone);
        var todayLocal = DateOnly.FromDateTime(nowLocal.DateTime);
        var range = ResolveRange(query, todayLocal, timeZone);
        var comparePrevious = !string.Equals(query.Compare, "none", StringComparison.OrdinalIgnoreCase);

        return (
            settings.Currency?.Code ?? "JOD",
            settings.Currency?.MinorUnit ?? 3,
            timeZone,
            range,
            comparePrevious);
    }

    private static ResolvedReportRange ResolveRange(
        MerchantReportQuery query,
        DateOnly todayLocal,
        TimeZoneInfo timeZone)
    {
        var preset = (query.Preset ?? "last30").Trim().ToLowerInvariant();
        DateOnly fromDate;
        DateOnly toDate;

        switch (preset)
        {
            case "last7":
                toDate = todayLocal;
                fromDate = todayLocal.AddDays(-6);
                break;
            case "last30":
                toDate = todayLocal;
                fromDate = todayLocal.AddDays(-29);
                break;
            case "last90":
                toDate = todayLocal;
                fromDate = todayLocal.AddDays(-89);
                break;
            case "custom":
                if (!DateOnly.TryParseExact(query.FromDate?.Trim(), "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out fromDate))
                {
                    throw new ArgumentException("FromDate must be a valid YYYY-MM-DD date.", nameof(query.FromDate));
                }
                if (!DateOnly.TryParseExact(query.ToDate?.Trim(), "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out toDate))
                {
                    throw new ArgumentException("ToDate must be a valid YYYY-MM-DD date.", nameof(query.ToDate));
                }
                if (fromDate > toDate)
                {
                    throw new ArgumentException("FromDate must be on or before ToDate.");
                }
                var spanDays = toDate.DayNumber - fromDate.DayNumber + 1;
                if (spanDays > MaxCustomRangeDays)
                {
                    throw new ArgumentException($"Custom report range must not exceed {MaxCustomRangeDays} days.");
                }
                break;
            default:
                throw new ArgumentException($"Unsupported report preset '{query.Preset}'. Allowed: last7, last30, last90, custom.");
        }

        var dayCount = toDate.DayNumber - fromDate.DayNumber + 1;
        var prevToDate = fromDate.AddDays(-1);
        var prevFromDate = prevToDate.AddDays(-(dayCount - 1));

        var startUtc = LocalMidnightToUtc(fromDate, timeZone);
        var endUtcExclusive = LocalMidnightToUtc(toDate.AddDays(1), timeZone);
        var prevStartUtc = LocalMidnightToUtc(prevFromDate, timeZone);

        return new ResolvedReportRange(
            preset,
            fromDate,
            toDate,
            startUtc,
            endUtcExclusive,
            prevFromDate,
            prevToDate,
            prevStartUtc);
    }

    private static DateTimeOffset LocalMidnightToUtc(DateOnly date, TimeZoneInfo timeZone)
    {
        var dt = date.ToDateTime(TimeOnly.MinValue, DateTimeKind.Unspecified);
        if (timeZone.IsInvalidTime(dt))
        {
            dt = dt.AddHours(1);
        }
        var offset = timeZone.GetUtcOffset(dt);
        return new DateTimeOffset(dt, offset).ToUniversalTime();
    }

    private static TimeZoneInfo ResolveTimeZone(string? timeZoneId)
    {
        if (string.IsNullOrWhiteSpace(timeZoneId))
        {
            return TimeZoneInfo.Utc;
        }

        try
        {
            return TimeZoneInfo.FindSystemTimeZoneById(timeZoneId.Trim());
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
}
