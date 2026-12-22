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
    public async Task<OrderDto?> UpdateDeliveryDestinationAsync(
        Guid storeId,
        Guid actorUserId,
        Guid orderId,
        UpdateDeliveryDestinationCommand command,
        IfMatchPrecondition? ifMatch,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);

        var order = await LoadOrderAggregateAsync(storeId, orderId, cancellationToken);
        if (order is null)
        {
            return null;
        }

        EnsureExpectedVersion(order, ifMatch);

        var settings = await _dbContext.StoreSettings
            .AsNoTracking()
            .Include(ss => ss.Currency)
            .SingleOrDefaultAsync(ss => ss.StoreId == storeId, cancellationToken)
            ?? throw new InvalidOperationException($"StoreSettings not found for store '{storeId}'.");

        var currency = settings.Currency
            ?? throw new InvalidOperationException($"Currency '{settings.CurrencyCode}' not found.");

        var zone = await _dbContext.DeliveryZones
            .AsNoTracking()
            .SingleOrDefaultAsync(z => z.Id == command.DeliveryZoneId && z.StoreId == storeId && z.IsEnabled, cancellationToken)
            ?? throw new ArgumentException("Selected delivery zone is unavailable.", nameof(command));

        order.UpdateDeliveryDestination(
            actorUserId,
            "MerchantOwner",
            zone.Id,
            zone.Name,
            command.DeliveryAddress,
            zone.FlatFee,
            settings,
            currency,
            _timeProvider.GetUtcNow());

        await SaveOrderChangesAsync(storeId, orderId, nameof(UpdateDeliveryDestinationAsync), cancellationToken);
        return Map(order);
    }

    public async Task<OrderDto?> ResolveDeliveryCorrectionAsync(
        Guid storeId,
        Guid actorUserId,
        Guid orderId,
        string resolutionNote,
        IfMatchPrecondition? ifMatch,
        CancellationToken cancellationToken)
    {
        var order = await LoadOrderAggregateAsync(storeId, orderId, cancellationToken);
        if (order is null)
        {
            return null;
        }

        EnsureExpectedVersion(order, ifMatch);
        order.ResolveDeliveryCorrection(actorUserId, "MerchantOwner", resolutionNote, _timeProvider.GetUtcNow());
        await SaveOrderChangesAsync(storeId, orderId, nameof(ResolveDeliveryCorrectionAsync), cancellationToken, requirePreconditionOnConcurrency: true);
        return Map(order);
    }

    public async Task<OrderDto?> RetryDeliveryAsync(
        Guid storeId,
        Guid actorUserId,
        Guid orderId,
        string idempotencyKey,
        string? note,
        IfMatchPrecondition? ifMatch,
        CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(idempotencyKey) || idempotencyKey.Trim().Length > 128)
        {
            throw new ArgumentException("Idempotency-Key header is required and must be at most 128 characters.", nameof(idempotencyKey));
        }

        var normalizedKey = idempotencyKey.Trim();
        var requestHash = ComputeRetryRequestHash(storeId, orderId, note);

        try
        {
            var order = await LoadOrderAggregateAsync(storeId, orderId, cancellationToken);
            if (order is null)
            {
                return null;
            }

            // Replay lookup BEFORE If-Match evaluation (lost-response retry may carry old ETag)
            var existingAttempt = order.FulfillmentAttempts
                .SingleOrDefault(a => string.Equals(a.RetryIdempotencyKey, normalizedKey, StringComparison.Ordinal));
            if (existingAttempt is not null)
            {
                if (!string.Equals(existingAttempt.RetryRequestHash, requestHash, StringComparison.Ordinal))
                {
                    throw new OrderIdempotencyPayloadMismatchException(
                        "Idempotency-Key was already used with a different delivery retry payload.");
                }

                return Map(order);
            }

            EnsureExpectedVersion(order, ifMatch);
            order.RetryDelivery(actorUserId, "MerchantOwner", _timeProvider.GetUtcNow(), normalizedKey, requestHash);

            await _dbContext.SaveChangesAsync(cancellationToken);
            return Map(order);
        }
        catch (Exception ex) when (ex is DbUpdateConcurrencyException || IsRetryIdempotencyUniqueViolation(ex) || IsActiveAttemptUniqueViolation(ex) || IsSqlDeadlock(ex))
        {
            _dbContext.ChangeTracker.Clear();

            Order? freshOrder;
            try
            {
                await using var scope = _scopeFactory.CreateAsyncScope();
                var freshDb = scope.ServiceProvider.GetRequiredService<RetailFlowDbContext>();
                freshOrder = await freshDb.Orders
                    .AsNoTracking()
                    .Include(o => o.Items)
                    .Include(o => o.FulfillmentAttempts)
                    .ThenInclude(a => a.Items)
                    .AsSplitQuery()
                    .SingleOrDefaultAsync(o => o.StoreId == storeId && o.Id == orderId, cancellationToken);
            }
            catch (Exception replayEx) when (IsSqlDeadlock(replayEx))
            {
                throw new OrderConcurrencyConflictException(orderId, nameof(RetryDeliveryAsync), replayEx);
            }

            if (freshOrder is not null)
            {
                var winnerAttempt = freshOrder.FulfillmentAttempts
                    .SingleOrDefault(a => string.Equals(a.RetryIdempotencyKey, normalizedKey, StringComparison.Ordinal));
                if (winnerAttempt is not null)
                {
                    if (!string.Equals(winnerAttempt.RetryRequestHash, requestHash, StringComparison.Ordinal))
                    {
                        throw new OrderIdempotencyPayloadMismatchException(
                            "Idempotency-Key was already used with a different delivery retry payload.");
                    }

                    return Map(freshOrder);
                }
            }

            if (ex is DbUpdateConcurrencyException || IsActiveAttemptUniqueViolation(ex))
            {
                throw new OrderPreconditionException(
                    "The order version does not match the current server state. Refresh the order and retry.",
                    isMissingPrecondition: false,
                    ex);
            }

            throw new OrderConcurrencyConflictException(orderId, nameof(RetryDeliveryAsync), ex);
        }
    }

    public async Task<OrderDto?> ResolveInventoryDispositionAsync(
        Guid storeId,
        Guid actorUserId,
        Guid orderId,
        Guid fulfillmentAttemptId,
        IReadOnlyList<OrderItemDispositionCommand> items,
        IfMatchPrecondition? ifMatch,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(items);
        if (items.Count == 0)
        {
            throw new ArgumentException("At least one item disposition is required.", nameof(items));
        }

        var order = await LoadOrderAggregateAsync(storeId, orderId, cancellationToken);
        if (order is null)
        {
            return null;
        }

        var attempt = order.FulfillmentAttempts.SingleOrDefault(a => a.Id == fulfillmentAttemptId);
        if (attempt is null)
        {
            return null;
        }

        // Per-attempt replay check BEFORE If-Match evaluation
        var isReplay = true;
        foreach (var itemCmd in items)
        {
            if (itemCmd.Disposition is not (ReturnDisposition.Restockable or ReturnDisposition.Damaged or ReturnDisposition.Lost))
            {
                throw new ArgumentOutOfRangeException(nameof(items), "Disposition must be Restockable, Damaged, or Lost.");
            }

            var attemptItem = attempt.Items.SingleOrDefault(ai => ai.OrderItemId == itemCmd.OrderItemId)
                ?? throw new ArgumentException($"OrderItemId '{itemCmd.OrderItemId}' does not belong to FulfillmentAttempt '{fulfillmentAttemptId}'.", nameof(items));

            if (attemptItem.ReturnDisposition == ReturnDisposition.Pending)
            {
                isReplay = false;
            }
            else if (attemptItem.ReturnDisposition != itemCmd.Disposition)
            {
                throw new OrderStateConflictException(
                    $"Attempt item '{itemCmd.OrderItemId}' already resolved as '{attemptItem.ReturnDisposition}'; cannot change to '{itemCmd.Disposition}'.");
            }
        }

        if (isReplay)
        {
            return Map(order);
        }

        EnsureExpectedVersion(order, ifMatch);

        var priorStatuses = order.Items.ToDictionary(i => i.Id, i => i.ReservationStatus);
        var now = _timeProvider.GetUtcNow();
        var domainDispositions = items
            .Select(i => (i.OrderItemId, i.Disposition, i.Note))
            .ToList();

        order.ResolveInventoryDisposition(actorUserId, "MerchantOwner", fulfillmentAttemptId, domainDispositions, now);

        await ApplyOrderItemInventoryEffectsAsync(
            order,
            priorStatuses,
            attempt,
            actorUserId,
            now,
            cancellationToken);

        await SaveOrderChangesAsync(storeId, orderId, nameof(ResolveInventoryDispositionAsync), cancellationToken, requirePreconditionOnConcurrency: true);
        return Map(order);
    }
}
