using RetailFlow.Application.Catalog;
using RetailFlow.Api.Auth;
using RetailFlow.Application.Stores;

namespace RetailFlow.Api.Catalog;

/// <summary>Public, unauthenticated read-only storefront catalog endpoints.</summary>
public static class PublicCatalogEndpoints
{
    public static WebApplication MapPublicCatalogEndpoints(this WebApplication app)
    {
        ArgumentNullException.ThrowIfNull(app);
        var storeGroup = app.MapGroup("/api/stores/{slug}")
            .WithMetadata(new PortalKindMetadata(PortalKind.Storefront))
            .AddEndpointFilter<StoreResolutionEndpointFilter>();
        storeGroup.MapGet("", GetStoreIdentityAsync).WithName("GetPublicStoreIdentity")
            .Produces<PublicStoreIdentityDto>(StatusCodes.Status200OK).ProducesProblem(StatusCodes.Status404NotFound);
        storeGroup.MapGet("/delivery-zones", GetDeliveryZonesAsync).WithName("GetPublicStoreDeliveryZones")
            .Produces<PublicDeliveryZonesResponse>(StatusCodes.Status200OK).ProducesProblem(StatusCodes.Status404NotFound);

        var group = storeGroup.MapGroup("/catalog")
            .AddEndpointFilter(ApplyPublicCatalogCacheControlAsync);
        group.MapGet("/categories", GetCategoriesAsync).WithName("GetPublicStoreCategories")
            .Produces<CatalogCategoriesResponse>(StatusCodes.Status200OK);
        group.MapGet("/brands", GetBrandsAsync).WithName("GetPublicStoreBrands")
            .Produces<IReadOnlyList<StoreBrandDto>>(StatusCodes.Status200OK);
        group.MapGet("/filters", GetFilterFacetsAsync).WithName("GetPublicStoreCatalogFilters")
            .Produces<CatalogFilterFacetsDto>(StatusCodes.Status200OK);
        group.MapGet("/products", GetProductsAsync).WithName("GetPublicStoreProducts")
            .Produces<CatalogProductsResponse>(StatusCodes.Status200OK)
            .ProducesValidationProblem(StatusCodes.Status400BadRequest);
        group.MapGet("/products/{productId:guid}", GetProductDetailsAsync).WithName("GetPublicStoreProductDetails")
            .Produces<CatalogProductDetailsDto>(StatusCodes.Status200OK).ProducesProblem(StatusCodes.Status404NotFound);
        return app;
    }

    private static async Task<IResult> GetStoreIdentityAsync(IStoreRequestContextAccessor storeContextAccessor,
        IPublicCatalogQueryService catalogQueryService, CancellationToken cancellationToken)
    {
        var store = storeContextAccessor.Current ?? throw new InvalidOperationException("Store context was not resolved.");
        var response = await catalogQueryService.GetStoreIdentityAsync(store, cancellationToken);
        return response is null ? TypedResults.NotFound() : TypedResults.Ok(response);
    }

    private static async Task<IResult> GetDeliveryZonesAsync(IStoreRequestContextAccessor storeContextAccessor,
        IPublicCatalogQueryService catalogQueryService, CancellationToken cancellationToken)
    {
        var store = storeContextAccessor.Current ?? throw new InvalidOperationException("Store context was not resolved.");
        var response = await catalogQueryService.GetEnabledDeliveryZonesAsync(store, cancellationToken);
        return response is null ? TypedResults.NotFound() : TypedResults.Ok(response);
    }

    private static async Task<IResult> GetCategoriesAsync(IStoreRequestContextAccessor accessor,
        IPublicCatalogQueryService service, CancellationToken cancellationToken)
    {
        var store = accessor.Current ?? throw new InvalidOperationException("Store context was not resolved.");
        return TypedResults.Ok(await service.GetCategoriesAsync(store, cancellationToken));
    }

    private static async Task<IResult> GetBrandsAsync(IStoreRequestContextAccessor accessor,
        IPublicCatalogQueryService service, CancellationToken cancellationToken)
    {
        var store = accessor.Current ?? throw new InvalidOperationException("Store context was not resolved.");
        return TypedResults.Ok(await service.GetBrandsAsync(store, cancellationToken));
    }

    private static async Task<IResult> GetFilterFacetsAsync(string? categorySlug,
        IStoreRequestContextAccessor accessor, IPublicCatalogQueryService service, CancellationToken cancellationToken)
    {
        var store = accessor.Current ?? throw new InvalidOperationException("Store context was not resolved.");
        return TypedResults.Ok(await service.GetFilterFacetsAsync(store, Normalize(categorySlug), cancellationToken));
    }

    private static async Task<IResult> GetProductsAsync(
        int? page, int? pageSize, string? search, Guid? categoryId, string? categorySlug, string? sort,
        decimal? minPrice, decimal? maxPrice, bool? inStock, string[]? manufacturer, string[]? cpuBrand,
        string[]? gpuBrand, string[]? ramCapacity, string[]? ramType, string[]? ssdCapacity,
        string? brandSlug, bool? onSale, bool? featuredOnly, int? seed,
        IStoreRequestContextAccessor accessor, IPublicCatalogQueryService service, CancellationToken cancellationToken)
    {
        var errors = new Dictionary<string, string[]>(StringComparer.OrdinalIgnoreCase);
        var resolvedPage = page ?? CatalogProductsQuery.DefaultPage;
        if (resolvedPage < 1) errors["page"] = ["Page must be greater than or equal to 1."];
        var resolvedPageSize = pageSize ?? CatalogProductsQuery.DefaultPageSize;
        if (resolvedPageSize < 1 || resolvedPageSize > CatalogProductsQuery.MaxPageSize)
            errors["pageSize"] = [$"PageSize must be between 1 and {CatalogProductsQuery.MaxPageSize}."];
        var normalizedSearch = Normalize(search);
        if (normalizedSearch is { Length: > CatalogProductsQuery.MaxSearchLength })
            errors["search"] = [$"Search must not exceed {CatalogProductsQuery.MaxSearchLength} characters."];
        if (!CatalogProductsQuery.TryParseSort(sort, out var resolvedSort))
            errors["sort"] = ["Sort must be one of: newest, price_asc, price_desc, name_asc, name_desc, popular, discount, random."];
        if (minPrice < 0 || maxPrice < 0 || (minPrice.HasValue && maxPrice.HasValue && minPrice > maxPrice))
            errors["price"] = ["Price range must be non-negative and minimum cannot exceed maximum."];

        ValidateFacet(manufacturer, "manufacturer", errors);
        ValidateFacet(cpuBrand, "cpuBrand", errors);
        ValidateFacet(gpuBrand, "gpuBrand", errors);
        ValidateFacet(ramCapacity, "ramCapacity", errors);
        ValidateFacet(ramType, "ramType", errors);
        ValidateFacet(ssdCapacity, "ssdCapacity", errors);
        if (errors.Count > 0) return TypedResults.ValidationProblem(errors);

        var store = accessor.Current ?? throw new InvalidOperationException("Store context was not resolved.");
        var query = new CatalogProductsQuery(resolvedPage, resolvedPageSize, normalizedSearch, categoryId,
            Normalize(categorySlug), resolvedSort, minPrice, maxPrice, inStock,
            NormalizeValues(manufacturer), NormalizeValues(cpuBrand), NormalizeValues(gpuBrand),
            NormalizeValues(ramCapacity), NormalizeValues(ramType), NormalizeValues(ssdCapacity),
            Normalize(brandSlug), onSale, featuredOnly, seed);
        return TypedResults.Ok(await service.GetProductsAsync(store, query, cancellationToken));
    }

    private static async Task<IResult> GetProductDetailsAsync(Guid productId,
        IStoreRequestContextAccessor accessor, IPublicCatalogQueryService service, CancellationToken cancellationToken)
    {
        var store = accessor.Current ?? throw new InvalidOperationException("Store context was not resolved.");
        var product = await service.GetProductDetailsAsync(store, productId, cancellationToken);
        return product is null
            ? TypedResults.Problem(statusCode: StatusCodes.Status404NotFound, title: "Product not found",
                detail: "The requested product was not found in this store.")
            : TypedResults.Ok(product);
    }

    private static async ValueTask<object?> ApplyPublicCatalogCacheControlAsync(
        EndpointFilterInvocationContext context,
        EndpointFilterDelegate next)
    {
        var result = await next(context);
        var httpContext = context.HttpContext;
        if (HttpMethods.IsGet(httpContext.Request.Method) &&
            result is IStatusCodeHttpResult { StatusCode: StatusCodes.Status200OK } &&
            !httpContext.Response.Headers.ContainsKey("Cache-Control"))
        {
            httpContext.Response.Headers.CacheControl = "public, max-age=30, stale-while-revalidate=60";
        }

        return result;
    }

    private static string? Normalize(string? value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();
    private static IReadOnlyList<string>? NormalizeValues(string[]? values) => values is null
        ? null : values.Select(value => value.Trim()).Where(value => value.Length > 0).Distinct(StringComparer.OrdinalIgnoreCase).ToArray();

    private static void ValidateFacet(string[]? values, string key, IDictionary<string, string[]> errors)
    {
        if (values is { Length: > CatalogProductsQuery.MaxFacetValues })
            errors[key] = [$"At most {CatalogProductsQuery.MaxFacetValues} values are allowed per filter."];
        else if (values?.Any(value => string.IsNullOrWhiteSpace(value) || value.Length > 120) == true)
            errors[key] = ["Filter values must be non-empty and no longer than 120 characters."];
    }
}
