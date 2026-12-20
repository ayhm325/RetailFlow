using RetailFlow.Application.Common;
using RetailFlow.Domain.Orders;

namespace RetailFlow.Application.Orders;

public sealed record CartItemDto(
    Guid ProductId,
    string ProductName,
    string? Sku,
    decimal UnitPrice,
    int Quantity,
    decimal LineTotal,
    bool IsAvailable,
    Guid? VariantId = null,
    string? VariantSummary = null);

public sealed record CartDto(
    Guid StoreId,
    Guid CustomerId,
    string CurrencyCode,
    decimal Subtotal,
    IReadOnlyList<CartItemDto> Items,
    string Version = "");

public sealed record UpsertCartItemCommand(Guid ProductId, int Quantity, Guid? VariantId = null);

public sealed record CheckoutCommand(
    FulfillmentMode FulfillmentMode,
    Guid? DeliveryZoneId,
    string? DeliveryAddress,
    string? CustomerPhone = null);

public enum CheckoutOutcomeStatus
{
    Created = 1,
    Replayed = 2,
    ConcurrentInFlight = 3,
    PayloadMismatch = 4,
    ValidationFailed = 5,
    BusinessRuleFailed = 6,
    ConcurrencyConflict = 7
}

public sealed record CheckoutResult(
    CheckoutOutcomeStatus Status,
    OrderDto? Order,
    string? ErrorDetail = null);

public enum CheckoutResolutionStatus
{
    Completed = 1,
    InProgress = 2,
    DefinitivelyNotCommitted = 3,
    Unresolved = 4,
    SafeToRetrySameOperation = 5
}

public sealed record ResolveCheckoutCommand(string IdempotencyKey);

public sealed record CheckoutResolutionResult(
    CheckoutResolutionStatus Status,
    OrderDto? Order = null,
    string? Detail = null);

public sealed record OrderItemDto(
    Guid ProductId,
    string ProductName,
    string? Sku,
    decimal UnitPrice,
    int Quantity,
    decimal LineTotal,
    InventoryReservationStatus ReservationStatus = InventoryReservationStatus.Active,
    Guid OrderItemId = default,
    Guid? VariantId = null,
    string? VariantSummary = null);

public sealed record FulfillmentAttemptItemDto(
    Guid Id,
    Guid OrderItemId,
    Guid ProductId,
    int Quantity,
    ReturnDisposition ReturnDisposition,
    DateTimeOffset? ReturnedAtUtc,
    DateTimeOffset? ResolvedAtUtc,
    Guid? ResolvedByUserId,
    string? ResolutionNote);

public sealed record FulfillmentAttemptDto(
    Guid Id,
    int? AttemptNumber,
    FulfillmentAttemptStatus Status,
    bool IsActive,
    DateTimeOffset PreparedAtUtc,
    DateTimeOffset? DispatchedAtUtc,
    DateTimeOffset? DeliveredAtUtc,
    DateTimeOffset? FailedAtUtc,
    DateTimeOffset? CancelledAtUtc,
    DeliveryFailureReasonCode? FailureReasonCode,
    DeliveryFailureCategory? FailureCategory,
    string? FailureNote,
    DateTimeOffset? ResolvedAtUtc,
    Guid? ResolvedByUserId,
    string? ResolutionNote,
    IReadOnlyList<FulfillmentAttemptItemDto> Items);

public sealed record OrderStatusHistoryDto(
    Guid Id,
    string ActorRole,
    string? ActorDisplayName,
    OrderStatus? FromOrderStatus,
    OrderStatus ToOrderStatus,
    FulfillmentStatus? FromFulfillmentStatus,
    FulfillmentStatus ToFulfillmentStatus,
    string? Note,
    DateTimeOffset OccurredAtUtc);

public sealed record OrderDto(
    Guid Id,
    Guid StoreId,
    Guid CustomerId,
    string OrderNumber,
    FulfillmentMode FulfillmentMode,
    OrderStatus OrderStatus,
    FulfillmentStatus FulfillmentStatus,
    PaymentStatus PaymentStatus,
    string CurrencyCode,
    decimal Subtotal,
    decimal DeliveryFee,
    decimal Total,
    Guid? DeliveryZoneId,
    string? DeliveryZoneName,
    string? DeliveryAddress,
    string? CancellationReason,
    DateTimeOffset CreatedAtUtc,
    DateTimeOffset ReservationExpiresAtUtc,
    IReadOnlyList<OrderItemDto> Items,
    OrderReservationSummary ReservationSummary = OrderReservationSummary.Active,
    string Version = "",
    IReadOnlyList<FulfillmentAttemptDto>? FulfillmentAttempts = null,
    string? CustomerPhone = null,
    string? CustomerDisplayName = null,
    IReadOnlyList<OrderStatusHistoryDto>? History = null);


public sealed record PublicOrderTrackingHistoryDto(
    OrderStatus? FromOrderStatus,
    OrderStatus ToOrderStatus,
    FulfillmentStatus? FromFulfillmentStatus,
    FulfillmentStatus ToFulfillmentStatus,
    DateTimeOffset OccurredAtUtc);

public sealed record PublicFulfillmentAttemptTrackingDto(
    int? AttemptNumber,
    FulfillmentAttemptStatus Status,
    DateTimeOffset PreparedAtUtc,
    DateTimeOffset? DispatchedAtUtc,
    DateTimeOffset? DeliveredAtUtc,
    DateTimeOffset? FailedAtUtc);

/// <summary>Minimal order state exposed by order-number/phone verification. Never contains customer PII or delivery address.</summary>
public sealed record PublicOrderTrackingDto(
    string OrderNumber,
    FulfillmentMode FulfillmentMode,
    OrderStatus OrderStatus,
    FulfillmentStatus FulfillmentStatus,
    PaymentStatus PaymentStatus,
    string CurrencyCode,
    decimal Total,
    DateTimeOffset CreatedAtUtc,
    IReadOnlyList<PublicOrderTrackingHistoryDto> StatusHistory,
    IReadOnlyList<PublicFulfillmentAttemptTrackingDto> DeliveryAttempts);

public sealed record OrderItemDispositionCommand(
    Guid OrderItemId,
    ReturnDisposition Disposition,
    string? Note);

public sealed class OrderPreconditionException : Exception
{
    public bool IsMissingPrecondition { get; }

    public OrderPreconditionException(string message, bool isMissingPrecondition, Exception? innerException = null)
        : base(message, innerException)
    {
        IsMissingPrecondition = isMissingPrecondition;
    }
}

public sealed class OrderIdempotencyPayloadMismatchException : IdempotencyPayloadMismatchException
{
    public OrderIdempotencyPayloadMismatchException(string message)
        : base(message)
    {
    }
}

public sealed class CartConcurrencyConflictException : Exception
{
    public bool IsPreconditionFailed { get; }

    public CartConcurrencyConflictException(string message, bool isPreconditionFailed, Exception? innerException = null)
        : base(message, innerException)
    {
        IsPreconditionFailed = isPreconditionFailed;
    }
}

public interface ICartService
{
    Task<CartDto> GetCartAsync(Guid storeId, Guid customerId, CancellationToken cancellationToken);
    Task<CartDto> UpsertItemAsync(Guid storeId, Guid customerId, UpsertCartItemCommand command, CancellationToken cancellationToken, IfMatchPrecondition? ifMatch = null);
    Task<CartDto> AddItemAsync(Guid storeId, Guid customerId, UpsertCartItemCommand command, Guid operationId, CancellationToken cancellationToken, IfMatchPrecondition? ifMatch = null);
    Task<CartDto> RemoveItemAsync(Guid storeId, Guid customerId, Guid productId, CancellationToken cancellationToken, IfMatchPrecondition? ifMatch = null, Guid? variantId = null);
    Task ClearCartAsync(Guid storeId, Guid customerId, CancellationToken cancellationToken, IfMatchPrecondition? ifMatch = null);
}

public interface ICheckoutService
{
    Task<CheckoutResult> CheckoutAsync(
        Guid storeId,
        Guid customerId,
        string idempotencyKey,
        CheckoutCommand command,
        CancellationToken cancellationToken);

    Task<CheckoutResolutionResult> ResolveCheckoutAsync(
        Guid storeId,
        Guid customerId,
        string idempotencyKey,
        CancellationToken cancellationToken);
}

public sealed record PagedOrdersResponse(
    int Page,
    int PageSize,
    int TotalCount,
    int TotalPages,
    IReadOnlyList<OrderDto> Items);

public sealed record UpdateDeliveryDestinationCommand(
    Guid DeliveryZoneId,
    string DeliveryAddress);

public enum MerchantOrderSortField
{
    CreatedAt = 0,
    OrderNumber = 1,
    Total = 2,
    OrderStatus = 3,
    FulfillmentStatus = 4,
    PaymentStatus = 5
}

public enum MerchantOrderSortDirection
{
    Desc = 0,
    Asc = 1
}

public static class MerchantOrderSortParser
{
    public static bool TryParse(
        string? rawSortBy,
        string? rawSortDir,
        out MerchantOrderSortField sortField,
        out MerchantOrderSortDirection sortDirection,
        out string? errorField,
        out string? errorMessage)
    {
        sortField = MerchantOrderSortField.CreatedAt;
        sortDirection = MerchantOrderSortDirection.Desc;
        errorField = null;
        errorMessage = null;

        if (!string.IsNullOrWhiteSpace(rawSortBy))
        {
            switch (rawSortBy.Trim().ToLowerInvariant())
            {
                case "createdat":
                    sortField = MerchantOrderSortField.CreatedAt;
                    break;
                case "ordernumber":
                    sortField = MerchantOrderSortField.OrderNumber;
                    break;
                case "total":
                    sortField = MerchantOrderSortField.Total;
                    break;
                case "orderstatus":
                    sortField = MerchantOrderSortField.OrderStatus;
                    break;
                case "fulfillmentstatus":
                    sortField = MerchantOrderSortField.FulfillmentStatus;
                    break;
                case "paymentstatus":
                    sortField = MerchantOrderSortField.PaymentStatus;
                    break;
                default:
                    errorField = "sortBy";
                    errorMessage = "Unsupported sortBy field. Allowed values: createdAt, orderNumber, total, orderStatus, fulfillmentStatus, paymentStatus.";
                    return false;
            }
        }

        if (!string.IsNullOrWhiteSpace(rawSortDir))
        {
            switch (rawSortDir.Trim().ToLowerInvariant())
            {
                case "desc":
                    sortDirection = MerchantOrderSortDirection.Desc;
                    break;
                case "asc":
                    sortDirection = MerchantOrderSortDirection.Asc;
                    break;
                default:
                    errorField = "sortDir";
                    errorMessage = "Unsupported sortDir direction. Allowed values: asc, desc.";
                    return false;
            }
        }

        return true;
    }
}

public sealed record MerchantOrderFilter(
    OrderStatus? OrderStatus = null,
    FulfillmentStatus? FulfillmentStatus = null,
    PaymentStatus? PaymentStatus = null,
    FulfillmentMode? FulfillmentMode = null,
    string? Query = null,
    DateTimeOffset? FromUtc = null,
    DateTimeOffset? ToUtc = null,
    bool? HasPendingDisposition = null,
    Guid? CustomerId = null,
    MerchantOrderSortField SortBy = MerchantOrderSortField.CreatedAt,
    MerchantOrderSortDirection SortDirection = MerchantOrderSortDirection.Desc);

public interface IOrderService
{
    Task<PublicOrderTrackingDto?> TrackPublicOrderAsync(Guid storeId, string orderNumber, string phoneNumber, CancellationToken cancellationToken);
    Task<PagedOrdersResponse> GetCustomerOrdersAsync(Guid storeId, Guid customerId, int page = 1, int pageSize = 20, CancellationToken cancellationToken = default);
    Task<OrderDto?> GetCustomerOrderByIdAsync(Guid storeId, Guid customerId, Guid orderId, CancellationToken cancellationToken);
    Task<OrderDto?> CancelByCustomerAsync(Guid storeId, Guid customerId, Guid orderId, string? reason, CancellationToken cancellationToken, IfMatchPrecondition? ifMatch = null);

    Task<PagedOrdersResponse> GetMerchantOrdersAsync(Guid storeId, int page = 1, int pageSize = 20, CancellationToken cancellationToken = default);
    Task<PagedOrdersResponse> GetMerchantOrdersAsync(Guid storeId, MerchantOrderFilter filter, int page = 1, int pageSize = 20, CancellationToken cancellationToken = default);
    Task<OrderDto?> GetMerchantOrderByIdAsync(Guid storeId, Guid orderId, CancellationToken cancellationToken);
    Task<IReadOnlyList<OrderStatusHistoryDto>?> GetMerchantOrderHistoryAsync(Guid storeId, Guid orderId, int maxCount = 200, CancellationToken cancellationToken = default);
    Task<OrderDto?> ConfirmOrderAsync(Guid storeId, Guid actorUserId, Guid orderId, CancellationToken cancellationToken, IfMatchPrecondition? ifMatch = null);
    Task<OrderDto?> RejectOrderAsync(Guid storeId, Guid actorUserId, Guid orderId, string reason, CancellationToken cancellationToken, IfMatchPrecondition? ifMatch = null);
    Task<OrderDto?> AdvanceFulfillmentAsync(Guid storeId, Guid actorUserId, Guid orderId, FulfillmentStatus nextStatus, CancellationToken cancellationToken, DeliveryFailureReasonCode? failureReasonCode = null, string? failureNote = null, IfMatchPrecondition? ifMatch = null);
    Task<OrderDto?> CollectCodPaymentAsync(Guid storeId, Guid actorUserId, Guid orderId, CancellationToken cancellationToken, IfMatchPrecondition? ifMatch = null);
    Task<OrderDto?> ResolveDeliveryCorrectionAsync(Guid storeId, Guid actorUserId, Guid orderId, string resolutionNote, IfMatchPrecondition? ifMatch, CancellationToken cancellationToken);
    Task<OrderDto?> UpdateDeliveryDestinationAsync(Guid storeId, Guid actorUserId, Guid orderId, UpdateDeliveryDestinationCommand command, IfMatchPrecondition? ifMatch, CancellationToken cancellationToken);
    Task<OrderDto?> RetryDeliveryAsync(Guid storeId, Guid actorUserId, Guid orderId, string idempotencyKey, string? note, IfMatchPrecondition? ifMatch, CancellationToken cancellationToken);
    Task<OrderDto?> CancelByMerchantAsync(Guid storeId, Guid actorUserId, Guid orderId, string reason, IfMatchPrecondition? ifMatch, CancellationToken cancellationToken);
    Task<OrderDto?> ResolveInventoryDispositionAsync(Guid storeId, Guid actorUserId, Guid orderId, Guid fulfillmentAttemptId, IReadOnlyList<OrderItemDispositionCommand> items, IfMatchPrecondition? ifMatch, CancellationToken cancellationToken);

    Task<int> ReleaseExpiredReservationsAsync(DateTimeOffset utcNow, CancellationToken cancellationToken);
}
