using RetailFlow.Application.Orders;
using RetailFlow.Domain.Orders;

namespace RetailFlow.Api.Merchant;

public static partial class MerchantEndpoints
{
    public sealed record SetInventoryRequest(int OnHand);
    public sealed record RejectOrderRequest(string? Reason);
    public sealed record AdvanceFulfillmentRequest(
        FulfillmentStatus NextStatus,
        DeliveryFailureReasonCode? FailureReasonCode = null,
        string? FailureNote = null);
    public sealed record ResolveDeliveryCorrectionRequest(string? ResolutionNote);
    public sealed record RetryDeliveryRequest(string? Note = null);
    public sealed record CancelMerchantOrderRequest(string? Reason);
    public sealed record OrderItemDispositionRequest(Guid OrderItemId, ReturnDisposition Disposition, string? Note = null);
    public sealed record ResolveInventoryDispositionRequest(Guid FulfillmentAttemptId, IReadOnlyList<OrderItemDispositionRequest>? Items);
    public sealed record MerchantCustomerSearchRequest(
        string? Query = null,
        bool? HasOrders = null,
        bool? IsActive = null,
        int Page = 1,
        int PageSize = 20);
    public sealed record MerchantOrderSearchRequest(
        OrderStatus? OrderStatus = null,
        FulfillmentStatus? FulfillmentStatus = null,
        PaymentStatus? PaymentStatus = null,
        FulfillmentMode? FulfillmentMode = null,
        string? Query = null,
        DateTimeOffset? FromUtc = null,
        DateTimeOffset? ToUtc = null,
        bool? HasPendingDisposition = null,
        int Page = 1,
        int PageSize = 20,
        string? SortBy = null,
        string? SortDir = null);
    public sealed record CreateSavedOrderViewRequest(
        string Name,
        MerchantSavedOrderViewDefinitionDto Definition,
        bool IsDefault = false);
    public sealed record UpdateSavedOrderViewRequest(
        string? Name = null,
        MerchantSavedOrderViewDefinitionDto? Definition = null);
    public sealed record SetSavedOrderViewDefaultRequest(bool IsDefault);
}
