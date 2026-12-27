using Microsoft.EntityFrameworkCore;

using RetailFlow.Application.Catalog;
using RetailFlow.Domain.Catalog;
using RetailFlow.Domain.Stores;
using RetailFlow.Infrastructure.Persistence;

namespace RetailFlow.Infrastructure.Catalog;

public sealed class StorefrontSeoQueryService : IStorefrontSeoQueryService
{
    private readonly RetailFlowDbContext _dbContext;

    public StorefrontSeoQueryService(RetailFlowDbContext dbContext)
    {
        _dbContext = dbContext;
    }

    public async Task<IReadOnlyList<SeoStoreEntry>> GetActiveStoresAsync(
        int take,
        CancellationToken cancellationToken)
    {
        return await _dbContext.Stores.AsNoTracking()
            .Where(s => s.Status == StoreStatus.Active)
            .OrderBy(s => s.Slug)
            .ThenBy(s => s.Id)
            .Select(s => new SeoStoreEntry(s.Id, s.Slug))
            .Take(take)
            .ToListAsync(cancellationToken);
    }

    public async Task<IReadOnlyList<SeoCategoryEntry>> GetActiveCategoriesAsync(
        IReadOnlyCollection<Guid> activeStoreIds,
        int take,
        CancellationToken cancellationToken)
    {
        if (activeStoreIds.Count == 0 || take <= 0)
        {
            return [];
        }

        return await _dbContext.Categories.AsNoTracking()
            .Where(c => activeStoreIds.Contains(c.StoreId) && c.IsActive)
            .OrderBy(c => c.Slug)
            .ThenBy(c => c.StoreId)
            .ThenBy(c => c.Id)
            .Select(c => new SeoCategoryEntry(c.StoreId, c.Id, c.Slug))
            .Take(take)
            .ToListAsync(cancellationToken);
    }

    public Task<bool> HasAnyActiveCategoryAsync(
        IReadOnlyCollection<Guid> activeStoreIds,
        CancellationToken cancellationToken)
    {
        if (activeStoreIds.Count == 0)
        {
            return Task.FromResult(false);
        }

        return _dbContext.Categories.AsNoTracking()
            .AnyAsync(c => activeStoreIds.Contains(c.StoreId) && c.IsActive, cancellationToken);
    }

    public async Task<IReadOnlyList<SeoProductEntry>> GetPublishedProductsAsync(
        IReadOnlyCollection<Guid> activeStoreIds,
        int take,
        CancellationToken cancellationToken)
    {
        if (activeStoreIds.Count == 0 || take <= 0)
        {
            return [];
        }

        return await _dbContext.Products.AsNoTracking()
            .Where(p => activeStoreIds.Contains(p.StoreId) && p.Status == ProductStatus.Published)
            .OrderBy(p => p.Id)
            .Select(p => new SeoProductEntry(p.StoreId, p.Id))
            .Take(take)
            .ToListAsync(cancellationToken);
    }

    public Task<bool> HasAnyPublishedProductAsync(
        IReadOnlyCollection<Guid> activeStoreIds,
        CancellationToken cancellationToken)
    {
        if (activeStoreIds.Count == 0)
        {
            return Task.FromResult(false);
        }

        return _dbContext.Products.AsNoTracking()
            .AnyAsync(p => activeStoreIds.Contains(p.StoreId) && p.Status == ProductStatus.Published, cancellationToken);
    }

    public Task<SeoStoreMetadata?> GetActiveStoreMetadataAsync(
        string storeSlug,
        CancellationToken cancellationToken)
    {
        return _dbContext.Stores.AsNoTracking()
            .Where(s => s.Slug == storeSlug && s.Status == StoreStatus.Active)
            .Select(s => new SeoStoreMetadata(s.Id, s.Name, s.LogoUrl))
            .FirstOrDefaultAsync(cancellationToken);
    }

    public async Task<SeoProductMetadata?> GetPublishedProductMetadataAsync(
        Guid storeId,
        Guid productId,
        CancellationToken cancellationToken)
    {
        var currencyCode = await _dbContext.StoreSettings.AsNoTracking()
            .Where(ss => ss.StoreId == storeId)
            .Select(ss => ss.Currency != null ? ss.Currency.Code : "JOD")
            .FirstOrDefaultAsync(cancellationToken) ?? "JOD";

        return await _dbContext.Products.AsNoTracking()
            .Where(p => p.Id == productId && p.StoreId == storeId && p.Status == ProductStatus.Published)
            .Select(p => new SeoProductMetadata(
                p.Name,
                p.Description,
                p.Sku,
                p.Price,
                currencyCode,
                p.Brand != null && p.Brand.IsActive ? p.Brand.Name : null,
                p.HasVariants
                    ? p.Variants.Any(v => v.IsActive && v.InventoryItem != null && v.InventoryItem.OnHand > v.InventoryItem.Reserved)
                    : p.InventoryItems.Any(i => i.VariantId == null && i.OnHand > i.Reserved),
                p.Images
                    .OrderBy(i => i.SortOrder)
                    .ThenBy(i => i.Id)
                    .Select(i => i.ImageUrl)
                    .FirstOrDefault()))
            .FirstOrDefaultAsync(cancellationToken);
    }
}
