using RetailFlow.Application.Catalog;
using RetailFlow.Domain.Catalog;

namespace RetailFlow.Infrastructure.Catalog;

internal static class CatalogProductProjection
{
    internal static IQueryable<CatalogProductSummaryDto> SelectSummary(
        this IQueryable<Product> query,
        string currencyCode)
        => query.Select(p => new CatalogProductSummaryDto(
            p.Id,
            p.CategoryId,
            p.Category!.Name,
            p.Category.Slug,
            p.Name,
            p.HasVariants
                ? p.Variants.Where(v => v.IsActive).Select(v => (decimal?)(v.Price ?? p.Price)).OrderBy(price => price).FirstOrDefault() ?? p.Price
                : p.Price,
            currencyCode,
            p.Images.OrderBy(i => i.SortOrder).ThenBy(i => i.Id).Select(i => i.ImageUrl).FirstOrDefault(),
            p.HasVariants
                ? p.Variants.Any(v => v.IsActive && v.InventoryItem != null && v.InventoryItem.OnHand > v.InventoryItem.Reserved)
                : p.InventoryItems.Any(i => i.VariantId == null && i.OnHand > i.Reserved),
            p.Brand != null && p.Brand.IsActive ? p.Brand.Name : null,
            p.Brand != null && p.Brand.IsActive ? p.Brand.Slug : null,
            !p.HasVariants || (p.Variants.Any(v => v.IsActive) && !p.Variants.Any(v => v.IsActive && v.Price.HasValue))
                ? p.CompareAtPrice
                : null,
            (!p.HasVariants || (p.Variants.Any(v => v.IsActive) && !p.Variants.Any(v => v.IsActive && v.Price.HasValue))) &&
                p.CompareAtPrice.HasValue && p.CompareAtPrice > p.Price
                ? ((p.CompareAtPrice.Value - p.Price) / p.CompareAtPrice.Value) * 100m
                : null,
            p.CreatedAtUtc,
            p.Description,
            p.IsFeatured,
            p.HasVariants));
}
