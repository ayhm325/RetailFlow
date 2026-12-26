using System.Security.Claims;

using RetailFlow.Api.Hosting;
using RetailFlow.Application.Stores;

namespace RetailFlow.Api.Merchant;

public static partial class MerchantEndpoints
{
    private static void MapSettingsEndpoints(RouteGroupBuilder group)
    {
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
            if (ifMatch.IsInvalid) return InvalidIfMatchHeader(httpRequest);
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
            if (ifMatch.IsInvalid) return InvalidIfMatchHeader(httpRequest);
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
            if (ifMatch.IsInvalid) return InvalidIfMatchHeader(httpRequest);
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
            if (ifMatch.IsInvalid) return InvalidIfMatchHeader(httpRequest);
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
            if (ifMatch.IsInvalid) return InvalidIfMatchHeader(httpRequest);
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
    }
}
