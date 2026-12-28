using RetailFlow.Application.Orders;

namespace RetailFlow.Application.Stores;

public sealed record MerchantOverviewQuery(
    string Preset = "last30",
    DateOnly? FromDate = null,
    DateOnly? ToDate = null,
    string Compare = "previous_period",
    string TopProductsSort = "units");

public sealed record MerchantPeriodMetadataDto(
    string Preset,
    DateOnly FromDate,
    DateOnly ToDate,
    int TotalDays,
    DateTimeOffset StartUtc,
    DateTimeOffset EndUtcExclusive,
    string CompareMode,
    DateOnly? PreviousFromDate,
    DateOnly? PreviousToDate,
    string ChartInterval);

public sealed record MerchantSalesKpisDto(
    decimal ConfirmedProductSales,
    decimal? PreviousConfirmedProductSales,
    decimal? ConfirmedProductSalesTrendPercent,
    bool HasProductSalesBaseline,
    int ConfirmedOrders,
    int? PreviousConfirmedOrders,
    decimal? ConfirmedOrdersTrendPercent,
    bool HasOrdersBaseline,
    decimal AverageOrderValue,
    decimal? PreviousAverageOrderValue,
    decimal? AverageOrderValueTrendPercent,
    bool HasAovBaseline,
    int UnitsInConfirmedOrders,
    int? PreviousUnitsInConfirmedOrders,
    decimal? UnitsTrendPercent,
    bool HasUnitsBaseline,
    int CurrencyMinorUnit);

public sealed record MerchantOperationalSnapshotDto(
    int TotalOrders,
    int PendingCount,
    int ConfirmedUnfulfilledCount,
    int PreparingCount,
    int OutForDeliveryCount,
    int ReadyForPickupCount,
    int DeliveredAwaitingCodCount,
    int PickedUpAwaitingCodCount,
    int FailedDeliveryCount,
    int CompletedCount,
    int CancelledCount,
    int RejectedCount);

public sealed record CommercialOrderLifecycleCountsDto(
    int Pending,
    int Confirmed,
    int Completed,
    int Rejected,
    int Cancelled);

public sealed record FulfillmentPipelineCountsDto(
    int Unfulfilled,
    int Preparing,
    int OutForDelivery,
    int ReadyForPickup,
    int Delivered,
    int PickedUp,
    int Failed,
    int Cancelled);

public sealed record PaymentCollectionCountsDto(
    int Pending,
    int Collected,
    int Voided);

public sealed record MerchantOrderPipelineDto(
    CommercialOrderLifecycleCountsDto Commercial,
    FulfillmentPipelineCountsDto Fulfillment,
    PaymentCollectionCountsDto Payment);

public sealed record MerchantCodOperationalSnapshotDto(
    decimal ConfirmedUnpaidCodExposure,
    int AwaitingCodOrderCount,
    decimal AwaitingCodOrderTotal,
    int CollectedOrderCount,
    decimal CollectedTotal,
    int PeriodCollectedOrderCount = 0,
    decimal PeriodCollectedTotal = 0m);

public sealed record MerchantInventorySnapshotDto(
    int TotalProducts,
    int PublishedProducts,
    int DraftProducts,
    int ArchivedProducts,
    int OutOfStockCount,
    int LowStockCount,
    int TotalReservedUnits,
    int TotalOnHandUnits = 0,
    int TotalAvailableUnits = 0,
    int LowStockThreshold = 5,
    int PublishedOutOfStockCount = 0,
    int PublishedLowStockCount = 0,
    int PublishedHealthyCount = 0);

public sealed record MerchantStoreDirectorySnapshotDto(
    int ActiveCategoriesCount,
    int TotalCategoriesCount,
    int ActiveBrandsCount,
    int EnabledDeliveryZonesCount,
    int TotalDeliveryZonesCount,
    int RegisteredCustomersCount);

public sealed record MerchantPeriodMetricsDto(
    decimal PeriodSalesAmount,
    decimal PreviousPeriodSalesAmount,
    decimal? SalesTrendPercent,
    int PeriodOrdersCount,
    int PreviousPeriodOrdersCount,
    decimal? OrdersTrendPercent,
    decimal ConfirmedUnpaidCodExposure);

public sealed record DailySalesPointDto(
    string Date,
    decimal SalesAmount,
    int OrdersCount,
    int UnitsCount = 0);

public sealed record TopSellingProductDto(
    Guid ProductId,
    string ProductName,
    string? Sku,
    int UnitsSold,
    decimal Revenue,
    string? PrimaryImageUrl,
    int AvailableStock = 0,
    bool IsArchived = false);

public sealed record MerchantActionCenterItemDto(
    string Id,
    string QueueType,
    string Severity,
    int PriorityRank,
    int AffectedCount,
    DateTimeOffset? OldestOccurredAtUtc,
    int? OldestAgeMinutes,
    string? OldestOrderNumber,
    Guid? OldestOrderId,
    string? Reason,
    decimal? OutstandingAmount,
    bool? RequiresAddressCorrection,
    int? AttemptsUsed,
    int? MaxAttempts,
    DateTimeOffset? ReservationExpiresAtUtc,
    string TargetRoute);

public sealed record MerchantStockMovementSummaryDto(
    Guid Id,
    Guid ProductId,
    string ProductName,
    string? Sku,
    int OperationType,
    int OnHandDelta,
    int ReservedDelta,
    int? ReasonCode,
    string? Note,
    Guid? OrderId,
    string? OrderNumber,
    DateTimeOffset OccurredAtUtc,
    Guid? VariantId = null,
    string? VariantSku = null,
    string? VariantSummary = null);

public sealed record MerchantOverviewSummaryDto(
    string CurrencyCode,
    string TimeZoneId,
    int PeriodDays,
    DateTimeOffset GeneratedAtUtc,
    MerchantOperationalSnapshotDto Operational,
    MerchantInventorySnapshotDto Inventory,
    MerchantStoreDirectorySnapshotDto Directory,
    MerchantPeriodMetricsDto PeriodMetrics,
    IReadOnlyList<DailySalesPointDto> SalesSeries,
    IReadOnlyList<TopSellingProductDto> TopProducts,
    IReadOnlyList<OrderDto> RecentOrders,
    MerchantPeriodMetadataDto? PeriodMetadata = null,
    MerchantSalesKpisDto? SalesKpis = null,
    IReadOnlyList<DailySalesPointDto>? PreviousSalesSeries = null,
    MerchantOrderPipelineDto? OrderPipeline = null,
    MerchantCodOperationalSnapshotDto? CodSnapshot = null,
    IReadOnlyList<MerchantActionCenterItemDto>? ActionCenter = null,
    IReadOnlyList<MerchantStockMovementSummaryDto>? RecentStockMovements = null);

public interface IMerchantOverviewService
{
    Task<MerchantOverviewSummaryDto> GetOverviewSummaryAsync(
        Guid storeId,
        int days = 30,
        CancellationToken cancellationToken = default);

    Task<MerchantOverviewSummaryDto> GetOverviewSummaryAsync(
        Guid storeId,
        MerchantOverviewQuery query,
        CancellationToken cancellationToken = default);
}
