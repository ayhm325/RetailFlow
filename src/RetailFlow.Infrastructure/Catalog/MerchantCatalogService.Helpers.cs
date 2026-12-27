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

    private static MerchantProductDto Map(Product product, string currencyCode, string? primaryImageUrl = null)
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
            variants,
            primaryImageUrl);
    }
}
