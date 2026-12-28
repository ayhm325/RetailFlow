using System.Security.Claims;

using RetailFlow.Api.Hosting;
using RetailFlow.Application.Catalog;
using RetailFlow.Application.Stores;

namespace RetailFlow.Api.Merchant;

public static partial class MerchantEndpoints
{
    private static void MapProductEndpoints(RouteGroupBuilder group)
    {
        group.MapPost("/products", async Task<IResult> (
            CreateProductCommand command,
            HttpResponse response,
            ClaimsPrincipal user,
            IStoreRequestContextAccessor accessor,
            IMerchantCatalogService catalogService,
            ILoggerFactory loggerFactory,
            CancellationToken ct) =>
        {
            var actorId = Guid.TryParse(user.FindFirstValue(ClaimTypes.NameIdentifier), out var parsedActorId)
                ? parsedActorId
                : (Guid?)null;
            var product = await catalogService.CreateProductAsync(accessor.Current!.StoreId, command, ct, actorId);
            loggerFactory.CreateLogger("RetailFlow.Audit.Merchant")
                .LogInformation(
                    "Audit: MerchantProductCreated StoreId={StoreId} ProductId={ProductId} ActorId={ActorId}",
                    accessor.Current.StoreId,
                    product.Id,
                    user.FindFirstValue(ClaimTypes.NameIdentifier));
            SetETag(response, product.ProductVersion);
            return TypedResults.Created($"/api/stores/{accessor.Current.StoreSlug}/catalog/products/{product.Id}", product);
        });

        group.MapPut("/products/{productId:guid}", async Task<IResult> (
            Guid productId,
            UpdateProductCommand command,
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
            var product = await catalogService.UpdateProductAsync(accessor.Current!.StoreId, productId, command, ifMatch, ct);
            if (product is null) return TypedResults.NotFound();
            loggerFactory.CreateLogger("RetailFlow.Audit.Merchant")
                .LogInformation(
                    "Audit: MerchantProductUpdated StoreId={StoreId} ProductId={ProductId} ActorId={ActorId}",
                    accessor.Current.StoreId,
                    product.Id,
                    user.FindFirstValue(ClaimTypes.NameIdentifier));
            SetETag(response, product.ProductVersion);
            return TypedResults.Ok(product);
        });

        group.MapPost("/products/{productId:guid}/publish", async Task<IResult> (
            Guid productId,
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
            var newVersion = await catalogService.PublishProductAsync(accessor.Current!.StoreId, productId, ifMatch, ct);
            if (newVersion is null) return TypedResults.NotFound();

            loggerFactory.CreateLogger("RetailFlow.Audit.Merchant")
                .LogInformation(
                    "Audit: MerchantProductPublished StoreId={StoreId} ProductId={ProductId} ActorId={ActorId}",
                    accessor.Current.StoreId,
                    productId,
                    user.FindFirstValue(ClaimTypes.NameIdentifier));

            SetETag(response, newVersion);
            return TypedResults.NoContent();
        });

        group.MapPost("/products/{productId:guid}/archive", async Task<IResult> (
            Guid productId,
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
            var newVersion = await catalogService.ArchiveProductAsync(accessor.Current!.StoreId, productId, ifMatch, ct);
            if (newVersion is null) return TypedResults.NotFound();

            loggerFactory.CreateLogger("RetailFlow.Audit.Merchant")
                .LogInformation(
                    "Audit: MerchantProductArchived StoreId={StoreId} ProductId={ProductId} ActorId={ActorId}",
                    accessor.Current.StoreId,
                    productId,
                    user.FindFirstValue(ClaimTypes.NameIdentifier));

            SetETag(response, newVersion);
            return TypedResults.NoContent();
        });

        group.MapGet("/products", async Task<IResult> (
            RetailFlow.Domain.Catalog.ProductStatus? status,
            Guid? categoryId,
            Guid? brandId,
            MerchantProductAvailabilityFilter? availabilityStatus,
            bool? hasReservations,
            string? q,
            int? page,
            int? pageSize,
            IStoreRequestContextAccessor accessor,
            IMerchantCatalogService catalogService,
            CancellationToken ct) =>
        {
            var filter = new MerchantProductFilter(
                Status: status,
                CategoryId: categoryId,
                BrandId: brandId,
                Availability: availabilityStatus ?? MerchantProductAvailabilityFilter.All,
                HasReservations: hasReservations,
                Query: q);

            var products = await catalogService.GetProductsAsync(
                accessor.Current!.StoreId,
                filter,
                page ?? 1,
                pageSize ?? 20,
                ct);
            return TypedResults.Ok(products);
        });

        group.MapGet("/products/{productId:guid}", async Task<IResult> (
            Guid productId,
            HttpResponse response,
            IStoreRequestContextAccessor accessor,
            IMerchantCatalogService catalogService,
            CancellationToken ct) =>
        {
            var product = await catalogService.GetProductByIdAsync(accessor.Current!.StoreId, productId, ct);
            if (product is null) return TypedResults.NotFound();
            SetETag(response, product.ProductVersion);
            return TypedResults.Ok(product);
        });

        group.MapPost("/products/{productId:guid}/move-to-draft", async Task<IResult> (
            Guid productId,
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
            var newVersion = await catalogService.MoveProductToDraftAsync(accessor.Current!.StoreId, productId, ifMatch, ct);
            if (newVersion is null) return TypedResults.NotFound();

            loggerFactory.CreateLogger("RetailFlow.Audit.Merchant")
                .LogInformation(
                    "Audit: MerchantProductMovedToDraft StoreId={StoreId} ProductId={ProductId} ActorId={ActorId}",
                    accessor.Current.StoreId,
                    productId,
                    user.FindFirstValue(ClaimTypes.NameIdentifier));

            SetETag(response, newVersion);
            return TypedResults.NoContent();
        });

        group.MapPost("/products/bulk-state", async Task<IResult> (
            BulkCatalogStateCommand command,
            HttpContext httpContext,
            ClaimsPrincipal user,
            IStoreRequestContextAccessor accessor,
            IMerchantCatalogService catalogService,
            ILoggerFactory loggerFactory,
            CancellationToken ct) =>
        {
            if (command.Items is null || command.Items.Count == 0 || command.Items.Count > 50)
            {
                return ValidationError(httpContext, "Items", "Bulk state update requires between 1 and 50 product items.");
            }

            if (!Enum.IsDefined(command.TargetState))
            {
                return ValidationError(httpContext, "TargetState", "TargetState must be Publish, Draft, or Archive.");
            }

            if (command.Items.Any(i => i.ProductId == Guid.Empty || string.IsNullOrWhiteSpace(i.ExpectedVersion)))
            {
                return ValidationError(httpContext, "Items", "Each item must specify a valid ProductId and ExpectedVersion.");
            }

            var actorId = Guid.Parse(user.FindFirstValue(ClaimTypes.NameIdentifier)!);
            var result = await catalogService.BulkUpdateProductStateAsync(accessor.Current!.StoreId, command, ct);
            loggerFactory.CreateLogger("RetailFlow.Audit.Merchant")
                .LogInformation(
                    "Audit: MerchantProductsBulkStateUpdated StoreId={StoreId} TargetState={TargetState} Succeeded={Succeeded} Failed={Failed} ActorId={ActorId}",
                    accessor.Current.StoreId,
                    command.TargetState,
                    result.SucceededCount,
                    result.FailedCount,
                    actorId);
            return TypedResults.Ok(result);
        });

        group.MapPost("/products/export", async Task<IResult> (
            MerchantProductFilter filter,
            ClaimsPrincipal user,
            IStoreRequestContextAccessor accessor,
            IMerchantCatalogService catalogService,
            ILoggerFactory loggerFactory,
            CancellationToken ct) =>
        {
            var actorId = Guid.Parse(user.FindFirstValue(ClaimTypes.NameIdentifier)!);
            var bytes = await catalogService.ExportProductsCsvAsync(accessor.Current!.StoreId, filter ?? new MerchantProductFilter(), ct);
            loggerFactory.CreateLogger("RetailFlow.Audit.Merchant")
                .LogInformation(
                    "Audit: MerchantProductsCsvExported StoreId={StoreId} ByteCount={ByteCount} ActorId={ActorId}",
                    accessor.Current.StoreId,
                    bytes.Length,
                    actorId);
            return TypedResults.File(bytes, "text/csv; charset=utf-8", "products-export.csv");
        }).AddEndpointFilter<RequireStoreManagerEndpointFilter>();

        group.MapGet("/products/{productId:guid}/images", async Task<IResult> (
            Guid productId,
            IStoreRequestContextAccessor accessor,
            IMerchantCatalogService catalogService,
            CancellationToken ct) =>
        {
            var images = await catalogService.GetProductImagesAsync(accessor.Current!.StoreId, productId, ct);
            return images is null ? TypedResults.NotFound() : TypedResults.Ok(images);
        });

        group.MapPost("/products/{productId:guid}/images", async Task<IResult> (
            Guid productId,
            AddProductImageCommand command,
            ClaimsPrincipal user,
            IStoreRequestContextAccessor accessor,
            IMerchantCatalogService catalogService,
            ILoggerFactory loggerFactory,
            CancellationToken ct) =>
        {
            var img = await catalogService.AddProductImageAsync(accessor.Current!.StoreId, productId, command, ct);
            if (img is null) return TypedResults.NotFound();
            loggerFactory.CreateLogger("RetailFlow.Audit.Merchant")
                .LogInformation(
                    "Audit: MerchantProductImageAdded StoreId={StoreId} ProductId={ProductId} ImageId={ImageId} ActorId={ActorId}",
                    accessor.Current.StoreId,
                    productId,
                    img.Id,
                    user.FindFirstValue(ClaimTypes.NameIdentifier));
            return TypedResults.Created($"/api/stores/{accessor.Current.StoreSlug}/catalog/products/{productId}", img);
        });

        group.MapDelete("/products/{productId:guid}/images/{imageId:guid}", async Task<IResult> (
            Guid productId,
            Guid imageId,
            ClaimsPrincipal user,
            IStoreRequestContextAccessor accessor,
            IMerchantCatalogService catalogService,
            ILoggerFactory loggerFactory,
            CancellationToken ct) =>
        {
            var ok = await catalogService.RemoveProductImageAsync(accessor.Current!.StoreId, productId, imageId, ct);
            if (ok)
            {
                loggerFactory.CreateLogger("RetailFlow.Audit.Merchant")
                    .LogInformation(
                        "Audit: MerchantProductImageRemoved StoreId={StoreId} ProductId={ProductId} ImageId={ImageId} ActorId={ActorId}",
                        accessor.Current.StoreId,
                        productId,
                        imageId,
                        user.FindFirstValue(ClaimTypes.NameIdentifier));
            }

            return ok ? TypedResults.NoContent() : TypedResults.NotFound();
        });
    }
}
