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

public sealed partial class MerchantCatalogService
{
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
}
