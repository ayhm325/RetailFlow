using System.Security.Claims;

using RetailFlow.Api.Catalog;
using RetailFlow.Api.Hosting;
using RetailFlow.Application.Catalog;
using RetailFlow.Application.Finance;
using RetailFlow.Application.Inventory;
using RetailFlow.Application.Notifications;
using RetailFlow.Application.Orders;
using RetailFlow.Application.Returns;
using RetailFlow.Application.Stores;
using RetailFlow.Domain.Inventory;
using RetailFlow.Domain.Orders;

namespace RetailFlow.Api.Merchant;

public static class MerchantEndpoints
{
    public const int MaxRetryDeliveryNoteLength = 500;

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

    public static WebApplication MapMerchantEndpoints(this WebApplication app)
    {
        ArgumentNullException.ThrowIfNull(app);

        var group = app.MapGroup("/api/stores/{slug}/merchant")
            .WithTags("Merchant")
            .RequireAuthorization("MerchantOwner")
            .WithSensitiveNoStoreCacheControl()
            .AddEndpointFilter<StoreResolutionEndpointFilter>()
            .AddEndpointFilter<TenantClaimMatchEndpointFilter>();

        group.MapGet("/settings", async Task<IResult> (
            HttpResponse response,
            IStoreRequestContextAccessor accessor,
            IMerchantStoreService storeService,
            CancellationToken ct) =>
        {
            var settings = await storeService.GetSettingsAsync(accessor.Current!.StoreId, ct);
            if (settings is null) return TypedResults.NotFound();
            SetETag(response, settings.SettingsVersion);
            return TypedResults.Ok(settings);
        });

        group.MapPut("/branding", async Task<IResult> (
            UpdateStoreBrandingCommand command,
            HttpRequest httpRequest,
            HttpResponse response,
            ClaimsPrincipal user,
            IStoreRequestContextAccessor accessor,
            IMerchantStoreService storeService,
            ILoggerFactory loggerFactory,
            CancellationToken ct) =>
        {
            var ifMatch = IfMatchHeaderParser.Parse(httpRequest);
            var updated = await storeService.UpdateBrandingAsync(accessor.Current!.StoreId, command, ifMatch, ct);
            if (updated is null) return TypedResults.NotFound();

            loggerFactory.CreateLogger("RetailFlow.Audit.Merchant")
                .LogInformation(
                    "Audit: MerchantStoreBrandingUpdated StoreId={StoreId} ActorId={ActorId}",
                    accessor.Current.StoreId,
                    user.FindFirstValue(ClaimTypes.NameIdentifier));

            SetETag(response, updated.StoreVersion);
            return TypedResults.Ok(updated);
        });

        group.MapPut("/addresses", async Task<IResult> (
            UpdateStoreAddressesCommand command,
            HttpRequest httpRequest,
            HttpResponse response,
            ClaimsPrincipal user,
            IStoreRequestContextAccessor accessor,
            IMerchantStoreService storeService,
            ILoggerFactory loggerFactory,
            CancellationToken ct) =>
        {
            var ifMatch = IfMatchHeaderParser.Parse(httpRequest);
            var updated = await storeService.UpdateAddressesAsync(accessor.Current!.StoreId, command, ifMatch, ct);
            if (updated is null) return TypedResults.NotFound();

            loggerFactory.CreateLogger("RetailFlow.Audit.Merchant")
                .LogInformation(
                    "Audit: MerchantStoreAddressesUpdated StoreId={StoreId} ActorId={ActorId}",
                    accessor.Current.StoreId,
                    user.FindFirstValue(ClaimTypes.NameIdentifier));

            SetETag(response, updated.SettingsVersion);
            return TypedResults.Ok(updated);
        });

        group.MapPut("/badge-policy", async Task<IResult> (
            UpdateStoreBadgePolicyCommand command,
            HttpRequest httpRequest,
            HttpResponse response,
            ClaimsPrincipal user,
            IStoreRequestContextAccessor accessor,
            IMerchantStoreService storeService,
            ILoggerFactory loggerFactory,
            CancellationToken ct) =>
        {
            var ifMatch = IfMatchHeaderParser.Parse(httpRequest);
            var updated = await storeService.UpdateBadgePolicyAsync(accessor.Current!.StoreId, command, ifMatch, ct);
            if (updated is null) return TypedResults.NotFound();

            loggerFactory.CreateLogger("RetailFlow.Audit.Merchant")
                .LogInformation(
                    "Audit: MerchantBadgePolicyUpdated StoreId={StoreId} NewProductBadgeDays={NewProductBadgeDays} MinDiscountBadgePercent={MinDiscountBadgePercent} ActorId={ActorId}",
                    accessor.Current.StoreId,
                    command.NewProductBadgeDays,
                    command.MinDiscountBadgePercent,
                    user.FindFirstValue(ClaimTypes.NameIdentifier));

            SetETag(response, updated.SettingsVersion);
            return TypedResults.Ok(updated);
        });

        group.MapGet("/inventory-policy", async Task<IResult> (
            IStoreRequestContextAccessor accessor,
            IMerchantStoreService storeService,
            CancellationToken ct) =>
        {
            var policy = await storeService.GetInventoryPolicyAsync(accessor.Current!.StoreId, ct);
            return policy is null ? TypedResults.NotFound() : TypedResults.Ok(policy);
        });

        group.MapPut("/inventory-policy", async Task<IResult> (
            UpdateStoreInventoryPolicyCommand command,
            HttpRequest httpRequest,
            HttpResponse response,
            ClaimsPrincipal user,
            IStoreRequestContextAccessor accessor,
            IMerchantStoreService storeService,
            ILoggerFactory loggerFactory,
            CancellationToken ct) =>
        {
            var ifMatch = IfMatchHeaderParser.Parse(httpRequest);
            var updated = await storeService.UpdateInventoryPolicyAsync(accessor.Current!.StoreId, command, ifMatch, ct);
            if (updated is null) return TypedResults.NotFound();

            loggerFactory.CreateLogger("RetailFlow.Audit.Merchant")
                .LogInformation(
                    "Audit: MerchantInventoryPolicyUpdated StoreId={StoreId} LowStockThreshold={LowStockThreshold} ActorId={ActorId}",
                    accessor.Current.StoreId,
                    command.LowStockThreshold,
                    user.FindFirstValue(ClaimTypes.NameIdentifier));

            SetETag(response, updated.SettingsVersion);
            return TypedResults.Ok(updated);
        });

        group.MapPut("/fulfillment-options", async Task<IResult> (
            UpdateFulfillmentOptionsCommand command,
            HttpRequest httpRequest,
            HttpResponse response,
            ClaimsPrincipal user,
            IStoreRequestContextAccessor accessor,
            IMerchantStoreService storeService,
            ILoggerFactory loggerFactory,
            CancellationToken ct) =>
        {
            var ifMatch = IfMatchHeaderParser.Parse(httpRequest);
            var updated = await storeService.UpdateFulfillmentOptionsAsync(accessor.Current!.StoreId, command, ifMatch, ct);
            if (updated is null) return TypedResults.NotFound();

            loggerFactory.CreateLogger("RetailFlow.Audit.Merchant")
                .LogInformation(
                    "Audit: MerchantFulfillmentOptionsUpdated StoreId={StoreId} DeliveryEnabled={DeliveryEnabled} PickupEnabled={PickupEnabled} ActorId={ActorId}",
                    accessor.Current.StoreId,
                    command.DeliveryEnabled,
                    command.PickupEnabled,
                    user.FindFirstValue(ClaimTypes.NameIdentifier));

            SetETag(response, updated.SettingsVersion);
            return TypedResults.Ok(updated);
        });

        group.MapGet("/overview/summary", async Task<IResult> (
            int? days,
            string? preset,
            DateOnly? fromDate,
            DateOnly? toDate,
            string? compare,
            string? topProductsSort,
            IStoreRequestContextAccessor accessor,
            IMerchantOverviewService overviewService,
            CancellationToken ct) =>
        {
            var resolvedPreset = !string.IsNullOrWhiteSpace(preset)
                ? preset
                : days switch
                {
                    7 => "last7",
                    90 => "last90",
                    _ => "last30"
                };

            var query = new MerchantOverviewQuery(
                Preset: resolvedPreset,
                FromDate: fromDate,
                ToDate: toDate,
                Compare: string.IsNullOrWhiteSpace(compare) ? "previous_period" : compare,
                TopProductsSort: string.IsNullOrWhiteSpace(topProductsSort) ? "units" : topProductsSort);

            var summary = await overviewService.GetOverviewSummaryAsync(
                accessor.Current!.StoreId,
                query,
                ct);
            return TypedResults.Ok(summary);
        });

        group.MapGet("/customers/count", async Task<IResult> (
            IStoreRequestContextAccessor accessor,
            IMerchantStoreService storeService,
            CancellationToken ct) =>
        {
            var registeredCustomers = await storeService.GetRegisteredCustomerCountAsync(accessor.Current!.StoreId, ct);
            return TypedResults.Ok(new { registeredCustomers });
        });

        group.MapGet("/customers", async Task<IResult> (
            bool? hasOrders,
            bool? isActive,
            int? page,
            int? pageSize,
            IStoreRequestContextAccessor accessor,
            IMerchantStoreService storeService,
            CancellationToken ct) =>
        {
            var customers = await storeService.GetCustomersAsync(
                accessor.Current!.StoreId,
                new MerchantCustomerFilter(HasOrders: hasOrders, IsActive: isActive),
                page ?? 1,
                pageSize ?? 20,
                ct);
            return TypedResults.Ok(customers);
        });

        group.MapPost("/customers/search", async Task<IResult> (
            MerchantCustomerSearchRequest request,
            IStoreRequestContextAccessor accessor,
            IMerchantStoreService storeService,
            CancellationToken ct) =>
        {
            var customers = await storeService.GetCustomersAsync(
                accessor.Current!.StoreId,
                new MerchantCustomerFilter(
                    Query: request.Query,
                    HasOrders: request.HasOrders,
                    IsActive: request.IsActive),
                request.Page,
                request.PageSize,
                ct);
            return TypedResults.Ok(customers);
        });

        group.MapGet("/customers/{customerId:guid}", async Task<IResult> (
            Guid customerId,
            IStoreRequestContextAccessor accessor,
            IMerchantStoreService storeService,
            CancellationToken ct) =>
        {
            var customer = await storeService.GetCustomerByIdAsync(accessor.Current!.StoreId, customerId, ct);
            return customer is null ? TypedResults.NotFound() : TypedResults.Ok(customer);
        });

        group.MapGet("/customers/{customerId:guid}/orders", async Task<IResult> (
            Guid customerId,
            int? page,
            int? pageSize,
            IStoreRequestContextAccessor accessor,
            IMerchantStoreService storeService,
            IOrderService orderService,
            CancellationToken ct) =>
        {
            var customer = await storeService.GetCustomerByIdAsync(accessor.Current!.StoreId, customerId, ct);
            if (customer is null) return TypedResults.NotFound();

            var orders = await orderService.GetMerchantOrdersAsync(
                accessor.Current.StoreId,
                new MerchantOrderFilter(CustomerId: customerId),
                page ?? 1,
                pageSize ?? 20,
                ct);
            return TypedResults.Ok(orders);
        });

        group.MapGet("/delivery-zones", async Task<IResult> (
            IStoreRequestContextAccessor accessor,
            IMerchantStoreService storeService,
            CancellationToken ct) =>
        {
            var zones = await storeService.GetDeliveryZonesAsync(accessor.Current!.StoreId, ct);
            return TypedResults.Ok(zones);
        });

        group.MapGet("/delivery-zones/{zoneId:guid}", async Task<IResult> (
            Guid zoneId,
            HttpResponse response,
            IStoreRequestContextAccessor accessor,
            IMerchantStoreService storeService,
            CancellationToken ct) =>
        {
            var zone = await storeService.GetDeliveryZoneByIdAsync(accessor.Current!.StoreId, zoneId, ct);
            if (zone is null) return TypedResults.NotFound();
            SetETag(response, zone.Version);
            return TypedResults.Ok(zone);
        });

        group.MapPost("/delivery-zones", async Task<IResult> (
            CreateDeliveryZoneCommand command,
            HttpResponse response,
            ClaimsPrincipal user,
            IStoreRequestContextAccessor accessor,
            IMerchantStoreService storeService,
            ILoggerFactory loggerFactory,
            CancellationToken ct) =>
        {
            var zone = await storeService.CreateDeliveryZoneAsync(accessor.Current!.StoreId, command, ct);
            loggerFactory.CreateLogger("RetailFlow.Audit.Merchant")
                .LogInformation(
                    "Audit: MerchantDeliveryZoneCreated StoreId={StoreId} ZoneId={ZoneId} ActorId={ActorId}",
                    accessor.Current.StoreId,
                    zone.Id,
                    user.FindFirstValue(ClaimTypes.NameIdentifier));
            SetETag(response, zone.Version);
            return TypedResults.Created($"/api/stores/{accessor.Current.StoreSlug}/delivery-zones", zone);
        });

        group.MapPut("/delivery-zones/{zoneId:guid}", async Task<IResult> (
            Guid zoneId,
            UpdateDeliveryZoneCommand command,
            HttpRequest httpRequest,
            HttpResponse response,
            ClaimsPrincipal user,
            IStoreRequestContextAccessor accessor,
            IMerchantStoreService storeService,
            ILoggerFactory loggerFactory,
            CancellationToken ct) =>
        {
            var ifMatch = IfMatchHeaderParser.Parse(httpRequest);
            var zone = await storeService.UpdateDeliveryZoneAsync(accessor.Current!.StoreId, zoneId, command, ifMatch, ct);
            if (zone is null) return TypedResults.NotFound();
            loggerFactory.CreateLogger("RetailFlow.Audit.Merchant")
                .LogInformation(
                    "Audit: MerchantDeliveryZoneUpdated StoreId={StoreId} ZoneId={ZoneId} ActorId={ActorId}",
                    accessor.Current.StoreId,
                    zone.Id,
                    user.FindFirstValue(ClaimTypes.NameIdentifier));
            SetETag(response, zone.Version);
            return TypedResults.Ok(zone);
        });

        group.MapDelete("/delivery-zones/{zoneId:guid}", async Task<IResult> (
            Guid zoneId,
            HttpRequest httpRequest,
            ClaimsPrincipal user,
            IStoreRequestContextAccessor accessor,
            IMerchantStoreService storeService,
            ILoggerFactory loggerFactory,
            CancellationToken ct) =>
        {
            var ifMatch = IfMatchHeaderParser.Parse(httpRequest);
            var deleted = await storeService.DeleteDeliveryZoneAsync(accessor.Current!.StoreId, zoneId, ifMatch, ct);
            if (!deleted) return TypedResults.NotFound();
            loggerFactory.CreateLogger("RetailFlow.Audit.Merchant")
                .LogInformation(
                    "Audit: MerchantDeliveryZoneDeleted StoreId={StoreId} ZoneId={ZoneId} ActorId={ActorId}",
                    accessor.Current.StoreId,
                    zoneId,
                    user.FindFirstValue(ClaimTypes.NameIdentifier));
            return TypedResults.NoContent();
        });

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
            var deleted = await catalogService.DeleteBrandAsync(accessor.Current!.StoreId, brandId, ifMatch, ct);
            if (!deleted) return TypedResults.NotFound();
            loggerFactory.CreateLogger("RetailFlow.Audit.Merchant").LogInformation(
                "Audit: MerchantBrandDeleted StoreId={StoreId} BrandId={BrandId} ActorId={ActorId}",
                accessor.Current.StoreId, brandId, user.FindFirstValue(ClaimTypes.NameIdentifier));
            return TypedResults.NoContent();
        });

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
        });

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

        group.MapGet("/orders/saved-views", async Task<IResult> (
            ClaimsPrincipal user,
            IStoreRequestContextAccessor accessor,
            IMerchantSavedOrderViewService savedViewService,
            CancellationToken ct) =>
        {
            var actorId = Guid.Parse(user.FindFirstValue(ClaimTypes.NameIdentifier)!);
            var views = await savedViewService.ListAsync(accessor.Current!.StoreId, actorId, ct);
            return TypedResults.Ok(views);
        });

        group.MapGet("/orders/saved-views/{viewId:guid}", async Task<IResult> (
            Guid viewId,
            ClaimsPrincipal user,
            IStoreRequestContextAccessor accessor,
            IMerchantSavedOrderViewService savedViewService,
            HttpResponse response,
            CancellationToken ct) =>
        {
            var actorId = Guid.Parse(user.FindFirstValue(ClaimTypes.NameIdentifier)!);
            var view = await savedViewService.GetByIdAsync(accessor.Current!.StoreId, actorId, viewId, ct);
            if (view is null) return TypedResults.NotFound();
            SetETag(response, view.Version);
            return TypedResults.Ok(view);
        });

        group.MapPost("/orders/saved-views", async Task<IResult> (
            CreateSavedOrderViewRequest request,
            ClaimsPrincipal user,
            HttpContext httpContext,
            IStoreRequestContextAccessor accessor,
            IMerchantSavedOrderViewService savedViewService,
            HttpResponse response,
            CancellationToken ct) =>
        {
            if (string.IsNullOrWhiteSpace(request.Name) || request.Name.Trim().Length > MerchantSavedOrderView.MaxNameLength)
            {
                return ValidationError(httpContext, "name", $"Saved view name must be between 1 and {MerchantSavedOrderView.MaxNameLength} characters.");
            }

            if (!SavedOrderViewDefinitionValidator.TryValidateAndNormalize(
                    request.Definition,
                    out var normalizedDef,
                    out var errorField,
                    out var errorMessage))
            {
                return ValidationError(httpContext, errorField!, errorMessage!);
            }

            var actorId = Guid.Parse(user.FindFirstValue(ClaimTypes.NameIdentifier)!);
            try
            {
                var created = await savedViewService.CreateAsync(
                    accessor.Current!.StoreId,
                    actorId,
                    new CreateSavedOrderViewCommand(request.Name, normalizedDef, request.IsDefault),
                    ct);
                SetETag(response, created.Version);
                return TypedResults.Created(
                    $"/api/stores/{Uri.EscapeDataString(accessor.Current.StoreSlug)}/merchant/orders/saved-views/{created.Id}",
                    created);
            }
            catch (InvalidOperationException ex)
            {
                return ValidationError(httpContext, "name", ex.Message);
            }
        });

        group.MapPut("/orders/saved-views/{viewId:guid}", async Task<IResult> (
            Guid viewId,
            UpdateSavedOrderViewRequest request,
            ClaimsPrincipal user,
            HttpContext httpContext,
            HttpRequest httpRequest,
            IStoreRequestContextAccessor accessor,
            IMerchantSavedOrderViewService savedViewService,
            HttpResponse response,
            CancellationToken ct) =>
        {
            var ifMatch = IfMatchHeaderParser.Parse(httpRequest);
            if (ifMatch.IsInvalid) return InvalidIfMatchHeader(httpRequest);

            if (request.Name is not null && (string.IsNullOrWhiteSpace(request.Name) || request.Name.Trim().Length > MerchantSavedOrderView.MaxNameLength))
            {
                return ValidationError(httpContext, "name", $"Saved view name must be between 1 and {MerchantSavedOrderView.MaxNameLength} characters.");
            }

            MerchantSavedOrderViewDefinitionDto? normalizedDef = null;
            if (request.Definition is not null)
            {
                if (!SavedOrderViewDefinitionValidator.TryValidateAndNormalize(
                        request.Definition,
                        out normalizedDef,
                        out var errorField,
                        out var errorMessage))
                {
                    return ValidationError(httpContext, errorField!, errorMessage!);
                }
            }

            var actorId = Guid.Parse(user.FindFirstValue(ClaimTypes.NameIdentifier)!);
            try
            {
                var updated = await savedViewService.UpdateAsync(
                    accessor.Current!.StoreId,
                    actorId,
                    viewId,
                    new UpdateSavedOrderViewCommand(request.Name, normalizedDef),
                    ifMatch,
                    ct);
                if (updated is null) return TypedResults.NotFound();
                SetETag(response, updated.Version);
                return TypedResults.Ok(updated);
            }
            catch (InvalidOperationException ex)
            {
                return ValidationError(httpContext, "name", ex.Message);
            }
        });

        group.MapPost("/orders/saved-views/{viewId:guid}/duplicate", async Task<IResult> (
            Guid viewId,
            ClaimsPrincipal user,
            HttpContext httpContext,
            IStoreRequestContextAccessor accessor,
            IMerchantSavedOrderViewService savedViewService,
            HttpResponse response,
            CancellationToken ct) =>
        {
            var actorId = Guid.Parse(user.FindFirstValue(ClaimTypes.NameIdentifier)!);
            try
            {
                var copy = await savedViewService.DuplicateAsync(accessor.Current!.StoreId, actorId, viewId, ct);
                if (copy is null) return TypedResults.NotFound();
                SetETag(response, copy.Version);
                return TypedResults.Created(
                    $"/api/stores/{Uri.EscapeDataString(accessor.Current.StoreSlug)}/merchant/orders/saved-views/{copy.Id}",
                    copy);
            }
            catch (InvalidOperationException ex)
            {
                return ValidationError(httpContext, "name", ex.Message);
            }
        });

        group.MapPut("/orders/saved-views/{viewId:guid}/default", async Task<IResult> (
            Guid viewId,
            SetSavedOrderViewDefaultRequest request,
            ClaimsPrincipal user,
            HttpRequest httpRequest,
            IStoreRequestContextAccessor accessor,
            IMerchantSavedOrderViewService savedViewService,
            HttpResponse response,
            CancellationToken ct) =>
        {
            var ifMatch = IfMatchHeaderParser.Parse(httpRequest);
            if (ifMatch.IsInvalid) return InvalidIfMatchHeader(httpRequest);

            var actorId = Guid.Parse(user.FindFirstValue(ClaimTypes.NameIdentifier)!);
            var updated = await savedViewService.SetDefaultAsync(
                accessor.Current!.StoreId,
                actorId,
                viewId,
                request.IsDefault,
                ifMatch,
                ct);
            if (updated is null) return TypedResults.NotFound();
            SetETag(response, updated.Version);
            return TypedResults.Ok(updated);
        });

        group.MapDelete("/orders/saved-views/{viewId:guid}", async Task<IResult> (
            Guid viewId,
            ClaimsPrincipal user,
            HttpRequest httpRequest,
            IStoreRequestContextAccessor accessor,
            IMerchantSavedOrderViewService savedViewService,
            CancellationToken ct) =>
        {
            var ifMatch = IfMatchHeaderParser.Parse(httpRequest);
            if (ifMatch.IsInvalid) return InvalidIfMatchHeader(httpRequest);

            var actorId = Guid.Parse(user.FindFirstValue(ClaimTypes.NameIdentifier)!);
            var deleted = await savedViewService.DeleteAsync(accessor.Current!.StoreId, actorId, viewId, ifMatch, ct);
            return deleted ? TypedResults.NoContent() : TypedResults.NotFound();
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
        });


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

        group.MapGet("/notifications", async Task<IResult> (
            bool? unreadOnly,
            int? page,
            int? pageSize,
            ClaimsPrincipal user,
            IStoreRequestContextAccessor accessor,
            IMerchantNotificationInboxService inboxService,
            CancellationToken ct) =>
        {
            var actorId = Guid.Parse(user.FindFirstValue(ClaimTypes.NameIdentifier)!);
            var safePage = page.HasValue && page.Value >= 1 ? page.Value : 1;
            var safePageSize = pageSize.HasValue ? Math.Clamp(pageSize.Value, 1, 50) : 20;
            var result = await inboxService.GetInboxAsync(
                accessor.Current!.StoreId,
                actorId,
                unreadOnly,
                safePage,
                safePageSize,
                ct);
            return TypedResults.Ok(result);
        });

        group.MapGet("/notifications/unread-count", async Task<IResult> (
            ClaimsPrincipal user,
            IStoreRequestContextAccessor accessor,
            IMerchantNotificationInboxService inboxService,
            CancellationToken ct) =>
        {
            var actorId = Guid.Parse(user.FindFirstValue(ClaimTypes.NameIdentifier)!);
            var unreadCount = await inboxService.GetUnreadCountAsync(accessor.Current!.StoreId, actorId, ct);
            return TypedResults.Ok(new MerchantNotificationUnreadCountDto(unreadCount));
        });

        group.MapPost("/notifications/{notificationId:guid}/read", async Task<IResult> (
            Guid notificationId,
            HttpContext httpContext,
            ClaimsPrincipal user,
            IStoreRequestContextAccessor accessor,
            IMerchantNotificationInboxService inboxService,
            CancellationToken ct) =>
        {
            if (notificationId == Guid.Empty)
            {
                return ValidationError(httpContext, "notificationId", "NotificationId is required.");
            }

            var actorId = Guid.Parse(user.FindFirstValue(ClaimTypes.NameIdentifier)!);
            var updated = await inboxService.MarkAsReadAsync(accessor.Current!.StoreId, actorId, notificationId, ct);
            return updated is null ? TypedResults.NotFound() : TypedResults.Ok(updated);
        });

        group.MapPost("/notifications/read-all", async Task<IResult> (
            ClaimsPrincipal user,
            IStoreRequestContextAccessor accessor,
            IMerchantNotificationInboxService inboxService,
            CancellationToken ct) =>
        {
            var actorId = Guid.Parse(user.FindFirstValue(ClaimTypes.NameIdentifier)!);
            var markedCount = await inboxService.MarkAllAsReadAsync(accessor.Current!.StoreId, actorId, ct);
            return TypedResults.Ok(new { markedCount });
        });

        group.MapGet("/reports/sales", async Task<IResult> (
            string? preset,
            string? fromDate,
            string? toDate,
            string? compare,
            HttpContext httpContext,
            IStoreRequestContextAccessor accessor,
            IMerchantReportsService reportsService,
            CancellationToken ct) =>
        {
            try
            {
                var query = new MerchantReportQuery(
                    Preset: string.IsNullOrWhiteSpace(preset) ? "last30" : preset,
                    FromDate: fromDate,
                    ToDate: toDate,
                    Compare: string.IsNullOrWhiteSpace(compare) ? "previous" : compare);
                return TypedResults.Ok(await reportsService.GetSalesReportAsync(accessor.Current!.StoreId, query, ct));
            }
            catch (ArgumentException ex)
            {
                return ValidationError(httpContext, ex.ParamName ?? "query", ex.Message);
            }
        });

        group.MapGet("/reports/orders", async Task<IResult> (
            string? preset,
            string? fromDate,
            string? toDate,
            HttpContext httpContext,
            IStoreRequestContextAccessor accessor,
            IMerchantReportsService reportsService,
            CancellationToken ct) =>
        {
            try
            {
                var query = new MerchantReportQuery(
                    Preset: string.IsNullOrWhiteSpace(preset) ? "last30" : preset,
                    FromDate: fromDate,
                    ToDate: toDate,
                    Compare: "none");
                return TypedResults.Ok(await reportsService.GetOrdersReportAsync(accessor.Current!.StoreId, query, ct));
            }
            catch (ArgumentException ex)
            {
                return ValidationError(httpContext, ex.ParamName ?? "query", ex.Message);
            }
        });

        group.MapGet("/reports/inventory", async Task<IResult> (
            string? preset,
            string? fromDate,
            string? toDate,
            HttpContext httpContext,
            IStoreRequestContextAccessor accessor,
            IMerchantReportsService reportsService,
            CancellationToken ct) =>
        {
            try
            {
                var query = new MerchantReportQuery(
                    Preset: string.IsNullOrWhiteSpace(preset) ? "last30" : preset,
                    FromDate: fromDate,
                    ToDate: toDate,
                    Compare: "none");
                return TypedResults.Ok(await reportsService.GetInventoryReportAsync(accessor.Current!.StoreId, query, ct));
            }
            catch (ArgumentException ex)
            {
                return ValidationError(httpContext, ex.ParamName ?? "query", ex.Message);
            }
        });

        group.MapGet("/finance/overview", async Task<IResult> (
            IStoreRequestContextAccessor accessor,
            IFinancialOperationsService financeService,
            CancellationToken ct) =>
            TypedResults.Ok(await financeService.GetOverviewAsync(accessor.Current!.StoreId, ct)));

        group.MapGet("/finance/ledger", async Task<IResult> (
            Guid? orderId,
            int? page,
            int? pageSize,
            IStoreRequestContextAccessor accessor,
            IFinancialOperationsService financeService,
            CancellationToken ct) =>
        {
            var safePage = page.HasValue && page.Value >= 1 ? page.Value : 1;
            var safePageSize = pageSize.HasValue ? Math.Clamp(pageSize.Value, 1, 50) : 20;
            return TypedResults.Ok(await financeService.GetLedgerAsync(accessor.Current!.StoreId, orderId, safePage, safePageSize, ct));
        });

        group.MapPost("/finance/ledger/adjustments", async Task<IResult> (
            RecordCodAdjustmentCommand command,
            HttpContext httpContext,
            ClaimsPrincipal user,
            IStoreRequestContextAccessor accessor,
            IFinancialOperationsService financeService,
            ILoggerFactory loggerFactory,
            CancellationToken ct) =>
        {
            if (command.OrderId == Guid.Empty)
            {
                return ValidationError(httpContext, "OrderId", "OrderId is required.");
            }

            if (command.AmountDelta == 0m)
            {
                return ValidationError(httpContext, "AmountDelta", "AmountDelta must be non-zero.");
            }

            if (string.IsNullOrWhiteSpace(command.Reason))
            {
                return ValidationError(httpContext, "Reason", "Reason is required.");
            }

            var actorId = Guid.Parse(user.FindFirstValue(ClaimTypes.NameIdentifier)!);
            try
            {
                var entry = await financeService.RecordAdjustmentAsync(accessor.Current!.StoreId, actorId, command, ct);
                loggerFactory.CreateLogger("RetailFlow.Audit.Merchant")
                    .LogInformation(
                        "Audit: MerchantCodLedgerAdjustmentRecorded StoreId={StoreId} OrderId={OrderId} EntryId={EntryId} AmountDelta={AmountDelta} ActorId={ActorId}",
                        accessor.Current.StoreId,
                        command.OrderId,
                        entry.Id,
                        command.AmountDelta,
                        actorId);
                return TypedResults.Created($"/api/stores/{accessor.Current.StoreSlug}/merchant/finance/ledger", entry);
            }
            catch (KeyNotFoundException)
            {
                return TypedResults.NotFound();
            }
            catch (InvalidOperationException ex)
            {
                return ValidationError(httpContext, "ParentEntryId", ex.Message);
            }
        });

        group.MapGet("/finance/sessions", async Task<IResult> (
            int? page,
            int? pageSize,
            IStoreRequestContextAccessor accessor,
            IFinancialOperationsService financeService,
            CancellationToken ct) =>
        {
            var safePage = page.HasValue && page.Value >= 1 ? page.Value : 1;
            var safePageSize = pageSize.HasValue ? Math.Clamp(pageSize.Value, 1, 50) : 20;
            return TypedResults.Ok(await financeService.GetSessionsAsync(accessor.Current!.StoreId, safePage, safePageSize, ct));
        });

        group.MapGet("/finance/sessions/{sessionId:guid}", async Task<IResult> (
            Guid sessionId,
            HttpResponse response,
            IStoreRequestContextAccessor accessor,
            IFinancialOperationsService financeService,
            CancellationToken ct) =>
        {
            var session = await financeService.GetSessionByIdAsync(accessor.Current!.StoreId, sessionId, ct);
            if (session is null) return TypedResults.NotFound();
            SetETag(response, session.Version);
            return TypedResults.Ok(session);
        });

        group.MapPost("/finance/sessions", async Task<IResult> (
            OpenCashSessionCommand command,
            HttpContext httpContext,
            HttpResponse response,
            ClaimsPrincipal user,
            IStoreRequestContextAccessor accessor,
            IFinancialOperationsService financeService,
            ILoggerFactory loggerFactory,
            CancellationToken ct) =>
        {
            var actorId = Guid.Parse(user.FindFirstValue(ClaimTypes.NameIdentifier)!);
            try
            {
                var session = await financeService.OpenSessionAsync(accessor.Current!.StoreId, actorId, command, ct);
                loggerFactory.CreateLogger("RetailFlow.Audit.Merchant")
                    .LogInformation(
                        "Audit: MerchantCashSessionOpened StoreId={StoreId} SessionId={SessionId} ExpectedAmount={ExpectedAmount} ActorId={ActorId}",
                        accessor.Current.StoreId,
                        session.Id,
                        session.ExpectedAmount,
                        actorId);
                SetETag(response, session.Version);
                return TypedResults.Created($"/api/stores/{accessor.Current.StoreSlug}/merchant/finance/sessions/{session.Id}", session);
            }
            catch (InvalidOperationException ex)
            {
                return ValidationError(httpContext, "Sessions", ex.Message);
            }
        });

        group.MapPost("/finance/sessions/{sessionId:guid}/close", async Task<IResult> (
            Guid sessionId,
            CloseCashSessionCommand command,
            HttpContext httpContext,
            HttpRequest httpRequest,
            HttpResponse response,
            ClaimsPrincipal user,
            IStoreRequestContextAccessor accessor,
            IFinancialOperationsService financeService,
            ILoggerFactory loggerFactory,
            CancellationToken ct) =>
        {
            var ifMatch = IfMatchHeaderParser.Parse(httpRequest);
            if (ifMatch.IsInvalid) return InvalidIfMatchHeader(httpRequest);
            var actorId = Guid.Parse(user.FindFirstValue(ClaimTypes.NameIdentifier)!);
            try
            {
                var session = await financeService.CloseSessionAsync(accessor.Current!.StoreId, actorId, sessionId, command, ifMatch, ct);
                if (session is null) return TypedResults.NotFound();
                loggerFactory.CreateLogger("RetailFlow.Audit.Merchant")
                    .LogInformation(
                        "Audit: MerchantCashSessionClosed StoreId={StoreId} SessionId={SessionId} Variance={Variance} Status={Status} ActorId={ActorId}",
                        accessor.Current.StoreId,
                        sessionId,
                        session.VarianceAmount,
                        session.Status,
                        actorId);
                SetETag(response, session.Version);
                return TypedResults.Ok(session);
            }
            catch (InvalidOperationException ex)
            {
                return ValidationError(httpContext, "VarianceReason", ex.Message);
            }
        });

        group.MapGet("/returns", async Task<IResult> (
            Domain.Returns.ReturnRequestStatus? status,
            int? page,
            int? pageSize,
            IStoreRequestContextAccessor accessor,
            ICustomerReturnService returnService,
            CancellationToken ct) =>
        {
            var safePage = page.HasValue && page.Value >= 1 ? page.Value : 1;
            var safePageSize = pageSize.HasValue ? Math.Clamp(pageSize.Value, 1, 50) : 20;
            return TypedResults.Ok(await returnService.GetReturnsAsync(accessor.Current!.StoreId, status, safePage, safePageSize, ct));
        });

        group.MapGet("/returns/{returnId:guid}", async Task<IResult> (
            Guid returnId,
            HttpResponse response,
            IStoreRequestContextAccessor accessor,
            ICustomerReturnService returnService,
            CancellationToken ct) =>
        {
            var ret = await returnService.GetReturnByIdAsync(accessor.Current!.StoreId, returnId, ct);
            if (ret is null) return TypedResults.NotFound();
            SetETag(response, ret.Version);
            return TypedResults.Ok(ret);
        });

        group.MapPost("/returns", async Task<IResult> (
            CreateCustomerReturnCommand command,
            HttpContext httpContext,
            HttpRequest httpRequest,
            HttpResponse response,
            ClaimsPrincipal user,
            IStoreRequestContextAccessor accessor,
            ICustomerReturnService returnService,
            ILoggerFactory loggerFactory,
            CancellationToken ct) =>
        {
            var rawKey = httpRequest.Headers["Idempotency-Key"].FirstOrDefault();
            if (string.IsNullOrWhiteSpace(rawKey) || rawKey.Trim().Length > Domain.Returns.CustomerReturn.MaxIdempotencyKeyLength)
            {
                return ValidationError(
                    httpContext,
                    "Idempotency-Key",
                    $"Idempotency-Key header is required and must be at most {Domain.Returns.CustomerReturn.MaxIdempotencyKeyLength} characters.");
            }

            try
            {
                var created = await returnService.CreateReturnAsync(accessor.Current!.StoreId, command, rawKey.Trim(), ct);
                loggerFactory.CreateLogger("RetailFlow.Audit.Merchant")
                    .LogInformation(
                        "Audit: CustomerReturnRequested StoreId={StoreId} ReturnId={ReturnId} OrderId={OrderId} ActorId={ActorId}",
                        accessor.Current.StoreId,
                        created.Id,
                        command.OrderId,
                        user.FindFirstValue(ClaimTypes.NameIdentifier));
                SetETag(response, created.Version);
                return TypedResults.Created($"/api/stores/{accessor.Current.StoreSlug}/merchant/returns/{created.Id}", created);
            }
            catch (KeyNotFoundException)
            {
                return TypedResults.NotFound();
            }
            catch (InvalidOperationException ex)
            {
                return ValidationError(httpContext, "Items", ex.Message);
            }
        });

        group.MapPost("/returns/{returnId:guid}/approve", async Task<IResult> (
            Guid returnId,
            HttpContext httpContext,
            HttpRequest httpRequest,
            HttpResponse response,
            IStoreRequestContextAccessor accessor,
            ICustomerReturnService returnService,
            CancellationToken ct) =>
        {
            var ifMatch = IfMatchHeaderParser.Parse(httpRequest);
            if (ifMatch.IsInvalid) return InvalidIfMatchHeader(httpRequest);
            try
            {
                var updated = await returnService.ApproveAsync(accessor.Current!.StoreId, returnId, ifMatch, ct);
                if (updated is null) return TypedResults.NotFound();
                SetETag(response, updated.Version);
                return TypedResults.Ok(updated);
            }
            catch (InvalidOperationException ex)
            {
                return ValidationError(httpContext, "ReturnStatus", ex.Message);
            }
        });

        group.MapPost("/returns/{returnId:guid}/reject", async Task<IResult> (
            Guid returnId,
            RejectReturnCommand command,
            HttpContext httpContext,
            HttpRequest httpRequest,
            HttpResponse response,
            IStoreRequestContextAccessor accessor,
            ICustomerReturnService returnService,
            CancellationToken ct) =>
        {
            var ifMatch = IfMatchHeaderParser.Parse(httpRequest);
            if (ifMatch.IsInvalid) return InvalidIfMatchHeader(httpRequest);
            try
            {
                var updated = await returnService.RejectAsync(accessor.Current!.StoreId, returnId, command, ifMatch, ct);
                if (updated is null) return TypedResults.NotFound();
                SetETag(response, updated.Version);
                return TypedResults.Ok(updated);
            }
            catch (InvalidOperationException ex)
            {
                return ValidationError(httpContext, "ReturnStatus", ex.Message);
            }
        });

        group.MapPost("/returns/{returnId:guid}/receive", async Task<IResult> (
            Guid returnId,
            HttpContext httpContext,
            HttpRequest httpRequest,
            HttpResponse response,
            IStoreRequestContextAccessor accessor,
            ICustomerReturnService returnService,
            CancellationToken ct) =>
        {
            var ifMatch = IfMatchHeaderParser.Parse(httpRequest);
            if (ifMatch.IsInvalid) return InvalidIfMatchHeader(httpRequest);
            try
            {
                var updated = await returnService.MarkReceivedAsync(accessor.Current!.StoreId, returnId, ifMatch, ct);
                if (updated is null) return TypedResults.NotFound();
                SetETag(response, updated.Version);
                return TypedResults.Ok(updated);
            }
            catch (InvalidOperationException ex)
            {
                return ValidationError(httpContext, "ReturnStatus", ex.Message);
            }
        });

        group.MapPost("/returns/{returnId:guid}/inspect", async Task<IResult> (
            Guid returnId,
            InspectReturnCommand command,
            HttpContext httpContext,
            HttpRequest httpRequest,
            HttpResponse response,
            ClaimsPrincipal user,
            IStoreRequestContextAccessor accessor,
            ICustomerReturnService returnService,
            CancellationToken ct) =>
        {
            var ifMatch = IfMatchHeaderParser.Parse(httpRequest);
            if (ifMatch.IsInvalid) return InvalidIfMatchHeader(httpRequest);
            var actorId = Guid.Parse(user.FindFirstValue(ClaimTypes.NameIdentifier)!);
            try
            {
                var updated = await returnService.InspectAsync(accessor.Current!.StoreId, actorId, returnId, command, ifMatch, ct);
                if (updated is null) return TypedResults.NotFound();
                SetETag(response, updated.Version);
                return TypedResults.Ok(updated);
            }
            catch (InvalidOperationException ex)
            {
                return ValidationError(httpContext, "ReturnStatus", ex.Message);
            }
        });

        group.MapPost("/returns/{returnId:guid}/refund-cod", async Task<IResult> (
            Guid returnId,
            RecordManualCodRefundCommand command,
            HttpContext httpContext,
            HttpRequest httpRequest,
            HttpResponse response,
            ClaimsPrincipal user,
            IStoreRequestContextAccessor accessor,
            ICustomerReturnService returnService,
            ILoggerFactory loggerFactory,
            CancellationToken ct) =>
        {
            var ifMatch = IfMatchHeaderParser.Parse(httpRequest);
            if (ifMatch.IsInvalid) return InvalidIfMatchHeader(httpRequest);
            var actorId = Guid.Parse(user.FindFirstValue(ClaimTypes.NameIdentifier)!);
            try
            {
                var updated = await returnService.RecordManualCodRefundAsync(accessor.Current!.StoreId, actorId, returnId, command, ifMatch, ct);
                if (updated is null) return TypedResults.NotFound();
                loggerFactory.CreateLogger("RetailFlow.Audit.Merchant")
                    .LogInformation(
                        "Audit: CustomerReturnManualCodRefundRecorded StoreId={StoreId} ReturnId={ReturnId} Amount={Amount} ActorId={ActorId}",
                        accessor.Current.StoreId,
                        returnId,
                        updated.EligibleRefundAmount,
                        actorId);
                SetETag(response, updated.Version);
                return TypedResults.Ok(updated);
            }
            catch (InvalidOperationException ex)
            {
                return ValidationError(httpContext, "Refund", ex.Message);
            }
        });

        group.MapGet("/stock-counts", async Task<IResult> (
            int? page,
            int? pageSize,
            IStoreRequestContextAccessor accessor,
            IStockCountService stockCountService,
            CancellationToken ct) =>
        {
            var safePage = page.HasValue && page.Value >= 1 ? page.Value : 1;
            var safePageSize = pageSize.HasValue ? Math.Clamp(pageSize.Value, 1, 50) : 20;
            return TypedResults.Ok(await stockCountService.GetSessionsAsync(accessor.Current!.StoreId, safePage, safePageSize, ct));
        });

        group.MapGet("/stock-counts/{sessionId:guid}", async Task<IResult> (
            Guid sessionId,
            HttpResponse response,
            IStoreRequestContextAccessor accessor,
            IStockCountService stockCountService,
            CancellationToken ct) =>
        {
            var session = await stockCountService.GetSessionByIdAsync(accessor.Current!.StoreId, sessionId, ct);
            if (session is null) return TypedResults.NotFound();
            SetETag(response, session.Version);
            return TypedResults.Ok(session);
        });

        group.MapPost("/stock-counts", async Task<IResult> (
            CreateStockCountCommand command,
            HttpContext httpContext,
            HttpResponse response,
            ClaimsPrincipal user,
            IStoreRequestContextAccessor accessor,
            IStockCountService stockCountService,
            ILoggerFactory loggerFactory,
            CancellationToken ct) =>
        {
            var actorId = Guid.Parse(user.FindFirstValue(ClaimTypes.NameIdentifier)!);
            try
            {
                var created = await stockCountService.CreateSessionAsync(accessor.Current!.StoreId, actorId, command, ct);
                loggerFactory.CreateLogger("RetailFlow.Audit.Merchant")
                    .LogInformation(
                        "Audit: StockCountSessionCreated StoreId={StoreId} SessionId={SessionId} Lines={Lines} ActorId={ActorId}",
                        accessor.Current.StoreId,
                        created.Id,
                        created.Lines.Count,
                        actorId);
                SetETag(response, created.Version);
                return TypedResults.Created($"/api/stores/{accessor.Current.StoreSlug}/merchant/stock-counts/{created.Id}", created);
            }
            catch (InvalidOperationException ex)
            {
                return ValidationError(httpContext, "StockCount", ex.Message);
            }
        });

        group.MapPost("/stock-counts/{sessionId:guid}/counts", async Task<IResult> (
            Guid sessionId,
            SubmitStockCountQuantitiesCommand command,
            HttpContext httpContext,
            HttpRequest httpRequest,
            HttpResponse response,
            IStoreRequestContextAccessor accessor,
            IStockCountService stockCountService,
            CancellationToken ct) =>
        {
            var ifMatch = IfMatchHeaderParser.Parse(httpRequest);
            if (ifMatch.IsInvalid) return InvalidIfMatchHeader(httpRequest);
            try
            {
                var updated = await stockCountService.SubmitCountsAsync(accessor.Current!.StoreId, sessionId, command, ifMatch, ct);
                if (updated is null) return TypedResults.NotFound();
                SetETag(response, updated.Version);
                return TypedResults.Ok(updated);
            }
            catch (InvalidOperationException ex)
            {
                return ValidationError(httpContext, "StockCount", ex.Message);
            }
        });

        group.MapPost("/stock-counts/{sessionId:guid}/reconcile", async Task<IResult> (
            Guid sessionId,
            ReconcileStockCountCommand command,
            HttpContext httpContext,
            HttpRequest httpRequest,
            HttpResponse response,
            ClaimsPrincipal user,
            IStoreRequestContextAccessor accessor,
            IStockCountService stockCountService,
            ILoggerFactory loggerFactory,
            CancellationToken ct) =>
        {
            var ifMatch = IfMatchHeaderParser.Parse(httpRequest);
            if (ifMatch.IsInvalid) return InvalidIfMatchHeader(httpRequest);
            var actorId = Guid.Parse(user.FindFirstValue(ClaimTypes.NameIdentifier)!);
            try
            {
                var updated = await stockCountService.ReconcileAndCompleteAsync(accessor.Current!.StoreId, actorId, sessionId, command, ifMatch, ct);
                if (updated is null) return TypedResults.NotFound();
                loggerFactory.CreateLogger("RetailFlow.Audit.Merchant")
                    .LogInformation(
                        "Audit: StockCountSessionReconciled StoreId={StoreId} SessionId={SessionId} ActorId={ActorId}",
                        accessor.Current.StoreId,
                        sessionId,
                        actorId);
                SetETag(response, updated.Version);
                return TypedResults.Ok(updated);
            }
            catch (InvalidOperationException ex)
            {
                return ValidationError(httpContext, "StockCount", ex.Message);
            }
        });

        group.MapPost("/stock-counts/{sessionId:guid}/cancel", async Task<IResult> (
            Guid sessionId,
            HttpContext httpContext,
            HttpRequest httpRequest,
            HttpResponse response,
            ClaimsPrincipal user,
            IStoreRequestContextAccessor accessor,
            IStockCountService stockCountService,
            ILoggerFactory loggerFactory,
            CancellationToken ct) =>
        {
            var ifMatch = IfMatchHeaderParser.Parse(httpRequest);
            if (ifMatch.IsInvalid) return InvalidIfMatchHeader(httpRequest);
            var actorId = Guid.Parse(user.FindFirstValue(ClaimTypes.NameIdentifier)!);
            try
            {
                var updated = await stockCountService.CancelSessionAsync(accessor.Current!.StoreId, actorId, sessionId, ifMatch, ct);
                if (updated is null) return TypedResults.NotFound();
                loggerFactory.CreateLogger("RetailFlow.Audit.Merchant")
                    .LogInformation(
                        "Audit: StockCountSessionCancelled StoreId={StoreId} SessionId={SessionId} ActorId={ActorId}",
                        accessor.Current.StoreId,
                        sessionId,
                        actorId);
                SetETag(response, updated.Version);
                return TypedResults.Ok(updated);
            }
            catch (InvalidOperationException ex)
            {
                return ValidationError(httpContext, "StockCount", ex.Message);
            }
        });

        group.MapPost("/stock-counts/{sessionId:guid}/lines/{lineId:guid}/begin", async Task<IResult> (
            Guid sessionId,
            Guid lineId,
            HttpContext httpContext,
            HttpRequest httpRequest,
            HttpResponse response,
            ClaimsPrincipal user,
            IStoreRequestContextAccessor accessor,
            IStockCountService stockCountService,
            CancellationToken ct) =>
        {
            var ifMatch = IfMatchHeaderParser.Parse(httpRequest);
            if (ifMatch.IsInvalid) return InvalidIfMatchHeader(httpRequest);
            var actorId = Guid.Parse(user.FindFirstValue(ClaimTypes.NameIdentifier)!);
            try
            {
                var updated = await stockCountService.BeginLineCountAsync(accessor.Current!.StoreId, actorId, sessionId, lineId, ifMatch, ct);
                if (updated is null) return TypedResults.NotFound();
                SetETag(response, updated.Version);
                return TypedResults.Ok(updated);
            }
            catch (KeyNotFoundException)
            {
                return TypedResults.NotFound();
            }
            catch (InventoryCountLockActiveException)
            {
                throw;
            }
            catch (InvalidOperationException ex)
            {
                return ValidationError(httpContext, "StockCount", ex.Message);
            }
        });

        group.MapPost("/stock-counts/{sessionId:guid}/lines/{lineId:guid}/renew", async Task<IResult> (
            Guid sessionId,
            Guid lineId,
            HttpContext httpContext,
            HttpRequest httpRequest,
            HttpResponse response,
            ClaimsPrincipal user,
            IStoreRequestContextAccessor accessor,
            IStockCountService stockCountService,
            CancellationToken ct) =>
        {
            var ifMatch = IfMatchHeaderParser.Parse(httpRequest);
            if (ifMatch.IsInvalid) return InvalidIfMatchHeader(httpRequest);
            var actorId = Guid.Parse(user.FindFirstValue(ClaimTypes.NameIdentifier)!);
            try
            {
                var updated = await stockCountService.RenewLineCountAsync(accessor.Current!.StoreId, actorId, sessionId, lineId, ifMatch, ct);
                if (updated is null) return TypedResults.NotFound();
                SetETag(response, updated.Version);
                return TypedResults.Ok(updated);
            }
            catch (KeyNotFoundException)
            {
                return TypedResults.NotFound();
            }
            catch (InvalidOperationException ex)
            {
                return ValidationError(httpContext, "StockCount", ex.Message);
            }
        });

        group.MapPost("/stock-counts/{sessionId:guid}/lines/{lineId:guid}/submit", async Task<IResult> (
            Guid sessionId,
            Guid lineId,
            SubmitLineCountCommand command,
            HttpContext httpContext,
            HttpRequest httpRequest,
            HttpResponse response,
            ClaimsPrincipal user,
            IStoreRequestContextAccessor accessor,
            IStockCountService stockCountService,
            CancellationToken ct) =>
        {
            var ifMatch = IfMatchHeaderParser.Parse(httpRequest);
            if (ifMatch.IsInvalid) return InvalidIfMatchHeader(httpRequest);
            var actorId = Guid.Parse(user.FindFirstValue(ClaimTypes.NameIdentifier)!);
            try
            {
                var updated = await stockCountService.SubmitLineCountAsync(accessor.Current!.StoreId, actorId, sessionId, lineId, command, ifMatch, ct);
                if (updated is null) return TypedResults.NotFound();
                SetETag(response, updated.Version);
                return TypedResults.Ok(updated);
            }
            catch (KeyNotFoundException)
            {
                return TypedResults.NotFound();
            }
            catch (InvalidOperationException ex)
            {
                return ValidationError(httpContext, "StockCount", ex.Message);
            }
        });

        group.MapPost("/stock-counts/{sessionId:guid}/lines/{lineId:guid}/cancel-lease", async Task<IResult> (
            Guid sessionId,
            Guid lineId,
            HttpContext httpContext,
            HttpRequest httpRequest,
            HttpResponse response,
            ClaimsPrincipal user,
            IStoreRequestContextAccessor accessor,
            IStockCountService stockCountService,
            CancellationToken ct) =>
        {
            var ifMatch = IfMatchHeaderParser.Parse(httpRequest);
            if (ifMatch.IsInvalid) return InvalidIfMatchHeader(httpRequest);
            var actorId = Guid.Parse(user.FindFirstValue(ClaimTypes.NameIdentifier)!);
            try
            {
                var updated = await stockCountService.CancelLineCountAsync(accessor.Current!.StoreId, actorId, sessionId, lineId, ifMatch, ct);
                if (updated is null) return TypedResults.NotFound();
                SetETag(response, updated.Version);
                return TypedResults.Ok(updated);
            }
            catch (KeyNotFoundException)
            {
                return TypedResults.NotFound();
            }
            catch (InvalidOperationException ex)
            {
                return ValidationError(httpContext, "StockCount", ex.Message);
            }
        });

        return app;
    }

    private static IResult ValidationError(HttpContext httpContext, string field, string message) =>
        TypedResults.ValidationProblem(
            errors: new Dictionary<string, string[]> { [field] = [message] },
            detail: "One or more validation errors occurred.",
            instance: httpContext.Request.Path,
            title: "Validation Failed",
            type: "about:blank",
            extensions: new Dictionary<string, object?>
            {
                ["code"] = "validation_error",
                ["traceId"] = System.Diagnostics.Activity.Current?.Id ?? httpContext.TraceIdentifier
            });

    private static void SetETag(HttpResponse response, string version)
    {
        if (!string.IsNullOrWhiteSpace(version))
        {
            response.Headers.ETag = $"\"{version}\"";
        }
    }

    private static void SetOrderETag(HttpResponse response, string version) =>
        SetETag(response, version);

    private static IResult InvalidIfMatchHeader(HttpRequest request) => TypedResults.Problem(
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
}

public sealed class TenantClaimMatchEndpointFilter : IEndpointFilter
{
    private readonly IStoreRequestContextAccessor _storeContextAccessor;

    public TenantClaimMatchEndpointFilter(IStoreRequestContextAccessor storeContextAccessor)
    {
        _storeContextAccessor = storeContextAccessor;
    }

    public async ValueTask<object?> InvokeAsync(EndpointFilterInvocationContext context, EndpointFilterDelegate next)
    {
        var store = _storeContextAccessor.Current;
        var claimStoreId = context.HttpContext.User.FindFirstValue("store_id");

        if (store is null || !Guid.TryParse(claimStoreId, out var userStoreId) || userStoreId != store.StoreId)
        {
            using var activity = RetailFlowTelemetry.StartSecurityActivity("security.tenant_boundary_violation", store?.StoreId);
            RetailFlowTelemetry.TenantBoundaryViolations.Add(1);
            var loggerFactory = context.HttpContext.RequestServices.GetService<ILoggerFactory>();
            loggerFactory?.CreateLogger("RetailFlow.Audit.Security")
                .LogWarning("Audit: TenantBoundaryViolation Path={Path}", context.HttpContext.Request.Path.Value);
            return TypedResults.Problem(
                statusCode: StatusCodes.Status403Forbidden,
                title: "Tenant mismatch",
                detail: "Your active session does not belong to this store.",
                extensions: new Dictionary<string, object?> { ["code"] = "TENANT_MISMATCH" });
        }

        return await next(context);
    }
}
