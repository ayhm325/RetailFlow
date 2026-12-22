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
    public async Task<OrderDto?> CancelByCustomerAsync(
        Guid storeId,
        Guid customerId,
        Guid orderId,
        string? reason,
        CancellationToken cancellationToken,
        IfMatchPrecondition? ifMatch = null)
    {
        var order = await _dbContext.Orders
            .Include(o => o.Items)
            .AsSplitQuery()
            .SingleOrDefaultAsync(o => o.StoreId == storeId && o.CustomerId == customerId && o.Id == orderId, cancellationToken);

        if (order is null)
        {
            return null;
        }

        if (ifMatch is not null && !ifMatch.IsMissing)
        {
            EnsureExpectedVersion(order, ifMatch);
        }

        var cancelledAt = _timeProvider.GetUtcNow();
        order.CancelByCustomer(customerId, reason, cancelledAt);
        new Notifications.MerchantNotificationOutboxWriter(_dbContext).EnqueueOrderCancelledByCustomer(
            storeId,
            order.Id,
            order.OrderNumber,
            cancelledAt);
        await ReleaseOrderReservationsAsync(order, cancellationToken);
        await SaveOrderChangesAsync(storeId, orderId, nameof(CancelByCustomerAsync), cancellationToken);

        return Map(order);
    }

    public async Task<OrderDto?> ConfirmOrderAsync(
        Guid storeId,
        Guid actorUserId,
        Guid orderId,
        CancellationToken cancellationToken,
        IfMatchPrecondition? ifMatch = null)
    {
        var order = await _dbContext.Orders
            .Include(o => o.Items)
            .Include(o => o.FulfillmentAttempts)
            .ThenInclude(a => a.Items)
            .AsSplitQuery()
            .SingleOrDefaultAsync(o => o.StoreId == storeId && o.Id == orderId, cancellationToken);

        if (order is null)
        {
            return null;
        }

        if (ifMatch is not null && !ifMatch.IsMissing)
        {
            EnsureExpectedVersion(order, ifMatch);
        }

        order.Confirm(actorUserId, "MerchantOwner", _timeProvider.GetUtcNow());
        await SaveOrderChangesAsync(storeId, orderId, nameof(ConfirmOrderAsync), cancellationToken);
        return Map(order);
    }

    public async Task<OrderDto?> RejectOrderAsync(
        Guid storeId,
        Guid actorUserId,
        Guid orderId,
        string reason,
        CancellationToken cancellationToken,
        IfMatchPrecondition? ifMatch = null)
    {
        var order = await _dbContext.Orders
            .Include(o => o.Items)
            .Include(o => o.FulfillmentAttempts)
            .ThenInclude(a => a.Items)
            .AsSplitQuery()
            .SingleOrDefaultAsync(o => o.StoreId == storeId && o.Id == orderId, cancellationToken);

        if (order is null)
        {
            return null;
        }

        if (ifMatch is not null && !ifMatch.IsMissing)
        {
            EnsureExpectedVersion(order, ifMatch);
        }

        order.Reject(actorUserId, "MerchantOwner", reason, _timeProvider.GetUtcNow());
        await ReleaseOrderReservationsAsync(order, cancellationToken);
        await SaveOrderChangesAsync(storeId, orderId, nameof(RejectOrderAsync), cancellationToken);

        return Map(order);
    }

    public async Task<OrderDto?> AdvanceFulfillmentAsync(
        Guid storeId,
        Guid actorUserId,
        Guid orderId,
        FulfillmentStatus nextStatus,
        CancellationToken cancellationToken,
        DeliveryFailureReasonCode? failureReasonCode = null,
        string? failureNote = null,
        IfMatchPrecondition? ifMatch = null)
    {
        var order = await _dbContext.Orders
            .Include(o => o.Items)
            .Include(o => o.FulfillmentAttempts)
            .ThenInclude(a => a.Items)
            .AsSplitQuery()
            .SingleOrDefaultAsync(o => o.StoreId == storeId && o.Id == orderId, cancellationToken);

        if (order is null)
        {
            return null;
        }

        if (ifMatch is not null && !ifMatch.IsMissing)
        {
            EnsureExpectedVersion(order, ifMatch);
        }

        if (nextStatus == FulfillmentStatus.Preparing &&
            order.OrderStatus == OrderStatus.Confirmed &&
            order.FulfillmentStatus == FulfillmentStatus.Preparing &&
            (order.FulfillmentMode == FulfillmentMode.Pickup ||
             order.FulfillmentAttempts.Any(a => a.Status == FulfillmentAttemptStatus.Prepared)))
        {
            return Map(order);
        }

        if (order.FulfillmentMode == FulfillmentMode.Delivery && nextStatus == FulfillmentStatus.Failed)
        {
            if (!failureReasonCode.HasValue || !Enum.IsDefined(failureReasonCode.Value))
            {
                throw new ArgumentException("A valid FailureReasonCode is required when marking delivery Failed.", nameof(failureReasonCode));
            }

            var failedAt = _timeProvider.GetUtcNow();
            order.RecordDeliveryFailure(actorUserId, "MerchantOwner", failureReasonCode.Value, failureNote, failedAt);
            new Notifications.MerchantNotificationOutboxWriter(_dbContext).EnqueueDeliveryFailed(
                storeId,
                order.Id,
                order.OrderNumber,
                failureReasonCode.Value.ToString(),
                order.FulfillmentAttempts.Any(a =>
                    a.Status == FulfillmentAttemptStatus.Failed &&
                    a.Items.Any(i => i.ReturnDisposition == ReturnDisposition.Pending)),
                failedAt);
        }
        else
        {
            order.AdvanceFulfillment(actorUserId, "MerchantOwner", nextStatus, _timeProvider.GetUtcNow());
        }

        await SaveOrderChangesAsync(storeId, orderId, nameof(AdvanceFulfillmentAsync), cancellationToken);
        return Map(order);
    }

    public async Task<OrderDto?> CollectCodPaymentAsync(
        Guid storeId,
        Guid actorUserId,
        Guid orderId,
        CancellationToken cancellationToken,
        IfMatchPrecondition? ifMatch = null)
    {
        var order = await _dbContext.Orders
            .Include(o => o.Items)
            .Include(o => o.FulfillmentAttempts)
            .ThenInclude(a => a.Items)
            .AsSplitQuery()
            .SingleOrDefaultAsync(o => o.StoreId == storeId && o.Id == orderId, cancellationToken);

        if (order is null)
        {
            return null;
        }

        if (ifMatch is not null && !ifMatch.IsMissing)
        {
            EnsureExpectedVersion(order, ifMatch);
        }

        var occurredAtUtc = _timeProvider.GetUtcNow();
        order.CollectCodPayment(actorUserId, "MerchantOwner", occurredAtUtc);
        var ledgerId = Guid.NewGuid();
        var codRef = $"COD-{order.OrderNumber}-{ledgerId.ToString("N")[..6].ToUpperInvariant()}";
        _dbContext.CodCollectionLedgerEntries.Add(Domain.Finance.CodCollectionLedgerEntry.CreateCollection(
            ledgerId,
            storeId,
            order.Id,
            order.Total,
            order.Total,
            order.CurrencyCode,
            codRef,
            actorUserId,
            occurredAtUtc,
            $"order-collect:{order.Id:N}"));
        new Notifications.MerchantNotificationOutboxWriter(_dbContext).EnqueueCodPaymentCollected(
            storeId,
            order.Id,
            order.OrderNumber,
            order.Total,
            order.CurrencyCode,
            occurredAtUtc);
        await CommitOrderReservationsAsync(order, actorUserId, occurredAtUtc, cancellationToken);
        await SaveOrderChangesAsync(storeId, orderId, nameof(CollectCodPaymentAsync), cancellationToken);

        return Map(order);
    }

    public async Task<OrderDto?> CancelByMerchantAsync(
        Guid storeId,
        Guid actorUserId,
        Guid orderId,
        string reason,
        IfMatchPrecondition? ifMatch,
        CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(reason))
        {
            throw new ArgumentException("Cancellation reason is required.", nameof(reason));
        }

        var normalizedReason = reason.Trim();
        var order = await LoadOrderAggregateAsync(storeId, orderId, cancellationToken);
        if (order is null)
        {
            return null;
        }

        // Replay lookup BEFORE If-Match evaluation
        if (order.OrderStatus == OrderStatus.Cancelled)
        {
            var cancelledByMerchant = order.History.Any(h =>
                h.ToOrderStatus == OrderStatus.Cancelled &&
                h.FromOrderStatus != OrderStatus.Cancelled &&
                string.Equals(h.ActorRole, "MerchantOwner", StringComparison.Ordinal));

            if (cancelledByMerchant && string.Equals(order.CancellationReason, normalizedReason, StringComparison.Ordinal))
            {
                return Map(order);
            }

            throw new OrderStateConflictException("Order is already cancelled with a different reason or actor.");
        }

        EnsureExpectedVersion(order, ifMatch);

        var priorStatuses = order.Items.ToDictionary(i => i.Id, i => i.ReservationStatus);
        var now = _timeProvider.GetUtcNow();
        order.CancelByMerchantOrTimeout(actorUserId, "MerchantOwner", normalizedReason, now);

        var latestFailed = order.FulfillmentAttempts
            .Where(a => a.Status == FulfillmentAttemptStatus.Failed)
            .OrderByDescending(a => a.AttemptNumber ?? 0)
            .ThenByDescending(a => a.PreparedAtUtc)
            .FirstOrDefault();

        await ApplyOrderItemInventoryEffectsAsync(
            order,
            priorStatuses,
            latestFailed,
            actorUserId,
            now,
            cancellationToken);

        await SaveOrderChangesAsync(storeId, orderId, nameof(CancelByMerchantAsync), cancellationToken, requirePreconditionOnConcurrency: true);
        return Map(order);
    }
}
