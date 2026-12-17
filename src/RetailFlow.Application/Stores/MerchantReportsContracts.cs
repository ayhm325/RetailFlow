using RetailFlow.Domain.Fulfillment;
using RetailFlow.Domain.Inventory;
using RetailFlow.Domain.Orders;

namespace RetailFlow.Application.Stores;

public sealed record MerchantReportQuery(
    string Preset = "last30",
    string? FromDate = null,
    string? ToDate = null,
    string Compare = "previous");

public sealed record MerchantSalesByCategoryRowDto(
    Guid CategoryId,
    string CategoryName,
    int OrderCount,
    int UnitsSold,
    decimal ConfirmedProductSales);

public sealed record MerchantSalesByProductRowDto(
    Guid ProductId,
    string ProductName,
    string? Sku,
    int UnitsSold,
    decimal ConfirmedProductSales);

public sealed record MerchantSalesReportDto(
    string CurrencyCode,
    int MinorUnit,
    string TimeZoneId,
    string Preset,
    string FromDate,
    string ToDate,
    string? PreviousFromDate,
    string? PreviousToDate,
    decimal ConfirmedProductSales,
    decimal? PreviousConfirmedProductSales,
    int ConfirmedOrders,
    int? PreviousConfirmedOrders,
    int UnitsSold,
    int? PreviousUnitsSold,
    decimal AverageOrderValue,
    decimal? PreviousAverageOrderValue,
    IReadOnlyList<DailySalesPointDto> DailySeries,
    IReadOnlyList<MerchantSalesByCategoryRowDto> ByCategory,
    IReadOnlyList<MerchantSalesByProductRowDto> TopProducts);

public sealed record MerchantOrderStatusCountDto(
    OrderStatus OrderStatus,
    int Count,
    decimal OrderTotalSum);

public sealed record MerchantFulfillmentStatusCountDto(
    FulfillmentStatus FulfillmentStatus,
    int Count);

public sealed record MerchantPaymentStatusCountDto(
    PaymentStatus PaymentStatus,
    int Count,
    decimal OrderTotalSum);

public sealed record MerchantFulfillmentModeCountDto(
    FulfillmentMode FulfillmentMode,
    int Count,
    decimal OrderTotalSum);

public sealed record MerchantOrdersBreakdownReportDto(
    string CurrencyCode,
    int MinorUnit,
    string TimeZoneId,
    string Preset,
    string FromDate,
    string ToDate,
    int TotalOrders,
    decimal CodCollectedAmount,
    decimal ConfirmedUnpaidCodExposure,
    decimal PendingAwaitingCodAmount,
    IReadOnlyList<MerchantOrderStatusCountDto> ByOrderStatus,
    IReadOnlyList<MerchantFulfillmentStatusCountDto> ByFulfillmentStatus,
    IReadOnlyList<MerchantPaymentStatusCountDto> ByPaymentStatus,
    IReadOnlyList<MerchantFulfillmentModeCountDto> ByFulfillmentMode);

public sealed record MerchantInventoryMovementSummaryRowDto(
    InventoryAdjustmentOperationType OperationType,
    int EventCount,
    int NetQuantityDelta);

public sealed record MerchantLowStockProductRowDto(
    Guid ProductId,
    string Name,
    string? Sku,
    int OnHand,
    int Reserved,
    int Available);

public sealed record MerchantInventoryReportDto(
    string TimeZoneId,
    string Preset,
    string FromDate,
    string ToDate,
    MerchantInventorySnapshotDto Snapshot,
    IReadOnlyList<MerchantInventoryMovementSummaryRowDto> MovementSummary,
    IReadOnlyList<MerchantLowStockProductRowDto> AttentionProducts);

public interface IMerchantReportsService
{
    Task<MerchantSalesReportDto> GetSalesReportAsync(
        Guid storeId,
        MerchantReportQuery query,
        CancellationToken cancellationToken = default);

    Task<MerchantOrdersBreakdownReportDto> GetOrdersReportAsync(
        Guid storeId,
        MerchantReportQuery query,
        CancellationToken cancellationToken = default);

    Task<MerchantInventoryReportDto> GetInventoryReportAsync(
        Guid storeId,
        MerchantReportQuery query,
        CancellationToken cancellationToken = default);
}
