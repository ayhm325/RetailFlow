using System.Security.Claims;

using RetailFlow.Api.Hosting;
using RetailFlow.Application.Orders;
using RetailFlow.Application.Stores;
using RetailFlow.Domain.Orders;

namespace RetailFlow.Api.Merchant;

public static partial class MerchantEndpoints
{
    private static void MapOrderDeliveryEndpoints(RouteGroupBuilder group)
    {
        group.MapPut("/orders/{orderId:guid}/delivery/destination", async Task<IResult> (
            Guid orderId,
            UpdateDeliveryDestinationCommand command,
            HttpContext httpContext,
            HttpResponse response,
            ClaimsPrincipal user,
            IStoreRequestContextAccessor accessor,
            IOrderService orderService,
            ILoggerFactory loggerFactory,
            CancellationToken ct) =>
        {
            if (command.DeliveryZoneId == Guid.Empty)
            {
                return ValidationError(httpContext, "DeliveryZoneId", "DeliveryZoneId is required.");
            }

            if (string.IsNullOrWhiteSpace(command.DeliveryAddress) || command.DeliveryAddress.Trim().Length > 500)
            {
                return ValidationError(httpContext, "DeliveryAddress", "DeliveryAddress is required and must not exceed 500 characters.");
            }

            var actorId = Guid.Parse(user.FindFirstValue(ClaimTypes.NameIdentifier)!);
            var ifMatch = IfMatchHeaderParser.Parse(httpContext.Request);
            if (ifMatch.IsInvalid) return InvalidIfMatchHeader(httpContext.Request);
            var order = await orderService.UpdateDeliveryDestinationAsync(accessor.Current!.StoreId, actorId, orderId, command, ifMatch.IsMissing ? null : ifMatch, ct);
            if (order is null) return TypedResults.NotFound();
            loggerFactory.CreateLogger("RetailFlow.Audit.Merchant")
                .LogInformation(
                    "Audit: MerchantDeliveryDestinationUpdated StoreId={StoreId} OrderId={OrderId} DeliveryZoneId={DeliveryZoneId} ActorId={ActorId}",
                    accessor.Current.StoreId,
                    orderId,
                    command.DeliveryZoneId,
                    actorId);
            SetOrderETag(response, order.Version);
            return TypedResults.Ok(order);
        });


        group.MapPost("/orders/{orderId:guid}/delivery/correction", async Task<IResult> (
            Guid orderId,
            ResolveDeliveryCorrectionRequest request,
            HttpContext httpContext,
            HttpRequest httpRequest,
            HttpResponse response,
            ClaimsPrincipal user,
            IStoreRequestContextAccessor accessor,
            IOrderService orderService,
            ILoggerFactory loggerFactory,
            CancellationToken ct) =>
        {
            if (string.IsNullOrWhiteSpace(request.ResolutionNote) || request.ResolutionNote.Trim().Length > 500)
            {
                return ValidationError(httpContext, "ResolutionNote", "Resolution note is required and must not exceed 500 characters.");
            }

            var actorId = Guid.Parse(user.FindFirstValue(ClaimTypes.NameIdentifier)!);
            var ifMatch = IfMatchHeaderParser.Parse(httpRequest);
            if (ifMatch.IsInvalid) return InvalidIfMatchHeader(httpRequest);
            var order = await orderService.ResolveDeliveryCorrectionAsync(accessor.Current!.StoreId, actorId, orderId, request.ResolutionNote, ifMatch.IsMissing ? null : ifMatch, ct);
            if (order is null) return TypedResults.NotFound();
            loggerFactory.CreateLogger("RetailFlow.Audit.Merchant")
                .LogInformation(
                    "Audit: MerchantDeliveryCorrectionResolved StoreId={StoreId} OrderId={OrderId} ActorId={ActorId}",
                    accessor.Current.StoreId,
                    orderId,
                    actorId);
            SetOrderETag(response, order.Version);
            return TypedResults.Ok(order);
        });


        group.MapPost("/orders/{orderId:guid}/delivery/retry", async Task<IResult> (
            Guid orderId,
            RetryDeliveryRequest? request,
            HttpContext httpContext,
            HttpRequest httpRequest,
            HttpResponse response,
            ClaimsPrincipal user,
            IStoreRequestContextAccessor accessor,
            IOrderService orderService,
            ILoggerFactory loggerFactory,
            CancellationToken ct) =>
        {
            var key = httpRequest.Headers["Idempotency-Key"].FirstOrDefault();
            if (string.IsNullOrWhiteSpace(key) || key.Trim().Length > 128)
            {
                return ValidationError(httpContext, "Idempotency-Key", "Idempotency-Key header is required and must be at most 128 characters.");
            }

            var normalizedNote = request?.Note?.Trim() ?? string.Empty;
            if (normalizedNote.Length > MaxRetryDeliveryNoteLength)
            {
                return ValidationError(httpContext, "Note", $"Retry delivery note must not exceed {MaxRetryDeliveryNoteLength} characters.");
            }

            var actorId = Guid.Parse(user.FindFirstValue(ClaimTypes.NameIdentifier)!);
            var ifMatch = IfMatchHeaderParser.Parse(httpRequest);
            if (ifMatch.IsInvalid) return InvalidIfMatchHeader(httpRequest);
            var order = await orderService.RetryDeliveryAsync(accessor.Current!.StoreId, actorId, orderId, key, request?.Note, ifMatch.IsMissing ? null : ifMatch, ct);
            if (order is null) return TypedResults.NotFound();
            loggerFactory.CreateLogger("RetailFlow.Audit.Merchant")
                .LogInformation(
                    "Audit: MerchantDeliveryRetryInitiated StoreId={StoreId} OrderId={OrderId} ActorId={ActorId}",
                    accessor.Current.StoreId,
                    orderId,
                    actorId);
            SetOrderETag(response, order.Version);
            return TypedResults.Ok(order);
        });

        group.MapPost("/orders/{orderId:guid}/inventory-disposition/resolve", async Task<IResult> (
            Guid orderId,
            ResolveInventoryDispositionRequest request,
            HttpContext httpContext,
            HttpRequest httpRequest,
            HttpResponse response,
            ClaimsPrincipal user,
            IStoreRequestContextAccessor accessor,
            IOrderService orderService,
            ILoggerFactory loggerFactory,
            CancellationToken ct) =>
        {
            if (request.FulfillmentAttemptId == Guid.Empty)
            {
                return ValidationError(httpContext, "FulfillmentAttemptId", "FulfillmentAttemptId is required.");
            }

            if (request.Items is null || request.Items.Count == 0)
            {
                return ValidationError(httpContext, "Items", "At least one item disposition is required.");
            }

            var seen = new HashSet<Guid>();
            foreach (var item in request.Items)
            {
                if (item.OrderItemId == Guid.Empty || !seen.Add(item.OrderItemId))
                {
                    return ValidationError(httpContext, "Items", "Each item must have a unique non-empty OrderItemId.");
                }

                if (item.Disposition is not (ReturnDisposition.Restockable or ReturnDisposition.Damaged or ReturnDisposition.Lost))
                {
                    return ValidationError(httpContext, "Items", "Disposition must be Restockable, Damaged, or Lost.");
                }

                if (item.Note is not null && item.Note.Trim().Length > FulfillmentAttemptItem.MaxResolutionNoteLength)
                {
                    return ValidationError(httpContext, "Note", $"Disposition note must not exceed {FulfillmentAttemptItem.MaxResolutionNoteLength} characters.");
                }
            }

            var actorId = Guid.Parse(user.FindFirstValue(ClaimTypes.NameIdentifier)!);
            var cmds = request.Items.Select(i => new OrderItemDispositionCommand(i.OrderItemId, i.Disposition, i.Note)).ToList();
            var ifMatch = IfMatchHeaderParser.Parse(httpRequest);
            if (ifMatch.IsInvalid) return InvalidIfMatchHeader(httpRequest);
            var order = await orderService.ResolveInventoryDispositionAsync(accessor.Current!.StoreId, actorId, orderId, request.FulfillmentAttemptId, cmds, ifMatch.IsMissing ? null : ifMatch, ct);
            if (order is null) return TypedResults.NotFound();
            loggerFactory.CreateLogger("RetailFlow.Audit.Merchant")
                .LogInformation(
                    "Audit: MerchantInventoryDispositionResolved StoreId={StoreId} OrderId={OrderId} FulfillmentAttemptId={FulfillmentAttemptId} ActorId={ActorId}",
                    accessor.Current.StoreId,
                    orderId,
                    request.FulfillmentAttemptId,
                    actorId);
            SetOrderETag(response, order.Version);
            return TypedResults.Ok(order);
        });
    }
}
