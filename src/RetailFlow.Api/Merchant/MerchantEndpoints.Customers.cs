using RetailFlow.Application.Orders;
using RetailFlow.Application.Stores;

namespace RetailFlow.Api.Merchant;

public static partial class MerchantEndpoints
{
    private static void MapCustomerEndpoints(RouteGroupBuilder group)
    {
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
    }
}
