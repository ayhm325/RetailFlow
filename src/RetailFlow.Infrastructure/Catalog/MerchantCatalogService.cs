using Microsoft.EntityFrameworkCore;
using Microsoft.Data.SqlClient;

using RetailFlow.Application.Catalog;
using RetailFlow.Application.Common;
using RetailFlow.Application.Orders;
using RetailFlow.Application.Stores;
using RetailFlow.Domain.Catalog;
using RetailFlow.Domain.Inventory;
using RetailFlow.Infrastructure.Inventory;
using RetailFlow.Infrastructure.Persistence;

namespace RetailFlow.Infrastructure.Catalog;

public sealed class MerchantCatalogService : IMerchantCatalogService
{
    private readonly RetailFlowDbContext _dbContext;
    private readonly TimeProvider _timeProvider;

    public MerchantCatalogService(RetailFlowDbContext dbContext, TimeProvider? timeProvider = null)
    {
        _dbContext = dbContext;
        _timeProvider = timeProvider ?? TimeProvider.System;
    }

    public async Task<IReadOnlyList<MerchantCategoryDto>> GetCategoriesAsync(
        Guid storeId,
        CancellationToken cancellationToken)
    {
        var rows = await _dbContext.Categories
            .AsNoTracking()
            .Where(c => c.StoreId == storeId)
            .OrderBy(c => c.SortOrder)
            .ThenBy(c => c.Id)
            .Select(c => new
            {
                Category = c,
                ProductCount = _dbContext.Products.Count(p => p.StoreId == storeId && p.CategoryId == c.Id),
                ChildCategoryCount = _dbContext.Categories.Count(child => child.StoreId == storeId && child.ParentCategoryId == c.Id),
            })
            .ToListAsync(cancellationToken);

        return rows.Select(x => Map(x.Category, x.ProductCount, x.ChildCategoryCount)).ToList();
    }

    public async Task<MerchantCategoryDto?> GetCategoryByIdAsync(
        Guid storeId,
        Guid categoryId,
        CancellationToken cancellationToken)
    {
        var row = await _dbContext.Categories
            .AsNoTracking()
            .Where(c => c.Id == categoryId && c.StoreId == storeId)
            .Select(c => new
            {
                Category = c,
                ProductCount = _dbContext.Products.Count(p => p.StoreId == storeId && p.CategoryId == c.Id),
                ChildCategoryCount = _dbContext.Categories.Count(child => child.StoreId == storeId && child.ParentCategoryId == c.Id),
            })
            .SingleOrDefaultAsync(cancellationToken);

        return row is null ? null : Map(row.Category, row.ProductCount, row.ChildCategoryCount);
    }

    public async Task<MerchantCategoryDto> CreateCategoryAsync(
        Guid storeId,
        CreateCategoryCommand command,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);

        await EnsureParentCategoryAllowedAsync(storeId, command.ParentCategoryId, null, cancellationToken);

        var category = Category.Create(
            Guid.NewGuid(), storeId, command.Name, command.Slug, command.IsActive,
            command.SortOrder, command.ParentCategoryId, command.Description, command.ImageUrl,
            command.NameAr, command.IconKey);

        var slugExists = await _dbContext.Categories
            .AsNoTracking()
            .AnyAsync(c => c.StoreId == storeId && c.Slug == category.Slug, cancellationToken);
        if (slugExists)
        {
            throw new StoreOperationException("A category with this slug already exists.", isConflict: true);
        }

        _dbContext.Categories.Add(category);
        await _dbContext.SaveChangesAsync(cancellationToken);

        return Map(category, 0, 0);
    }

    public async Task<MerchantCategoryDto?> UpdateCategoryAsync(
        Guid storeId,
        Guid categoryId,
        UpdateCategoryCommand command,
        IfMatchPrecondition ifMatch,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        ArgumentNullException.ThrowIfNull(ifMatch);

        var category = await _dbContext.Categories
            .SingleOrDefaultAsync(c => c.Id == categoryId && c.StoreId == storeId, cancellationToken);

        if (category is null)
        {
            return null;
        }

        ifMatch.EnsureMatches(category.RowVersion, "category");

        await EnsureParentCategoryAllowedAsync(storeId, command.ParentCategoryId, categoryId, cancellationToken);
        category.Update(command.Name, command.Slug, command.IsActive, command.SortOrder,
            command.ParentCategoryId, command.Description, command.ImageUrl, command.NameAr, command.IconKey);

        var slugExists = await _dbContext.Categories
            .AsNoTracking()
            .AnyAsync(c => c.StoreId == storeId && c.Slug == category.Slug && c.Id != categoryId, cancellationToken);
        if (slugExists)
        {
            throw new StoreOperationException("A category with this slug already exists.", isConflict: true);
        }

        await SaveChangesWithPreconditionAsync("category", cancellationToken);

        var productCount = await _dbContext.Products
            .AsNoTracking()
            .CountAsync(p => p.StoreId == storeId && p.CategoryId == categoryId, cancellationToken);
        var childCount = await _dbContext.Categories
            .AsNoTracking()
            .CountAsync(c => c.StoreId == storeId && c.ParentCategoryId == categoryId, cancellationToken);

        return Map(category, productCount, childCount);
    }

    public async Task<bool> DeleteCategoryAsync(
        Guid storeId,
        Guid categoryId,
        IfMatchPrecondition ifMatch,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(ifMatch);

        var category = await _dbContext.Categories
            .SingleOrDefaultAsync(c => c.Id == categoryId && c.StoreId == storeId, cancellationToken);

        if (category is null)
        {
            return false;
        }

        ifMatch.EnsureMatches(category.RowVersion, "category");

        var hasProducts = await _dbContext.Products
            .AsNoTracking()
            .AnyAsync(p => p.StoreId == storeId && p.CategoryId == categoryId, cancellationToken);
        if (hasProducts)
        {
            throw new StoreOperationException(
                "Cannot delete a category that has assigned products. Reassign products or deactivate the category instead.",
                isConflict: true);
        }

        var hasChildren = await _dbContext.Categories
            .AsNoTracking()
            .AnyAsync(c => c.StoreId == storeId && c.ParentCategoryId == categoryId, cancellationToken);
        if (hasChildren)
        {
            throw new StoreOperationException(
                "Cannot delete a category that has child categories. Reassign or delete child categories first.",
                isConflict: true);
        }

        _dbContext.Categories.Remove(category);
        await SaveChangesWithPreconditionAsync("category", cancellationToken);
        return true;
    }

    public async Task<IReadOnlyList<MerchantBrandDto>> GetBrandsAsync(Guid storeId, CancellationToken cancellationToken)
    {
        var rows = await _dbContext.Brands
            .AsNoTracking()
            .Where(b => b.StoreId == storeId)
            .OrderBy(b => b.SortOrder)
            .ThenBy(b => b.Name)
            .ThenBy(b => b.Id)
            .Select(b => new
            {
                Brand = b,
                ProductCount = _dbContext.Products.Count(p => p.StoreId == storeId && p.BrandId == b.Id),
            })
            .ToListAsync(cancellationToken);

        return rows.Select(x => Map(x.Brand, x.ProductCount)).ToList();
    }

    public async Task<MerchantBrandDto?> GetBrandByIdAsync(Guid storeId, Guid brandId, CancellationToken cancellationToken)
    {
        var row = await _dbContext.Brands
            .AsNoTracking()
            .Where(b => b.StoreId == storeId && b.Id == brandId)
            .Select(b => new
            {
                Brand = b,
                ProductCount = _dbContext.Products.Count(p => p.StoreId == storeId && p.BrandId == b.Id),
            })
            .SingleOrDefaultAsync(cancellationToken);

        return row is null ? null : Map(row.Brand, row.ProductCount);
    }

    public async Task<MerchantBrandDto> CreateBrandAsync(Guid storeId, CreateBrandCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        var brand = Brand.Create(Guid.NewGuid(), storeId, command.Name, command.Slug,
            command.LogoUrl, command.Description, command.IsActive, command.SortOrder);

        var slugExists = await _dbContext.Brands
            .AsNoTracking()
            .AnyAsync(b => b.StoreId == storeId && b.Slug == brand.Slug, cancellationToken);
        if (slugExists)
        {
            throw new StoreOperationException("A brand with this slug already exists.", isConflict: true);
        }

        _dbContext.Brands.Add(brand);
        await _dbContext.SaveChangesAsync(cancellationToken);
        return Map(brand, 0);
    }

    public async Task<MerchantBrandDto?> UpdateBrandAsync(Guid storeId, Guid brandId, UpdateBrandCommand command,
        IfMatchPrecondition ifMatch, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        ArgumentNullException.ThrowIfNull(ifMatch);
        var brand = await _dbContext.Brands.SingleOrDefaultAsync(b => b.StoreId == storeId && b.Id == brandId, cancellationToken);
        if (brand is null) return null;
        ifMatch.EnsureMatches(brand.RowVersion, "brand");
        brand.Update(command.Name, command.Slug, command.LogoUrl, command.Description, command.IsActive, command.SortOrder);

        var slugExists = await _dbContext.Brands
            .AsNoTracking()
            .AnyAsync(b => b.StoreId == storeId && b.Slug == brand.Slug && b.Id != brandId, cancellationToken);
        if (slugExists)
        {
            throw new StoreOperationException("A brand with this slug already exists.", isConflict: true);
        }

        await SaveChangesWithPreconditionAsync("brand", cancellationToken);
        var productCount = await _dbContext.Products
            .AsNoTracking()
            .CountAsync(p => p.StoreId == storeId && p.BrandId == brandId, cancellationToken);
        return Map(brand, productCount);
    }

    public async Task<bool> DeleteBrandAsync(
        Guid storeId,
        Guid brandId,
        IfMatchPrecondition ifMatch,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(ifMatch);

        var brand = await _dbContext.Brands
            .SingleOrDefaultAsync(b => b.StoreId == storeId && b.Id == brandId, cancellationToken);

        if (brand is null)
        {
            return false;
        }

        ifMatch.EnsureMatches(brand.RowVersion, "brand");

        var hasProducts = await _dbContext.Products
            .AsNoTracking()
            .AnyAsync(p => p.StoreId == storeId && p.BrandId == brandId, cancellationToken);
        if (hasProducts)
        {
            throw new StoreOperationException(
                "Cannot delete a brand that is assigned to products. Reassign products or deactivate the brand instead.",
                isConflict: true);
        }

        _dbContext.Brands.Remove(brand);
        await SaveChangesWithPreconditionAsync("brand", cancellationToken);
        return true;
    }

    public async Task<MerchantPagedProductsDto> GetProductsAsync(
        Guid storeId,
        ProductStatus? status,
        int page,
        int pageSize,
        CancellationToken cancellationToken)
        => await GetProductsAsync(storeId, new MerchantProductFilter(Status: status), page, pageSize, cancellationToken);

    public Task<MerchantPagedProductsDto> GetProductsAsync(
        Guid storeId,
        MerchantProductFilter filter,
        int page,
        int pageSize,
        CancellationToken cancellationToken)
        => GetProductsCoreAsync(storeId, filter, page, pageSize, maxPageSize: 50, cancellationToken);

    private async Task<MerchantPagedProductsDto> GetProductsCoreAsync(
        Guid storeId,
        MerchantProductFilter filter,
        int page,
        int pageSize,
        int maxPageSize,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(filter);

        var safePage = Math.Max(1, page);
        var safePageSize = Math.Clamp(pageSize, 1, maxPageSize);

        var settings = await _dbContext.StoreSettings
            .AsNoTracking()
            .SingleOrDefaultAsync(ss => ss.StoreId == storeId, cancellationToken)
            ?? throw new InvalidOperationException($"StoreSettings not found for store '{storeId}'.");

        var query = _dbContext.Products
            .AsNoTracking()
            .Include(p => p.InventoryItems)
            .Include(p => p.Specifications)
            .Include(p => p.Options)
            .Include(p => p.Variants)
            .ThenInclude(v => v.OptionValues)
            .Include(p => p.Variants)
            .ThenInclude(v => v.InventoryItem)
            .AsSplitQuery()
            .Where(p => p.StoreId == storeId);

        if (filter.Status.HasValue)
        {
            query = query.Where(p => p.Status == filter.Status.Value);
        }

        if (filter.CategoryId.HasValue)
        {
            query = query.Where(p => p.CategoryId == filter.CategoryId.Value);
        }

        if (filter.BrandId.HasValue)
        {
            query = query.Where(p => p.BrandId == filter.BrandId.Value);
        }

        if (filter.HasReservations == true)
        {
            query = query.Where(p => p.HasVariants
                ? p.InventoryItems.Any(i => i.VariantId != null && i.Reserved > 0)
                : p.InventoryItems.Any(i => i.VariantId == null && i.Reserved > 0));
        }
        else if (filter.HasReservations == false)
        {
            query = query.Where(p => p.HasVariants
                ? !p.InventoryItems.Any(i => i.VariantId != null && i.Reserved > 0)
                : !p.InventoryItems.Any(i => i.VariantId == null && i.Reserved > 0));
        }

        switch (filter.Availability)
        {
            case MerchantProductAvailabilityFilter.InStock:
                query = query.Where(p => p.HasVariants
                    ? p.Variants.Any(v => v.IsActive && v.InventoryItem != null && (v.InventoryItem.OnHand - v.InventoryItem.Reserved) > 0)
                    : p.InventoryItems.Any(i => i.VariantId == null && (i.OnHand - i.Reserved) > 0));
                break;
            case MerchantProductAvailabilityFilter.OutOfStock:
                query = query.Where(p => p.HasVariants
                    ? !p.Variants.Any(v => v.IsActive && v.InventoryItem != null && (v.InventoryItem.OnHand - v.InventoryItem.Reserved) > 0)
                    : !p.InventoryItems.Any(i => i.VariantId == null && (i.OnHand - i.Reserved) > 0));
                break;
            case MerchantProductAvailabilityFilter.LowStock:
                var lowStockThreshold = settings.LowStockThreshold;
                query = query.Where(p => p.HasVariants
                    ? p.Variants.Any(v => v.IsActive && v.InventoryItem != null && (v.InventoryItem.OnHand - v.InventoryItem.Reserved) > 0 && (v.InventoryItem.OnHand - v.InventoryItem.Reserved) <= lowStockThreshold)
                    : p.InventoryItems.Any(i => i.VariantId == null && (i.OnHand - i.Reserved) > 0 && (i.OnHand - i.Reserved) <= lowStockThreshold));
                break;
        }

        if (!string.IsNullOrWhiteSpace(filter.Query))
        {
            var trimmed = filter.Query.Trim();
            if (trimmed.Length > 100)
            {
                trimmed = trimmed[..100];
            }

            query = query.Where(p =>
                p.Name.Contains(trimmed)
                || (p.Sku != null && p.Sku.Contains(trimmed))
                || p.Variants.Any(v => v.Sku != null && v.Sku.Contains(trimmed)));
        }

        var totalCount = await query.CountAsync(cancellationToken);
        var products = await query
            .OrderByDescending(p => p.CreatedAtUtc)
            .ThenBy(p => p.Id)
            .Skip((safePage - 1) * safePageSize)
            .Take(safePageSize)
            .ToListAsync(cancellationToken);

        var items = products.Select(p => Map(p, settings.CurrencyCode)).ToList();
        return new MerchantPagedProductsDto(items, totalCount, safePage, safePageSize);
    }

    public async Task<MerchantProductDto?> GetProductByIdAsync(
        Guid storeId,
        Guid productId,
        CancellationToken cancellationToken)
    {
        var settings = await _dbContext.StoreSettings
            .AsNoTracking()
            .SingleOrDefaultAsync(ss => ss.StoreId == storeId, cancellationToken)
            ?? throw new InvalidOperationException($"StoreSettings not found for store '{storeId}'.");

        var product = await _dbContext.Products
            .AsNoTracking()
            .Include(p => p.InventoryItems)
            .Include(p => p.Specifications)
            .Include(p => p.Options)
            .Include(p => p.Variants)
            .ThenInclude(v => v.OptionValues)
            .Include(p => p.Variants)
            .ThenInclude(v => v.InventoryItem)
            .AsSplitQuery()
            .SingleOrDefaultAsync(p => p.Id == productId && p.StoreId == storeId, cancellationToken);

        return product is null ? null : Map(product, settings.CurrencyCode);
    }

    public async Task<MerchantProductDto> CreateProductAsync(
        Guid storeId,
        CreateProductCommand command,
        CancellationToken cancellationToken,
        Guid? actorUserId = null)
    {
        ArgumentNullException.ThrowIfNull(command);

        var settings = await _dbContext.StoreSettings
            .AsNoTracking()
            .Include(ss => ss.Currency)
            .SingleOrDefaultAsync(ss => ss.StoreId == storeId, cancellationToken)
            ?? throw new InvalidOperationException($"StoreSettings not found for store '{storeId}'.");

        var currency = settings.Currency
            ?? throw new InvalidOperationException($"Currency '{settings.CurrencyCode}' not found.");

        var categoryExistsInStore = await _dbContext.Categories
            .AnyAsync(c => c.Id == command.CategoryId && c.StoreId == storeId, cancellationToken);

        if (!categoryExistsInStore)
        {
            throw new StoreOperationException($"Category '{command.CategoryId}' does not belong to store '{storeId}'.");
        }

        await EnsureBrandAllowedAsync(storeId, command.BrandId, allowInactive: false, cancellationToken: cancellationToken);
        EnsureSpecificationsValid(command.Specifications);

        var nowUtc = _timeProvider.GetUtcNow();
        var product = Product.Create(
            Guid.NewGuid(),
            storeId,
            command.CategoryId,
            command.Name,
            command.Price,
            settings,
            currency,
            command.InitialStatus,
            nowUtc,
            command.Description,
            command.Sku,
            command.BrandId,
            command.CompareAtPrice,
            command.IsFeatured,
            command.Warranty);

        var inventory = InventoryItem.Create(
            Guid.NewGuid(),
            storeId,
            product.Id,
            command.InitialOnHand,
            reserved: 0);

        _dbContext.Products.Add(product);
        _dbContext.InventoryItems.Add(inventory);
        if (command.InitialOnHand > 0)
        {
            _dbContext.InventoryAdjustments.Add(InventoryAdjustment.CreateInitialStock(
                Guid.NewGuid(),
                storeId,
                product.Id,
                command.InitialOnHand,
                actorUserId,
                nowUtc));
        }
        AddSpecifications(storeId, product, command.Specifications);
        try
        {
            await _dbContext.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException ex) when (ex.GetBaseException() is SqlException { Number: 2601 or 2627 })
        {
            throw new StoreOperationException("A product or variant SKU already exists in this store.", isConflict: true);
        }

        return Map(product, settings.CurrencyCode);
    }

    public async Task<MerchantProductDto?> UpdateProductAsync(
        Guid storeId,
        Guid productId,
        UpdateProductCommand command,
        IfMatchPrecondition ifMatch,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        ArgumentNullException.ThrowIfNull(ifMatch);

        var product = await _dbContext.Products
            .Include(p => p.InventoryItems)
            .Include(p => p.Specifications)
            .Include(p => p.Options)
            .Include(p => p.Variants)
            .ThenInclude(v => v.OptionValues)
            .Include(p => p.Variants)
            .ThenInclude(v => v.InventoryItem)
            .AsSplitQuery()
            .SingleOrDefaultAsync(p => p.Id == productId && p.StoreId == storeId, cancellationToken);

        if (product is null)
        {
            return null;
        }

        ifMatch.EnsureMatches(product.RowVersion, "product");

        var settings = await _dbContext.StoreSettings
            .AsNoTracking()
            .Include(ss => ss.Currency)
            .SingleOrDefaultAsync(ss => ss.StoreId == storeId, cancellationToken)
            ?? throw new InvalidOperationException($"StoreSettings not found for store '{storeId}'.");

        var currency = settings.Currency
            ?? throw new InvalidOperationException($"Currency '{settings.CurrencyCode}' not found.");

        var categoryExistsInStore = await _dbContext.Categories
            .AnyAsync(c => c.Id == command.CategoryId && c.StoreId == storeId, cancellationToken);

        if (!categoryExistsInStore)
        {
            throw new StoreOperationException($"Category '{command.CategoryId}' does not belong to store '{storeId}'.");
        }

        await EnsureBrandAllowedAsync(storeId, command.BrandId, allowInactive: command.BrandId == product.BrandId, cancellationToken: cancellationToken);
        EnsureSpecificationsValid(command.Specifications);

        product.UpdateDetails(
            command.CategoryId,
            command.Name,
            command.Price,
            settings,
            currency,
            command.Description,
            command.Sku,
            command.BrandId,
            command.CompareAtPrice,
            command.IsFeatured,
            command.Warranty);

        if (command.Specifications is not null)
        {
            // Replace specifications atomically. Deleting first avoids transient unique-key
            // conflicts when an editor changes a value but keeps the same group/name pair.
            await using var transaction = await _dbContext.Database.BeginTransactionAsync(cancellationToken);
            var trackedSpecifications = product.Specifications.ToArray();
            await _dbContext.ProductSpecifications
                .Where(specification => specification.StoreId == storeId && specification.ProductId == product.Id)
                .ExecuteDeleteAsync(cancellationToken);
            foreach (var specification in trackedSpecifications)
                _dbContext.Entry(specification).State = EntityState.Detached;
            product.ClearSpecifications();
            AddSpecifications(storeId, product, command.Specifications);
            // Specifications are part of the product aggregate: force the product row to
            // participate in this save so its rowversion also advances when only specs change.
            _dbContext.Entry(product).Property(entity => entity.IsFeatured).IsModified = true;
            await SaveChangesWithPreconditionAsync("product", cancellationToken);
            await transaction.CommitAsync(cancellationToken);
        }
        else
        {
            await SaveChangesWithPreconditionAsync("product", cancellationToken);
        }

        return Map(product, settings.CurrencyCode);
    }

    public async Task<string?> PublishProductAsync(
        Guid storeId,
        Guid productId,
        IfMatchPrecondition ifMatch,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(ifMatch);

        var product = await _dbContext.Products
            .SingleOrDefaultAsync(p => p.Id == productId && p.StoreId == storeId, cancellationToken);

        if (product is null)
        {
            return null;
        }

        ifMatch.EnsureMatches(product.RowVersion, "product");

        product.Publish();
        await SaveChangesWithPreconditionAsync("product", cancellationToken);
        return EncodeRowVersion(product.RowVersion);
    }

    public async Task<string?> MoveProductToDraftAsync(
        Guid storeId,
        Guid productId,
        IfMatchPrecondition ifMatch,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(ifMatch);

        var product = await _dbContext.Products
            .SingleOrDefaultAsync(p => p.Id == productId && p.StoreId == storeId, cancellationToken);

        if (product is null)
        {
            return null;
        }

        ifMatch.EnsureMatches(product.RowVersion, "product");

        product.MoveToDraft();
        await SaveChangesWithPreconditionAsync("product", cancellationToken);
        return EncodeRowVersion(product.RowVersion);
    }

    public async Task<string?> ArchiveProductAsync(
        Guid storeId,
        Guid productId,
        IfMatchPrecondition ifMatch,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(ifMatch);

        var product = await _dbContext.Products
            .SingleOrDefaultAsync(p => p.Id == productId && p.StoreId == storeId, cancellationToken);

        if (product is null)
        {
            return null;
        }

        ifMatch.EnsureMatches(product.RowVersion, "product");

        product.Archive();
        await SaveChangesWithPreconditionAsync("product", cancellationToken);
        return EncodeRowVersion(product.RowVersion);
    }

    public async Task<BulkCatalogStateResponse> BulkUpdateProductStateAsync(
        Guid storeId,
        BulkCatalogStateCommand command,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        var results = new List<BulkCatalogItemResultDto>(command.Items.Count);
        var succeeded = 0;

        // One tenant-scoped read for the whole batch. Each row is still saved independently below
        // to preserve the endpoint's partial-success and per-item RowVersion contract.
        var productIds = command.Items
            .Select(item => item.ProductId)
            .Distinct()
            .ToArray();
        var productsById = await _dbContext.Products
            .Where(product => product.StoreId == storeId && productIds.Contains(product.Id))
            .ToDictionaryAsync(product => product.Id, cancellationToken);

        foreach (var item in command.Items)
        {
            var ifMatch = IfMatchPrecondition.FromVersion(item.ExpectedVersion);
            if (!productsById.TryGetValue(item.ProductId, out var product))
            {
                results.Add(new BulkCatalogItemResultDto(
                    item.ProductId,
                    BulkCatalogItemOutcomeStatus.NotFound,
                    null,
                    "Product not found."));
                continue;
            }

            try
            {
                ifMatch.EnsureMatches(product.RowVersion, "product");

                switch (command.TargetState)
                {
                    case BulkCatalogStateTarget.Publish:
                        product.Publish();
                        break;
                    case BulkCatalogStateTarget.Draft:
                        product.MoveToDraft();
                        break;
                    case BulkCatalogStateTarget.Archive:
                        product.Archive();
                        break;
                    default:
                        throw new ArgumentOutOfRangeException(
                            nameof(command.TargetState),
                            "Unsupported target state.");
                }

                await SaveChangesWithPreconditionAsync("product", cancellationToken);
                succeeded++;
                results.Add(new BulkCatalogItemResultDto(
                    item.ProductId,
                    BulkCatalogItemOutcomeStatus.Succeeded,
                    EncodeRowVersion(product.RowVersion),
                    null));
            }
            catch (OrderPreconditionException ex)
            {
                // If SQL rejected the update because another writer won the race, refresh only this
                // tracked row. A stale caller-supplied If-Match leaves the entity unchanged and needs
                // no extra query. This also keeps repeated IDs in the same batch correctly fenced.
                var entry = _dbContext.Entry(product);
                if (entry.State == EntityState.Modified)
                {
                    await entry.ReloadAsync(cancellationToken);
                    if (entry.State == EntityState.Detached)
                    {
                        productsById.Remove(item.ProductId);
                    }
                }

                results.Add(new BulkCatalogItemResultDto(
                    item.ProductId,
                    BulkCatalogItemOutcomeStatus.Conflict412,
                    null,
                    ex.Message));
            }
            catch (InvalidOperationException ex)
            {
                var entry = _dbContext.Entry(product);
                if (entry.State == EntityState.Modified)
                {
                    await entry.ReloadAsync(cancellationToken);
                    if (entry.State == EntityState.Detached)
                    {
                        productsById.Remove(item.ProductId);
                    }
                }

                results.Add(new BulkCatalogItemResultDto(
                    item.ProductId,
                    BulkCatalogItemOutcomeStatus.InvalidTransition,
                    null,
                    ex.Message));
            }
        }

        return new BulkCatalogStateResponse(succeeded, results.Count - succeeded, results);
    }

    public async Task<byte[]> ExportProductsCsvAsync(
        Guid storeId,
        MerchantProductFilter filter,
        CancellationToken cancellationToken)
    {
        const int maxExportRows = 1000;
        var page = await GetProductsCoreAsync(storeId, filter, page: 1, pageSize: maxExportRows, maxPageSize: maxExportRows, cancellationToken);

        var sb = new System.Text.StringBuilder();
        sb.AppendLine("Name,SKU,Status,Price,Currency,OnHand,Reserved,Available,HasVariants");
        foreach (var p in page.Items)
        {
            var available = Math.Max(0, p.OnHand - p.Reserved);
            sb.Append(CsvExportSanitizer.SanitizeCell(p.Name)).Append(',')
              .Append(CsvExportSanitizer.SanitizeCell(p.Sku)).Append(',')
              .Append(CsvExportSanitizer.SanitizeCell(p.Status.ToString())).Append(',')
              .Append(CsvExportSanitizer.FormatNumericCell(p.Price)).Append(',')
              .Append(CsvExportSanitizer.SanitizeCell(p.CurrencyCode)).Append(',')
              .Append(CsvExportSanitizer.FormatNumericCell(p.OnHand)).Append(',')
              .Append(CsvExportSanitizer.FormatNumericCell(p.Reserved)).Append(',')
              .Append(CsvExportSanitizer.FormatNumericCell(available)).Append(',')
              .AppendLine(p.HasVariants ? "Yes" : "No");
        }

        var bom = new byte[] { 0xEF, 0xBB, 0xBF };
        var csvBytes = System.Text.Encoding.UTF8.GetBytes(sb.ToString());
        var output = new byte[bom.Length + csvBytes.Length];
        Buffer.BlockCopy(bom, 0, output, 0, bom.Length);
        Buffer.BlockCopy(csvBytes, 0, output, bom.Length, csvBytes.Length);
        return output;
    }

    public async Task<string?> SetInventoryOnHandAsync(
        Guid storeId,
        Guid productId,
        int onHand,
        IfMatchPrecondition ifMatch,
        CancellationToken cancellationToken,
        Guid? actorUserId = null,
        string? note = null)
    {
        ArgumentNullException.ThrowIfNull(ifMatch);

        var hasVariants = await _dbContext.Products
            .AsNoTracking()
            .Where(p => p.Id == productId && p.StoreId == storeId)
            .Select(p => (bool?)p.HasVariants)
            .SingleOrDefaultAsync(cancellationToken);

        if (hasVariants is null)
        {
            return null;
        }

        if (hasVariants.Value)
        {
            throw new StoreOperationException("Cannot set product-level inventory on a variant-enabled product. Update individual variant stock instead.", isConflict: true);
        }

        var inventory = await _dbContext.InventoryItems
            .SingleOrDefaultAsync(i => i.ProductId == productId && i.StoreId == storeId && i.VariantId == null, cancellationToken);

        if (inventory is null)
        {
            return null;
        }

        ifMatch.EnsureMatches(inventory.RowVersion, "inventory item");

        await using var transaction = _dbContext.Database.IsRelational()
            ? await _dbContext.Database.BeginTransactionAsync(cancellationToken)
            : null;

        await InventoryCountLockGuard.AcquireLocksAndEnsureNoActiveCountLockAsync(
            _dbContext,
            storeId,
            [(productId, (Guid?)null)],
            _timeProvider.GetUtcNow(),
            cancellationToken);

        var previousOnHand = inventory.OnHand;
        inventory.SetOnHand(onHand);
        var delta = onHand - previousOnHand;
        if (delta != 0)
        {
            _dbContext.InventoryAdjustments.Add(InventoryAdjustment.CreateManualAdjustment(
                Guid.NewGuid(),
                storeId,
                productId,
                delta,
                actorUserId,
                _timeProvider.GetUtcNow(),
                note));
        }
        try
        {
            await _dbContext.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateConcurrencyException ex) when (ex.Entries.Count > 0 && ex.Entries.All(e => e.Entity is InventoryItem))
        {
            throw new InventoryConcurrencyConflictException(
                storeId,
                productId,
                nameof(SetInventoryOnHandAsync),
                ex);
        }

        if (transaction is not null)
        {
            await transaction.CommitAsync(cancellationToken);
        }

        return EncodeRowVersion(inventory.RowVersion);
    }

    public async Task<string?> SetVariantInventoryOnHandAsync(
        Guid storeId,
        Guid productId,
        Guid variantId,
        int onHand,
        IfMatchPrecondition ifMatch,
        CancellationToken cancellationToken,
        Guid? actorUserId = null,
        string? note = null)
    {
        ArgumentNullException.ThrowIfNull(ifMatch);

        var inventory = await _dbContext.InventoryItems
            .SingleOrDefaultAsync(
                i => i.StoreId == storeId && i.ProductId == productId && i.VariantId == variantId,
                cancellationToken);

        if (inventory is null)
        {
            return null;
        }

        ifMatch.EnsureMatches(inventory.RowVersion, "variant inventory item");

        await using var transaction = _dbContext.Database.IsRelational()
            ? await _dbContext.Database.BeginTransactionAsync(cancellationToken)
            : null;

        await InventoryCountLockGuard.AcquireLocksAndEnsureNoActiveCountLockAsync(
            _dbContext,
            storeId,
            [(productId, (Guid?)variantId)],
            _timeProvider.GetUtcNow(),
            cancellationToken);

        var previousOnHand = inventory.OnHand;
        inventory.SetOnHand(onHand);
        var delta = onHand - previousOnHand;
        if (delta != 0)
        {
            _dbContext.InventoryAdjustments.Add(InventoryAdjustment.CreateManualAdjustment(
                Guid.NewGuid(),
                storeId,
                productId,
                delta,
                actorUserId,
                _timeProvider.GetUtcNow(),
                note,
                variantId));
        }

        try
        {
            await _dbContext.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateConcurrencyException ex) when (ex.Entries.Count > 0 && ex.Entries.All(e => e.Entity is InventoryItem))
        {
            throw new InventoryConcurrencyConflictException(
                storeId,
                productId,
                nameof(SetVariantInventoryOnHandAsync),
                ex);
        }

        if (transaction is not null)
        {
            await transaction.CommitAsync(cancellationToken);
        }

        return EncodeRowVersion(inventory.RowVersion);
    }

    private async Task<bool> HasVariantReferencesAsync(
        Guid storeId,
        IReadOnlyCollection<Guid> variantIds,
        CancellationToken cancellationToken)
    {
        if (variantIds.Count == 0)
        {
            return false;
        }

        return await _dbContext.OrderItems.AnyAsync(oi => oi.StoreId == storeId && oi.VariantId != null && variantIds.Contains(oi.VariantId.Value), cancellationToken) ||
               await _dbContext.CartItems.AnyAsync(ci => ci.StoreId == storeId && ci.VariantId != null && variantIds.Contains(ci.VariantId.Value), cancellationToken) ||
               await _dbContext.InventoryAdjustments.AnyAsync(ia => ia.StoreId == storeId && ia.VariantId != null && variantIds.Contains(ia.VariantId.Value), cancellationToken) ||
               await _dbContext.CustomerReturnItems.AnyAsync(ri => ri.StoreId == storeId && ((ri.VariantId != null && variantIds.Contains(ri.VariantId.Value)) || (ri.RestockedVariantId != null && variantIds.Contains(ri.RestockedVariantId.Value))), cancellationToken) ||
               await _dbContext.StockCountLines.AnyAsync(sl => sl.StoreId == storeId && sl.VariantId != null && variantIds.Contains(sl.VariantId.Value), cancellationToken) ||
               await _dbContext.CartAddOperations.AnyAsync(op => op.StoreId == storeId && op.VariantId != null && variantIds.Contains(op.VariantId.Value), cancellationToken);
    }

    public async Task<MerchantProductDto?> SaveProductVariantsAsync(
        Guid storeId,
        Guid productId,
        SaveProductVariantsCommand command,
        IfMatchPrecondition ifMatch,
        CancellationToken cancellationToken,
        Guid? actorUserId = null)
    {
        ArgumentNullException.ThrowIfNull(command);
        ArgumentNullException.ThrowIfNull(ifMatch);

        var product = await _dbContext.Products
            .Include(p => p.InventoryItems)
            .Include(p => p.Specifications)
            .Include(p => p.Options)
            .Include(p => p.Variants)
            .ThenInclude(v => v.OptionValues)
            .Include(p => p.Variants)
            .ThenInclude(v => v.InventoryItem)
            .AsSplitQuery()
            .SingleOrDefaultAsync(p => p.Id == productId && p.StoreId == storeId, cancellationToken);

        if (product is null)
        {
            return null;
        }

        ifMatch.EnsureMatches(product.RowVersion, "product");

        var settings = await _dbContext.StoreSettings
            .AsNoTracking()
            .Include(ss => ss.Currency)
            .SingleOrDefaultAsync(ss => ss.StoreId == storeId, cancellationToken)
            ?? throw new InvalidOperationException($"StoreSettings not found for store '{storeId}'.");

        var currency = settings.Currency
            ?? throw new InvalidOperationException($"Currency '{settings.CurrencyCode}' not found.");

        if (!command.HasVariants)
        {
            if (product.HasVariants)
            {
                var existingVariantIds = product.Variants.Select(v => v.Id).ToList();
                var hasActiveReservations = product.Variants.Any(v => v.InventoryItem is { Reserved: > 0 });
                if (hasActiveReservations)
                {
                    throw new StoreOperationException("Cannot disable variants while any variant has active reservations.", isConflict: true);
                }

                var hasReferences = existingVariantIds.Count > 0 &&
                    await HasVariantReferencesAsync(storeId, existingVariantIds, cancellationToken);

                if (hasReferences)
                {
                    throw new StoreOperationException("Cannot convert a product with referenced variants back to a simple product. Deactivate individual variants instead.", isConflict: true);
                }

                var simpleInventory = product.InventoryItems.SingleOrDefault(i => i.VariantId == null);
                if (simpleInventory is { Reserved: > 0 })
                {
                    throw new StoreOperationException("Cannot convert variants while the simple product inventory has active reservations.", isConflict: true);
                }

                var physicalOnHand = product.Variants.Sum(v => (long)(v.InventoryItem?.OnHand ?? 0)) + (simpleInventory?.OnHand ?? 0L);
                if (physicalOnHand > int.MaxValue)
                {
                    throw new StoreOperationException("Variant inventory exceeds the supported simple-product quantity.");
                }
                await using var tx = await _dbContext.Database.BeginTransactionAsync(cancellationToken);
                await AcquireProductInventoryLocksAsync(storeId, product, cancellationToken);

                foreach (var v in product.Variants)
                {
                    if (v.InventoryItem is not null) _dbContext.InventoryItems.Remove(v.InventoryItem);
                }
                _dbContext.ProductVariantOptionValues.RemoveRange(product.Variants.SelectMany(v => v.OptionValues));
                _dbContext.ProductVariants.RemoveRange(product.Variants);
                _dbContext.ProductOptions.RemoveRange(product.Options);

                if (simpleInventory is null)
                {
                    _dbContext.InventoryItems.Add(InventoryItem.Create(Guid.NewGuid(), storeId, product.Id, (int)physicalOnHand, 0));
                }
                else
                {
                    simpleInventory.SetOnHand((int)physicalOnHand);
                }

                product.SetHasVariants(false);
                await SaveChangesWithPreconditionAsync("product", cancellationToken);
                await tx.CommitAsync(cancellationToken);
            }

            return await GetProductByIdAsync(storeId, productId, cancellationToken);
        }

        // Variant mode validation
        if (command.Options is null || command.Options.Count == 0 || command.Options.Count > 10)
        {
            throw new StoreOperationException("Between 1 and 10 product options are required when variants are enabled.");
        }

        if (command.Variants is null || command.Variants.Count == 0 || command.Variants.Count > 100)
        {
            throw new StoreOperationException("Between 1 and 100 product variants are required when variants are enabled.");
        }

        var optionNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var opt in command.Options)
        {
            if (opt is null || string.IsNullOrWhiteSpace(opt.Name) || opt.Name.Trim().Length > ProductOption.MaxNameLength || opt.SortOrder < 0)
            {
                throw new StoreOperationException("Each option requires a valid name and non-negative sort order.");
            }
            if (!optionNames.Add(opt.Name.Trim()))
            {
                throw new StoreOperationException($"Duplicate option name '{opt.Name.Trim()}'.", isConflict: true);
            }
        }

        var simpleInv = product.InventoryItems.FirstOrDefault(i => i.VariantId == null);
        if (!product.HasVariants && simpleInv is { Reserved: > 0 })
        {
            throw new StoreOperationException("Cannot enable variants while the simple product has active reservations.", isConflict: true);
        }

        if (!product.HasVariants && await _dbContext.CartItems.AnyAsync(
                item => item.StoreId == storeId && item.ProductId == productId && item.VariantId == null,
                cancellationToken))
        {
            throw new StoreOperationException("Cannot enable variants while simple-product items remain in customer carts. Ask customers to remove the item and retry.", isConflict: true);
        }

        var seenKeys = new HashSet<string>(StringComparer.Ordinal);
        var seenSkus = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var preparedVariants = new List<(SaveProductVariantInput Input, string CombinationKey, string OptionSummary, string? NormalizedSku)>(command.Variants.Count);

        foreach (var v in command.Variants)
        {
            if (v is null || v.OptionValues is null || v.OptionValues.Count != command.Options.Count)
            {
                throw new StoreOperationException("Each variant must specify a value for every defined option.");
            }

            var pairs = new List<(string OptionName, string Value)>(command.Options.Count);
            var seenVariantOpts = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var ov in v.OptionValues)
            {
                if (ov is null || string.IsNullOrWhiteSpace(ov.OptionName) || string.IsNullOrWhiteSpace(ov.Value) || !optionNames.Contains(ov.OptionName.Trim()))
                {
                    throw new StoreOperationException("Variant option values must match the defined product options.");
                }
                if (!seenVariantOpts.Add(ov.OptionName.Trim()))
                {
                    throw new StoreOperationException("Duplicate option in variant combination.");
                }
                pairs.Add((ov.OptionName.Trim(), ov.Value.Trim()));
            }

            var orderedPairs = command.Options
                .OrderBy(o => o.SortOrder)
                .ThenBy(o => o.Name, StringComparer.OrdinalIgnoreCase)
                .Select(o => pairs.Single(p => string.Equals(p.OptionName, o.Name.Trim(), StringComparison.OrdinalIgnoreCase)))
                .ToList();

            var comboKey = ProductVariant.BuildCombinationKey(orderedPairs);
            if (!seenKeys.Add(comboKey))
            {
                throw new StoreOperationException("Duplicate variant combination in request.", isConflict: true);
            }

            var normalizedSku = string.IsNullOrWhiteSpace(v.Sku) ? null : v.Sku.Trim();
            if (normalizedSku is not null && !seenSkus.Add(normalizedSku))
            {
                throw new StoreOperationException($"Duplicate variant SKU '{normalizedSku}'.", isConflict: true);
            }

            preparedVariants.Add((v, comboKey, ProductVariant.BuildOptionSummary(orderedPairs), normalizedSku));
        }

        if (!product.HasVariants)
        {
            var existingOnHand = simpleInv?.OnHand ?? 0;
            if (preparedVariants.Any(v => !v.Input.OnHand.HasValue || v.Input.OnHand.Value < 0) ||
                preparedVariants.Sum(v => (long)v.Input.OnHand!.Value) != existingOnHand)
            {
                throw new StoreOperationException(
                    $"Variant stock allocation must be explicitly provided for every variant and total exactly {existingOnHand} units.");
            }
        }

        // Cross-check SKUs against other variants and products in the store
        if (seenSkus.Count > 0)
        {
            var skuList = seenSkus.ToList();
            var productSkuConflict = await _dbContext.Products
                .AsNoTracking()
                .AnyAsync(p => p.StoreId == storeId && p.Sku != null && skuList.Contains(p.Sku), cancellationToken);
            if (productSkuConflict)
            {
                throw new StoreOperationException("One or more variant SKUs conflict with an existing product SKU in this store.", isConflict: true);
            }

            var otherVariantSkuConflict = await _dbContext.ProductVariants
                .AsNoTracking()
                .AnyAsync(v => v.StoreId == storeId && v.ProductId != productId && v.Sku != null && skuList.Contains(v.Sku), cancellationToken);
            if (otherVariantSkuConflict)
            {
                throw new StoreOperationException("One or more variant SKUs conflict with an existing variant SKU in this store.", isConflict: true);
            }
        }

        // Guard removal of existing variants that are referenced or have reservations
        var incomingIds = preparedVariants.Where(x => x.Input.Id.HasValue).Select(x => x.Input.Id!.Value).ToHashSet();
        var variantsToRemove = product.Variants.Where(v => !incomingIds.Contains(v.Id)).ToList();
        if (variantsToRemove.Count > 0)
        {
            var removeIds = variantsToRemove.Select(v => v.Id).ToList();
            if (variantsToRemove.Any(v => v.InventoryItem is { Reserved: > 0 }))
            {
                throw new StoreOperationException("Cannot delete a variant that has active inventory reservations. Deactivate it instead.", isConflict: true);
            }

            var referenced = await HasVariantReferencesAsync(storeId, removeIds, cancellationToken);

            if (referenced)
            {
                throw new StoreOperationException("Cannot delete a variant referenced by orders, carts, or inventory history. Deactivate it instead.", isConflict: true);
            }
        }

        await using var transaction = await _dbContext.Database.BeginTransactionAsync(cancellationToken);
        await AcquireProductInventoryLocksAsync(storeId, product, cancellationToken);

        // Remove deleted variants first
        foreach (var rem in variantsToRemove)
        {
            if (rem.InventoryItem is not null) _dbContext.InventoryItems.Remove(rem.InventoryItem);
            _dbContext.ProductVariantOptionValues.RemoveRange(rem.OptionValues);
            _dbContext.ProductVariants.Remove(rem);
        }

        // Sync ProductOptions by NormalizedName
        var optionsByNorm = product.Options.ToDictionary(o => o.NormalizedName, StringComparer.Ordinal);
        var activeOptions = new Dictionary<string, ProductOption>(StringComparer.Ordinal);
        foreach (var optInput in command.Options)
        {
            var trimmed = optInput.Name.Trim();
            var norm = trimmed.ToUpperInvariant();
            if (optionsByNorm.TryGetValue(norm, out var existingOpt))
            {
                existingOpt.Update(trimmed, optInput.SortOrder);
                activeOptions[norm] = existingOpt;
            }
            else
            {
                var createdOpt = ProductOption.Create(Guid.NewGuid(), storeId, product.Id, trimmed, optInput.SortOrder);
                _dbContext.ProductOptions.Add(createdOpt);
                activeOptions[norm] = createdOpt;
            }
        }

        var optionsToRemove = product.Options.Where(o => !activeOptions.ContainsKey(o.NormalizedName)).ToList();
        if (optionsToRemove.Count > 0)
        {
            var removeOptionIds = optionsToRemove.Select(o => o.Id).ToList();
            var staleValues = await _dbContext.ProductVariantOptionValues
                .Where(ov => ov.StoreId == storeId && ov.ProductId == product.Id && removeOptionIds.Contains(ov.OptionId))
                .ToListAsync(cancellationToken);
            _dbContext.ProductVariantOptionValues.RemoveRange(staleValues);
            _dbContext.ProductOptions.RemoveRange(optionsToRemove);
        }

        var nowUtc = _timeProvider.GetUtcNow();
        var existingVariantsById = product.Variants.ToDictionary(v => v.Id);
        var conversionStockAllocations = new List<(Guid VariantId, int Quantity)>();

        foreach (var (input, comboKey, summary, normalizedSku) in preparedVariants)
        {
            if (input.Id.HasValue && existingVariantsById.TryGetValue(input.Id.Value, out var existingVariant))
            {
                existingVariant.Update(normalizedSku, comboKey, summary, input.Price, settings, currency, input.IsActive, input.SortOrder);
                _dbContext.ProductVariantOptionValues.RemoveRange(existingVariant.OptionValues);

                var newValues = input.OptionValues.Select(ov =>
                {
                    var opt = activeOptions[ov.OptionName.Trim().ToUpperInvariant()];
                    return ProductVariantOptionValue.Create(Guid.NewGuid(), storeId, product.Id, existingVariant.Id, opt.Id, ov.Value);
                }).ToList();
                _dbContext.ProductVariantOptionValues.AddRange(newValues);

                if (input.OnHand.HasValue && existingVariant.InventoryItem is not null && input.OnHand.Value != existingVariant.InventoryItem.OnHand)
                {
                    var prev = existingVariant.InventoryItem.OnHand;
                    existingVariant.InventoryItem.SetOnHand(input.OnHand.Value);
                    _dbContext.InventoryAdjustments.Add(InventoryAdjustment.CreateManualAdjustment(
                        Guid.NewGuid(),
                        storeId,
                        product.Id,
                        input.OnHand.Value - prev,
                        actorUserId,
                        nowUtc,
                        "Variant matrix stock update",
                        existingVariant.Id));
                }
            }
            else
            {
                var newVariantId = Guid.NewGuid();
                var createdVariant = ProductVariant.Create(
                    newVariantId,
                    storeId,
                    product.Id,
                    normalizedSku,
                    comboKey,
                    summary,
                    input.Price,
                    settings,
                    currency,
                    input.IsActive,
                    input.SortOrder);
                _dbContext.ProductVariants.Add(createdVariant);

                var newValues = input.OptionValues.Select(ov =>
                {
                    var opt = activeOptions[ov.OptionName.Trim().ToUpperInvariant()];
                    return ProductVariantOptionValue.Create(Guid.NewGuid(), storeId, product.Id, newVariantId, opt.Id, ov.Value);
                }).ToList();
                _dbContext.ProductVariantOptionValues.AddRange(newValues);

                var initialOnHand = Math.Max(0, input.OnHand ?? 0);
                var invItem = InventoryItem.Create(Guid.NewGuid(), storeId, product.Id, initialOnHand, 0, newVariantId);
                _dbContext.InventoryItems.Add(invItem);

                if (!product.HasVariants && initialOnHand > 0)
                {
                    conversionStockAllocations.Add((newVariantId, initialOnHand));
                }

                if (initialOnHand > 0 && product.HasVariants)
                {
                    _dbContext.InventoryAdjustments.Add(InventoryAdjustment.CreateInitialStock(
                        Guid.NewGuid(),
                        storeId,
                        product.Id,
                        initialOnHand,
                        actorUserId,
                        nowUtc,
                        "Variant initial stock",
                        newVariantId));
                }
            }
        }

        if (!product.HasVariants && simpleInv is { OnHand: > 0 })
        {
            _dbContext.InventoryAdjustments.Add(InventoryAdjustment.CreateManualAdjustment(
                Guid.NewGuid(), storeId, product.Id, -simpleInv.OnHand, actorUserId, nowUtc,
                "Stock reclassified from simple product during variant conversion"));

            foreach (var (variantId, quantity) in conversionStockAllocations)
            {
                _dbContext.InventoryAdjustments.Add(InventoryAdjustment.CreateManualAdjustment(
                    Guid.NewGuid(), storeId, product.Id, quantity, actorUserId, nowUtc,
                    "Stock reclassified to variant during product conversion", variantId));
            }
        }

        // Remove simple inventory item when transitioning to variants (only if not referenced by historical ledger/reservations)
        if (!product.HasVariants && simpleInv is not null)
        {
            _dbContext.InventoryItems.Remove(simpleInv);
        }

        product.SetHasVariants(true);
        _dbContext.Entry(product).Property(e => e.HasVariants).IsModified = true;

        await SaveChangesWithPreconditionAsync("product", cancellationToken);
        await transaction.CommitAsync(cancellationToken);

        return await GetProductByIdAsync(storeId, productId, cancellationToken);
    }

    public async Task<IReadOnlyList<MerchantProductImageDto>?> GetProductImagesAsync(
        Guid storeId,
        Guid productId,
        CancellationToken cancellationToken)
    {
        var productExists = await _dbContext.Products
            .AsNoTracking()
            .AnyAsync(p => p.Id == productId && p.StoreId == storeId, cancellationToken);

        if (!productExists)
        {
            return null;
        }

        return await _dbContext.ProductImages
            .AsNoTracking()
            .Where(i => i.ProductId == productId && i.StoreId == storeId)
            .OrderBy(i => i.SortOrder)
            .ThenBy(i => i.Id)
            .Select(i => new MerchantProductImageDto(
                i.Id,
                i.StoreId,
                i.ProductId,
                i.ImageUrl,
                i.AltText,
                i.SortOrder))
            .ToListAsync(cancellationToken);
    }

    public async Task<MerchantProductImageDto?> AddProductImageAsync(
        Guid storeId,
        Guid productId,
        AddProductImageCommand command,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);

        var product = await _dbContext.Products
            .AsNoTracking()
            .SingleOrDefaultAsync(p => p.Id == productId && p.StoreId == storeId, cancellationToken);

        if (product is null)
        {
            return null;
        }

        if (product.Status == ProductStatus.Archived)
        {
            throw new StoreOperationException("Cannot add images to an archived product.", isConflict: true);
        }

        var image = ProductImage.Create(
            Guid.NewGuid(),
            storeId,
            productId,
            command.ImageUrl,
            command.SortOrder,
            command.AltText);

        _dbContext.ProductImages.Add(image);
        try
        {
            await _dbContext.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException exception) when (exception.GetBaseException() is SqlException { Number: 2601 or 2627 })
        {
            _dbContext.Entry(image).State = EntityState.Detached;
            throw new StoreOperationException("An image already uses this sort order for the product.", isConflict: true);
        }

        return new MerchantProductImageDto(
            image.Id,
            image.StoreId,
            image.ProductId,
            image.ImageUrl,
            image.AltText,
            image.SortOrder);
    }

    public async Task<bool> RemoveProductImageAsync(
        Guid storeId,
        Guid productId,
        Guid imageId,
        CancellationToken cancellationToken)
    {
        var image = await _dbContext.ProductImages
            .SingleOrDefaultAsync(
                i => i.Id == imageId && i.ProductId == productId && i.StoreId == storeId,
                cancellationToken);

        if (image is null)
        {
            return false;
        }

        _dbContext.ProductImages.Remove(image);
        await _dbContext.SaveChangesAsync(cancellationToken);
        return true;
    }

    private Task AcquireProductInventoryLocksAsync(
        Guid storeId,
        Product product,
        CancellationToken cancellationToken)
    {
        var targets = product.InventoryItems
            .Select(item => (item.ProductId, item.VariantId))
            .Concat(product.Variants
                .Where(variant => variant.InventoryItem is not null)
                .Select(variant => (variant.InventoryItem!.ProductId, variant.InventoryItem.VariantId)))
            .Distinct()
            .ToArray();

        return InventoryCountLockGuard.AcquireLocksAndEnsureNoActiveCountLockAsync(
            _dbContext,
            storeId,
            targets,
            _timeProvider.GetUtcNow(),
            cancellationToken);
    }

    private async Task EnsureParentCategoryAllowedAsync(Guid storeId, Guid? parentCategoryId, Guid? currentCategoryId, CancellationToken cancellationToken)
    {
        if (!parentCategoryId.HasValue) return;
        var categories = await _dbContext.Categories.AsNoTracking()
            .Where(c => c.StoreId == storeId)
            .Select(c => new { c.Id, c.ParentCategoryId })
            .ToListAsync(cancellationToken);
        var parent = categories.SingleOrDefault(c => c.Id == parentCategoryId.Value);
        if (parent is null) throw new StoreOperationException("Parent category does not belong to this store.");
        if (currentCategoryId.HasValue)
        {
            var byId = categories.ToDictionary(c => c.Id, c => c.ParentCategoryId);
            var cursor = parentCategoryId;
            var visited = new HashSet<Guid>();
            while (cursor.HasValue && visited.Add(cursor.Value))
            {
                if (cursor.Value == currentCategoryId.Value)
                    throw new StoreOperationException("A category cannot be moved beneath itself or one of its descendants.");
                cursor = byId.TryGetValue(cursor.Value, out var next) ? next : null;
            }
        }
    }

    private async Task EnsureBrandAllowedAsync(Guid storeId, Guid? brandId, bool allowInactive, CancellationToken cancellationToken)
    {
        if (!brandId.HasValue) return;
        var exists = await _dbContext.Brands.AnyAsync(b => b.StoreId == storeId && b.Id == brandId.Value &&
            (allowInactive || b.IsActive), cancellationToken);
        if (!exists) throw new StoreOperationException("Brand does not belong to this store or is inactive.");
    }

    private static void EnsureSpecificationsValid(IReadOnlyList<ProductSpecificationInput>? specifications)
    {
        if (specifications is null) return;
        if (specifications.Count > 100) throw new StoreOperationException("A product cannot have more than 100 specifications.");
        if (specifications.Any(x => x is null || string.IsNullOrWhiteSpace(x.GroupName) ||
            string.IsNullOrWhiteSpace(x.Name) || string.IsNullOrWhiteSpace(x.Value) || x.SortOrder < 0 ||
            x.GroupName.Trim().Length > 100 || x.Name.Trim().Length > 100 || x.Value.Trim().Length > 500))
            throw new StoreOperationException("Each specification requires a group (max 100), name (max 100), value (max 500), and non-negative sort order.");
        var duplicate = specifications
            .GroupBy(x => x.GroupName.Trim(), StringComparer.OrdinalIgnoreCase)
            .Any(group => group.Select(item => item.Name.Trim())
                .Distinct(StringComparer.OrdinalIgnoreCase).Count() != group.Count());
        if (duplicate) throw new StoreOperationException("Specification names must be unique within each group.");
    }

    private void AddSpecifications(Guid storeId, Product product, IReadOnlyList<ProductSpecificationInput>? specifications)
    {
        if (specifications is null) return;
        foreach (var item in specifications)
        {
            var specification = ProductSpecification.Create(
                Guid.NewGuid(), storeId, product.Id, item.GroupName, item.Name, item.Value, item.SortOrder);
            product.AddSpecification(specification);
            _dbContext.ProductSpecifications.Add(specification);
        }
    }

    private async Task SaveChangesWithPreconditionAsync(string resourceName, CancellationToken cancellationToken)
    {
        try
        {
            await _dbContext.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateConcurrencyException ex)
        {
            throw new OrderPreconditionException(
                $"The {resourceName} was modified concurrently. Refresh and retry.",
                isMissingPrecondition: false,
                ex);
        }
        catch (DbUpdateException ex) when (ex.GetBaseException() is SqlException { Number: 2601 or 2627 })
        {
            throw new StoreOperationException("A product SKU, variant SKU, or variant combination conflicts with an existing value in this store.", isConflict: true);
        }
    }

    private static string EncodeRowVersion(byte[] rowVersion) =>
        rowVersion.Length == 0 ? string.Empty : Convert.ToBase64String(rowVersion);

    private static MerchantCategoryDto Map(Category category, int productCount, int childCategoryCount) =>
        new(
            category.Id,
            category.StoreId,
            category.Name,
            category.Slug,
            category.SortOrder,
            category.IsActive,
            EncodeRowVersion(category.RowVersion),
            category.ParentCategoryId,
            category.Description,
            category.ImageUrl,
            category.NameAr,
            category.IconKey,
            productCount,
            childCategoryCount);

    private static MerchantBrandDto Map(Brand brand, int productCount) =>
        new(brand.Id, brand.StoreId, brand.Name, brand.Slug, brand.LogoUrl, brand.Description,
            brand.IsActive, brand.SortOrder, EncodeRowVersion(brand.RowVersion), productCount);

    public async Task<MerchantPagedInventoryMovementsDto> GetInventoryMovementsAsync(
        Guid storeId,
        MerchantInventoryMovementFilter filter,
        int page,
        int pageSize,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(filter);

        var safePage = Math.Max(1, page);
        var safePageSize = Math.Clamp(pageSize, 1, 50);

        var query = _dbContext.InventoryAdjustments
            .AsNoTracking()
            .Where(ia => ia.StoreId == storeId);

        if (filter.ProductId.HasValue)
        {
            query = query.Where(ia => ia.ProductId == filter.ProductId.Value);
        }

        if (filter.OperationType.HasValue)
        {
            query = query.Where(ia => ia.OperationType == filter.OperationType.Value);
        }

        if (filter.OrderId.HasValue)
        {
            query = query.Where(ia => ia.OrderId == filter.OrderId.Value);
        }

        if (filter.FromUtc.HasValue)
        {
            query = query.Where(ia => ia.OccurredAtUtc >= filter.FromUtc.Value);
        }

        if (filter.ToUtc.HasValue)
        {
            query = query.Where(ia => ia.OccurredAtUtc < filter.ToUtc.Value);
        }

        if (!string.IsNullOrWhiteSpace(filter.Query))
        {
            var trimmed = filter.Query.Trim();
            if (trimmed.Length > 100)
            {
                trimmed = trimmed[..100];
            }

            query = query.Where(ia =>
                _dbContext.Products.Any(p =>
                    p.StoreId == storeId &&
                    p.Id == ia.ProductId &&
                    (p.Name.Contains(trimmed) || (p.Sku != null && p.Sku.Contains(trimmed)))) ||
                (ia.VariantId != null &&
                 _dbContext.ProductVariants.Any(v =>
                     v.StoreId == storeId &&
                     v.ProductId == ia.ProductId &&
                     v.Id == ia.VariantId &&
                     ((v.Sku != null && v.Sku.Contains(trimmed)) || v.OptionSummary.Contains(trimmed)))) ||
                (ia.OrderId != null &&
                 _dbContext.Orders.Any(o =>
                     o.StoreId == storeId &&
                     o.Id == ia.OrderId &&
                     o.OrderNumber.Contains(trimmed))));
        }

        var totalCount = await query.CountAsync(cancellationToken);

        var items = await query
            .OrderByDescending(ia => ia.OccurredAtUtc)
            .ThenByDescending(ia => ia.Id)
            .Skip((safePage - 1) * safePageSize)
            .Take(safePageSize)
            .Select(ia => new MerchantInventoryMovementDto(
                ia.Id,
                ia.ProductId,
                _dbContext.Products
                    .Where(p => p.StoreId == storeId && p.Id == ia.ProductId)
                    .Select(p => p.Name)
                    .FirstOrDefault() ?? "Unknown Product",
                _dbContext.Products
                    .Where(p => p.StoreId == storeId && p.Id == ia.ProductId)
                    .Select(p => p.Sku)
                    .FirstOrDefault(),
                _dbContext.Products
                    .Where(p => p.StoreId == storeId && p.Id == ia.ProductId)
                    .Select(p => p.Status == ProductStatus.Archived)
                    .FirstOrDefault(),
                ia.OperationType,
                ia.OnHandDelta,
                ia.ReservedDelta,
                ia.ReasonCode,
                ia.Note,
                ia.OrderId,
                ia.OrderId.HasValue
                    ? _dbContext.Orders
                        .Where(o => o.StoreId == storeId && o.Id == ia.OrderId.Value)
                        .Select(o => o.OrderNumber)
                        .FirstOrDefault()
                    : null,
                ia.OrderItemId,
                ia.FulfillmentAttemptItemId,
                ia.ActorUserId.HasValue
                    ? _dbContext.Users
                        .Where(u => u.StoreId == storeId && u.Id == ia.ActorUserId.Value)
                        .Select(u => u.DisplayName)
                        .FirstOrDefault()
                    : null,
                ia.OccurredAtUtc,
                ia.VariantId,
                ia.VariantId.HasValue
                    ? _dbContext.ProductVariants
                        .Where(v => v.StoreId == storeId && v.Id == ia.VariantId.Value)
                        .Select(v => v.Sku)
                        .FirstOrDefault()
                    : null,
                ia.VariantId.HasValue
                    ? _dbContext.ProductVariants
                        .Where(v => v.StoreId == storeId && v.Id == ia.VariantId.Value)
                        .Select(v => v.OptionSummary)
                        .FirstOrDefault()
                    : null))
            .ToListAsync(cancellationToken);

        return new MerchantPagedInventoryMovementsDto(items, totalCount, safePage, safePageSize);
    }

    private static MerchantProductDto Map(Product product, string currencyCode)
    {
        var simpleInventory = product.InventoryItems.FirstOrDefault(i => i.VariantId == null);
        var onHand = product.HasVariants
            ? product.Variants.Sum(v => v.InventoryItem?.OnHand ?? 0)
            : (simpleInventory?.OnHand ?? 0);
        var reserved = product.HasVariants
            ? product.Variants.Sum(v => v.InventoryItem?.Reserved ?? 0)
            : (simpleInventory?.Reserved ?? 0);
        var inventoryVersion = product.HasVariants || simpleInventory is null || simpleInventory.RowVersion.Length == 0
            ? null
            : EncodeRowVersion(simpleInventory.RowVersion);

        var options = product.HasVariants
            ? product.Options
                .OrderBy(o => o.SortOrder)
                .ThenBy(o => o.Name)
                .Select(o => new MerchantProductOptionDto(o.Id, o.Name, o.SortOrder))
                .ToList()
            : null;

        var optionNameById = product.Options.ToDictionary(o => o.Id, o => o.Name);
        var optionOrderById = product.Options.ToDictionary(o => o.Id, o => o.SortOrder);

        var variants = product.HasVariants
            ? product.Variants
                .OrderBy(v => v.SortOrder)
                .ThenBy(v => v.Id)
                .Select(v => new MerchantProductVariantDto(
                    v.Id,
                    v.ProductId,
                    v.Sku,
                    v.CombinationKey,
                    v.OptionSummary,
                    v.Price,
                    v.ResolveEffectivePrice(product.Price),
                    v.IsActive,
                    v.SortOrder,
                    v.InventoryItem?.OnHand ?? 0,
                    v.InventoryItem?.Reserved ?? 0,
                    v.InventoryItem is null || v.InventoryItem.RowVersion.Length == 0 ? null : EncodeRowVersion(v.InventoryItem.RowVersion),
                    EncodeRowVersion(v.RowVersion),
                    v.OptionValues
                        .OrderBy(ov => optionOrderById.TryGetValue(ov.OptionId, out var ord) ? ord : int.MaxValue)
                        .Select(ov => new MerchantProductVariantOptionValueDto(
                            ov.OptionId,
                            optionNameById.TryGetValue(ov.OptionId, out var name) ? name : string.Empty,
                            ov.Value))
                        .ToList()))
                .ToList()
            : null;

        return new MerchantProductDto(
            product.Id,
            product.StoreId,
            product.CategoryId,
            product.Name,
            product.Description,
            product.Sku,
            product.Price,
            currencyCode,
            product.Status,
            onHand,
            reserved,
            inventoryVersion,
            EncodeRowVersion(product.RowVersion),
            product.BrandId,
            product.CompareAtPrice,
            product.IsFeatured,
            product.Warranty,
            product.Specifications.OrderBy(x => x.GroupName).ThenBy(x => x.SortOrder).ThenBy(x => x.Name)
                .Select(x => new ProductSpecificationInput(x.GroupName, x.Name, x.Value, x.SortOrder)).ToList(),
            product.HasVariants,
            options,
            variants);
    }
}
