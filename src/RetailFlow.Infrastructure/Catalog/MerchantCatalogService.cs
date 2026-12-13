using Microsoft.EntityFrameworkCore;

using RetailFlow.Application.Catalog;
using RetailFlow.Application.Common;
using RetailFlow.Application.Orders;
using RetailFlow.Application.Stores;
using RetailFlow.Domain.Catalog;
using RetailFlow.Domain.Inventory;
using RetailFlow.Infrastructure.Persistence;

namespace RetailFlow.Infrastructure.Catalog;

public sealed class MerchantCatalogService : IMerchantCatalogService
{
    private readonly RetailFlowDbContext _dbContext;

    public MerchantCatalogService(RetailFlowDbContext dbContext)
    {
        _dbContext = dbContext;
    }

    public async Task<IReadOnlyList<MerchantCategoryDto>> GetCategoriesAsync(
        Guid storeId,
        CancellationToken cancellationToken)
    {
        var categories = await _dbContext.Categories
            .AsNoTracking()
            .Where(c => c.StoreId == storeId)
            .OrderBy(c => c.SortOrder)
            .ThenBy(c => c.Id)
            .ToListAsync(cancellationToken);

        return categories.Select(Map).ToList();
    }

    public async Task<MerchantCategoryDto?> GetCategoryByIdAsync(
        Guid storeId,
        Guid categoryId,
        CancellationToken cancellationToken)
    {
        var category = await _dbContext.Categories
            .AsNoTracking()
            .SingleOrDefaultAsync(c => c.Id == categoryId && c.StoreId == storeId, cancellationToken);

        return category is null ? null : Map(category);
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

        _dbContext.Categories.Add(category);
        await _dbContext.SaveChangesAsync(cancellationToken);

        return Map(category);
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
        await SaveChangesWithPreconditionAsync("category", cancellationToken);

        return Map(category);
    }

    public async Task<IReadOnlyList<MerchantBrandDto>> GetBrandsAsync(Guid storeId, CancellationToken cancellationToken)
    {
        var brands = await _dbContext.Brands.AsNoTracking()
            .Where(b => b.StoreId == storeId)
            .OrderBy(b => b.SortOrder).ThenBy(b => b.Name).ThenBy(b => b.Id)
            .ToListAsync(cancellationToken);
        return brands.Select(Map).ToList();
    }

    public async Task<MerchantBrandDto> CreateBrandAsync(Guid storeId, CreateBrandCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        var brand = Brand.Create(Guid.NewGuid(), storeId, command.Name, command.Slug,
            command.LogoUrl, command.Description, command.IsActive, command.SortOrder);
        _dbContext.Brands.Add(brand);
        await _dbContext.SaveChangesAsync(cancellationToken);
        return Map(brand);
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
        await SaveChangesWithPreconditionAsync("brand", cancellationToken);
        return Map(brand);
    }

    public async Task<MerchantPagedProductsDto> GetProductsAsync(
        Guid storeId,
        ProductStatus? status,
        int page,
        int pageSize,
        CancellationToken cancellationToken)
    {
        var safePage = Math.Max(1, page);
        var safePageSize = Math.Clamp(pageSize, 1, 50);

        var settings = await _dbContext.StoreSettings
            .AsNoTracking()
            .SingleOrDefaultAsync(ss => ss.StoreId == storeId, cancellationToken)
            ?? throw new InvalidOperationException($"StoreSettings not found for store '{storeId}'.");

        var query = _dbContext.Products
            .AsNoTracking()
            .Include(p => p.InventoryItem)
            .Include(p => p.Specifications)
            .Where(p => p.StoreId == storeId);

        if (status.HasValue)
        {
            query = query.Where(p => p.Status == status.Value);
        }

        var totalCount = await query.CountAsync(cancellationToken);
        var products = await query
            .OrderByDescending(p => p.CreatedAtUtc)
            .ThenBy(p => p.Id)
            .Skip((safePage - 1) * safePageSize)
            .Take(safePageSize)
            .ToListAsync(cancellationToken);

        var items = products.Select(p => Map(p, settings.CurrencyCode, p.InventoryItem)).ToList();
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
            .Include(p => p.InventoryItem)
            .Include(p => p.Specifications)
            .SingleOrDefaultAsync(p => p.Id == productId && p.StoreId == storeId, cancellationToken);

        return product is null ? null : Map(product, settings.CurrencyCode, product.InventoryItem);
    }

    public async Task<MerchantProductDto> CreateProductAsync(
        Guid storeId,
        CreateProductCommand command,
        CancellationToken cancellationToken)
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

        var product = Product.Create(
            Guid.NewGuid(),
            storeId,
            command.CategoryId,
            command.Name,
            command.Price,
            settings,
            currency,
            command.InitialStatus,
            DateTimeOffset.UtcNow,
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
        AddSpecifications(storeId, product, command.Specifications);
        await _dbContext.SaveChangesAsync(cancellationToken);

        return Map(product, settings.CurrencyCode, inventory);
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
            .Include(p => p.InventoryItem)
            .Include(p => p.Specifications)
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

        return Map(product, settings.CurrencyCode, product.InventoryItem);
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

    public async Task<string?> SetInventoryOnHandAsync(
        Guid storeId,
        Guid productId,
        int onHand,
        IfMatchPrecondition ifMatch,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(ifMatch);

        var inventory = await _dbContext.InventoryItems
            .SingleOrDefaultAsync(i => i.ProductId == productId && i.StoreId == storeId, cancellationToken);

        if (inventory is null)
        {
            return null;
        }

        ifMatch.EnsureMatches(inventory.RowVersion, "inventory item");

        inventory.SetOnHand(onHand);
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

        return EncodeRowVersion(inventory.RowVersion);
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
        await _dbContext.SaveChangesAsync(cancellationToken);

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
    }

    private static string EncodeRowVersion(byte[] rowVersion) =>
        rowVersion.Length == 0 ? string.Empty : Convert.ToBase64String(rowVersion);

    private static MerchantCategoryDto Map(Category category) =>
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
            category.IconKey);

    private static MerchantBrandDto Map(Brand brand) =>
        new(brand.Id, brand.StoreId, brand.Name, brand.Slug, brand.LogoUrl, brand.Description,
            brand.IsActive, brand.SortOrder, EncodeRowVersion(brand.RowVersion));

    private static MerchantProductDto Map(Product product, string currencyCode, InventoryItem? inventory) =>
        new(
            product.Id,
            product.StoreId,
            product.CategoryId,
            product.Name,
            product.Description,
            product.Sku,
            product.Price,
            currencyCode,
            product.Status,
            inventory?.OnHand ?? 0,
            inventory?.Reserved ?? 0,
            inventory is null || inventory.RowVersion.Length == 0 ? null : EncodeRowVersion(inventory.RowVersion),
            EncodeRowVersion(product.RowVersion),
            product.BrandId,
            product.CompareAtPrice,
            product.IsFeatured,
            product.Warranty,
            product.Specifications.OrderBy(x => x.GroupName).ThenBy(x => x.SortOrder).ThenBy(x => x.Name)
                .Select(x => new ProductSpecificationInput(x.GroupName, x.Name, x.Value, x.SortOrder)).ToList());
}
