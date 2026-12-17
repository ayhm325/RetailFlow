using Microsoft.EntityFrameworkCore;
using RetailFlow.Domain.Inventory;
using RetailFlow.Infrastructure.Persistence;

namespace RetailFlow.Infrastructure.Inventory;

internal static class InventoryCountLockGuard
{
    public static Task EnsureNoActiveCountLockAsync(
        RetailFlowDbContext dbContext,
        Guid storeId,
        Guid productId,
        Guid? variantId,
        DateTimeOffset utcNow,
        CancellationToken cancellationToken)
        => EnsureNoActiveCountLockAsync(dbContext, storeId, [(productId, variantId)], utcNow, cancellationToken);

    public static async Task EnsureNoActiveCountLockAsync(
        RetailFlowDbContext dbContext,
        Guid storeId,
        IEnumerable<(Guid ProductId, Guid? VariantId)> targets,
        DateTimeOffset utcNow,
        CancellationToken cancellationToken)
    {
        var distinctTargets = targets.Distinct().ToList();
        if (distinctTargets.Count == 0)
        {
            return;
        }

        var productIds = distinctTargets.Select(t => t.ProductId).Distinct().ToList();

        var activeLocks = await dbContext.StockCountLines
            .AsNoTracking()
            .Where(l => l.StoreId == storeId
                && l.HasActiveLease
                && l.LeaseExpiresAtUtc != null
                && l.LeaseExpiresAtUtc > utcNow
                && productIds.Contains(l.ProductId))
            .Select(l => new
            {
                l.ProductId,
                l.VariantId,
                LeaseExpiresAtUtc = l.LeaseExpiresAtUtc!.Value
            })
            .ToListAsync(cancellationToken);

        foreach (var active in activeLocks)
        {
            if (distinctTargets.Contains((active.ProductId, active.VariantId)))
            {
                throw new InventoryCountLockActiveException(
                    storeId,
                    active.ProductId,
                    active.VariantId,
                    active.LeaseExpiresAtUtc);
            }
        }
    }
}
