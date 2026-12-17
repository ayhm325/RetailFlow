using RetailFlow.Application.Stores;

namespace RetailFlow.Application.Catalog;

public interface ICustomerSavedProductService
{
    Task<IReadOnlyList<CatalogProductSummaryDto>> GetSavedProductsAsync(
        StoreRequestContext store,
        Guid customerId,
        CancellationToken cancellationToken);

    Task<IReadOnlyList<CatalogProductSummaryDto>> SaveProductAsync(
        StoreRequestContext store,
        Guid customerId,
        Guid productId,
        CancellationToken cancellationToken);

    Task<IReadOnlyList<CatalogProductSummaryDto>> MergeSavedProductsAsync(
        StoreRequestContext store,
        Guid customerId,
        IReadOnlyList<Guid> productIds,
        CancellationToken cancellationToken);

    Task RemoveSavedProductAsync(
        Guid storeId,
        Guid customerId,
        Guid productId,
        CancellationToken cancellationToken);

    Task ClearSavedProductsAsync(
        Guid storeId,
        Guid customerId,
        CancellationToken cancellationToken);
}
