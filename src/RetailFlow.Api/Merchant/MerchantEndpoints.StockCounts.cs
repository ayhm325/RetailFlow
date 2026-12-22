using System.Security.Claims;

using RetailFlow.Api.Hosting;
using RetailFlow.Application.Inventory;
using RetailFlow.Application.Stores;
using RetailFlow.Domain.Inventory;

namespace RetailFlow.Api.Merchant;

public static partial class MerchantEndpoints
{
    private static void MapStockCountEndpoints(RouteGroupBuilder group)
    {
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
    }
}
