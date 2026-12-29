using System.Security.Claims;

using RetailFlow.Api.Hosting;
using RetailFlow.Application.Orders;
using RetailFlow.Application.Stores;
using RetailFlow.Domain.Orders;

namespace RetailFlow.Api.Merchant;

public static partial class MerchantEndpoints
{
    private static void MapOrderEndpoints(RouteGroupBuilder group)
    {
        group.MapGet("/orders", async Task<IResult> (
            OrderStatus? orderStatus,
            FulfillmentStatus? fulfillmentStatus,
            PaymentStatus? paymentStatus,
            FulfillmentMode? fulfillmentMode,
            string? q,
            DateTimeOffset? fromUtc,
            DateTimeOffset? toUtc,
            bool? hasPendingDisposition,
            string? sortBy,
            string? sortDir,
            int? page,
            int? pageSize,
            HttpContext httpContext,
            IStoreRequestContextAccessor accessor,
            IOrderService orderService,
            CancellationToken ct) =>
        {
            if (!MerchantOrderSortParser.TryParse(
                    sortBy,
                    sortDir,
                    out var parsedSortBy,
                    out var parsedSortDir,
                    out var errorField,
                    out var errorMessage))
            {
                return ValidationError(httpContext, errorField!, errorMessage!);
            }

            var filter = new MerchantOrderFilter(
                OrderStatus: orderStatus,
                FulfillmentStatus: fulfillmentStatus,
                PaymentStatus: paymentStatus,
                FulfillmentMode: fulfillmentMode,
                Query: q,
                FromUtc: fromUtc,
                ToUtc: toUtc,
                HasPendingDisposition: hasPendingDisposition,
                SortBy: parsedSortBy,
                SortDirection: parsedSortDir);

            var orders = await orderService.GetMerchantOrdersAsync(
                accessor.Current!.StoreId,
                filter,
                page ?? 1,
                pageSize ?? 20,
                ct);
            return TypedResults.Ok(orders);
        });

        group.MapPost("/orders/search", async Task<IResult> (
            MerchantOrderSearchRequest request,
            HttpContext httpContext,
            IStoreRequestContextAccessor accessor,
            IOrderService orderService,
            CancellationToken ct) =>
        {
            if (!MerchantOrderSortParser.TryParse(
                    request.SortBy,
                    request.SortDir,
                    out var parsedSortBy,
                    out var parsedSortDir,
                    out var errorField,
                    out var errorMessage))
            {
                return ValidationError(httpContext, errorField!, errorMessage!);
            }

            var filter = new MerchantOrderFilter(
                OrderStatus: request.OrderStatus,
                FulfillmentStatus: request.FulfillmentStatus,
                PaymentStatus: request.PaymentStatus,
                FulfillmentMode: request.FulfillmentMode,
                Query: request.Query,
                FromUtc: request.FromUtc,
                ToUtc: request.ToUtc,
                HasPendingDisposition: request.HasPendingDisposition,
                SortBy: parsedSortBy,
                SortDirection: parsedSortDir);

            var orders = await orderService.GetMerchantOrdersAsync(
                accessor.Current!.StoreId,
                filter,
                request.Page,
                request.PageSize,
                ct);
            return TypedResults.Ok(orders);
        });

        group.MapGet("/orders/{orderId:guid}", async Task<IResult> (
            Guid orderId,
            HttpResponse response,
            IStoreRequestContextAccessor accessor,
            IOrderService orderService,
            CancellationToken ct) =>
        {
            var order = await orderService.GetMerchantOrderByIdAsync(accessor.Current!.StoreId, orderId, ct);
            if (order is null) return TypedResults.NotFound();
            SetOrderETag(response, order.Version);
            return TypedResults.Ok(order);
        });

        group.MapGet("/orders/{orderId:guid}/history", async Task<IResult> (
            Guid orderId,
            int? maxCount,
            IStoreRequestContextAccessor accessor,
            IOrderService orderService,
            CancellationToken ct) =>
        {
            var history = await orderService.GetMerchantOrderHistoryAsync(
                accessor.Current!.StoreId,
                orderId,
                maxCount ?? 200,
                ct);
            return history is null ? TypedResults.NotFound() : TypedResults.Ok(history);
        });

        group.MapPost("/orders/{orderId:guid}/confirm", async Task<IResult> (
            Guid orderId,
            HttpRequest httpRequest,
            HttpResponse response,
            ClaimsPrincipal user,
            IStoreRequestContextAccessor accessor,
            IOrderService orderService,
            ILoggerFactory loggerFactory,
            CancellationToken ct) =>
        {
            var actorId = Guid.Parse(user.FindFirstValue(ClaimTypes.NameIdentifier)!);
            var ifMatch = IfMatchHeaderParser.Parse(httpRequest);
            if (ifMatch.IsInvalid) return InvalidIfMatchHeader(httpRequest);
            var order = await orderService.ConfirmOrderAsync(accessor.Current!.StoreId, actorId, orderId, ct, ifMatch.IsMissing ? null : ifMatch);
            if (order is null) return TypedResults.NotFound();
            loggerFactory.CreateLogger("RetailFlow.Audit.Merchant")
                .LogInformation(
                    "Audit: MerchantOrderConfirmed StoreId={StoreId} OrderId={OrderId} ActorId={ActorId}",
                    accessor.Current.StoreId,
                    orderId,
                    actorId);
            SetOrderETag(response, order.Version);
            return TypedResults.Ok(order);
        });


        group.MapPost("/orders/{orderId:guid}/reject", async Task<IResult> (
            Guid orderId,
            RejectOrderRequest request,
            HttpContext httpContext,
            HttpResponse response,
            ClaimsPrincipal user,
            IStoreRequestContextAccessor accessor,
            IOrderService orderService,
            ILoggerFactory loggerFactory,
            CancellationToken ct) =>
        {
            if (string.IsNullOrWhiteSpace(request.Reason) || request.Reason.Trim().Length > 500)
            {
                return ValidationError(httpContext, "Reason", "Rejection reason is required and must not exceed 500 characters.");
            }

            var actorId = Guid.Parse(user.FindFirstValue(ClaimTypes.NameIdentifier)!);
            var ifMatch = IfMatchHeaderParser.Parse(httpContext.Request);
            if (ifMatch.IsInvalid) return InvalidIfMatchHeader(httpContext.Request);
            var order = await orderService.RejectOrderAsync(accessor.Current!.StoreId, actorId, orderId, request.Reason, ct, ifMatch.IsMissing ? null : ifMatch);
            if (order is null) return TypedResults.NotFound();
            loggerFactory.CreateLogger("RetailFlow.Audit.Merchant")
                .LogInformation(
                    "Audit: MerchantOrderRejected StoreId={StoreId} OrderId={OrderId} ActorId={ActorId}",
                    accessor.Current.StoreId,
                    orderId,
                    actorId);
            SetOrderETag(response, order.Version);
            return TypedResults.Ok(order);
        });


        group.MapPost("/orders/{orderId:guid}/fulfillment", async Task<IResult> (
            Guid orderId,
            AdvanceFulfillmentRequest request,
            HttpContext httpContext,
            HttpResponse response,
            ClaimsPrincipal user,
            IStoreRequestContextAccessor accessor,
            IOrderService orderService,
            ILoggerFactory loggerFactory,
            CancellationToken ct) =>
        {
            if (request.NextStatus == FulfillmentStatus.Failed &&
                (!request.FailureReasonCode.HasValue || !Enum.IsDefined(request.FailureReasonCode.Value)))
            {
                return ValidationError(httpContext, "FailureReasonCode", "A valid FailureReasonCode is required when marking delivery Failed.");
            }

            if (!string.IsNullOrWhiteSpace(request.FailureNote) && request.FailureNote.Trim().Length > 500)
            {
                return ValidationError(httpContext, "FailureNote", "FailureNote must not exceed 500 characters.");
            }

            var actorId = Guid.Parse(user.FindFirstValue(ClaimTypes.NameIdentifier)!);
            var ifMatch = IfMatchHeaderParser.Parse(httpContext.Request);
            if (ifMatch.IsInvalid) return InvalidIfMatchHeader(httpContext.Request);
            var order = await orderService.AdvanceFulfillmentAsync(
                accessor.Current!.StoreId,
                actorId,
                orderId,
                request.NextStatus,
                ct,
                request.FailureReasonCode,
                request.FailureNote,
                ifMatch.IsMissing ? null : ifMatch);
            if (order is null) return TypedResults.NotFound();
            loggerFactory.CreateLogger("RetailFlow.Audit.Merchant")
                .LogInformation(
                    "Audit: MerchantOrderFulfillmentAdvanced StoreId={StoreId} OrderId={OrderId} ActorId={ActorId} NextStatus={NextStatus}",
                    accessor.Current.StoreId,
                    orderId,
                    actorId,
                    request.NextStatus);
            SetOrderETag(response, order.Version);
            return TypedResults.Ok(order);
        });


        group.MapPost("/orders/{orderId:guid}/collect-payment", async Task<IResult> (
            Guid orderId,
            HttpRequest httpRequest,
            HttpResponse response,
            ClaimsPrincipal user,
            IStoreRequestContextAccessor accessor,
            IOrderService orderService,
            ILoggerFactory loggerFactory,
            CancellationToken ct) =>
        {
            var actorId = Guid.Parse(user.FindFirstValue(ClaimTypes.NameIdentifier)!);
            var ifMatch = IfMatchHeaderParser.Parse(httpRequest);
            if (ifMatch.IsInvalid) return InvalidIfMatchHeader(httpRequest);
            var order = await orderService.CollectCodPaymentAsync(accessor.Current!.StoreId, actorId, orderId, ct, ifMatch.IsMissing ? null : ifMatch);
            if (order is null) return TypedResults.NotFound();
            loggerFactory.CreateLogger("RetailFlow.Audit.Merchant")
                .LogInformation(
                    "Audit: MerchantCodPaymentCollected StoreId={StoreId} OrderId={OrderId} ActorId={ActorId}",
                    accessor.Current.StoreId,
                    orderId,
                    actorId);
            SetOrderETag(response, order.Version);
            return TypedResults.Ok(order);
        }).AddEndpointFilter<RequireStoreManagerEndpointFilter>();

        group.MapPost("/orders/{orderId:guid}/cancel", async Task<IResult> (
            Guid orderId,
            CancelMerchantOrderRequest request,
            HttpContext httpContext,
            HttpRequest httpRequest,
            HttpResponse response,
            ClaimsPrincipal user,
            IStoreRequestContextAccessor accessor,
            IOrderService orderService,
            ILoggerFactory loggerFactory,
            CancellationToken ct) =>
        {
            if (string.IsNullOrWhiteSpace(request.Reason) || request.Reason.Trim().Length > 500)
            {
                return ValidationError(httpContext, "Reason", "Cancellation reason is required and must not exceed 500 characters.");
            }

            var actorId = Guid.Parse(user.FindFirstValue(ClaimTypes.NameIdentifier)!);
            var ifMatch = IfMatchHeaderParser.Parse(httpRequest);
            if (ifMatch.IsInvalid) return InvalidIfMatchHeader(httpRequest);
            var order = await orderService.CancelByMerchantAsync(accessor.Current!.StoreId, actorId, orderId, request.Reason, ifMatch.IsMissing ? null : ifMatch, ct);
            if (order is null) return TypedResults.NotFound();
            loggerFactory.CreateLogger("RetailFlow.Audit.Merchant")
                .LogInformation(
                    "Audit: MerchantOrderCancelled StoreId={StoreId} OrderId={OrderId} ActorId={ActorId}",
                    accessor.Current.StoreId,
                    orderId,
                    actorId);
            SetOrderETag(response, order.Version);
            return TypedResults.Ok(order);
        });
    }
}
