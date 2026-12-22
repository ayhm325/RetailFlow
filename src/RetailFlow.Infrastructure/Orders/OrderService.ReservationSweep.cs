using System.Data;
using System.Globalization;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text;

using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

using RetailFlow.Application.Common;
using RetailFlow.Application.Catalog;
using RetailFlow.Application.Orders;
using RetailFlow.Domain.Inventory;
using RetailFlow.Domain.Orders;
using RetailFlow.Infrastructure.Inventory;
using RetailFlow.Infrastructure.Persistence;

namespace RetailFlow.Infrastructure.Orders;

public sealed partial class OrderService
{
    public async Task<int> ReleaseExpiredReservationsAsync(DateTimeOffset utcNow, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();

        var releasedCount = 0;
        var skippedOrderIds = new HashSet<Guid>();

        while (!cancellationToken.IsCancellationRequested)
        {
            // Query only candidate Order IDs without tracking so each order executes in an isolated Unit of Work.
            var candidateIds = await _dbContext.Orders
                .AsNoTracking()
                .Where(o =>
                    o.OrderStatus == OrderStatus.Pending &&
                    o.ReservationExpiresAtUtc <= utcNow &&
                    !skippedOrderIds.Contains(o.Id))
                .OrderBy(o => o.ReservationExpiresAtUtc)
                .ThenBy(o => o.Id)
                .Select(o => o.Id)
                .Take(ReservationSweepBatchSize)
                .ToListAsync(cancellationToken);

            if (candidateIds.Count == 0)
            {
                break;
            }

            foreach (var orderId in candidateIds)
            {
                cancellationToken.ThrowIfCancellationRequested();

                var outcome = await ReleaseSingleExpiredOrderAsync(orderId, utcNow, cancellationToken);
                if (outcome == OrderReleaseOutcome.Released)
                {
                    releasedCount++;
                }
                else if (outcome == OrderReleaseOutcome.Skipped)
                {
                    skippedOrderIds.Add(orderId);
                }
            }

            if (candidateIds.Count < ReservationSweepBatchSize)
            {
                break;
            }
        }

        return releasedCount;
    }

    private enum OrderReleaseOutcome
    {
        Released = 1,
        AlreadyProcessed = 2,
        Skipped = 3
    }

    private async Task<OrderReleaseOutcome> ReleaseSingleExpiredOrderAsync(
        Guid orderId,
        DateTimeOffset utcNow,
        CancellationToken cancellationToken)
    {
        for (var attempt = 1; attempt <= MaxOrderConcurrencyRetries; attempt++)
        {
            await using var scope = _scopeFactory.CreateAsyncScope();
            var unitDb = scope.ServiceProvider.GetRequiredService<RetailFlowDbContext>();

            Guid? storeId = null;
            try
            {
                await using var tx = await unitDb.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted, cancellationToken);

                var order = await unitDb.Orders
                    .Include(o => o.Items)
                    .AsSplitQuery()
                    .SingleOrDefaultAsync(o => o.Id == orderId, cancellationToken);

                if (order is null || order.OrderStatus != OrderStatus.Pending || order.ReservationExpiresAtUtc > utcNow)
                {
                    await tx.CommitAsync(cancellationToken);
                    return OrderReleaseOutcome.AlreadyProcessed;
                }

                storeId = order.StoreId;
                order.CancelByMerchantOrTimeout(null, "System", "Reservation expired (24-hour timeout)", utcNow);
                await ReleaseOrderReservationsAsync(unitDb, order, cancellationToken);

                if (_releaseHook is not null)
                {
                    await _releaseHook.OnBeforeSaveOrderReleaseAsync(order.Id, attempt, cancellationToken);
                    cancellationToken.ThrowIfCancellationRequested();
                }

                // Acquire the shared inventory lock at the persistence boundary. This keeps the
                // order snapshot optimistic until a competing worker has had a chance to commit,
                // then serializes the active-count guard and inventory write through SaveChanges/commit.
                await InventoryCountLockGuard.AcquireLocksAndEnsureNoActiveCountLockAsync(
                    unitDb,
                    order.StoreId,
                    order.Items.Select(item => (item.ProductId, item.VariantId)),
                    utcNow,
                    cancellationToken);

                new Notifications.MerchantNotificationOutboxWriter(unitDb).EnqueueOrderReservationExpired(
                    order.StoreId,
                    order.Id,
                    order.OrderNumber,
                    utcNow);

                await unitDb.SaveChangesAsync(cancellationToken);
                cancellationToken.ThrowIfCancellationRequested();
                await tx.CommitAsync(cancellationToken);

                _logger.LogInformation(
                    "Expired order reservation released. StoreId={StoreId} OrderId={OrderId} Attempt={Attempt} Outcome={Outcome}",
                    storeId,
                    orderId,
                    attempt,
                    "Released");

                return OrderReleaseOutcome.Released;
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                throw;
            }
            catch (Exception ex) when (ex is DbUpdateConcurrencyException or InventoryConcurrencyConflictException)
            {
                _logger.LogWarning(
                    ex,
                    "Concurrency conflict releasing expired order. StoreId={StoreId} OrderId={OrderId} Attempt={Attempt} ExceptionType={ExceptionType} Outcome={Outcome}",
                    storeId,
                    orderId,
                    attempt,
                    ex.GetType().Name,
                    attempt < MaxOrderConcurrencyRetries ? "Retrying" : "ConcurrencyExhausted");

                if (attempt == MaxOrderConcurrencyRetries)
                {
                    return OrderReleaseOutcome.Skipped;
                }
            }
            catch (Exception ex) when (ex is InvalidOperationException or ArgumentException)
            {
                _logger.LogError(
                    ex,
                    "Domain/state error releasing expired order; skipping order. StoreId={StoreId} OrderId={OrderId} Attempt={Attempt} ExceptionType={ExceptionType} Outcome={Outcome}",
                    storeId,
                    orderId,
                    attempt,
                    ex.GetType().Name,
                    "Skipped");
                return OrderReleaseOutcome.Skipped;
            }
        }

        return OrderReleaseOutcome.Skipped;
    }
}
