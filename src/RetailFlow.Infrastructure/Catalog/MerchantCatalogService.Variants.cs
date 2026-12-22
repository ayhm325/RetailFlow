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
}
