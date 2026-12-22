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
}
