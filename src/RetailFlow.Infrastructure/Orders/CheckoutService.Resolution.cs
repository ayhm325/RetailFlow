using Microsoft.EntityFrameworkCore;
using RetailFlow.Application.Orders;
using RetailFlow.Domain.Orders;

namespace RetailFlow.Infrastructure.Orders;

public sealed partial class CheckoutService
{
    public async Task<CheckoutResolutionResult> ResolveCheckoutAsync(
        Guid storeId,
        Guid customerId,
        string idempotencyKey,
        CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(idempotencyKey) || idempotencyKey.Trim().Length > 128)
        {
            throw new ArgumentException("Idempotency-Key is required and must be at most 128 characters.", nameof(idempotencyKey));
        }

        var normalizedKey = idempotencyKey.Trim();
        var now = _timeProvider.GetUtcNow();

        // 1. Durable server-authoritative Order completion lookup (survives CheckoutRequests cleanup).
        var durableOrder = await _dbContext.Orders
            .AsNoTracking()
            .Include(o => o.Items)
            .Include(o => o.FulfillmentAttempts)
            .ThenInclude(a => a.Items)
            .AsSplitQuery()
            .SingleOrDefaultAsync(
                o => o.StoreId == storeId
                     && o.CustomerId == customerId
                     && o.CheckoutIdempotencyKey == normalizedKey,
                cancellationToken);

        if (durableOrder is not null)
        {
            return new CheckoutResolutionResult(
                CheckoutResolutionStatus.Completed,
                OrderService.Map(durableOrder));
        }

        // 2. Non-mutating lookup of transient CheckoutRequest (NEVER creates or reclaims a claim).
        var request = await _dbContext.CheckoutRequests
            .AsNoTracking()
            .SingleOrDefaultAsync(
                r => r.StoreId == storeId
                     && r.CustomerId == customerId
                     && r.IdempotencyKey == normalizedKey,
                cancellationToken);

        if (request is null)
        {
            // Missing transient row does NOT prove non-creation for legacy/purged operations.
            return new CheckoutResolutionResult(
                CheckoutResolutionStatus.Unresolved,
                null,
                "No durable order completion record or active checkout request was found for this key.");
        }

        if (request.Status == CheckoutRequestStatus.Completed && request.OrderId.HasValue)
        {
            var completedOrder = await LoadOrderDtoAsync(_dbContext, storeId, request.OrderId.Value, cancellationToken);
            if (completedOrder is not null && completedOrder.CustomerId == customerId)
            {
                return new CheckoutResolutionResult(CheckoutResolutionStatus.Completed, completedOrder);
            }

            return new CheckoutResolutionResult(
                CheckoutResolutionStatus.Unresolved,
                null,
                "Completed checkout reference could not be resolved to an existing order.");
        }

        if (request.Status == CheckoutRequestStatus.InProgress && request.LeaseExpiresAtUtc > now)
        {
            return new CheckoutResolutionResult(
                CheckoutResolutionStatus.InProgress,
                null,
                "The checkout operation is still in progress.");
        }

        if (request.Status == CheckoutRequestStatus.InProgress && request.LeaseExpiresAtUtc <= now && !request.OrderId.HasValue)
        {
            return new CheckoutResolutionResult(
                CheckoutResolutionStatus.SafeToRetrySameOperation,
                null,
                "The previous checkout attempt's lease expired without a committed order. It is safe to retry the exact same operation.");
        }

        if (request.Status == CheckoutRequestStatus.Failed && !request.OrderId.HasValue && request.ExpiresAtUtc > now)
        {
            return new CheckoutResolutionResult(
                CheckoutResolutionStatus.DefinitivelyNotCommitted,
                null,
                "The checkout operation failed before committing an order.");
        }

        return new CheckoutResolutionResult(
            CheckoutResolutionStatus.Unresolved,
            null,
            "The outcome of the checkout operation could not be definitively determined.");
    }

    private async Task<CheckoutResult?> TryReplayDurableOrderAsync(
        Guid storeId,
        Guid customerId,
        string normalizedKey,
        CheckoutCommand command,
        string cartSignature,
        string requestHash,
        CancellationToken cancellationToken)
    {
        var existingOrder = await _dbContext.Orders
            .AsNoTracking()
            .Include(o => o.Items)
            .Include(o => o.FulfillmentAttempts)
            .ThenInclude(a => a.Items)
            .AsSplitQuery()
            .SingleOrDefaultAsync(
                o => o.StoreId == storeId
                     && o.CustomerId == customerId
                     && o.CheckoutIdempotencyKey == normalizedKey,
                cancellationToken);

        if (existingOrder is null)
        {
            return null;
        }

        var effectiveHash = requestHash;
        if (string.IsNullOrEmpty(cartSignature))
        {
            var orderCartSignature = string.Join(
                ",",
                existingOrder.Items
                    .OrderBy(i => i.ProductId)
                    .ThenBy(i => i.VariantId)
                    .Select(i => i.VariantId.HasValue
                        ? $"{i.ProductId}:{i.VariantId.Value}:{i.Quantity}"
                        : $"{i.ProductId}:{i.Quantity}"));
            effectiveHash = ComputeRequestHash(storeId, customerId, command, orderCartSignature);
        }

        if (!string.Equals(existingOrder.CheckoutRequestHash, effectiveHash, StringComparison.Ordinal))
        {
            return new CheckoutResult(
                CheckoutOutcomeStatus.PayloadMismatch,
                null,
                "Idempotency-Key was already used with a different checkout payload.");
        }

        return new CheckoutResult(CheckoutOutcomeStatus.Replayed, OrderService.Map(existingOrder));
    }

    private static bool CanMarkClaimFailed(bool txStarted, bool commitAttempted, bool rollbackConfirmed) =>
        !txStarted || (rollbackConfirmed && !commitAttempted);

    private static bool TryResolvePendingOutcome(
        bool txStarted,
        bool commitAttempted,
        bool leaseLost,
        bool rollbackConfirmed,
        ReconciliationResult reconciled,
        out CheckoutResult result)
    {
        if ((commitAttempted || leaseLost || (txStarted && !rollbackConfirmed)) &&
            reconciled.Status == ReconciliationStatus.StillInProgress)
        {
            result = new CheckoutResult(
                CheckoutOutcomeStatus.ConcurrentInFlight,
                null,
                "Checkout outcome is pending verification. Please retry with the same Idempotency-Key.");
            return true;
        }

        result = default!;
        return false;
    }
}
