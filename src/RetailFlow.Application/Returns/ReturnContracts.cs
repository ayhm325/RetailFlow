using RetailFlow.Application.Common;
using RetailFlow.Domain.Returns;

namespace RetailFlow.Application.Returns;

public sealed record RestockTargetVariantDto(
    Guid VariantId,
    string? Sku,
    string OptionSummary);

public sealed record CustomerReturnItemDto(
    Guid Id,
    Guid OrderItemId,
    Guid ProductId,
    Guid? VariantId,
    string ProductName,
    decimal UnitPrice,
    int Quantity,
    ReturnItemDisposition Disposition,
    Guid? RestockedVariantId = null,
    bool RequiresRestockTarget = false,
    IReadOnlyList<RestockTargetVariantDto>? AvailableRestockTargets = null);

public sealed record CustomerReturnDto(
    Guid Id,
    Guid OrderId,
    string OrderNumber,
    Guid CustomerId,
    string ReturnNumber,
    ReturnRequestStatus Status,
    string Reason,
    string? RejectionReason,
    string CurrencyCode,
    decimal EligibleRefundAmount,
    ReturnRefundStatus RefundStatus,
    string? RefundReference,
    DateTimeOffset CreatedAtUtc,
    DateTimeOffset UpdatedAtUtc,
    DateTimeOffset? CompletedAtUtc,
    IReadOnlyList<CustomerReturnItemDto> Items,
    string Version);

public sealed record PagedCustomerReturnsResponse(
    IReadOnlyList<CustomerReturnDto> Items,
    int TotalCount,
    int Page,
    int PageSize,
    int TotalPages);

public sealed record CreateReturnItemInput(Guid OrderItemId, int Quantity);

public sealed record CreateCustomerReturnCommand(
    Guid OrderId,
    string Reason,
    IReadOnlyList<CreateReturnItemInput> Items);

public sealed record RejectReturnCommand(string Reason);

public sealed record InspectReturnItemInput(
    Guid ReturnItemId,
    ReturnItemDisposition Disposition,
    Guid? TargetVariantId = null);

public sealed record InspectReturnCommand(IReadOnlyList<InspectReturnItemInput> Items);

public sealed record RecordManualCodRefundCommand(string RefundReference, string IdempotencyKey);

public interface ICustomerReturnService
{
    Task<PagedCustomerReturnsResponse> GetReturnsAsync(
        Guid storeId,
        ReturnRequestStatus? status,
        int page,
        int pageSize,
        CancellationToken cancellationToken = default);

    Task<CustomerReturnDto?> GetReturnByIdAsync(
        Guid storeId,
        Guid returnId,
        CancellationToken cancellationToken = default);

    Task<CustomerReturnDto> CreateReturnAsync(
        Guid storeId,
        CreateCustomerReturnCommand command,
        string idempotencyKey,
        CancellationToken cancellationToken = default);

    Task<CustomerReturnDto?> ApproveAsync(
        Guid storeId,
        Guid returnId,
        IfMatchPrecondition ifMatch,
        CancellationToken cancellationToken = default);

    Task<CustomerReturnDto?> RejectAsync(
        Guid storeId,
        Guid returnId,
        RejectReturnCommand command,
        IfMatchPrecondition ifMatch,
        CancellationToken cancellationToken = default);

    Task<CustomerReturnDto?> MarkReceivedAsync(
        Guid storeId,
        Guid returnId,
        IfMatchPrecondition ifMatch,
        CancellationToken cancellationToken = default);

    Task<CustomerReturnDto?> InspectAsync(
        Guid storeId,
        Guid actorUserId,
        Guid returnId,
        InspectReturnCommand command,
        IfMatchPrecondition ifMatch,
        CancellationToken cancellationToken = default);

    Task<CustomerReturnDto?> RecordManualCodRefundAsync(
        Guid storeId,
        Guid actorUserId,
        Guid returnId,
        RecordManualCodRefundCommand command,
        IfMatchPrecondition ifMatch,
        CancellationToken cancellationToken = default);
}
