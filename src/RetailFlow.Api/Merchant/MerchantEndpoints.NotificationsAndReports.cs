using System.Security.Claims;

using RetailFlow.Application.Notifications;
using RetailFlow.Application.Stores;

namespace RetailFlow.Api.Merchant;

public static partial class MerchantEndpoints
{
    private static void MapNotificationAndReportEndpoints(RouteGroupBuilder group)
    {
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
    }
}
