using System.Security.Claims;

using RetailFlow.Api.Hosting;
using RetailFlow.Application.Finance;
using RetailFlow.Application.Stores;

namespace RetailFlow.Api.Merchant;

public static partial class MerchantEndpoints
{
    private static void MapFinanceEndpoints(RouteGroupBuilder group)
    {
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
    }
}
