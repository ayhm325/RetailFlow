using RetailFlow.Application.Common;
using RetailFlow.Domain.Finance;

namespace RetailFlow.Application.Finance;

public sealed record FinancialOverviewDto(
    string CurrencyCode,
    int MinorUnit,
    decimal ExpectedCodUncollectedAmount,
    decimal TotalLedgerCollectedAmount,
    decimal UnsettledCollectedAmount,
    decimal TotalSettledAmount,
    decimal NetVarianceAmount,
    int OpenSessionsCount,
    int DiscrepancySessionsCount);

public sealed record CodLedgerEntryDto(
    Guid Id,
    Guid OrderId,
    string OrderNumber,
    CodLedgerEntryType EntryType,
    decimal ExpectedAmount,
    decimal CollectedAmount,
    string CurrencyCode,
    string CollectionReference,
    Guid? ParentEntryId,
    Guid? CashSessionId,
    Guid ActorUserId,
    string? Reason,
    DateTimeOffset OccurredAtUtc);

public sealed record PagedCodLedgerResponse(
    IReadOnlyList<CodLedgerEntryDto> Items,
    int TotalCount,
    int Page,
    int PageSize,
    int TotalPages);

public sealed record RecordCodAdjustmentCommand(
    Guid OrderId,
    Guid? ParentEntryId,
    CodLedgerEntryType EntryType,
    decimal AmountDelta,
    string Reason,
    string? IdempotencyKey = null);

public sealed record CashReconciliationSessionDto(
    Guid Id,
    string SessionReference,
    CashSessionStatus Status,
    string CurrencyCode,
    decimal ExpectedAmount,
    decimal CountedRemittedAmount,
    decimal VarianceAmount,
    string? VarianceReason,
    Guid OpenedByUserId,
    DateTimeOffset OpenedAtUtc,
    Guid? ClosedByUserId,
    DateTimeOffset? ClosedAtUtc,
    int AttachedEntriesCount,
    string Version);

public sealed record PagedCashSessionsResponse(
    IReadOnlyList<CashReconciliationSessionDto> Items,
    int TotalCount,
    int Page,
    int PageSize,
    int TotalPages);

public sealed record OpenCashSessionCommand(
    string? SessionReference,
    IReadOnlyList<Guid>? LedgerEntryIds);

public sealed record CloseCashSessionCommand(
    decimal CountedRemittedAmount,
    string? VarianceReason);

public interface IFinancialOperationsService
{
    Task<FinancialOverviewDto> GetOverviewAsync(Guid storeId, CancellationToken cancellationToken = default);

    Task<PagedCodLedgerResponse> GetLedgerAsync(
        Guid storeId,
        Guid? orderId,
        int page,
        int pageSize,
        CancellationToken cancellationToken = default);

    Task<CodLedgerEntryDto> RecordAdjustmentAsync(
        Guid storeId,
        Guid actorUserId,
        RecordCodAdjustmentCommand command,
        CancellationToken cancellationToken = default);

    Task<PagedCashSessionsResponse> GetSessionsAsync(
        Guid storeId,
        int page,
        int pageSize,
        CancellationToken cancellationToken = default);

    Task<CashReconciliationSessionDto?> GetSessionByIdAsync(
        Guid storeId,
        Guid sessionId,
        CancellationToken cancellationToken = default);

    Task<CashReconciliationSessionDto> OpenSessionAsync(
        Guid storeId,
        Guid actorUserId,
        OpenCashSessionCommand command,
        CancellationToken cancellationToken = default);

    Task<CashReconciliationSessionDto?> CloseSessionAsync(
        Guid storeId,
        Guid actorUserId,
        Guid sessionId,
        CloseCashSessionCommand command,
        IfMatchPrecondition ifMatch,
        CancellationToken cancellationToken = default);
}
