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
}
