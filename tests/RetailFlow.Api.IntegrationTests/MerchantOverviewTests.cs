using RetailFlow.Application.Stores;
using RetailFlow.Domain.Orders;
using RetailFlow.Infrastructure.Stores;
using Xunit;

namespace RetailFlow.Api.IntegrationTests;

public sealed class MerchantOverviewCalculationTests
{
    [Fact]
    public void ResolveDateRange_Handles_Presets_Month_Year_And_ChartIntervals()
    {
        var tz = TimeZoneInfo.Utc;
        var today = new DateOnly(2026, 1, 2); // crosses year boundary for last7/last30

        var rToday = MerchantOverviewService.ResolveDateRange(new MerchantOverviewQuery("today"), today, tz);
        Assert.Equal(today, rToday.FromDate);
        Assert.Equal(today, rToday.ToDate);
        Assert.Equal(1, rToday.TotalDays);
        Assert.Equal("daily", rToday.ChartInterval);

        var rYesterday = MerchantOverviewService.ResolveDateRange(new MerchantOverviewQuery("yesterday"), today, tz);
        Assert.Equal(new DateOnly(2026, 1, 1), rYesterday.FromDate);
        Assert.Equal(new DateOnly(2026, 1, 1), rYesterday.ToDate);

        var rLast7 = MerchantOverviewService.ResolveDateRange(new MerchantOverviewQuery("last7"), today, tz);
        Assert.Equal(new DateOnly(2025, 12, 27), rLast7.FromDate);
        Assert.Equal(today, rLast7.ToDate);
        Assert.Equal(7, rLast7.TotalDays);
        Assert.Equal(new DateOnly(2025, 12, 20), rLast7.PreviousFromDate);
        Assert.Equal(new DateOnly(2025, 12, 26), rLast7.PreviousToDate);

        var rWeekly = MerchantOverviewService.ResolveDateRange(
            new MerchantOverviewQuery("custom", new DateOnly(2026, 1, 1), new DateOnly(2026, 6, 30)),
            today,
            tz);
        Assert.Equal("weekly", rWeekly.ChartInterval);

        var rMonthly = MerchantOverviewService.ResolveDateRange(
            new MerchantOverviewQuery("custom", new DateOnly(2025, 1, 1), new DateOnly(2026, 6, 30)),
            today,
            tz);
        Assert.Equal("monthly", rMonthly.ChartInterval);
    }

    [Fact]
    public void ToUtcStartOfDay_Handles_Dst_SpringForward_And_FallBack_Deterministically()
    {
        // America/New_York springs forward on 2026-03-08 (2:00 AM -> 3:00 AM) and falls back on 2026-11-01
        var ny = MerchantOverviewService.ResolveTimeZone("America/New_York");
        var spring = MerchantOverviewService.ToUtcStartOfDay(new DateOnly(2026, 3, 8), ny);
        var fall = MerchantOverviewService.ToUtcStartOfDay(new DateOnly(2026, 11, 1), ny);

        Assert.Equal(TimeSpan.Zero, spring.Offset);
        Assert.Equal(TimeSpan.Zero, fall.Offset);
        Assert.True(fall > spring);
    }

    [Fact]
    public void BuildSalesAnalytics_Computes_Consistent_Kpis_And_Zero_Baseline_Behavior()
    {
        var tz = TimeZoneInfo.Utc;
        var today = new DateOnly(2026, 12, 15);
        var range = MerchantOverviewService.ResolveDateRange(new MerchantOverviewQuery("last7"), today, tz);

        var rows = new List<(DateTimeOffset, decimal, int)>
        {
            (new DateTimeOffset(2026, 12, 14, 10, 0, 0, TimeSpan.Zero), 100.000m, 2),
            (new DateTimeOffset(2026, 12, 15, 12, 0, 0, TimeSpan.Zero), 50.000m, 1),
        };

        var (kpis, _, series, prevSeries) = MerchantOverviewService.BuildSalesAnalytics(
            rows,
            range,
            comparePrevious: true,
            tz,
            minorUnit: 3,
            confirmedUnpaidCodExposure: 150.000m);

        Assert.Equal(150.000m, kpis.ConfirmedProductSales);
        Assert.Equal(2, kpis.ConfirmedOrders);
        Assert.Equal(75.000m, kpis.AverageOrderValue);
        Assert.Equal(3, kpis.UnitsInConfirmedOrders);
        Assert.False(kpis.HasProductSalesBaseline);
        Assert.Null(kpis.ConfirmedProductSalesTrendPercent);
        Assert.Equal(7, series.Count);
        Assert.Equal(7, prevSeries.Count);
    }

    [Fact]
    public void BuildSalesAnalytics_Returns_Zero_Aov_When_Denominator_Is_Zero()
    {
        var tz = TimeZoneInfo.Utc;
        var today = new DateOnly(2026, 12, 15);
        var range = MerchantOverviewService.ResolveDateRange(new MerchantOverviewQuery("last7"), today, tz);

        var (kpis, _, _, _) = MerchantOverviewService.BuildSalesAnalytics(
            [],
            range,
            comparePrevious: false,
            tz,
            minorUnit: 3,
            confirmedUnpaidCodExposure: 0m);

        Assert.Equal(0m, kpis.ConfirmedProductSales);
        Assert.Equal(0, kpis.ConfirmedOrders);
        Assert.Equal(0m, kpis.AverageOrderValue);
        Assert.Equal(0, kpis.UnitsInConfirmedOrders);
        Assert.Null(kpis.PreviousConfirmedProductSales);
    }

    [Fact]
    public void BuildOrderSnapshots_Partitions_Three_Independent_Dimensions()
    {
        var rows = new[]
        {
            (OrderStatus.Pending, FulfillmentStatus.Unfulfilled, PaymentStatus.Pending, 2, 40m),
            (OrderStatus.Confirmed, FulfillmentStatus.Preparing, PaymentStatus.Pending, 3, 90m),
            (OrderStatus.Confirmed, FulfillmentStatus.Delivered, PaymentStatus.Pending, 1, 25m),
            (OrderStatus.Completed, FulfillmentStatus.Delivered, PaymentStatus.Collected, 4, 200m),
            (OrderStatus.Cancelled, FulfillmentStatus.Cancelled, PaymentStatus.Voided, 1, 15m),
        };

        var (op, pipeline, cod) = MerchantOverviewService.BuildOrderSnapshots(rows);

        Assert.Equal(11, op.TotalOrders);
        Assert.Equal(2, pipeline.Commercial.Pending);
        Assert.Equal(4, pipeline.Commercial.Confirmed);
        Assert.Equal(4, pipeline.Commercial.Completed);
        Assert.Equal(1, pipeline.Commercial.Cancelled);
        Assert.Equal(5, pipeline.Fulfillment.Delivered);
        Assert.Equal(6, pipeline.Payment.Pending);
        Assert.Equal(4, pipeline.Payment.Collected);
        Assert.Equal(1, pipeline.Payment.Voided);
        Assert.Equal(115m, cod.ConfirmedUnpaidCodExposure);
        Assert.Equal(1, cod.AwaitingCodOrderCount);
        Assert.Equal(25m, cod.AwaitingCodOrderTotal);
        Assert.Equal(4, cod.CollectedOrderCount);
        Assert.Equal(200m, cod.CollectedTotal);
    }
}
