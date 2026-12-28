using RetailFlow.Application.Stores;

namespace RetailFlow.Infrastructure.Stores;

public sealed partial class MerchantOverviewService
{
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

        var currentMap = currentBuckets.ToDictionary(b => b, _ => (Sales: 0m, Orders: 0, Units: 0));
        var previousMap = previousBuckets.ToDictionary(b => b, _ => (Sales: 0m, Orders: 0, Units: 0));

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
                        b.Orders + row.Orders,
                        b.Units + row.Units);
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
                        b.Orders + row.Orders,
                        b.Units + row.Units);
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
            .Select(k => new DailySalesPointDto(k.ToString("yyyy-MM-dd"), currentMap[k].Sales, currentMap[k].Orders, currentMap[k].Units))
            .ToList();

        var previousSeries = previousBuckets
            .Select(k => new DailySalesPointDto(k.ToString("yyyy-MM-dd"), previousMap[k].Sales, previousMap[k].Orders, previousMap[k].Units))
            .ToList();

        return (kpis, legacy, currentSeries, previousSeries);
    }

    private static decimal? ComputeTrendPercent(decimal current, decimal previous)
    {
        if (previous <= 0m)
        {
            return null;
        }

        return Math.Round(((current - previous) / previous) * 100m, 1, MidpointRounding.AwayFromZero);
    }
}
