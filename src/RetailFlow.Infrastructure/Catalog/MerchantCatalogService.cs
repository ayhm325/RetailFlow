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

        var category = Category.Create(
            Guid.NewGuid(),
            storeId,
            command.Name,
            command.Slug,
            command.IsActive,
            command.SortOrder);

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

        category.Update(command.Name, command.Slug, command.IsActive, command.SortOrder);
        await SaveChangesWithPreconditionAsync("category", cancellationToken);

        return Map(category);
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
            command.Sku);

        var inventory = InventoryItem.Create(
            Guid.NewGuid(),
            storeId,
            product.Id,
            command.InitialOnHand,
            reserved: 0);

        _dbContext.Products.Add(product);
        _dbContext.InventoryItems.Add(inventory);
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

        product.UpdateDetails(
            command.CategoryId,
            command.Name,
            command.Price,
            settings,
            currency,
            command.Description,
            command.Sku);

        await SaveChangesWithPreconditionAsync("product", cancellationToken);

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
            EncodeRowVersion(category.RowVersion));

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
            EncodeRowVersion(product.RowVersion));
}
