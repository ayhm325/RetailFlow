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
}
