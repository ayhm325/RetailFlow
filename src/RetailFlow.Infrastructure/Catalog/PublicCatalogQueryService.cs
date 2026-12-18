using Microsoft.EntityFrameworkCore;
using RetailFlow.Application.Catalog;
using RetailFlow.Application.Stores;
using RetailFlow.Domain.Catalog;
using RetailFlow.Domain.Stores;
using RetailFlow.Infrastructure.Persistence;

namespace RetailFlow.Infrastructure.Catalog;

public sealed class PublicCatalogQueryService : IPublicCatalogQueryService
{
    private readonly RetailFlowDbContext _dbContext;

    public PublicCatalogQueryService(RetailFlowDbContext dbContext) => _dbContext = dbContext;

    public async Task<PublicStoreIdentityDto?> GetStoreIdentityAsync(StoreRequestContext store, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(store);
        return await _dbContext.Stores.AsNoTracking()
            .Where(s => s.Id == store.StoreId && s.Status == StoreStatus.Active && s.Settings != null)
            .Select(s => new PublicStoreIdentityDto(s.Name, s.Slug, s.StoreType, s.Settings!.CurrencyCode,
                s.LogoUrl, s.PrimaryColor, s.ContactEmail, s.ContactPhone, s.Settings.DeliveryEnabled,
                s.StoreType == StoreType.Physical && s.Settings.PickupEnabled,
                s.StoreType == StoreType.Physical ? s.Settings.PublicAddress : null,
                s.Settings.NewProductBadgeDays,
                s.Settings.MinDiscountBadgePercent))
            .SingleOrDefaultAsync(cancellationToken);
    }

    public async Task<PublicDeliveryZonesResponse?> GetEnabledDeliveryZonesAsync(StoreRequestContext store, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(store);
        var storeInfo = await _dbContext.Stores.AsNoTracking()
            .Where(s => s.Id == store.StoreId && s.Status == StoreStatus.Active && s.Settings != null)
            .Select(s => new { s.Name, s.Slug, s.Settings!.CurrencyCode, s.Settings.DeliveryEnabled })
            .SingleOrDefaultAsync(cancellationToken);
        if (storeInfo is null) return null;
        IReadOnlyList<PublicDeliveryZoneDto> zones = storeInfo.DeliveryEnabled
            ? await _dbContext.DeliveryZones.AsNoTracking()
                .Where(z => z.StoreId == store.StoreId && z.IsEnabled)
                .OrderBy(z => z.Name).ThenBy(z => z.Id)
                .Select(z => new PublicDeliveryZoneDto(z.Id, z.Name, z.FlatFee)).ToListAsync(cancellationToken)
            : Array.Empty<PublicDeliveryZoneDto>();
        return new PublicDeliveryZonesResponse(storeInfo.Name, storeInfo.Slug, storeInfo.CurrencyCode, storeInfo.DeliveryEnabled, zones);
    }

    public async Task<CatalogCategoriesResponse> GetCategoriesAsync(StoreRequestContext store, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(store);
        var categories = await LoadVisibleCategoryNodesAsync(store.StoreId, cancellationToken);
        var visibleIds = categories.Select(category => category.Id).ToArray();
        var directCounts = await _dbContext.Products.AsNoTracking()
            .Where(product => product.StoreId == store.StoreId && visibleIds.Contains(product.CategoryId) &&
                product.Status == ProductStatus.Published)
            .GroupBy(product => product.CategoryId)
            .Select(group => new { CategoryId = group.Key, Count = group.Count() })
            .ToDictionaryAsync(item => item.CategoryId, item => item.Count, cancellationToken);

        var children = categories.Where(category => category.ParentCategoryId.HasValue)
            .GroupBy(category => category.ParentCategoryId!.Value)
            .ToDictionary(group => group.Key, group => group.Select(category => category.Id).ToArray());
        var aggregateCounts = new Dictionary<Guid, int>();
        int CountTree(Guid categoryId, HashSet<Guid> path)
        {
            if (aggregateCounts.TryGetValue(categoryId, out var cached)) return cached;
            if (!path.Add(categoryId)) return directCounts.GetValueOrDefault(categoryId);
            var count = directCounts.GetValueOrDefault(categoryId);
            if (children.TryGetValue(categoryId, out var childIds))
                foreach (var childId in childIds) count += CountTree(childId, path);
            path.Remove(categoryId);
            aggregateCounts[categoryId] = count;
            return count;
        }

        var items = categories
            .OrderBy(category => category.SortOrder).ThenBy(category => category.Name).ThenBy(category => category.Id)
            .Select(category => new CatalogCategoryDto(
                category.Id, category.Name, category.Slug, category.SortOrder, category.ParentCategoryId,
                category.Description, category.ImageUrl, CountTree(category.Id, new HashSet<Guid>()),
                category.NameAr, category.IconKey))
            .ToList();
        return new CatalogCategoriesResponse(store.StoreName, store.StoreSlug, items);
    }

    public async Task<IReadOnlyList<StoreBrandDto>> GetBrandsAsync(StoreRequestContext store, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(store);
        var visibleCategoryIds = (await LoadVisibleCategoryNodesAsync(store.StoreId, cancellationToken))
            .Select(category => category.Id).ToArray();
        return await _dbContext.Brands.AsNoTracking()
            .Where(b => b.StoreId == store.StoreId && b.IsActive)
            .OrderBy(b => b.SortOrder).ThenBy(b => b.Name).ThenBy(b => b.Id)
            .Select(b => new StoreBrandDto(
                b.Id, b.Name, b.Slug, b.LogoUrl, b.Description,
                _dbContext.Products.Count(p => p.StoreId == store.StoreId && p.BrandId == b.Id &&
                    p.Status == ProductStatus.Published && visibleCategoryIds.Contains(p.CategoryId))))
            .ToListAsync(cancellationToken);
    }

    public async Task<CatalogFilterFacetsDto> GetFilterFacetsAsync(StoreRequestContext store, string? categorySlug, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(store);
        var products = await BuildBaseQueryAsync(store, cancellationToken);
        if (!string.IsNullOrWhiteSpace(categorySlug))
        {
            var categoryIds = await GetCategoryAndDescendantIdsAsync(store.StoreId, categorySlug, cancellationToken);
            products = products.Where(p => categoryIds.Contains(p.CategoryId));
        }

        var simplePrices = products
            .Where(p => !p.HasVariants)
            .Select(p => new { p.StoreId, Price = (decimal?)p.Price });
        var variantPrices = products
            .Where(p => p.HasVariants)
            .SelectMany(p => p.Variants.Where(v => v.IsActive)
                .Select(v => new { p.StoreId, Price = (decimal?)(v.Price ?? p.Price) }));
        var priceSummary = await simplePrices
            .Concat(variantPrices)
            .GroupBy(row => row.StoreId)
            .Select(group => new
            {
                Min = group.Min(row => row.Price),
                Max = group.Max(row => row.Price)
            })
            .SingleOrDefaultAsync(cancellationToken);
        var min = priceSummary?.Min ?? 0m;
        var max = priceSummary?.Max ?? 0m;

        var stockSummary = await products
            .GroupBy(product => product.StoreId)
            .Select(group => new
            {
                Total = group.Count(),
                InStock = group.Count(product => product.HasVariants
                    ? product.Variants.Any(variant => variant.IsActive
                        && variant.InventoryItem != null
                        && variant.InventoryItem.OnHand > variant.InventoryItem.Reserved)
                    : product.InventoryItems.Any(item => item.VariantId == null && item.OnHand > item.Reserved))
            })
            .SingleOrDefaultAsync(cancellationToken);
        var inStock = stockSummary?.InStock ?? 0;
        var total = stockSummary?.Total ?? 0;

        var manufacturerRows = await products
            .Where(p => p.BrandId.HasValue)
            .Join(
                _dbContext.Brands.AsNoTracking().Where(b => b.StoreId == store.StoreId && b.IsActive),
                p => p.BrandId!.Value,
                b => b.Id,
                (p, b) => new { b.Slug, b.Name })
            .GroupBy(b => new { b.Slug, b.Name })
            .Select(g => new { g.Key.Slug, g.Key.Name, Count = g.Count() })
            .OrderByDescending(x => x.Count)
            .ThenBy(x => x.Name)
            .Take(100)
            .ToListAsync(cancellationToken);
        var manufacturers = manufacturerRows
            .Select(x => new CatalogFacetValueDto(x.Slug, x.Name, x.Count))
            .ToList();

        var cpuBrands = await GetSpecificationFacetsAsync(products, "cpu", cancellationToken);
        var gpuBrands = await GetSpecificationFacetsAsync(products, "gpu", cancellationToken);
        var ramCapacities = await GetSpecificationFacetsAsync(products, "ram-capacity", cancellationToken);
        var ramTypes = await GetSpecificationFacetsAsync(products, "ram-type", cancellationToken);
        var ssdCapacities = await GetSpecificationFacetsAsync(products, "ssd-capacity", cancellationToken);

        return new CatalogFilterFacetsDto(new CatalogPriceRangeDto(min, max), inStock, Math.Max(0, total - inStock),
            manufacturers, cpuBrands, gpuBrands, ramCapacities, ramTypes, ssdCapacities);
    }

    public async Task<CatalogProductsResponse> GetProductsAsync(StoreRequestContext store, CatalogProductsQuery query, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(store);
        ArgumentNullException.ThrowIfNull(query);
        var productsQuery = await BuildBaseQueryAsync(store, cancellationToken);

        if (query.CategoryId.HasValue)
            productsQuery = productsQuery.Where(p => p.CategoryId == query.CategoryId.Value);

        if (!string.IsNullOrWhiteSpace(query.CategorySlug))
        {
            var categoryIds = await GetCategoryAndDescendantIdsAsync(store.StoreId, query.CategorySlug, cancellationToken);
            productsQuery = productsQuery.Where(p => categoryIds.Contains(p.CategoryId));
        }

        if (!string.IsNullOrWhiteSpace(query.Search))
        {
            var search = query.Search.Trim();
            productsQuery = productsQuery.Where(p => p.Name.Contains(search) ||
                (p.Description != null && p.Description.Contains(search)) ||
                (p.Sku != null && p.Sku.Contains(search)) ||
                (p.Brand != null && p.Brand.Name.Contains(search)) ||
                _dbContext.ProductSpecifications.Any(specification => specification.StoreId == p.StoreId &&
                    specification.ProductId == p.Id && (specification.Name.Contains(search) || specification.Value.Contains(search))));
        }

        if (query.MinPrice.HasValue || query.MaxPrice.HasValue)
        {
            productsQuery = productsQuery.Where(p => p.HasVariants
                ? p.Variants.Any(v => v.IsActive &&
                    (!query.MinPrice.HasValue || (v.Price ?? p.Price) >= query.MinPrice.Value) &&
                    (!query.MaxPrice.HasValue || (v.Price ?? p.Price) <= query.MaxPrice.Value))
                : (!query.MinPrice.HasValue || p.Price >= query.MinPrice.Value) &&
                  (!query.MaxPrice.HasValue || p.Price <= query.MaxPrice.Value));
        }
        if (query.InStock.HasValue)
            productsQuery = query.InStock.Value
                ? productsQuery.Where(p => p.HasVariants
                    ? p.Variants.Any(v => v.IsActive && v.InventoryItem != null && v.InventoryItem.OnHand > v.InventoryItem.Reserved)
                    : p.InventoryItems.Any(i => i.VariantId == null && i.OnHand > i.Reserved))
                : productsQuery.Where(p => p.HasVariants
                    ? !p.Variants.Any(v => v.IsActive && v.InventoryItem != null && v.InventoryItem.OnHand > v.InventoryItem.Reserved)
                    : !p.InventoryItems.Any(i => i.VariantId == null && i.OnHand > i.Reserved));
        if (query.OnSale == true) productsQuery = productsQuery.Where(p => p.HasVariants
            ? p.Variants.Any(v => v.IsActive) && !p.Variants.Any(v => v.IsActive && v.Price.HasValue) && p.CompareAtPrice > p.Price
            : p.CompareAtPrice != null && p.CompareAtPrice > p.Price);
        if (query.OnSale == false) productsQuery = productsQuery.Where(p => p.HasVariants
            ? !p.Variants.Any(v => v.IsActive) || p.Variants.Any(v => v.IsActive && v.Price.HasValue) || p.CompareAtPrice == null || p.CompareAtPrice <= p.Price
            : p.CompareAtPrice == null);
        if (query.FeaturedOnly == true) productsQuery = productsQuery.Where(p => p.IsFeatured);
        if (!string.IsNullOrWhiteSpace(query.BrandSlug))
            productsQuery = productsQuery.Where(p => p.Brand != null && p.Brand.IsActive && p.Brand.Slug == query.BrandSlug);
        if (query.Manufacturer is { Count: > 0 })
            productsQuery = productsQuery.Where(p => p.Brand != null && p.Brand.IsActive && query.Manufacturer.Contains(p.Brand.Slug));

        productsQuery = ApplySpecificationFilter(productsQuery, query.CpuBrand, "cpu");
        productsQuery = ApplySpecificationFilter(productsQuery, query.GpuBrand, "gpu");
        productsQuery = ApplySpecificationFilter(productsQuery, query.RamCapacity, "ram-capacity");
        productsQuery = ApplySpecificationFilter(productsQuery, query.RamType, "ram-type");
        productsQuery = ApplySpecificationFilter(productsQuery, query.SsdCapacity, "ssd-capacity");

        var totalCount = await productsQuery.CountAsync(cancellationToken);
        var skipLong = (long)(query.Page - 1) * query.PageSize;

        IReadOnlyList<CatalogProductSummaryDto> items;
        if (totalCount == 0 || skipLong >= totalCount)
        {
            items = [];
        }
        else if (query.Sort == CatalogSortOption.Random)
        {
            // Keep a stable randomized order across pages for the same seed, but let SQL Server
            // rank and page the matching products instead of transferring every product ID to the app.
            // ProductId is the deterministic tie-breaker because CHECKSUM is not unique.
            var seed = query.Seed ?? Random.Shared.Next();
            items = await productsQuery
                .OrderBy(p => SqlServerCatalogFunctions.SeededRandomSortKey(p.Id, seed))
                .ThenBy(p => p.Id)
                .Skip((int)skipLong)
                .Take(query.PageSize)
                .SelectSummary(store.CurrencyCode)
                .ToListAsync(cancellationToken);
        }
        else
        {
            IOrderedQueryable<Product> orderedQuery = query.Sort switch
            {
                CatalogSortOption.PriceAsc => productsQuery.OrderBy(p => p.HasVariants
                    ? p.Variants.Where(v => v.IsActive).Select(v => (decimal?)(v.Price ?? p.Price)).OrderBy(price => price).FirstOrDefault() ?? p.Price
                    : p.Price).ThenBy(p => p.Id),
                CatalogSortOption.PriceDesc => productsQuery.OrderByDescending(p => p.HasVariants
                    ? p.Variants.Where(v => v.IsActive).Select(v => (decimal?)(v.Price ?? p.Price)).OrderBy(price => price).FirstOrDefault() ?? p.Price
                    : p.Price).ThenBy(p => p.Id),
                CatalogSortOption.NameAsc => productsQuery.OrderBy(p => p.Name).ThenBy(p => p.Id),
                CatalogSortOption.NameDesc => productsQuery.OrderByDescending(p => p.Name).ThenBy(p => p.Id),
                CatalogSortOption.Discount => productsQuery.OrderByDescending(p => p.HasVariants
                    ? (p.CompareAtPrice.HasValue && p.CompareAtPrice > p.Price && p.Variants.Any(v => v.IsActive) && !p.Variants.Any(v => v.IsActive && v.Price.HasValue)
                        ? (p.CompareAtPrice.Value - p.Price) / p.CompareAtPrice.Value : 0m)
                    : p.CompareAtPrice.HasValue ? (p.CompareAtPrice.Value - p.Price) / p.CompareAtPrice.Value : 0m).ThenBy(p => p.Id),
                CatalogSortOption.Popular => productsQuery.OrderByDescending(p => _dbContext.OrderItems
                    .Where(item => item.StoreId == store.StoreId && item.ProductId == p.Id).Sum(item => (int?)item.Quantity) ?? 0)
                    .ThenByDescending(p => p.CreatedAtUtc).ThenBy(p => p.Id),
                _ => productsQuery.OrderByDescending(p => p.CreatedAtUtc).ThenBy(p => p.Id)
            };

            items = await orderedQuery.Skip((int)skipLong).Take(query.PageSize)
                .SelectSummary(store.CurrencyCode)
                .ToListAsync(cancellationToken);
        }

        var totalPages = totalCount == 0 ? 0 : (int)Math.Ceiling(totalCount / (double)query.PageSize);
        return new CatalogProductsResponse(query.Page, query.PageSize, totalCount, totalPages, items);
    }

    public async Task<CatalogProductDetailsDto?> GetProductDetailsAsync(StoreRequestContext store, Guid productId, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(store);
        if (productId == Guid.Empty) return null;
        var visibleCategoryIds = (await LoadVisibleCategoryNodesAsync(store.StoreId, cancellationToken))
            .Select(category => category.Id).ToArray();
        var product = await _dbContext.Products.AsNoTracking()
            .Where(p => p.StoreId == store.StoreId && p.Id == productId && p.Status == ProductStatus.Published &&
                visibleCategoryIds.Contains(p.CategoryId) && p.Category != null && p.Category.StoreId == store.StoreId)
            .Select(p => new CatalogProductDetailsDto(
                p.Id, p.CategoryId, p.Category!.Name, p.Category.Slug, p.Name, p.Description, p.Sku,
                p.Price, store.CurrencyCode,
                p.HasVariants
                    ? p.Variants.Any(v => v.IsActive && v.InventoryItem != null && v.InventoryItem.OnHand > v.InventoryItem.Reserved)
                    : p.InventoryItems.Any(i => i.VariantId == null && i.OnHand > i.Reserved),
                p.Images.OrderBy(i => i.SortOrder).ThenBy(i => i.Id)
                    .Select(i => new CatalogProductImageDto(i.ImageUrl, i.AltText, i.SortOrder)).ToList(),
                p.Brand != null && p.Brand.IsActive ? p.Brand.Name : null,
                p.Brand != null && p.Brand.IsActive ? p.Brand.Slug : null,
                p.CompareAtPrice,
                p.CompareAtPrice.HasValue && p.CompareAtPrice > p.Price
                    ? ((p.CompareAtPrice.Value - p.Price) / p.CompareAtPrice.Value) * 100m
                    : null,
                p.Warranty,
                null,
                p.IsFeatured,
                p.HasVariants))
            .SingleOrDefaultAsync(cancellationToken);
        if (product is null) return null;

        var specifications = await _dbContext.ProductSpecifications.AsNoTracking()
            .Where(s => s.StoreId == store.StoreId && s.ProductId == productId)
            .OrderBy(s => s.GroupName).ThenBy(s => s.SortOrder).ThenBy(s => s.Name)
            .ToListAsync(cancellationToken);
        var groups = specifications.GroupBy(s => s.GroupName, StringComparer.OrdinalIgnoreCase)
            .Select(group => new CatalogSpecificationGroupDto(group.Key,
                group.Select(item => new CatalogSpecificationItemDto(item.Name, item.Value)).ToList()))
            .ToList();

        if (!product.HasVariants)
        {
            return product with { SpecificationGroups = groups };
        }

        var options = await _dbContext.ProductOptions.AsNoTracking()
            .Where(o => o.StoreId == store.StoreId && o.ProductId == productId)
            .OrderBy(o => o.SortOrder).ThenBy(o => o.Name)
            .ToListAsync(cancellationToken);

        var variants = await _dbContext.ProductVariants.AsNoTracking()
            .Include(v => v.OptionValues)
            .Include(v => v.InventoryItem)
            .Where(v => v.StoreId == store.StoreId && v.ProductId == productId && v.IsActive)
            .OrderBy(v => v.SortOrder).ThenBy(v => v.Id)
            .ToListAsync(cancellationToken);

        var optionById = options.ToDictionary(o => o.Id);
        var publicVariants = variants.Select(v =>
        {
            var effectivePrice = v.ResolveEffectivePrice(product.Price);
            var availableQty = v.InventoryItem is null ? 0 : Math.Max(0, v.InventoryItem.OnHand - v.InventoryItem.Reserved);
            var mappedValues = v.OptionValues
                .OrderBy(ov => optionById.TryGetValue(ov.OptionId, out var opt) ? opt.SortOrder : int.MaxValue)
                .Select(ov => new MerchantProductVariantOptionValueDto(
                    ov.OptionId,
                    optionById.TryGetValue(ov.OptionId, out var opt) ? opt.Name : string.Empty,
                    ov.Value))
                .ToList();

            return new PublicProductVariantDto(
                v.Id,
                v.Sku,
                v.CombinationKey,
                v.OptionSummary,
                effectivePrice,
                v.Price is null && product.RegularPrice.HasValue && product.RegularPrice.Value > effectivePrice
                    ? product.RegularPrice.Value
                    : null,
                v.IsActive,
                availableQty > 0,
                availableQty,
                mappedValues);
        }).ToList();

        var publicOptions = options.Select(o =>
        {
            var values = variants
                .SelectMany(v => v.OptionValues.Where(ov => ov.OptionId == o.Id).Select(ov => ov.Value))
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .ToList();
            return new PublicProductOptionDto(o.Id, o.Name, o.SortOrder, values);
        }).ToList();

        return product with
        {
            Price = publicVariants.Count > 0 ? publicVariants.Min(v => v.Price) : product.Price,
            RegularPrice = null,
            DiscountPercent = null,
            SpecificationGroups = groups,
            Options = publicOptions,
            Variants = publicVariants
        };
    }

    private async Task<IQueryable<Product>> BuildBaseQueryAsync(StoreRequestContext store, CancellationToken cancellationToken)
    {
        var visibleCategoryIds = (await LoadVisibleCategoryNodesAsync(store.StoreId, cancellationToken))
            .Select(category => category.Id).ToArray();
        return _dbContext.Products.AsNoTracking()
            .Where(p => p.StoreId == store.StoreId && p.Status == ProductStatus.Published &&
                visibleCategoryIds.Contains(p.CategoryId));
    }

    private async Task<Guid[]> GetCategoryAndDescendantIdsAsync(Guid storeId, string categorySlug, CancellationToken cancellationToken)
    {
        var categories = await LoadVisibleCategoryNodesAsync(storeId, cancellationToken);
        var root = categories.SingleOrDefault(category => category.Slug == categorySlug.Trim().ToLowerInvariant());
        if (root is null) return [];
        var childrenByParent = categories.Where(category => category.ParentCategoryId.HasValue)
            .GroupBy(category => category.ParentCategoryId!.Value)
            .ToDictionary(group => group.Key, group => group.Select(category => category.Id).ToArray());
        var result = new List<Guid>();
        var pending = new Stack<Guid>();
        pending.Push(root.Id);
        var visited = new HashSet<Guid>();
        while (pending.TryPop(out var current))
        {
            if (!visited.Add(current)) continue;
            result.Add(current);
            if (childrenByParent.TryGetValue(current, out var children))
                foreach (var child in children) pending.Push(child);
        }
        return result.ToArray();
    }

    private async Task<List<CategoryNode>> LoadVisibleCategoryNodesAsync(Guid storeId, CancellationToken cancellationToken)
    {
        var all = await _dbContext.Categories.AsNoTracking()
            .Where(category => category.StoreId == storeId)
            .Select(category => new CategoryNode(category.Id, category.Name, category.Slug, category.SortOrder,
                category.ParentCategoryId, category.Description, category.ImageUrl, category.NameAr, category.IconKey, category.IsActive))
            .ToListAsync(cancellationToken);

        return ResolveVisibleCategoryNodes(all);
    }

    // Resolve each category's ancestor chain once. Memoization avoids re-walking shared
    // ancestors for every descendant (expected O(N) work instead of O(N * depth)).
    internal static List<CategoryNode> ResolveVisibleCategoryNodes(IReadOnlyList<CategoryNode> all)
    {
        var byId = all.ToDictionary(category => category.Id);
        var visibilityById = new Dictionary<Guid, bool>(all.Count);

        foreach (var category in all)
        {
            if (visibilityById.ContainsKey(category.Id))
            {
                continue;
            }

            var path = new List<Guid>();
            var pathIds = new HashSet<Guid>();
            var cursor = category;
            var isVisible = false;

            while (true)
            {
                if (visibilityById.TryGetValue(cursor.Id, out isVisible))
                {
                    break;
                }

                if (!cursor.IsActive)
                {
                    visibilityById[cursor.Id] = false;
                    isVisible = false;
                    break;
                }

                if (!pathIds.Add(cursor.Id))
                {
                    // A cycle makes every category on the unresolved path non-public.
                    isVisible = false;
                    break;
                }

                path.Add(cursor.Id);
                if (!cursor.ParentCategoryId.HasValue)
                {
                    isVisible = true;
                    break;
                }

                if (!byId.TryGetValue(cursor.ParentCategoryId.Value, out var parent))
                {
                    isVisible = false;
                    break;
                }

                cursor = parent;
            }

            foreach (var categoryId in path)
            {
                visibilityById[categoryId] = isVisible;
            }
        }

        return all.Where(category => visibilityById[category.Id]).ToList();
    }

    internal sealed record CategoryNode(Guid Id, string Name, string Slug, int SortOrder,
        Guid? ParentCategoryId, string? Description, string? ImageUrl, string? NameAr, string? IconKey, bool IsActive);

    private async Task<IReadOnlyList<CatalogFacetValueDto>> GetSpecificationFacetsAsync(
        IQueryable<Product> products, string facet, CancellationToken cancellationToken)
    {
        var specs = _dbContext.ProductSpecifications.AsNoTracking()
            .Join(products.Select(p => new { p.StoreId, ProductId = p.Id }),
                spec => new { spec.StoreId, spec.ProductId },
                product => new { product.StoreId, product.ProductId },
                (spec, _) => spec);
        specs = facet switch
        {
            "cpu" => specs.Where(s =>
                ((s.GroupName.ToLower() == "processor" || s.GroupName.ToLower() == "cpu") &&
                    (s.Name.ToLower() == "brand" || s.Name.ToLower() == "manufacturer")) ||
                s.Name.ToLower() == "cpu brand" || s.Name.ToLower() == "processor brand"),
            "gpu" => specs.Where(s =>
                ((s.GroupName.ToLower() == "graphics" || s.GroupName.ToLower() == "gpu" || s.GroupName.ToLower() == "graphics card") &&
                    (s.Name.ToLower() == "brand" || s.Name.ToLower() == "manufacturer")) ||
                s.Name.ToLower() == "gpu brand" || s.Name.ToLower() == "graphics card brand"),
            "ram-capacity" => specs.Where(s => (s.GroupName.ToLower().Contains("memory") || s.GroupName.ToLower().Contains("ram")) && (s.Name.ToLower().Contains("capacity") || s.Name.ToLower() == "size")),
            "ram-type" => specs.Where(s => (s.GroupName.ToLower().Contains("memory") || s.GroupName.ToLower().Contains("ram")) && (s.Name.ToLower().Contains("type") || s.Name.ToLower().Contains("generation"))),
            "ssd-capacity" => specs.Where(s => (s.GroupName.ToLower().Contains("storage") || s.GroupName.ToLower().Contains("ssd")) && (s.Name.ToLower().Contains("capacity") || s.Name.ToLower() == "size")),
            _ => specs.Where(_ => false)
        };
        var rows = await specs.GroupBy(s => s.Value)
            .Select(g => new { Value = g.Key, Count = g.Select(x => x.ProductId).Distinct().Count() })
            .OrderByDescending(x => x.Count)
            .ThenBy(x => x.Value)
            .Take(40)
            .ToListAsync(cancellationToken);
        return rows.Select(x => new CatalogFacetValueDto(x.Value, x.Value, x.Count)).ToList();
    }

    private IQueryable<Product> ApplySpecificationFilter(IQueryable<Product> query, IReadOnlyList<string>? values, string facet)
    {
        if (values is not { Count: > 0 }) return query;
        return facet switch
        {
            "cpu" => query.Where(p => _dbContext.ProductSpecifications.Any(s => s.StoreId == p.StoreId && s.ProductId == p.Id && values.Contains(s.Value) &&
                (((s.GroupName.ToLower() == "processor" || s.GroupName.ToLower() == "cpu") &&
                    (s.Name.ToLower() == "brand" || s.Name.ToLower() == "manufacturer")) ||
                 s.Name.ToLower() == "cpu brand" || s.Name.ToLower() == "processor brand"))),
            "gpu" => query.Where(p => _dbContext.ProductSpecifications.Any(s => s.StoreId == p.StoreId && s.ProductId == p.Id && values.Contains(s.Value) &&
                (((s.GroupName.ToLower() == "graphics" || s.GroupName.ToLower() == "gpu" || s.GroupName.ToLower() == "graphics card") &&
                    (s.Name.ToLower() == "brand" || s.Name.ToLower() == "manufacturer")) ||
                 s.Name.ToLower() == "gpu brand" || s.Name.ToLower() == "graphics card brand"))),
            "ram-capacity" => query.Where(p => _dbContext.ProductSpecifications.Any(s => s.StoreId == p.StoreId && s.ProductId == p.Id && values.Contains(s.Value) && (s.GroupName.ToLower().Contains("memory") || s.GroupName.ToLower().Contains("ram")) && (s.Name.ToLower().Contains("capacity") || s.Name.ToLower() == "size"))),
            "ram-type" => query.Where(p => _dbContext.ProductSpecifications.Any(s => s.StoreId == p.StoreId && s.ProductId == p.Id && values.Contains(s.Value) && (s.GroupName.ToLower().Contains("memory") || s.GroupName.ToLower().Contains("ram")) && (s.Name.ToLower().Contains("type") || s.Name.ToLower().Contains("generation")))),
            "ssd-capacity" => query.Where(p => _dbContext.ProductSpecifications.Any(s => s.StoreId == p.StoreId && s.ProductId == p.Id && values.Contains(s.Value) && (s.GroupName.ToLower().Contains("storage") || s.GroupName.ToLower().Contains("ssd")) && (s.Name.ToLower().Contains("capacity") || s.Name.ToLower() == "size"))),
            _ => query
        };
    }
}
