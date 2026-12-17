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
    string? DecisionNote,
    int? ObservedOnHand = null,
    int? ObservedReserved = null,
    DateTimeOffset? CountObservedAtUtc = null,
    bool HasActiveLease = false,
    Guid? LeaseOwnerUserId = null,
    DateTimeOffset? LeaseExpiresAtUtc = null,
    VarianceReasonCode? VarianceReasonCode = null,
    Guid? ReconciledByUserId = null,
    DateTimeOffset? ReconciledAtUtc = null);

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
    string Version,
    int TotalEligibleItems = 0,
    int IncludedItems = 0,
    int ExcludedItems = 0,
    Guid? NextCursorInventoryItemId = null);

public sealed record PagedStockCountsResponse(
    IReadOnlyList<StockCountSessionDto> Items,
    int TotalCount,
    int Page,
    int PageSize,
    int TotalPages);

public sealed record CreateStockCountCommand(
    string? CountReference,
    string? Note,
    IReadOnlyList<Guid>? ProductIds,
    Guid? AfterInventoryItemId = null);

public sealed record SubmitLineCountCommand(
    int CountedOnHand,
    VarianceReasonCode? ReasonCode = null,
    string? Note = null);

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

    Task<StockCountSessionDto?> CancelSessionAsync(
        Guid storeId,
        Guid actorUserId,
        Guid sessionId,
        IfMatchPrecondition ifMatch,
        CancellationToken cancellationToken = default);

    Task<StockCountSessionDto?> BeginLineCountAsync(
        Guid storeId,
        Guid actorUserId,
        Guid sessionId,
        Guid lineId,
        IfMatchPrecondition ifMatch,
        CancellationToken cancellationToken = default);

    Task<StockCountSessionDto?> RenewLineCountAsync(
        Guid storeId,
        Guid actorUserId,
        Guid sessionId,
        Guid lineId,
        IfMatchPrecondition ifMatch,
        CancellationToken cancellationToken = default);

    Task<StockCountSessionDto?> SubmitLineCountAsync(
        Guid storeId,
        Guid actorUserId,
        Guid sessionId,
        Guid lineId,
        SubmitLineCountCommand command,
        IfMatchPrecondition ifMatch,
        CancellationToken cancellationToken = default);

    Task<StockCountSessionDto?> CancelLineCountAsync(
        Guid storeId,
        Guid actorUserId,
        Guid sessionId,
        Guid lineId,
        IfMatchPrecondition ifMatch,
        CancellationToken cancellationToken = default);
}
