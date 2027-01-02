using System.Security.Claims;

using RetailFlow.Api.Hosting;
using RetailFlow.Api.Auth;
using RetailFlow.Api.Merchant;
using RetailFlow.Application.Catalog;
using RetailFlow.Application.Stores;

namespace RetailFlow.Api.Catalog;

public static class CustomerSavedProductsEndpoints
{
    public sealed record MergeSavedProductsRequest(IReadOnlyList<Guid> ProductIds);

    public static WebApplication MapCustomerSavedProductsEndpoints(this WebApplication app)
    {
        var group = app.MapGroup("/api/stores/{slug}/saved-products")
            .WithTags("CustomerSavedProducts")
            .WithMetadata(new PortalKindMetadata(PortalKind.Storefront))
            .RequireAuthorization("Customer")
            .WithSensitiveNoStoreCacheControl()
            .AddEndpointFilter<StoreResolutionEndpointFilter>()
            .AddEndpointFilter<TenantClaimMatchEndpointFilter>();

        group.MapGet("/", async Task<IResult> (
            ClaimsPrincipal user,
            IStoreRequestContextAccessor accessor,
            ICustomerSavedProductService service,
            CancellationToken ct) =>
        {
            var customerId = Guid.Parse(user.FindFirstValue(ClaimTypes.NameIdentifier)!);
            var items = await service.GetSavedProductsAsync(accessor.Current!, customerId, ct);
            return TypedResults.Ok(items);
        })
        .Produces<IReadOnlyList<CatalogProductSummaryDto>>(StatusCodes.Status200OK);

        group.MapPut("/{productId:guid}", async Task<IResult> (
            Guid productId,
            ClaimsPrincipal user,
            IStoreRequestContextAccessor accessor,
            ICustomerSavedProductService service,
            CancellationToken ct) =>
        {
            var customerId = Guid.Parse(user.FindFirstValue(ClaimTypes.NameIdentifier)!);
            var items = await service.SaveProductAsync(accessor.Current!, customerId, productId, ct);
            return TypedResults.Ok(items);
        })
        .Produces<IReadOnlyList<CatalogProductSummaryDto>>(StatusCodes.Status200OK);

        group.MapPost("/merge", async Task<IResult> (
            MergeSavedProductsRequest request,
            ClaimsPrincipal user,
            IStoreRequestContextAccessor accessor,
            ICustomerSavedProductService service,
            CancellationToken ct) =>
        {
            var customerId = Guid.Parse(user.FindFirstValue(ClaimTypes.NameIdentifier)!);
            var ids = request?.ProductIds ?? [];
            var items = await service.MergeSavedProductsAsync(accessor.Current!, customerId, ids, ct);
            return TypedResults.Ok(items);
        })
        .Produces<IReadOnlyList<CatalogProductSummaryDto>>(StatusCodes.Status200OK);

        group.MapDelete("/{productId:guid}", async Task<IResult> (
            Guid productId,
            ClaimsPrincipal user,
            IStoreRequestContextAccessor accessor,
            ICustomerSavedProductService service,
            CancellationToken ct) =>
        {
            var customerId = Guid.Parse(user.FindFirstValue(ClaimTypes.NameIdentifier)!);
            await service.RemoveSavedProductAsync(accessor.Current!.StoreId, customerId, productId, ct);
            return TypedResults.NoContent();
        })
        .Produces(StatusCodes.Status204NoContent);

        group.MapDelete("/", async Task<IResult> (
            ClaimsPrincipal user,
            IStoreRequestContextAccessor accessor,
            ICustomerSavedProductService service,
            CancellationToken ct) =>
        {
            var customerId = Guid.Parse(user.FindFirstValue(ClaimTypes.NameIdentifier)!);
            await service.ClearSavedProductsAsync(accessor.Current!.StoreId, customerId, ct);
            return TypedResults.NoContent();
        })
        .Produces(StatusCodes.Status204NoContent);

        return app;
    }
}
