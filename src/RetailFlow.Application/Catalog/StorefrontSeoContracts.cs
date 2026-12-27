namespace RetailFlow.Application.Catalog;

public interface IStorefrontSeoQueryService
{
    Task<IReadOnlyList<SeoStoreEntry>> GetActiveStoresAsync(
        int take,
        CancellationToken cancellationToken);

    Task<IReadOnlyList<SeoCategoryEntry>> GetActiveCategoriesAsync(
        IReadOnlyCollection<Guid> activeStoreIds,
        int take,
        CancellationToken cancellationToken);

    Task<bool> HasAnyActiveCategoryAsync(
        IReadOnlyCollection<Guid> activeStoreIds,
        CancellationToken cancellationToken);

    Task<IReadOnlyList<SeoProductEntry>> GetPublishedProductsAsync(
        IReadOnlyCollection<Guid> activeStoreIds,
        int take,
        CancellationToken cancellationToken);

    Task<bool> HasAnyPublishedProductAsync(
        IReadOnlyCollection<Guid> activeStoreIds,
        CancellationToken cancellationToken);

    Task<SeoStoreMetadata?> GetActiveStoreMetadataAsync(
        string storeSlug,
        CancellationToken cancellationToken);

    Task<SeoProductMetadata?> GetPublishedProductMetadataAsync(
        Guid storeId,
        Guid productId,
        CancellationToken cancellationToken);
}

public sealed record SeoStoreEntry(Guid Id, string Slug);

public sealed record SeoCategoryEntry(Guid StoreId, Guid Id, string Slug);

public sealed record SeoProductEntry(Guid StoreId, Guid Id);

public sealed record SeoStoreMetadata(Guid Id, string Name, string? LogoUrl);

public sealed record SeoProductMetadata(
    string Name,
    string? Description,
    string? Sku,
    decimal Price,
    string CurrencyCode,
    string? BrandName,
    bool IsAvailable,
    string? ImageUrl);
