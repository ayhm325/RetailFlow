using Microsoft.EntityFrameworkCore;
using RetailFlow.Application.Stores;
using RetailFlow.Domain.Orders;
using RetailFlow.Domain.Stores;

namespace RetailFlow.Infrastructure.Stores;

public sealed partial class MerchantOverviewService
{
    private async Task<IReadOnlyList<MerchantActionCenterItemDto>> BuildActionCenterAsync(
        Guid storeId,
        DateTimeOffset nowUtc,
        MerchantOperationalSnapshotDto operational,
        MerchantCodOperationalSnapshotDto codSnapshot,
        MerchantInventorySnapshotDto inventory,
        int enabledDeliveryZonesCount,
        bool deliveryEnabled,
        StoreType storeType,
        string? publicAddress,
        CancellationToken cancellationToken)
    {
        var items = new List<MerchantActionCenterItemDto>();

        // 1. Critical: Failed Deliveries
        if (operational.FailedDeliveryCount > 0)
        {
            var oldestFailed = await _dbContext.Orders
                .AsNoTracking()
                .Where(o => o.StoreId == storeId
                    && o.OrderStatus == OrderStatus.Confirmed
                    && o.FulfillmentStatus == FulfillmentStatus.Failed)
                .Select(o => new
                {
                    o.Id,
                    o.OrderNumber,
                    o.CreatedAtUtc,
                    FailedAtUtc = o.FulfillmentAttempts
                        .Where(a => a.Status == FulfillmentAttemptStatus.Failed)
                        .OrderByDescending(a => a.AttemptNumber)
                        .Select(a => a.FailedAtUtc)
                        .FirstOrDefault(),
                    FailureReason = o.FulfillmentAttempts
                        .Where(a => a.Status == FulfillmentAttemptStatus.Failed)
                        .OrderByDescending(a => a.AttemptNumber)
                        .Select(a => a.FailureReasonCode)
                        .FirstOrDefault(),
                    RequiresCorrection = o.FulfillmentAttempts
                        .Where(a => a.Status == FulfillmentAttemptStatus.Failed)
                        .OrderByDescending(a => a.AttemptNumber)
                        .Select(a => a.FailureCategory == DeliveryFailureCategory.RequiresCorrection && a.ResolvedAtUtc == null)
                        .FirstOrDefault(),
                    AttemptsUsed = o.FulfillmentAttempts.Count(a => a.AttemptNumber != null)
                })
                .OrderBy(x => x.FailedAtUtc ?? x.CreatedAtUtc)
                .FirstOrDefaultAsync(cancellationToken);

            var occurredAt = oldestFailed?.FailedAtUtc ?? oldestFailed?.CreatedAtUtc;
            items.Add(new MerchantActionCenterItemDto(
                Id: "failed-deliveries",
                QueueType: "failed_delivery",
                Severity: "critical",
                PriorityRank: 1,
                AffectedCount: operational.FailedDeliveryCount,
                OldestOccurredAtUtc: occurredAt,
                OldestAgeMinutes: occurredAt.HasValue ? Math.Max(0, (int)(nowUtc - occurredAt.Value).TotalMinutes) : null,
                OldestOrderNumber: oldestFailed?.OrderNumber,
                OldestOrderId: oldestFailed?.Id,
                Reason: oldestFailed?.FailureReason?.ToString(),
                OutstandingAmount: null,
                RequiresAddressCorrection: oldestFailed?.RequiresCorrection,
                AttemptsUsed: oldestFailed?.AttemptsUsed,
                MaxAttempts: 3,
                ReservationExpiresAtUtc: null,
                TargetRoute: "orders?fulfillmentStatus=7"));
        }

        // 2. Critical: Pending Inventory Disposition (failed/cancelled fulfillment attempts)
        var pendingDispositionQuery = _dbContext.FulfillmentAttempts
            .AsNoTracking()
            .Where(a => a.StoreId == storeId
                && (a.Status == FulfillmentAttemptStatus.Failed || a.Status == FulfillmentAttemptStatus.Cancelled)
                && a.Items.Any(i => i.ReturnDisposition == ReturnDisposition.Pending))
            .Select(a => new
            {
                a.OrderId,
                OccurredAt = a.FailedAtUtc ?? a.CancelledAtUtc ?? a.PreparedAtUtc,
                OrderNumber = _dbContext.Orders
                    .Where(o => o.StoreId == storeId && o.Id == a.OrderId)
                    .Select(o => o.OrderNumber)
                    .FirstOrDefault()
            });

        var pendingDispositionCount = await pendingDispositionQuery.CountAsync(cancellationToken);
        if (pendingDispositionCount > 0)
        {
            var oldestDisp = await pendingDispositionQuery
                .OrderBy(x => x.OccurredAt)
                .ThenBy(x => x.OrderId)
                .FirstAsync(cancellationToken);
            var dispTargetRoute = "orders?hasPendingDisposition=true";
            items.Add(new MerchantActionCenterItemDto(
                Id: "pending-disposition",
                QueueType: "pending_disposition",
                Severity: "critical",
                PriorityRank: 2,
                AffectedCount: pendingDispositionCount,
                OldestOccurredAtUtc: oldestDisp.OccurredAt,
                OldestAgeMinutes: Math.Max(0, (int)(nowUtc - oldestDisp.OccurredAt).TotalMinutes),
                OldestOrderNumber: oldestDisp.OrderNumber,
                OldestOrderId: oldestDisp.OrderId,
                Reason: "ReturnPending",
                OutstandingAmount: null,
                RequiresAddressCorrection: null,
                AttemptsUsed: null,
                MaxAttempts: null,
                ReservationExpiresAtUtc: null,
                TargetRoute: dispTargetRoute));
        }

        // 3. High: Delayed Fulfillment (Confirmed orders in Unfulfilled/Preparing > 24h or OutForDelivery/ReadyForPickup > 48h)
        var inFlightOrders = _dbContext.Orders
            .AsNoTracking()
            .Where(o => o.StoreId == storeId
                && o.OrderStatus == OrderStatus.Confirmed
                && (o.FulfillmentStatus == FulfillmentStatus.Unfulfilled
                    || o.FulfillmentStatus == FulfillmentStatus.Preparing
                    || o.FulfillmentStatus == FulfillmentStatus.OutForDelivery
                    || o.FulfillmentStatus == FulfillmentStatus.ReadyForPickup))
            .Select(o => new
            {
                o.Id,
                o.OrderNumber,
                o.FulfillmentStatus,
                StageEnteredAtUtc = o.FulfillmentStatus == FulfillmentStatus.OutForDelivery
                    ? (o.FulfillmentAttempts.Where(a => a.IsActive).Select(a => a.DispatchedAtUtc).FirstOrDefault() ?? o.CreatedAtUtc)
                    : o.FulfillmentStatus == FulfillmentStatus.Preparing
                        ? (o.FulfillmentAttempts.Where(a => a.IsActive).Select(a => (DateTimeOffset?)a.PreparedAtUtc).FirstOrDefault() ?? o.CreatedAtUtc)
                        : (o.History
                            .OrderByDescending(h => h.OccurredAtUtc)
                            .Select(h => (DateTimeOffset?)h.OccurredAtUtc)
                            .FirstOrDefault() ?? o.CreatedAtUtc)
            });

        var prepDelayedCutoffUtc = nowUtc - PrepDelayedThreshold;
        var transitDelayedCutoffUtc = nowUtc - TransitDelayedThreshold;
        var delayedOrders = inFlightOrders.Where(o =>
            (o.FulfillmentStatus == FulfillmentStatus.OutForDelivery
                || o.FulfillmentStatus == FulfillmentStatus.ReadyForPickup)
                ? o.StageEnteredAtUtc < transitDelayedCutoffUtc
                : o.StageEnteredAtUtc < prepDelayedCutoffUtc);

        var delayedOrderCount = await delayedOrders.CountAsync(cancellationToken);
        if (delayedOrderCount > 0)
        {
            var oldestDelayed = await delayedOrders
                .OrderBy(o => o.StageEnteredAtUtc)
                .ThenBy(o => o.Id)
                .FirstAsync(cancellationToken);
            items.Add(new MerchantActionCenterItemDto(
                Id: "delayed-fulfillment",
                QueueType: "delayed_fulfillment",
                Severity: "high",
                PriorityRank: 3,
                AffectedCount: delayedOrderCount,
                OldestOccurredAtUtc: oldestDelayed.StageEnteredAtUtc,
                OldestAgeMinutes: Math.Max(0, (int)(nowUtc - oldestDelayed.StageEnteredAtUtc).TotalMinutes),
                OldestOrderNumber: oldestDelayed.OrderNumber,
                OldestOrderId: oldestDelayed.Id,
                Reason: oldestDelayed.FulfillmentStatus.ToString(),
                OutstandingAmount: null,
                RequiresAddressCorrection: null,
                AttemptsUsed: null,
                MaxAttempts: null,
                ReservationExpiresAtUtc: null,
                TargetRoute: "orders?orderStatus=2"));
        }

        // 4. High: Delivered / PickedUp Awaiting COD Collection
        if (codSnapshot.AwaitingCodOrderCount > 0)
        {
            var oldestCod = await _dbContext.Orders
                .AsNoTracking()
                .Where(o => o.StoreId == storeId
                    && o.OrderStatus == OrderStatus.Confirmed
                    && o.PaymentStatus == PaymentStatus.Pending
                    && (o.FulfillmentStatus == FulfillmentStatus.Delivered || o.FulfillmentStatus == FulfillmentStatus.PickedUp))
                .Select(o => new
                {
                    o.Id,
                    o.OrderNumber,
                    EventAtUtc = o.FulfillmentAttempts
                        .Where(a => a.Status == FulfillmentAttemptStatus.Delivered)
                        .OrderByDescending(a => a.DeliveredAtUtc)
                        .Select(a => a.DeliveredAtUtc)
                        .FirstOrDefault()
                        ?? o.History
                            .OrderByDescending(h => h.OccurredAtUtc)
                            .Select(h => (DateTimeOffset?)h.OccurredAtUtc)
                            .FirstOrDefault()
                        ?? o.CreatedAtUtc
                })
                .OrderBy(x => x.EventAtUtc)
                .ThenBy(x => x.Id)
                .FirstOrDefaultAsync(cancellationToken);
            items.Add(new MerchantActionCenterItemDto(
                Id: "awaiting-cod",
                QueueType: "awaiting_cod",
                Severity: "high",
                PriorityRank: 4,
                AffectedCount: codSnapshot.AwaitingCodOrderCount,
                OldestOccurredAtUtc: oldestCod?.EventAtUtc,
                OldestAgeMinutes: oldestCod is not null ? Math.Max(0, (int)(nowUtc - oldestCod.EventAtUtc).TotalMinutes) : null,
                OldestOrderNumber: oldestCod?.OrderNumber,
                OldestOrderId: oldestCod?.Id,
                Reason: "CODPendingCollection",
                OutstandingAmount: codSnapshot.AwaitingCodOrderTotal,
                RequiresAddressCorrection: null,
                AttemptsUsed: null,
                MaxAttempts: null,
                ReservationExpiresAtUtc: null,
                TargetRoute: "orders?orderStatus=2&paymentStatus=1"));
        }

        // 5. Warning: Pending Confirmation
        if (operational.PendingCount > 0)
        {
            var oldestPending = await _dbContext.Orders
                .AsNoTracking()
                .Where(o => o.StoreId == storeId && o.OrderStatus == OrderStatus.Pending)
                .OrderBy(o => o.CreatedAtUtc)
                .Select(o => new
                {
                    o.Id,
                    o.OrderNumber,
                    o.CreatedAtUtc,
                    o.ReservationExpiresAtUtc
                })
                .FirstOrDefaultAsync(cancellationToken);

            items.Add(new MerchantActionCenterItemDto(
                Id: "pending-orders",
                QueueType: "pending_confirmation",
                Severity: "warning",
                PriorityRank: 5,
                AffectedCount: operational.PendingCount,
                OldestOccurredAtUtc: oldestPending?.CreatedAtUtc,
                OldestAgeMinutes: oldestPending is not null ? Math.Max(0, (int)(nowUtc - oldestPending.CreatedAtUtc).TotalMinutes) : null,
                OldestOrderNumber: oldestPending?.OrderNumber,
                OldestOrderId: oldestPending?.Id,
                Reason: "AwaitingConfirmation",
                OutstandingAmount: null,
                RequiresAddressCorrection: null,
                AttemptsUsed: null,
                MaxAttempts: null,
                ReservationExpiresAtUtc: oldestPending?.ReservationExpiresAtUtc,
                TargetRoute: "orders?orderStatus=1"));
        }

        // 6. Warning: Published Inventory Alerts (Out of Stock & Low Stock separated)
        if (inventory.PublishedOutOfStockCount > 0)
        {
            items.Add(new MerchantActionCenterItemDto(
                Id: "published-out-of-stock",
                QueueType: "out_of_stock",
                Severity: "warning",
                PriorityRank: 6,
                AffectedCount: inventory.PublishedOutOfStockCount,
                OldestOccurredAtUtc: null,
                OldestAgeMinutes: null,
                OldestOrderNumber: null,
                OldestOrderId: null,
                Reason: "AvailableZero",
                OutstandingAmount: null,
                RequiresAddressCorrection: null,
                AttemptsUsed: null,
                MaxAttempts: null,
                ReservationExpiresAtUtc: null,
                TargetRoute: "products?status=2&availabilityStatus=2"));
        }

        if (inventory.PublishedLowStockCount > 0)
        {
            items.Add(new MerchantActionCenterItemDto(
                Id: "published-low-stock",
                QueueType: "low_stock",
                Severity: "warning",
                PriorityRank: 7,
                AffectedCount: inventory.PublishedLowStockCount,
                OldestOccurredAtUtc: null,
                OldestAgeMinutes: null,
                OldestOrderNumber: null,
                OldestOrderId: null,
                Reason: $"BelowOrEqualThreshold:{inventory.LowStockThreshold}",
                OutstandingAmount: null,
                RequiresAddressCorrection: null,
                AttemptsUsed: null,
                MaxAttempts: null,
                ReservationExpiresAtUtc: null,
                TargetRoute: "products?status=2&availabilityStatus=3"));
        }

        // 7. Information: Store Setup Warnings (secondary)
        if (deliveryEnabled && enabledDeliveryZonesCount == 0)
        {
            items.Add(new MerchantActionCenterItemDto(
                Id: "setup-no-zones",
                QueueType: "store_setup",
                Severity: "info",
                PriorityRank: 8,
                AffectedCount: 1,
                OldestOccurredAtUtc: null,
                OldestAgeMinutes: null,
                OldestOrderNumber: null,
                OldestOrderId: null,
                Reason: "DeliveryWithoutActiveZones",
                OutstandingAmount: null,
                RequiresAddressCorrection: null,
                AttemptsUsed: null,
                MaxAttempts: null,
                ReservationExpiresAtUtc: null,
                TargetRoute: "zones"));
        }

        if (inventory.PublishedProducts == 0)
        {
            items.Add(new MerchantActionCenterItemDto(
                Id: "setup-no-published-products",
                QueueType: "store_setup",
                Severity: "info",
                PriorityRank: 9,
                AffectedCount: 1,
                OldestOccurredAtUtc: null,
                OldestAgeMinutes: null,
                OldestOrderNumber: null,
                OldestOrderId: null,
                Reason: "NoPublishedProducts",
                OutstandingAmount: null,
                RequiresAddressCorrection: null,
                AttemptsUsed: null,
                MaxAttempts: null,
                ReservationExpiresAtUtc: null,
                TargetRoute: "products"));
        }

        if (storeType == StoreType.Physical && string.IsNullOrWhiteSpace(publicAddress))
        {
            items.Add(new MerchantActionCenterItemDto(
                Id: "setup-missing-public-address",
                QueueType: "store_setup",
                Severity: "info",
                PriorityRank: 10,
                AffectedCount: 1,
                OldestOccurredAtUtc: null,
                OldestAgeMinutes: null,
                OldestOrderNumber: null,
                OldestOrderId: null,
                Reason: "MissingPublicAddress",
                OutstandingAmount: null,
                RequiresAddressCorrection: null,
                AttemptsUsed: null,
                MaxAttempts: null,
                ReservationExpiresAtUtc: null,
                TargetRoute: "settings"));
        }

        return items
            .OrderBy(i => i.PriorityRank)
            .ThenBy(i => i.OldestOccurredAtUtc ?? DateTimeOffset.MaxValue)
            .ToList();
    }
}
