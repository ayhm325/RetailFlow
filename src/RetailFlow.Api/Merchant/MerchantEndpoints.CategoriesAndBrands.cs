using System.Security.Claims;

using RetailFlow.Api.Hosting;
using RetailFlow.Application.Catalog;
using RetailFlow.Application.Stores;

namespace RetailFlow.Api.Merchant;

public static partial class MerchantEndpoints
{
    private static void MapCategoryAndBrandEndpoints(RouteGroupBuilder group)
    {
        group.MapGet("/categories", async Task<IResult> (
            IStoreRequestContextAccessor accessor,
            IMerchantCatalogService catalogService,
            CancellationToken ct) =>
        {
            var categories = await catalogService.GetCategoriesAsync(accessor.Current!.StoreId, ct);
            return TypedResults.Ok(categories);
        });

        group.MapGet("/categories/{categoryId:guid}", async Task<IResult> (
            Guid categoryId,
            HttpResponse response,
            IStoreRequestContextAccessor accessor,
            IMerchantCatalogService catalogService,
            CancellationToken ct) =>
        {
            var category = await catalogService.GetCategoryByIdAsync(accessor.Current!.StoreId, categoryId, ct);
            if (category is null) return TypedResults.NotFound();
            SetETag(response, category.Version);
            return TypedResults.Ok(category);
        });

        group.MapPost("/categories", async Task<IResult> (
            CreateCategoryCommand command,
            HttpResponse response,
            ClaimsPrincipal user,
            IStoreRequestContextAccessor accessor,
            IMerchantCatalogService catalogService,
            ILoggerFactory loggerFactory,
            CancellationToken ct) =>
        {
            var cat = await catalogService.CreateCategoryAsync(accessor.Current!.StoreId, command, ct);
            loggerFactory.CreateLogger("RetailFlow.Audit.Merchant")
                .LogInformation(
                    "Audit: MerchantCategoryCreated StoreId={StoreId} CategoryId={CategoryId} ActorId={ActorId}",
                    accessor.Current.StoreId,
                    cat.Id,
                    user.FindFirstValue(ClaimTypes.NameIdentifier));
            SetETag(response, cat.Version);
            return TypedResults.Created($"/api/stores/{accessor.Current.StoreSlug}/catalog/categories", cat);
        });

        group.MapPut("/categories/{categoryId:guid}", async Task<IResult> (
            Guid categoryId,
            UpdateCategoryCommand command,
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
            var cat = await catalogService.UpdateCategoryAsync(accessor.Current!.StoreId, categoryId, command, ifMatch, ct);
            if (cat is null) return TypedResults.NotFound();
            loggerFactory.CreateLogger("RetailFlow.Audit.Merchant")
                .LogInformation(
                    "Audit: MerchantCategoryUpdated StoreId={StoreId} CategoryId={CategoryId} ActorId={ActorId}",
                    accessor.Current.StoreId,
                    cat.Id,
                    user.FindFirstValue(ClaimTypes.NameIdentifier));
            SetETag(response, cat.Version);
            return TypedResults.Ok(cat);
        });

        group.MapDelete("/categories/{categoryId:guid}", async Task<IResult> (
            Guid categoryId,
            HttpRequest httpRequest,
            ClaimsPrincipal user,
            IStoreRequestContextAccessor accessor,
            IMerchantCatalogService catalogService,
            ILoggerFactory loggerFactory,
            CancellationToken ct) =>
        {
            var ifMatch = IfMatchHeaderParser.Parse(httpRequest);
            if (ifMatch.IsInvalid) return InvalidIfMatchHeader(httpRequest);
            var deleted = await catalogService.DeleteCategoryAsync(accessor.Current!.StoreId, categoryId, ifMatch, ct);
            if (!deleted) return TypedResults.NotFound();
            loggerFactory.CreateLogger("RetailFlow.Audit.Merchant")
                .LogInformation(
                    "Audit: MerchantCategoryDeleted StoreId={StoreId} CategoryId={CategoryId} ActorId={ActorId}",
                    accessor.Current.StoreId,
                    categoryId,
                    user.FindFirstValue(ClaimTypes.NameIdentifier));
            return TypedResults.NoContent();
        });

        group.MapGet("/brands", async Task<IResult> (
            IStoreRequestContextAccessor accessor,
            IMerchantCatalogService catalogService,
            CancellationToken ct) =>
        {
            var brands = await catalogService.GetBrandsAsync(accessor.Current!.StoreId, ct);
            return TypedResults.Ok(brands);
        });

        group.MapGet("/brands/{brandId:guid}", async Task<IResult> (
            Guid brandId,
            HttpResponse response,
            IStoreRequestContextAccessor accessor,
            IMerchantCatalogService catalogService,
            CancellationToken ct) =>
        {
            var brand = await catalogService.GetBrandByIdAsync(accessor.Current!.StoreId, brandId, ct);
            if (brand is null) return TypedResults.NotFound();
            SetETag(response, brand.Version);
            return TypedResults.Ok(brand);
        });

        group.MapPost("/brands", async Task<IResult> (
            CreateBrandCommand command,
            HttpResponse response,
            ClaimsPrincipal user,
            IStoreRequestContextAccessor accessor,
            IMerchantCatalogService catalogService,
            ILoggerFactory loggerFactory,
            CancellationToken ct) =>
        {
            var brand = await catalogService.CreateBrandAsync(accessor.Current!.StoreId, command, ct);
            loggerFactory.CreateLogger("RetailFlow.Audit.Merchant").LogInformation(
                "Audit: MerchantBrandCreated StoreId={StoreId} BrandId={BrandId} ActorId={ActorId}",
                accessor.Current.StoreId, brand.Id, user.FindFirstValue(ClaimTypes.NameIdentifier));
            SetETag(response, brand.Version);
            return TypedResults.Created($"/api/stores/{accessor.Current.StoreSlug}/merchant/brands/{brand.Id}", brand);
        });

        group.MapPut("/brands/{brandId:guid}", async Task<IResult> (
            Guid brandId,
            UpdateBrandCommand command,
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
            var brand = await catalogService.UpdateBrandAsync(accessor.Current!.StoreId, brandId, command, ifMatch, ct);
            if (brand is null) return TypedResults.NotFound();
            loggerFactory.CreateLogger("RetailFlow.Audit.Merchant").LogInformation(
                "Audit: MerchantBrandUpdated StoreId={StoreId} BrandId={BrandId} ActorId={ActorId}",
                accessor.Current.StoreId, brand.Id, user.FindFirstValue(ClaimTypes.NameIdentifier));
            SetETag(response, brand.Version);
            return TypedResults.Ok(brand);
        });

        group.MapDelete("/brands/{brandId:guid}", async Task<IResult> (
            Guid brandId,
            HttpRequest httpRequest,
            ClaimsPrincipal user,
            IStoreRequestContextAccessor accessor,
            IMerchantCatalogService catalogService,
            ILoggerFactory loggerFactory,
            CancellationToken ct) =>
        {
            var ifMatch = IfMatchHeaderParser.Parse(httpRequest);
            if (ifMatch.IsInvalid) return InvalidIfMatchHeader(httpRequest);
            var deleted = await catalogService.DeleteBrandAsync(accessor.Current!.StoreId, brandId, ifMatch, ct);
            if (!deleted) return TypedResults.NotFound();
            loggerFactory.CreateLogger("RetailFlow.Audit.Merchant").LogInformation(
                "Audit: MerchantBrandDeleted StoreId={StoreId} BrandId={BrandId} ActorId={ActorId}",
                accessor.Current.StoreId, brandId, user.FindFirstValue(ClaimTypes.NameIdentifier));
            return TypedResults.NoContent();
        });
    }
}
