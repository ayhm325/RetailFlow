using Microsoft.EntityFrameworkCore;
using Microsoft.Data.SqlClient;
using RetailFlow.Application.Catalog;
using RetailFlow.Domain.Inventory;
using RetailFlow.Infrastructure.Persistence;

namespace RetailFlow.Infrastructure.Inventory;

internal static class InventoryCountLockGuard
{
    public static async Task AcquireInventoryItemLocksAsync(
        RetailFlowDbContext dbContext,
        Guid storeId,
        IEnumerable<(Guid ProductId, Guid? VariantId)> targets,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(dbContext);
        ArgumentNullException.ThrowIfNull(targets);

        if (!string.Equals(
                dbContext.Database.ProviderName,
                "Microsoft.EntityFrameworkCore.SqlServer",
                StringComparison.Ordinal))
        {
            return;
        }

        if (dbContext.Database.CurrentTransaction is null)
        {
            throw new InvalidOperationException("Inventory item locks require an active SQL Server transaction.");
        }

        var orderedTargets = targets
            .Distinct()
            .OrderBy(target => target.ProductId)
            .ThenBy(target => target.VariantId)
            .ToArray();

        foreach (var target in orderedTargets)
        {
            var variantKey = target.VariantId?.ToString("N") ?? "simple";
            var resource = $"RetailFlow:InventoryItem:{storeId:N}:{target.ProductId:N}:{variantKey}";

            try
            {
                await dbContext.Database.ExecuteSqlInterpolatedAsync($"""
                    DECLARE @lockResult int;
                    EXEC @lockResult = sys.sp_getapplock
                        @Resource = {resource},
                        @LockMode = N'Exclusive',
                        @LockOwner = N'Transaction',
                        @LockTimeout = 15000,
                        @DbPrincipal = N'public';
                    IF @lockResult < 0
                        THROW 51022, 'Unable to acquire the inventory item transaction lock.', 1;
                    """, cancellationToken);
            }
            catch (SqlException ex) when (ex.Number == 51022)
            {
                throw new InventoryConcurrencyConflictException(
                    storeId,
                    target.ProductId,
                    "AcquireInventoryItemLock",
                    ex);
            }
        }
    }

    public static async Task AcquireLocksAndEnsureNoActiveCountLockAsync(
        RetailFlowDbContext dbContext,
        Guid storeId,
        IEnumerable<(Guid ProductId, Guid? VariantId)> targets,
        DateTimeOffset utcNow,
        CancellationToken cancellationToken)
    {
        var targetList = targets.Distinct().ToArray();
        await AcquireInventoryItemLocksAsync(dbContext, storeId, targetList, cancellationToken);
        await EnsureNoActiveCountLockAsync(dbContext, storeId, targetList, utcNow, cancellationToken);
    }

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
        var targetSet = targets.ToHashSet();
        if (targetSet.Count == 0)
        {
            return;
        }

        var productIds = targetSet.Select(t => t.ProductId).Distinct().ToArray();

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
            if (targetSet.Contains((active.ProductId, active.VariantId)))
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
