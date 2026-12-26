using System.Security.Claims;

using RetailFlow.Api.Hosting;
using RetailFlow.Application.Stores;

namespace RetailFlow.Api.Merchant;

public static partial class MerchantEndpoints
{
    private static void MapDeliveryZoneEndpoints(RouteGroupBuilder group)
    {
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
            if (ifMatch.IsInvalid) return InvalidIfMatchHeader(httpRequest);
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
            if (ifMatch.IsInvalid) return InvalidIfMatchHeader(httpRequest);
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
    }
}
