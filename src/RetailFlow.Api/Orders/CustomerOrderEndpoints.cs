using System.Security.Claims;
using System.Text.Json;

using Microsoft.AspNetCore.Http.Features;
using Microsoft.AspNetCore.Http.Json;
using Microsoft.Extensions.Options;

using RetailFlow.Api.Catalog;
using RetailFlow.Api.Hosting;
using RetailFlow.Api.Auth;
using RetailFlow.Api.Merchant;
using RetailFlow.Application.Orders;
using RetailFlow.Application.Identity;
using RetailFlow.Application.Stores;
using RetailFlow.Domain.Orders;

namespace RetailFlow.Api.Orders;

public static class CustomerOrderEndpoints
{
    public sealed record CancelOrderRequest(string? Reason);
    public sealed record TrackPublicOrderRequest(string OrderNumber, string PhoneNumber);

    public static WebApplication MapCustomerOrderEndpoints(this WebApplication app)
    {
        ArgumentNullException.ThrowIfNull(app);

        var publicTrackingGroup = app.MapGroup("/api/stores/{slug}/orders")
            .WithTags("OrderTracking")
            .WithMetadata(new PortalKindMetadata(PortalKind.Storefront))
            .WithSensitiveNoStoreCacheControl()
            .AddEndpointFilter<StoreResolutionEndpointFilter>();

        publicTrackingGroup.MapPost("/track", async Task<IResult> (
            TrackPublicOrderRequest command,
            HttpContext httpContext,
            IStoreRequestContextAccessor accessor,
            IAccountRateLimiter rateLimiter,
            IOrderService orderService,
            CancellationToken ct) =>
        {
            var store = accessor.Current ?? throw new InvalidOperationException("Store context was not resolved.");
            var remoteIp = httpContext.Connection.RemoteIpAddress?.ToString();
            var hasValidOrderNumber = !string.IsNullOrWhiteSpace(command.OrderNumber) && command.OrderNumber.Trim().Length <= 64;
            var trackingPartition = hasValidOrderNumber
                ? command.OrderNumber.Trim()
                : $"invalid:{remoteIp ?? "unknown"}";

            await rateLimiter.EnforceAsync(
                "order_tracking",
                store.StoreId.ToString("N"),
                trackingPartition,
                remoteIp,
                ct);

            if (!hasValidOrderNumber ||
                string.IsNullOrWhiteSpace(command.PhoneNumber) || command.PhoneNumber.Trim().Length is < 7 or > 24)
            {
                return TypedResults.ValidationProblem(new Dictionary<string, string[]>
                {
                    ["orderNumber"] = ["A valid order number is required."],
                    ["phoneNumber"] = ["A valid phone number is required."]
                });
            }

            var tracked = await orderService.TrackPublicOrderAsync(
                store.StoreId,
                command.OrderNumber,
                command.PhoneNumber,
                ct);

            return tracked is null ? TypedResults.NotFound() : TypedResults.Ok(tracked);
        })
        .WithName("TrackPublicStoreOrder")
        .Produces<PublicOrderTrackingDto>(StatusCodes.Status200OK)
        .ProducesProblem(StatusCodes.Status404NotFound)
        .ProducesValidationProblem(StatusCodes.Status400BadRequest);

        var group = app.MapGroup("/api/stores/{slug}")
            .WithTags("CustomerOrders")
            .WithMetadata(new PortalKindMetadata(PortalKind.Storefront))
            .RequireAuthorization("Customer")
            .WithSensitiveNoStoreCacheControl()
            .AddEndpointFilter<StoreResolutionEndpointFilter>()
            .AddEndpointFilter<TenantClaimMatchEndpointFilter>();

        group.MapGet("/cart", async Task<IResult> (
            HttpResponse response,
            ClaimsPrincipal user,
            IStoreRequestContextAccessor accessor,
            ICartService cartService,
            CancellationToken ct) =>
        {
            var customerId = Guid.Parse(user.FindFirstValue(ClaimTypes.NameIdentifier)!);
            var cart = await cartService.GetCartAsync(accessor.Current!.StoreId, customerId, ct);
            SetCartETag(response, cart.Version);
            return TypedResults.Ok(cart);
        });

        group.MapPut("/cart/items", async Task<IResult> (
            UpsertCartItemCommand command,
            HttpRequest request,
            HttpResponse response,
            ClaimsPrincipal user,
            IStoreRequestContextAccessor accessor,
            ICartService cartService,
            CancellationToken ct) =>
        {
            if (command.Quantity <= 0)
            {
                return TypedResults.ValidationProblem(
                    errors: new Dictionary<string, string[]>
                    {
                        ["Quantity"] = ["Quantity must be greater than zero."]
                    },
                    detail: "One or more validation errors occurred.",
                    instance: request.Path,
                    title: "Validation Failed",
                    type: "about:blank",
                    extensions: new Dictionary<string, object?>
                    {
                        ["code"] = "validation_error",
                        ["traceId"] = System.Diagnostics.Activity.Current?.Id ?? request.HttpContext.TraceIdentifier
                    });
            }

            var customerId = Guid.Parse(user.FindFirstValue(ClaimTypes.NameIdentifier)!);
            var ifMatch = IfMatchHeaderParser.Parse(request);
            if (ifMatch.IsInvalid)
            {
                return MapInvalidIfMatchHeader(request);
            }

            try
            {
                var cart = await cartService.UpsertItemAsync(
                    accessor.Current!.StoreId,
                    customerId,
                    command,
                    ct,
                    ifMatch.IsMissing ? null : ifMatch);
                SetCartETag(response, cart.Version);
                return TypedResults.Ok(cart);
            }
            catch (CartProductUnavailableException)
            {
                return TypedResults.Problem(
                    statusCode: StatusCodes.Status404NotFound,
                    title: "Product Unavailable",
                    detail: "The requested product is unavailable.",
                    type: "about:blank",
                    instance: request.Path,
                    extensions: new Dictionary<string, object?>
                    {
                        ["code"] = "product_unavailable",
                        ["traceId"] = System.Diagnostics.Activity.Current?.Id ?? request.HttpContext.TraceIdentifier
                    });
            }
            catch (CartConcurrencyConflictException ex)
            {
                return MapCartConflict(ex);
            }
        });

        group.MapPost("/cart/items/add", async Task<IResult> (
            UpsertCartItemCommand command,
            HttpRequest request,
            HttpResponse response,
            ClaimsPrincipal user,
            IStoreRequestContextAccessor accessor,
            ICartService cartService,
            CancellationToken ct) =>
        {
            if (command.Quantity <= 0)
                return TypedResults.ValidationProblem(new Dictionary<string, string[]> { ["Quantity"] = ["Quantity must be greater than zero."] });

            if (!Guid.TryParse(request.Headers["Idempotency-Key"].ToString(), out var operationId) || operationId == Guid.Empty)
                return TypedResults.ValidationProblem(new Dictionary<string, string[]> { ["Idempotency-Key"] = ["A valid idempotency key is required."] });

            var customerId = Guid.Parse(user.FindFirstValue(ClaimTypes.NameIdentifier)!);
            var ifMatch = IfMatchHeaderParser.Parse(request);
            if (ifMatch.IsInvalid) return MapInvalidIfMatchHeader(request);

            try
            {
                var cart = await cartService.AddItemAsync(
                    accessor.Current!.StoreId, customerId, command, operationId, ct, ifMatch.IsMissing ? null : ifMatch);
                SetCartETag(response, cart.Version);
                return TypedResults.Ok(cart);
            }
            catch (CartProductUnavailableException)
            {
                return TypedResults.Problem(statusCode: StatusCodes.Status404NotFound, title: "Product Unavailable", detail: "The requested product is unavailable.");
            }
            catch (CartConcurrencyConflictException ex)
            {
                return MapCartConflict(ex);
            }
        });

        group.MapDelete("/cart/items/{productId:guid}", async Task<IResult> (
            Guid productId,
            Guid? variantId,
            HttpRequest request,
            HttpResponse response,
            ClaimsPrincipal user,
            IStoreRequestContextAccessor accessor,
            ICartService cartService,
            CancellationToken ct) =>
        {
            var customerId = Guid.Parse(user.FindFirstValue(ClaimTypes.NameIdentifier)!);
            var ifMatch = IfMatchHeaderParser.Parse(request);
            if (ifMatch.IsInvalid)
            {
                return MapInvalidIfMatchHeader(request);
            }

            try
            {
                var cart = await cartService.RemoveItemAsync(
                    accessor.Current!.StoreId,
                    customerId,
                    productId,
                    ct,
                    ifMatch.IsMissing ? null : ifMatch,
                    variantId);
                SetCartETag(response, cart.Version);
                return TypedResults.Ok(cart);
            }
            catch (CartConcurrencyConflictException ex)
            {
                return MapCartConflict(ex);
            }
        });

        group.MapDelete("/cart", async Task<IResult> (
            HttpRequest request,
            ClaimsPrincipal user,
            IStoreRequestContextAccessor accessor,
            ICartService cartService,
            CancellationToken ct) =>
        {
            var customerId = Guid.Parse(user.FindFirstValue(ClaimTypes.NameIdentifier)!);
            var ifMatch = IfMatchHeaderParser.Parse(request);
            if (ifMatch.IsInvalid)
            {
                return MapInvalidIfMatchHeader(request);
            }

            try
            {
                await cartService.ClearCartAsync(
                    accessor.Current!.StoreId,
                    customerId,
                    ct,
                    ifMatch.IsMissing ? null : ifMatch);
                return TypedResults.NoContent();
            }
            catch (CartConcurrencyConflictException ex)
            {
                return MapCartConflict(ex);
            }
        });

        group.MapPost("/checkout", async Task<IResult> (
            CheckoutCommand command,
            HttpRequest request,
            ClaimsPrincipal user,
            IStoreRequestContextAccessor accessor,
            ICheckoutService checkoutService,
            CancellationToken ct) =>
        {
            var customerId = Guid.Parse(user.FindFirstValue(ClaimTypes.NameIdentifier)!);
            var idempotencyKey = request.Headers["Idempotency-Key"].FirstOrDefault() ?? string.Empty;

            var result = await checkoutService.CheckoutAsync(
                accessor.Current!.StoreId,
                customerId,
                idempotencyKey,
                command,
                ct);

            return result.Status switch
            {
                CheckoutOutcomeStatus.Created => TypedResults.Created($"/api/stores/{accessor.Current.StoreSlug}/orders/{result.Order!.Id}", result.Order),
                CheckoutOutcomeStatus.Replayed => TypedResults.Ok(result.Order),
                CheckoutOutcomeStatus.ConcurrentInFlight => TypedResults.Problem(
                    statusCode: StatusCodes.Status409Conflict,
                    title: "Conflict",
                    detail: result.ErrorDetail,
                    extensions: new Dictionary<string, object?> { ["code"] = "checkout_concurrent_in_flight" }),
                CheckoutOutcomeStatus.ConcurrencyConflict => TypedResults.Problem(
                    statusCode: StatusCodes.Status409Conflict,
                    title: "Checkout Concurrency Conflict",
                    detail: result.ErrorDetail,
                    extensions: new Dictionary<string, object?> { ["code"] = "checkout_concurrency_conflict" }),
                CheckoutOutcomeStatus.PayloadMismatch => TypedResults.Problem(
                    statusCode: StatusCodes.Status422UnprocessableEntity,
                    title: "Idempotency Key Payload Mismatch",
                    detail: result.ErrorDetail,
                    extensions: new Dictionary<string, object?> { ["code"] = "checkout_payload_mismatch" }),
                CheckoutOutcomeStatus.BusinessRuleFailed => TypedResults.Problem(
                    statusCode: StatusCodes.Status422UnprocessableEntity,
                    title: "Checkout Business Rule Failed",
                    detail: result.ErrorDetail,
                    extensions: new Dictionary<string, object?> { ["code"] = "checkout_business_rule_failed" }),
                _ => TypedResults.Problem(
                    statusCode: StatusCodes.Status400BadRequest,
                    title: "Checkout Validation Failed",
                    detail: result.ErrorDetail,
                    extensions: new Dictionary<string, object?> { ["code"] = "checkout_validation_failed" })
            };
        });

        group.MapPost("/checkout/resolve", async Task<IResult> (
            ResolveCheckoutCommand command,
            ClaimsPrincipal user,
            IStoreRequestContextAccessor accessor,
            ICheckoutService checkoutService,
            CancellationToken ct) =>
        {
            if (string.IsNullOrWhiteSpace(command.IdempotencyKey) || command.IdempotencyKey.Trim().Length > 128)
            {
                return TypedResults.ValidationProblem(new Dictionary<string, string[]>
                {
                    ["idempotencyKey"] = ["Idempotency-Key is required and must be at most 128 characters."]
                });
            }

            var customerId = Guid.Parse(user.FindFirstValue(ClaimTypes.NameIdentifier)!);
            var resolved = await checkoutService.ResolveCheckoutAsync(
                accessor.Current!.StoreId,
                customerId,
                command.IdempotencyKey,
                ct);
            return TypedResults.Ok(resolved);
        })
        .WithName("ResolveCustomerCheckout")
        .Produces<CheckoutResolutionResult>(StatusCodes.Status200OK)
        .ProducesValidationProblem(StatusCodes.Status400BadRequest);

        group.MapGet("/orders", async Task<IResult> (
            int? page,
            int? pageSize,
            ClaimsPrincipal user,
            IStoreRequestContextAccessor accessor,
            IOrderService orderService,
            CancellationToken ct) =>
        {
            var customerId = Guid.Parse(user.FindFirstValue(ClaimTypes.NameIdentifier)!);
            var orders = await orderService.GetCustomerOrdersAsync(
                accessor.Current!.StoreId,
                customerId,
                page ?? 1,
                pageSize ?? 20,
                ct);
            return TypedResults.Ok(orders);
        });

        group.MapGet("/orders/{orderId:guid}", async Task<IResult> (
            Guid orderId,
            ClaimsPrincipal user,
            IStoreRequestContextAccessor accessor,
            IOrderService orderService,
            CancellationToken ct) =>
        {
            var customerId = Guid.Parse(user.FindFirstValue(ClaimTypes.NameIdentifier)!);
            var order = await orderService.GetCustomerOrderByIdAsync(accessor.Current!.StoreId, customerId, orderId, ct);
            return order is null ? TypedResults.NotFound() : TypedResults.Ok(order);
        });

        group.MapPost("/orders/{orderId:guid}/cancel", async Task<IResult> (
            Guid orderId,
            HttpRequest httpRequest,
            ClaimsPrincipal user,
            IStoreRequestContextAccessor accessor,
            IOrderService orderService,
            CancellationToken ct) =>
        {
            var (request, parseError) = await ReadOptionalCancelOrderRequestAsync(httpRequest, ct);
            if (parseError is not null)
            {
                return parseError;
            }

            if (request?.Reason is not null && request.Reason.Trim().Length > Order.MaxCancellationReasonLength)
            {
                return TypedResults.ValidationProblem(
                    errors: new Dictionary<string, string[]> { ["Reason"] = ["Cancellation reason must not exceed 500 characters."] },
                    detail: "One or more validation errors occurred.",
                    instance: httpRequest.Path,
                    title: "Validation Failed",
                    type: "about:blank",
                    extensions: new Dictionary<string, object?>
                    {
                        ["code"] = "validation_error",
                        ["traceId"] = System.Diagnostics.Activity.Current?.Id ?? httpRequest.HttpContext.TraceIdentifier
                    });
            }

            var customerId = Guid.Parse(user.FindFirstValue(ClaimTypes.NameIdentifier)!);
            var ifMatch = IfMatchHeaderParser.Parse(httpRequest);
            if (ifMatch.IsInvalid)
            {
                return MapInvalidIfMatchHeader(httpRequest);
            }

            var order = await orderService.CancelByCustomerAsync(
                accessor.Current!.StoreId,
                customerId,
                orderId,
                request?.Reason,
                ct,
                ifMatch.IsMissing ? null : ifMatch);
            return order is null ? TypedResults.NotFound() : TypedResults.Ok(order);
        });

        return app;
    }

    private static async Task<(CancelOrderRequest? Request, IResult? Error)> ReadOptionalCancelOrderRequestAsync(
        HttpRequest httpRequest,
        CancellationToken ct)
    {
        if (httpRequest.ContentLength is 0)
        {
            return (null, null);
        }

        var bodyDetection = httpRequest.HttpContext.Features.Get<IHttpRequestBodyDetectionFeature>();
        if (bodyDetection is { CanHaveBody: false })
        {
            return (null, null);
        }

        var probe = new byte[1];
        var firstRead = await httpRequest.Body.ReadAsync(probe.AsMemory(0, 1), ct);
        if (firstRead == 0)
        {
            return (null, null);
        }

        if (!httpRequest.HasJsonContentType())
        {
            return (null, TypedResults.Problem(
                statusCode: StatusCodes.Status415UnsupportedMediaType,
                title: "Unsupported Media Type",
                detail: "Content-Type must be application/json when a request body is provided.",
                instance: httpRequest.Path,
                extensions: new Dictionary<string, object?>
                {
                    ["code"] = "unsupported_media_type",
                    ["traceId"] = System.Diagnostics.Activity.Current?.Id ?? httpRequest.HttpContext.TraceIdentifier
                }));
        }

        using var buffer = new MemoryStream();
        buffer.WriteByte(probe[0]);
        await httpRequest.Body.CopyToAsync(buffer, ct);
        buffer.Position = 0;

        var serializerOptions = httpRequest.HttpContext.RequestServices
            .GetService<IOptions<JsonOptions>>()?.Value.SerializerOptions
            ?? new JsonSerializerOptions(JsonSerializerDefaults.Web);

        try
        {
            var request = await JsonSerializer.DeserializeAsync<CancelOrderRequest>(buffer, serializerOptions, ct);
            return (request, null);
        }
        catch (JsonException)
        {
            return (null, TypedResults.Problem(
                statusCode: StatusCodes.Status400BadRequest,
                title: "Bad Request",
                detail: "The request body contains malformed JSON.",
                instance: httpRequest.Path,
                extensions: new Dictionary<string, object?>
                {
                    ["code"] = "bad_request",
                    ["traceId"] = System.Diagnostics.Activity.Current?.Id ?? httpRequest.HttpContext.TraceIdentifier
                }));
        }
    }

    private static void SetCartETag(HttpResponse response, string version)
    {
        if (!string.IsNullOrWhiteSpace(version))
        {
            response.Headers.ETag = $"\"{version}\"";
        }
    }

    private static IResult MapInvalidIfMatchHeader(HttpRequest request) => TypedResults.Problem(
        statusCode: StatusCodes.Status400BadRequest,
        title: "Invalid If-Match Header",
        detail: "The If-Match header must contain a valid entity tag or a standalone wildcard.",
        type: "about:blank",
        instance: request.Path,
        extensions: new Dictionary<string, object?>
        {
            ["code"] = "invalid_if_match_header",
            ["traceId"] = System.Diagnostics.Activity.Current?.Id ?? request.HttpContext.TraceIdentifier
        });

    private static IResult MapCartConflict(CartConcurrencyConflictException ex)
    {
        var status = ex.IsPreconditionFailed
            ? StatusCodes.Status412PreconditionFailed
            : StatusCodes.Status409Conflict;

        return TypedResults.Problem(
            statusCode: status,
            title: ex.IsPreconditionFailed ? "Precondition Failed" : "Cart Concurrency Conflict",
            detail: ex.Message,
            extensions: new Dictionary<string, object?> { ["code"] = "cart_concurrency_conflict" });
    }
}
