using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using RetailFlow.Application.Orders;
using RetailFlow.Domain.Orders;
using RetailFlow.Infrastructure.Persistence;

namespace RetailFlow.Infrastructure.Orders;

public sealed partial class CheckoutService
{
    private async Task<(ExecutionClaim? Claim, CheckoutResult? Result)> AcquireOrClassifyAsync(
        Guid storeId,
        Guid customerId,
        string normalizedKey,
        CheckoutCommand command,
        string cartSignature,
        string requestHash,
        DateTimeOffset now,
        CancellationToken cancellationToken)
    {
        for (var attempt = 1; attempt <= MaxAcquisitionAttempts; attempt++)
        {
            var claimToken = Guid.NewGuid();
            var pendingClaim = CheckoutRequest.Claim(Guid.NewGuid(), storeId, customerId, normalizedKey, requestHash, now, claimToken);
            _dbContext.CheckoutRequests.Add(pendingClaim);

            try
            {
                await _dbContext.SaveChangesAsync(cancellationToken);
                _dbContext.Entry(pendingClaim).State = EntityState.Detached;
                return (new ExecutionClaim(pendingClaim.Id, claimToken, requestHash), null);
            }
            catch (DbUpdateException ex) when (IsCheckoutRequestUniqueViolation(ex, pendingClaim))
            {
                _dbContext.Entry(pendingClaim).State = EntityState.Detached;

                var existing = await _dbContext.CheckoutRequests
                    .AsNoTracking()
                    .SingleOrDefaultAsync(
                        r => r.StoreId == storeId && r.CustomerId == customerId && r.IdempotencyKey == normalizedKey,
                        cancellationToken);

                if (existing is null)
                {
                    if (attempt < MaxAcquisitionAttempts)
                    {
                        continue;
                    }

                    return (null, new CheckoutResult(CheckoutOutcomeStatus.ConcurrentInFlight, null, "Duplicate checkout in flight."));
                }

                // Expired Retention for non-completed rows with no active Lease -> Atomic Reclaim as a new logical generation.
                // Per ADR-014, Completed rows MUST NEVER be reclaimed even after transient retention expires.
                if (existing.Status != CheckoutRequestStatus.Completed &&
                    existing.ExpiresAtUtc <= now &&
                    (existing.Status != CheckoutRequestStatus.InProgress || existing.LeaseExpiresAtUtc <= now))
                {
                    var newLease = now.Add(CheckoutRequest.DefaultLeaseDuration);
                    var newRetention = now.Add(CheckoutRequest.DefaultRetentionDuration);

                    var reclaimedRows = await _dbContext.CheckoutRequests
                        .Where(r =>
                            r.Id == existing.Id &&
                            r.StoreId == storeId &&
                            r.ClaimToken == existing.ClaimToken &&
                            r.Status != CheckoutRequestStatus.Completed &&
                            r.ExpiresAtUtc <= now &&
                            (r.Status != CheckoutRequestStatus.InProgress || r.LeaseExpiresAtUtc <= now))
                        .ExecuteUpdateAsync(
                            s => s
                                .SetProperty(r => r.RequestHash, requestHash)
                                .SetProperty(r => r.Status, CheckoutRequestStatus.InProgress)
                                .SetProperty(r => r.ClaimToken, claimToken)
                                .SetProperty(r => r.OrderId, (Guid?)null)
                                .SetProperty(r => r.ResponseStatusCode, (int?)null)
                                .SetProperty(r => r.CompletedAtUtc, (DateTimeOffset?)null)
                                .SetProperty(r => r.LastAttemptAtUtc, now)
                                .SetProperty(r => r.LeaseExpiresAtUtc, newLease)
                                .SetProperty(r => r.ExpiresAtUtc, newRetention),
                            cancellationToken);

                    if (reclaimedRows == 1)
                    {
                        return (new ExecutionClaim(existing.Id, claimToken, requestHash), null);
                    }

                    var currentAfterReclaimRace = await _dbContext.CheckoutRequests
                        .AsNoTracking()
                        .SingleOrDefaultAsync(
                            r => r.StoreId == storeId && r.CustomerId == customerId && r.IdempotencyKey == normalizedKey,
                            cancellationToken);

                    if (currentAfterReclaimRace is null)
                    {
                        if (attempt < MaxAcquisitionAttempts)
                        {
                            continue;
                        }

                        return (null, new CheckoutResult(CheckoutOutcomeStatus.ConcurrentInFlight, null, "Duplicate checkout in flight."));
                    }

                    existing = currentAfterReclaimRace;
                }

                // Active generation (or lost reclaim race): classify existing row
                var (classifiedClaim, classifiedResult) = await ClassifyOrRecoverExistingAsync(
                    existing,
                    storeId,
                    customerId,
                    normalizedKey,
                    command,
                    cartSignature,
                    requestHash,
                    claimToken,
                    now,
                    cancellationToken);

                if (classifiedClaim is not null || classifiedResult is not null)
                {
                    return (classifiedClaim, classifiedResult);
                }

                // Row was deleted concurrently during recovery race -> retry acquisition if attempts remain
                if (attempt < MaxAcquisitionAttempts)
                {
                    continue;
                }

                return (null, new CheckoutResult(
                    CheckoutOutcomeStatus.ConcurrentInFlight,
                    null,
                    "A checkout request with this Idempotency-Key is currently being recovered or completed."));
            }
        }

        return (null, new CheckoutResult(CheckoutOutcomeStatus.ConcurrentInFlight, null, "Duplicate checkout in flight."));
    }

    private async Task<(ExecutionClaim? Claim, CheckoutResult? Result)> ClassifyOrRecoverExistingAsync(
        CheckoutRequest existing,
        Guid storeId,
        Guid customerId,
        string normalizedKey,
        CheckoutCommand command,
        string cartSignature,
        string requestHash,
        Guid newClaimToken,
        DateTimeOffset now,
        CancellationToken cancellationToken)
    {
        var effectiveHash = requestHash;
        OrderDto? completedOrder = null;
        if (string.IsNullOrEmpty(cartSignature) && existing.Status == CheckoutRequestStatus.Completed && existing.OrderId.HasValue)
        {
            completedOrder = await LoadOrderDtoAsync(_dbContext, storeId, existing.OrderId.Value, cancellationToken);
            if (completedOrder is not null)
            {
                var orderCartSignature = string.Join(",", completedOrder.Items.OrderBy(i => i.ProductId).ThenBy(i => i.VariantId).Select(i => i.VariantId.HasValue ? $"{i.ProductId}:{i.VariantId.Value}:{i.Quantity}" : $"{i.ProductId}:{i.Quantity}"));
                effectiveHash = ComputeRequestHash(storeId, customerId, command, orderCartSignature);
            }
        }

        if (!string.Equals(existing.RequestHash, effectiveHash, StringComparison.Ordinal))
        {
            return (null, new CheckoutResult(
                CheckoutOutcomeStatus.PayloadMismatch,
                null,
                "Idempotency-Key was already used with a different checkout payload."));
        }

        if (existing.Status == CheckoutRequestStatus.Completed && existing.OrderId.HasValue)
        {
            var replayedOrder = completedOrder ?? await LoadOrderDtoAsync(_dbContext, storeId, existing.OrderId.Value, cancellationToken);
            if (replayedOrder is not null)
            {
                return (null, new CheckoutResult(CheckoutOutcomeStatus.Replayed, replayedOrder));
            }
        }

        if (existing.Status == CheckoutRequestStatus.InProgress && existing.LeaseExpiresAtUtc > now)
        {
            return (null, new CheckoutResult(
                CheckoutOutcomeStatus.ConcurrentInFlight,
                null,
                "A checkout request with this Idempotency-Key is currently in progress."));
        }

        // Stale InProgress lease expired OR previous Failed attempt within retention: attempt conditional Lease Recovery
        var newLease = now.Add(CheckoutRequest.DefaultLeaseDuration);
        var minProtectedRetention = newLease.Add(CheckoutRequest.LeaseRecoveryRetentionGrace);
        var recoveredRetention = existing.ExpiresAtUtc >= minProtectedRetention ? existing.ExpiresAtUtc : minProtectedRetention;

        var recoveredRows = await _dbContext.CheckoutRequests
            .Where(r =>
                r.Id == existing.Id &&
                r.StoreId == storeId &&
                r.ClaimToken == existing.ClaimToken &&
                ((r.Status == CheckoutRequestStatus.InProgress && r.LeaseExpiresAtUtc <= now) ||
                 r.Status == CheckoutRequestStatus.Failed))
            .ExecuteUpdateAsync(
                s => s
                    .SetProperty(r => r.Status, CheckoutRequestStatus.InProgress)
                    .SetProperty(r => r.ClaimToken, newClaimToken)
                    .SetProperty(r => r.LastAttemptAtUtc, now)
                    .SetProperty(r => r.LeaseExpiresAtUtc, newLease)
                    .SetProperty(r => r.ExpiresAtUtc, recoveredRetention),
                cancellationToken);

        if (recoveredRows == 1)
        {
            return (new ExecutionClaim(existing.Id, newClaimToken, requestHash), null);
        }

        // Zero-row recovery race: re-read current state and classify (may be Replay if winner just completed)
        var afterRace = await _dbContext.CheckoutRequests
            .AsNoTracking()
            .SingleOrDefaultAsync(
                r => r.StoreId == storeId && r.CustomerId == customerId && r.IdempotencyKey == normalizedKey,
                cancellationToken);

        if (afterRace is null)
        {
            return (null, null); // Deleted by cleanup; caller may retry acquisition
        }

        if (afterRace.Status == CheckoutRequestStatus.Completed && afterRace.OrderId.HasValue)
        {
            var winnerOrder = await LoadOrderDtoAsync(_dbContext, storeId, afterRace.OrderId.Value, cancellationToken);
            if (winnerOrder is not null)
            {
                var winnerHash = string.IsNullOrEmpty(cartSignature)
                    ? ComputeRequestHash(storeId, customerId, command, string.Join(",", winnerOrder.Items.OrderBy(i => i.ProductId).ThenBy(i => i.VariantId).Select(i => i.VariantId.HasValue ? $"{i.ProductId}:{i.VariantId.Value}:{i.Quantity}" : $"{i.ProductId}:{i.Quantity}")))
                    : requestHash;

                if (!string.Equals(afterRace.RequestHash, winnerHash, StringComparison.Ordinal))
                {
                    return (null, new CheckoutResult(
                        CheckoutOutcomeStatus.PayloadMismatch,
                        null,
                        "Idempotency-Key was already used with a different checkout payload."));
                }

                return (null, new CheckoutResult(CheckoutOutcomeStatus.Replayed, winnerOrder));
            }
        }

        return (null, new CheckoutResult(
            CheckoutOutcomeStatus.ConcurrentInFlight,
            null,
            "A checkout request with this Idempotency-Key is currently being recovered or completed."));
    }

    private async Task TryMarkClaimFailedInNewScopeIfOwnedAsync(
        Guid storeId,
        Guid claimId,
        Guid claimToken,
        int statusCode,
        CancellationToken cancellationToken)
    {
        try
        {
            await using var scope = _scopeFactory.CreateAsyncScope();
            var freshDb = scope.ServiceProvider.GetRequiredService<RetailFlowDbContext>();
            await freshDb.CheckoutRequests
                .Where(r => r.Id == claimId && r.StoreId == storeId && r.ClaimToken == claimToken && r.Status == CheckoutRequestStatus.InProgress)
                .ExecuteUpdateAsync(
                    s => s
                        .SetProperty(r => r.Status, CheckoutRequestStatus.Failed)
                        .SetProperty(r => r.ResponseStatusCode, statusCode),
                    cancellationToken);
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Best-effort claim failure update failed for ClaimId={ClaimId}.", claimId);
        }
    }
}
