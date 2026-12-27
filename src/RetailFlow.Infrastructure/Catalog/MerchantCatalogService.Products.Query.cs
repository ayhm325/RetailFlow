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

        var productIds = products.Select(p => p.Id).ToList();
        var primaryImages = productIds.Count == 0
            ? new Dictionary<Guid, string>()
            : (await _dbContext.ProductImages
                .AsNoTracking()
                .Where(img => img.StoreId == storeId && productIds.Contains(img.ProductId))
                .OrderBy(img => img.SortOrder)
                .ThenBy(img => img.Id)
                .Select(img => new { img.ProductId, img.ImageUrl })
                .ToListAsync(cancellationToken))
                .GroupBy(img => img.ProductId)
                .ToDictionary(g => g.Key, g => g.First().ImageUrl);

        var items = products
            .Select(p => Map(p, settings.CurrencyCode, primaryImages.GetValueOrDefault(p.Id)))
            .ToList();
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
}
