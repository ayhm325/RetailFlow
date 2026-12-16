using RetailFlow.Application.Common;
using RetailFlow.Domain.Inventory;

namespace RetailFlow.Application.Inventory;

public sealed record StockCountLineDto(
    Guid Id,
    Guid ProductId,
    Guid? VariantId,
    string ProductName,
    string? Sku,
    int SnapshotOnHand,
    int SnapshotReserved,
    int? CountedOnHand,
    int? VarianceAtCount,
    int? LiveOnHandAtReconciliation,
    int? AppliedAdjustmentDelta,
    Guid? InventoryAdjustmentId,
    StockCountLineStatus LineStatus,
    string? DecisionNote);

public sealed record StockCountSessionDto(
    Guid Id,
    string CountReference,
    StockCountStatus Status,
    string? Note,
    Guid CreatedByUserId,
    DateTimeOffset CreatedAtUtc,
    Guid? CompletedByUserId,
    DateTimeOffset? CompletedAtUtc,
    IReadOnlyList<StockCountLineDto> Lines,
    string Version);

public sealed record PagedStockCountsResponse(
    IReadOnlyList<StockCountSessionDto> Items,
    int TotalCount,
    int Page,
    int PageSize,
    int TotalPages);

public sealed record CreateStockCountCommand(
    string? CountReference,
    string? Note,
    IReadOnlyList<Guid>? ProductIds);

public sealed record SubmitStockCountQuantitiesCommand(
    IReadOnlyList<StockCountQuantityInput> Items);

public sealed record StockCountQuantityInput(Guid LineId, int CountedOnHand);

public sealed record ReconcileStockCountLineInput(Guid LineId, bool Approve, string? Note);

public sealed record ReconcileStockCountCommand(
    IReadOnlyList<ReconcileStockCountLineInput> Decisions);

public interface IStockCountService
{
    Task<PagedStockCountsResponse> GetSessionsAsync(
        Guid storeId,
        int page,
        int pageSize,
        CancellationToken cancellationToken = default);

    Task<StockCountSessionDto?> GetSessionByIdAsync(
        Guid storeId,
        Guid sessionId,
        CancellationToken cancellationToken = default);

    Task<StockCountSessionDto> CreateSessionAsync(
        Guid storeId,
        Guid actorUserId,
        CreateStockCountCommand command,
        CancellationToken cancellationToken = default);

    Task<StockCountSessionDto?> SubmitCountsAsync(
        Guid storeId,
        Guid sessionId,
        SubmitStockCountQuantitiesCommand command,
        IfMatchPrecondition ifMatch,
        CancellationToken cancellationToken = default);

    Task<StockCountSessionDto?> ReconcileAndCompleteAsync(
        Guid storeId,
        Guid actorUserId,
        Guid sessionId,
        ReconcileStockCountCommand command,
        IfMatchPrecondition ifMatch,
        CancellationToken cancellationToken = default);
}
