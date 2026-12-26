using System.Security.Claims;

using RetailFlow.Api.Hosting;
using RetailFlow.Application.Catalog;
using RetailFlow.Application.Inventory;
using RetailFlow.Application.Stores;
using RetailFlow.Domain.Inventory;

namespace RetailFlow.Api.Merchant;

public static partial class MerchantEndpoints
{
    private static void MapInventoryEndpoints(RouteGroupBuilder group)
    {
        group.MapPut("/products/{productId:guid}/inventory", async Task<IResult> (
            Guid productId,
            SetInventoryRequest request,
            HttpContext httpContext,
            ClaimsPrincipal user,
            IStoreRequestContextAccessor accessor,
            IMerchantCatalogService catalogService,
            ILoggerFactory loggerFactory,
            CancellationToken ct) =>
        {
            if (request.OnHand < 0)
            {
                return TypedResults.ValidationProblem(
                    errors: new Dictionary<string, string[]>
                    {
                        ["OnHand"] = ["OnHand cannot be negative."]
                    },
                    detail: "One or more validation errors occurred.",
                    instance: httpContext.Request.Path,
                    title: "Validation Failed",
                    type: "about:blank",
                    extensions: new Dictionary<string, object?>
                    {
                        ["code"] = "validation_error",
                        ["traceId"] = System.Diagnostics.Activity.Current?.Id ?? httpContext.TraceIdentifier
                    });
            }

            var ifMatch = IfMatchHeaderParser.Parse(httpContext.Request);
            if (ifMatch.IsInvalid) return InvalidIfMatchHeader(httpContext.Request);
            var actorId = Guid.TryParse(user.FindFirstValue(ClaimTypes.NameIdentifier), out var parsedActorId)
                ? parsedActorId
                : (Guid?)null;
            var newVersion = await catalogService.SetInventoryOnHandAsync(accessor.Current!.StoreId, productId, request.OnHand, ifMatch, ct, actorId);
            if (newVersion is null) return TypedResults.NotFound();

            loggerFactory.CreateLogger("RetailFlow.Audit.Merchant")
                .LogInformation(
                    "Audit: MerchantInventoryUpdated StoreId={StoreId} ProductId={ProductId} ActorId={ActorId} OnHand={OnHand}",
                    accessor.Current.StoreId,
                    productId,
                    user.FindFirstValue(ClaimTypes.NameIdentifier),
                    request.OnHand);

            SetETag(httpContext.Response, newVersion);
            return TypedResults.NoContent();
        });

        group.MapPut("/products/{productId:guid}/variants", async Task<IResult> (
            Guid productId,
            SaveProductVariantsCommand command,
            HttpRequest httpRequest,
            HttpResponse response,
            ClaimsPrincipal user,
            IStoreRequestContextAccessor accessor,
            IMerchantCatalogService catalogService,
            ILoggerFactory loggerFactory,
            CancellationToken ct) =>
        {
            var ifMatch = IfMatchHeaderParser.Parse(httpRequest);
            if (ifMatch.IsInvalid) return InvalidIfMatchHeader(httpRequest);
            var actorId = Guid.TryParse(user.FindFirstValue(ClaimTypes.NameIdentifier), out var parsedActorId)
                ? parsedActorId
                : (Guid?)null;
            var updated = await catalogService.SaveProductVariantsAsync(
                accessor.Current!.StoreId,
                productId,
                command,
                ifMatch,
                ct,
                actorId);
            if (updated is null) return TypedResults.NotFound();

            loggerFactory.CreateLogger("RetailFlow.Audit.Merchant")
                .LogInformation(
                    "Audit: MerchantProductVariantsUpdated StoreId={StoreId} ProductId={ProductId} HasVariants={HasVariants} VariantCount={VariantCount} ActorId={ActorId}",
                    accessor.Current.StoreId,
                    productId,
                    updated.HasVariants,
                    updated.Variants?.Count ?? 0,
                    user.FindFirstValue(ClaimTypes.NameIdentifier));

            SetETag(response, updated.ProductVersion);
            return TypedResults.Ok(updated);
        });

        group.MapPut("/products/{productId:guid}/variants/{variantId:guid}/inventory", async Task<IResult> (
            Guid productId,
            Guid variantId,
            SetInventoryRequest request,
            HttpContext httpContext,
            ClaimsPrincipal user,
            IStoreRequestContextAccessor accessor,
            IMerchantCatalogService catalogService,
            ILoggerFactory loggerFactory,
            CancellationToken ct) =>
        {
            if (request.OnHand < 0)
            {
                return TypedResults.ValidationProblem(
                    errors: new Dictionary<string, string[]>
                    {
                        ["OnHand"] = ["OnHand cannot be negative."]
                    },
                    detail: "One or more validation errors occurred.",
                    instance: httpContext.Request.Path,
                    title: "Validation Failed",
                    type: "about:blank",
                    extensions: new Dictionary<string, object?>
                    {
                        ["code"] = "validation_error",
                        ["traceId"] = System.Diagnostics.Activity.Current?.Id ?? httpContext.TraceIdentifier
                    });
            }

            var ifMatch = IfMatchHeaderParser.Parse(httpContext.Request);
            if (ifMatch.IsInvalid) return InvalidIfMatchHeader(httpContext.Request);
            var actorId = Guid.TryParse(user.FindFirstValue(ClaimTypes.NameIdentifier), out var parsedActorId)
                ? parsedActorId
                : (Guid?)null;
            var newVersion = await catalogService.SetVariantInventoryOnHandAsync(
                accessor.Current!.StoreId,
                productId,
                variantId,
                request.OnHand,
                ifMatch,
                ct,
                actorId);
            if (newVersion is null) return TypedResults.NotFound();

            loggerFactory.CreateLogger("RetailFlow.Audit.Merchant")
                .LogInformation(
                    "Audit: MerchantVariantInventoryUpdated StoreId={StoreId} ProductId={ProductId} VariantId={VariantId} ActorId={ActorId} OnHand={OnHand}",
                    accessor.Current.StoreId,
                    productId,
                    variantId,
                    user.FindFirstValue(ClaimTypes.NameIdentifier),
                    request.OnHand);

            SetETag(httpContext.Response, newVersion);
            return TypedResults.NoContent();
        });

        group.MapGet("/inventory/movements", async Task<IResult> (
            Guid? productId,
            RetailFlow.Domain.Inventory.InventoryAdjustmentOperationType? operationType,
            Guid? orderId,
            DateTimeOffset? fromUtc,
            DateTimeOffset? toUtc,
            string? q,
            int? page,
            int? pageSize,
            IStoreRequestContextAccessor accessor,
            IMerchantCatalogService catalogService,
            CancellationToken ct) =>
        {
            var filter = new MerchantInventoryMovementFilter(
                ProductId: productId,
                OperationType: operationType,
                OrderId: orderId,
                FromUtc: fromUtc,
                ToUtc: toUtc,
                Query: q);

            var movements = await catalogService.GetInventoryMovementsAsync(
                accessor.Current!.StoreId,
                filter,
                page ?? 1,
                pageSize ?? 20,
                ct);

            return TypedResults.Ok(movements);
        });
    }
}
