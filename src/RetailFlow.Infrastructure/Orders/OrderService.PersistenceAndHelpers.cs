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
    private async Task SaveOrderChangesAsync(
        Guid storeId,
        Guid orderId,
        string operation,
        CancellationToken cancellationToken,
        bool requirePreconditionOnConcurrency = false)
    {
        Microsoft.EntityFrameworkCore.Storage.IDbContextTransaction? ownedTransaction = null;
        try
        {
            _dbContext.ChangeTracker.DetectChanges();
            var inventoryTargets = _dbContext.ChangeTracker
                .Entries<InventoryItem>()
                .Where(entry => entry.State == EntityState.Modified &&
                    (entry.Property(item => item.OnHand).IsModified ||
                     entry.Property(item => item.Reserved).IsModified))
                .Select(entry => (entry.Entity.ProductId, entry.Entity.VariantId))
                .Distinct()
                .ToArray();

            if (inventoryTargets.Length > 0 && _dbContext.Database.IsRelational())
            {
                if (_dbContext.Database.CurrentTransaction is null)
                {
                    ownedTransaction = await _dbContext.Database.BeginTransactionAsync(cancellationToken);
                }

                await InventoryCountLockGuard.AcquireLocksAndEnsureNoActiveCountLockAsync(
                    _dbContext,
                    storeId,
                    inventoryTargets,
                    _timeProvider.GetUtcNow(),
                    cancellationToken);
            }

            await _dbContext.SaveChangesAsync(cancellationToken);
            if (ownedTransaction is not null)
            {
                await ownedTransaction.CommitAsync(cancellationToken);
            }
        }
        catch (DbUpdateConcurrencyException ex)
        {
            if (ownedTransaction is not null)
            {
                await ownedTransaction.RollbackAsync(CancellationToken.None);
            }

            _dbContext.ChangeTracker.Clear();

            _logger.LogWarning(
                ex,
                "OrderConcurrencyConflict StoreId={StoreId} OrderId={OrderId} Operation={Operation}",
                storeId,
                orderId,
                operation);

            if (requirePreconditionOnConcurrency && ex.Entries.Any(e => e.Entity is Order))
            {
                throw new OrderPreconditionException(
                    "The order version does not match the current server state. Refresh the order and retry.",
                    isMissingPrecondition: false,
                    ex);
            }

            throw new OrderConcurrencyConflictException(orderId, operation, ex);
        }
        catch (DbUpdateException ex) when (IsOrderLifecycleUniqueRace(ex))
        {
            if (ownedTransaction is not null)
            {
                await ownedTransaction.RollbackAsync(CancellationToken.None);
            }

            _dbContext.ChangeTracker.Clear();

            _logger.LogWarning(
                ex,
                "OrderConcurrencyConflict (UniqueIndexRace) StoreId={StoreId} OrderId={OrderId} Operation={Operation}",
                storeId,
                orderId,
                operation);

            if (requirePreconditionOnConcurrency)
            {
                throw new OrderPreconditionException(
                    "The order version does not match the current server state. Refresh the order and retry.",
                    isMissingPrecondition: false,
                    ex);
            }

            throw new OrderConcurrencyConflictException(orderId, operation, ex);
        }
        finally
        {
            if (ownedTransaction is not null)
            {
                await ownedTransaction.DisposeAsync();
            }
        }
    }

    private static bool IsOrderLifecycleUniqueRace(DbUpdateException ex) =>
        ex.InnerException is SqlException sqlEx &&
        sqlEx.Number is 2601 or 2627 &&
        (sqlEx.Message.Contains("UX_InventoryAdjustments_OrderItem_WriteOff", StringComparison.OrdinalIgnoreCase) ||
         sqlEx.Message.Contains("UX_FulfillmentAttempts_StoreId_OrderId_Active", StringComparison.OrdinalIgnoreCase) ||
         sqlEx.Message.Contains("UX_FulfillmentAttempts_StoreId_OrderId_AttemptNumber", StringComparison.OrdinalIgnoreCase));

    private Task<Order?> LoadOrderAggregateAsync(Guid storeId, Guid orderId, CancellationToken cancellationToken) =>
        _dbContext.Orders
            .Include(o => o.Items)
            .Include(o => o.History)
            .Include(o => o.FulfillmentAttempts)
            .ThenInclude(a => a.Items)
            .AsSplitQuery()
            .SingleOrDefaultAsync(o => o.StoreId == storeId && o.Id == orderId, cancellationToken);

    private static void EnsureExpectedVersion(Order order, IfMatchPrecondition? ifMatch)
    {
        ArgumentNullException.ThrowIfNull(order);
        (ifMatch ?? IfMatchPrecondition.Missing).EnsureMatches(
            EncodeVersion(order.RowVersion),
            resourceExists: true,
            resourceName: "order");
    }

    private async Task ApplyOrderItemInventoryEffectsAsync(
        Order order,
        IReadOnlyDictionary<Guid, InventoryReservationStatus> priorStatuses,
        FulfillmentAttempt? sourceAttempt,
        Guid actorUserId,
        DateTimeOffset occurredAtUtc,
        CancellationToken cancellationToken)
    {
        var changedItems = order.Items
            .Where(i => priorStatuses.TryGetValue(i.Id, out var prev) &&
                        prev != i.ReservationStatus &&
                        i.ReservationStatus is InventoryReservationStatus.Released or InventoryReservationStatus.WrittenOff)
            .ToList();

        if (changedItems.Count == 0)
        {
            return;
        }

        var productIds = changedItems.Select(i => i.ProductId).Distinct().ToList();
        var inventories = await _dbContext.InventoryItems
            .Where(i => i.StoreId == order.StoreId && productIds.Contains(i.ProductId))
            .ToDictionaryAsync(i => (i.ProductId, i.VariantId), cancellationToken);

        foreach (var item in changedItems)
        {
            if (!inventories.TryGetValue((item.ProductId, item.VariantId), out var inv))
            {
                throw new InvalidOperationException($"InventoryItem missing for StoreId={order.StoreId}, ProductId={item.ProductId}, VariantId={item.VariantId}.");
            }

            if (item.ReservationStatus == InventoryReservationStatus.Released)
            {
                inv.ReleaseReservation(item.Quantity);
            }
            else if (item.ReservationStatus == InventoryReservationStatus.WrittenOff)
            {
                inv.WriteOffReservation(item.Quantity);
                var attemptItem = sourceAttempt?.Items.SingleOrDefault(ai => ai.OrderItemId == item.Id);
                var opType = attemptItem?.ReturnDisposition == ReturnDisposition.Lost
                    ? InventoryAdjustmentOperationType.WriteOffLost
                    : InventoryAdjustmentOperationType.WriteOffDamaged;

                _dbContext.InventoryAdjustments.Add(InventoryAdjustment.CreateWriteOff(
                    Guid.NewGuid(),
                    order.StoreId,
                    item.ProductId,
                    order.Id,
                    item.Id,
                    attemptItem?.Id,
                    opType,
                    item.Quantity,
                    sourceAttempt?.FailureReasonCode,
                    actorUserId,
                    occurredAtUtc,
                    attemptItem?.ResolutionNote,
                    item.VariantId));
            }
        }
    }

    private static string EncodeVersion(byte[]? rowVersion) =>
        rowVersion is { Length: > 0 } ? Convert.ToBase64String(rowVersion) : string.Empty;

    private static string ComputeRetryRequestHash(Guid storeId, Guid orderId, string? note)
    {
        var canonical = JsonSerializer.SerializeToUtf8Bytes(new
        {
            Operation = "order.delivery.retry.v1",
            StoreId = storeId,
            OrderId = orderId,
            Note = note?.Trim() ?? string.Empty
        });
        return Convert.ToHexString(SHA256.HashData(canonical));
    }

    private static bool IsRetryIdempotencyUniqueViolation(Exception ex) =>
        ex is DbUpdateException dbEx &&
        dbEx.InnerException is SqlException sqlEx &&
        sqlEx.Number is 2601 or 2627 &&
        sqlEx.Message.Contains("UX_FulfillmentAttempts_StoreId_OrderId_RetryIdempotencyKey", StringComparison.OrdinalIgnoreCase);

    private static bool IsActiveAttemptUniqueViolation(Exception ex) =>
        ex is DbUpdateException dbEx &&
        dbEx.InnerException is SqlException sqlEx &&
        sqlEx.Number is 2601 or 2627 &&
        sqlEx.Message.Contains("UX_FulfillmentAttempts_StoreId_OrderId_Active", StringComparison.OrdinalIgnoreCase);

    private static bool IsSqlDeadlock(Exception ex)
    {
        for (var current = ex; current is not null; current = current.InnerException)
        {
            if (current is SqlException { Number: 1205 })
            {
                return true;
            }
        }

        return false;
    }

    private static async Task ReleaseOrderReservationsAsync(
        RetailFlowDbContext dbContext,
        Order order,
        CancellationToken cancellationToken)
    {
        var productIds = order.Items.Select(i => i.ProductId).Distinct().ToList();
        var inventories = await dbContext.InventoryItems
            .Where(i => i.StoreId == order.StoreId && productIds.Contains(i.ProductId))
            .ToDictionaryAsync(i => (i.ProductId, i.VariantId), cancellationToken);

        foreach (var item in order.Items)
        {
            if (!inventories.TryGetValue((item.ProductId, item.VariantId), out var inv))
            {
                throw new InvalidOperationException($"Inventory item not found for product '{item.ProductId}' (variant '{item.VariantId}').");
            }

            inv.ReleaseReservation(item.Quantity);
        }
    }

    private Task ReleaseOrderReservationsAsync(Order order, CancellationToken cancellationToken) =>
        ReleaseOrderReservationsAsync(_dbContext, order, cancellationToken);

    private async Task CommitOrderReservationsAsync(
        Order order,
        Guid actorUserId,
        DateTimeOffset occurredAtUtc,
        CancellationToken cancellationToken)
    {
        var productIds = order.Items.Select(i => i.ProductId).Distinct().ToList();
        var inventories = await _dbContext.InventoryItems
            .Where(i => i.StoreId == order.StoreId && productIds.Contains(i.ProductId))
            .ToDictionaryAsync(i => (i.ProductId, i.VariantId), cancellationToken);

        foreach (var item in order.Items)
        {
            if (!inventories.TryGetValue((item.ProductId, item.VariantId), out var inv))
            {
                throw new InvalidOperationException($"Inventory item not found for product '{item.ProductId}' (variant '{item.VariantId}').");
            }

            inv.CommitReservation(item.Quantity);
            _dbContext.InventoryAdjustments.Add(InventoryAdjustment.CreateOrderCommitted(
                Guid.NewGuid(),
                order.StoreId,
                item.ProductId,
                order.Id,
                item.Id,
                item.Quantity,
                actorUserId,
                occurredAtUtc,
                variantId: item.VariantId));
        }
    }
}
