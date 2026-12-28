using System.Security.Claims;

using RetailFlow.Api.Hosting;
using RetailFlow.Application.Returns;
using RetailFlow.Application.Stores;

namespace RetailFlow.Api.Merchant;

public static partial class MerchantEndpoints
{
    private static void MapReturnEndpoints(RouteGroupBuilder group)
    {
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
        }).AddEndpointFilter<RequireStoreManagerEndpointFilter>();
    }
}
