using Microsoft.EntityFrameworkCore;

using RetailFlow.Application.Catalog;
using RetailFlow.Application.Stores;
using RetailFlow.Domain.Catalog;
using RetailFlow.Infrastructure.Persistence;

namespace RetailFlow.Infrastructure.Catalog;

public sealed class CustomerSavedProductService : ICustomerSavedProductService
{
    private const int MaxSavedProducts = 100;

    private readonly RetailFlowDbContext _dbContext;
    private readonly TimeProvider _timeProvider;

    public CustomerSavedProductService(RetailFlowDbContext dbContext, TimeProvider timeProvider)
    {
        _dbContext = dbContext;
        _timeProvider = timeProvider;
    }

    public async Task<IReadOnlyList<CatalogProductSummaryDto>> GetSavedProductsAsync(
        StoreRequestContext store,
        Guid customerId,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(store);
        if (customerId == Guid.Empty) return [];

        var visibleCategoryIds = await LoadVisibleCategoryIdsAsync(store.StoreId, cancellationToken);
        if (visibleCategoryIds.Length == 0) return [];

        var savedProductIds = await _dbContext.CustomerSavedProducts.AsNoTracking()
            .Where(x => x.StoreId == store.StoreId && x.CustomerId == customerId)
            .OrderByDescending(x => x.CreatedAtUtc)
            .Take(MaxSavedProducts)
            .Select(x => x.ProductId)
            .ToListAsync(cancellationToken);

        if (savedProductIds.Count == 0) return [];

        var summaries = await _dbContext.Products.AsNoTracking()
            .Where(p => p.StoreId == store.StoreId
                && savedProductIds.Contains(p.Id)
                && p.Status == ProductStatus.Published
                && visibleCategoryIds.Contains(p.CategoryId)
                && p.Category != null
                && p.Category.StoreId == store.StoreId)
            .SelectSummary(store.CurrencyCode)
            .ToDictionaryAsync(p => p.Id, cancellationToken);

        return savedProductIds
            .Where(summaries.ContainsKey)
            .Select(id => summaries[id])
            .ToList();
    }

    public async Task<IReadOnlyList<CatalogProductSummaryDto>> SaveProductAsync(
        StoreRequestContext store,
        Guid customerId,
        Guid productId,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(store);
        if (customerId == Guid.Empty || productId == Guid.Empty)
        {
            return await GetSavedProductsAsync(store, customerId, cancellationToken);
        }

        await MergeSavedProductsAsync(store, customerId, [productId], cancellationToken);
        return await GetSavedProductsAsync(store, customerId, cancellationToken);
    }

    public async Task<IReadOnlyList<CatalogProductSummaryDto>> MergeSavedProductsAsync(
        StoreRequestContext store,
        Guid customerId,
        IReadOnlyList<Guid> productIds,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(store);
        if (customerId == Guid.Empty || productIds.Count == 0)
        {
            return await GetSavedProductsAsync(store, customerId, cancellationToken);
        }

        var distinctIds = productIds.Where(id => id != Guid.Empty).Distinct().Take(MaxSavedProducts).ToArray();
        if (distinctIds.Length == 0)
        {
            return await GetSavedProductsAsync(store, customerId, cancellationToken);
        }

        var visibleCategoryIds = await LoadVisibleCategoryIdsAsync(store.StoreId, cancellationToken);
        var validProductIds = await _dbContext.Products.AsNoTracking()
            .Where(p => p.StoreId == store.StoreId
                && distinctIds.Contains(p.Id)
                && p.Status == ProductStatus.Published
                && visibleCategoryIds.Contains(p.CategoryId))
            .Select(p => p.Id)
            .ToListAsync(cancellationToken);

        if (validProductIds.Count > 0)
        {
            // The quota is an aggregate invariant. A unique row index prevents duplicate product
            // rows, but it cannot prevent two requests from independently consuming the same final slot.
            await using var transaction = _dbContext.Database.IsRelational()
                ? await _dbContext.Database.BeginTransactionAsync(cancellationToken)
                : null;

            if (transaction is not null)
            {
                await AcquireCustomerSavedProductsLockAsync(
                    store.StoreId,
                    customerId,
                    cancellationToken);
            }

            var existingIds = await _dbContext.CustomerSavedProducts
                .Where(x => x.StoreId == store.StoreId && x.CustomerId == customerId)
                .Select(x => x.ProductId)
                .ToListAsync(cancellationToken);

            var existingSet = existingIds.ToHashSet();
            var remainingSlots = Math.Max(0, MaxSavedProducts - existingSet.Count);
            var now = _timeProvider.GetUtcNow();

            var toAdd = validProductIds
                .Where(id => !existingSet.Contains(id))
                .Take(remainingSlots)
                .Select((id, idx) => CustomerSavedProduct.Create(store.StoreId, customerId, id, now.AddMilliseconds(-idx)))
                .ToList();

            if (toAdd.Count > 0)
            {
                _dbContext.CustomerSavedProducts.AddRange(toAdd);
                await _dbContext.SaveChangesAsync(cancellationToken);
            }

            if (transaction is not null)
            {
                await transaction.CommitAsync(cancellationToken);
            }
        }

        return await GetSavedProductsAsync(store, customerId, cancellationToken);
    }

    public async Task RemoveSavedProductAsync(
        Guid storeId,
        Guid customerId,
        Guid productId,
        CancellationToken cancellationToken)
    {
        if (storeId == Guid.Empty || customerId == Guid.Empty || productId == Guid.Empty) return;

        await _dbContext.CustomerSavedProducts
            .Where(x => x.StoreId == storeId && x.CustomerId == customerId && x.ProductId == productId)
            .ExecuteDeleteAsync(cancellationToken);
    }

    public async Task ClearSavedProductsAsync(
        Guid storeId,
        Guid customerId,
        CancellationToken cancellationToken)
    {
        if (storeId == Guid.Empty || customerId == Guid.Empty) return;

        await _dbContext.CustomerSavedProducts
            .Where(x => x.StoreId == storeId && x.CustomerId == customerId)
            .ExecuteDeleteAsync(cancellationToken);
    }

    private async Task AcquireCustomerSavedProductsLockAsync(
        Guid storeId,
        Guid customerId,
        CancellationToken cancellationToken)
    {
        if (!string.Equals(
                _dbContext.Database.ProviderName,
                "Microsoft.EntityFrameworkCore.SqlServer",
                StringComparison.Ordinal))
        {
            return;
        }

        if (_dbContext.Database.CurrentTransaction is null)
        {
            throw new InvalidOperationException("Customer saved-product quota locking requires an active transaction.");
        }

        var resource = $"RetailFlow:CustomerSavedProducts:{storeId:N}:{customerId:N}";
        await _dbContext.Database.ExecuteSqlInterpolatedAsync($"""
            DECLARE @lockResult int;
            EXEC @lockResult = sys.sp_getapplock
                @Resource = {resource},
                @LockMode = N'Exclusive',
                @LockOwner = N'Transaction',
                @LockTimeout = 15000,
                @DbPrincipal = N'public';
            IF @lockResult < 0
                THROW 51026, 'Unable to acquire the customer saved-product quota lock.', 1;
            """, cancellationToken);
    }

    private async Task<Guid[]> LoadVisibleCategoryIdsAsync(Guid storeId, CancellationToken cancellationToken)
    {
        var categories = await _dbContext.Categories.AsNoTracking()
            .Where(c => c.StoreId == storeId)
            .Select(c => new { c.Id, c.ParentCategoryId, c.IsActive })
            .ToListAsync(cancellationToken);

        var byId = categories.ToDictionary(c => c.Id);
        var visible = new List<Guid>(categories.Count);
        foreach (var category in categories)
        {
            var current = category;
            var isVisible = true;
            var depth = 0;
            while (current is not null && depth++ < 32)
            {
                if (!current.IsActive)
                {
                    isVisible = false;
                    break;
                }
                if (!current.ParentCategoryId.HasValue) break;
                current = byId.TryGetValue(current.ParentCategoryId.Value, out var parent) ? parent : null;
                if (current is null)
                {
                    isVisible = false;
                    break;
                }
            }
            if (isVisible) visible.Add(category.Id);
        }

        return visible.ToArray();
    }
}
