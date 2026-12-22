using System.Security.Claims;

using RetailFlow.Api.Hosting;
using RetailFlow.Application.Orders;
using RetailFlow.Application.Stores;
using RetailFlow.Domain.Orders;

namespace RetailFlow.Api.Merchant;

public static partial class MerchantEndpoints
{
    private static void MapSavedOrderViewEndpoints(RouteGroupBuilder group)
    {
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
    }
}
