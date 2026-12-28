using System.Data;

using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

using RetailFlow.Application.Orders;
using RetailFlow.Domain.Catalog;
using RetailFlow.Domain.Inventory;
using RetailFlow.Domain.Orders;
using RetailFlow.Infrastructure.Inventory;
using RetailFlow.Infrastructure.Persistence;

namespace RetailFlow.Infrastructure.Orders;

internal interface ICheckoutFinalizationHook
{
    Task OnBeforeFinalizationAsync(Guid claimId, Guid claimToken, CancellationToken cancellationToken);
}

/// <summary>
/// Implements atomic Checkout Idempotency per ADR-005 (Amended for AUD-004),
/// separating short Processing Lease (60s) from 24h Completed Retention,
/// Atomic Reclaim for expired generations, ExecutionClaim persisted identity continuity,
/// and bounded independent-context Commit reconciliation.
/// </summary>
public sealed partial class CheckoutService : ICheckoutService
{
    private const int MaxAcquisitionAttempts = 2;
    private static readonly TimeSpan ReconciliationTimeout = TimeSpan.FromSeconds(5);

    private readonly RetailFlowDbContext _dbContext;
    private readonly IServiceScopeFactory _scopeFactory;
    private readonly TimeProvider _timeProvider;
    private readonly ILogger<CheckoutService> _logger;
    private readonly ICheckoutFinalizationHook? _finalizationHook;

    private readonly record struct ExecutionClaim(Guid ClaimId, Guid ClaimToken, string RequestHash);

    private enum ReconciliationStatus
    {
        Completed = 1,
        StillInProgress = 2,
        NotCompleted = 3,
        Inconclusive = 4
    }

    private readonly record struct ReconciliationResult(ReconciliationStatus Status, OrderDto? Order);

    public CheckoutService(
        RetailFlowDbContext dbContext,
        IServiceScopeFactory scopeFactory,
        ILogger<CheckoutService> logger,
        TimeProvider? timeProvider = null)
        : this(dbContext, scopeFactory, logger, timeProvider, null)
    {
    }

    internal CheckoutService(
        RetailFlowDbContext dbContext,
        IServiceScopeFactory scopeFactory,
        ILogger<CheckoutService> logger,
        TimeProvider? timeProvider,
        ICheckoutFinalizationHook? finalizationHook)
    {
        _dbContext = dbContext;
        _scopeFactory = scopeFactory;
        _logger = logger;
        _timeProvider = timeProvider ?? TimeProvider.System;
        _finalizationHook = finalizationHook;
    }

    public async Task<CheckoutResult> CheckoutAsync(
        Guid storeId,
        Guid customerId,
        string idempotencyKey,
        CheckoutCommand command,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);

        if (string.IsNullOrWhiteSpace(idempotencyKey) || idempotencyKey.Trim().Length > 128)
        {
            return new CheckoutResult(
                CheckoutOutcomeStatus.ValidationFailed,
                null,
                "Idempotency-Key header is required and must be at most 128 characters.");
        }

        var normalizedKey = idempotencyKey.Trim();
        var now = _timeProvider.GetUtcNow();

        var cart = await _dbContext.Carts
            .Include(c => c.Items)
            .SingleOrDefaultAsync(c => c.StoreId == storeId && c.CustomerId == customerId, cancellationToken);

        var cartSignature = cart is null || cart.Items.Count == 0
            ? string.Empty
            : string.Join(",", cart.Items.OrderBy(i => i.ProductId).ThenBy(i => i.VariantId).Select(i => i.VariantId.HasValue ? $"{i.ProductId}:{i.VariantId.Value}:{i.Quantity}" : $"{i.ProductId}:{i.Quantity}"));

        var requestHash = ComputeRequestHash(storeId, customerId, command, cartSignature);

        // Step 0: Check durable completion identity on Orders BEFORE consulting/reclaiming transient CheckoutRequests.
        // Ensures completed orders remain replayable for their full lifetime even after CheckoutRequest cleanup.
        var durableResult = await TryReplayDurableOrderAsync(
            storeId,
            customerId,
            normalizedKey,
            command,
            cartSignature,
            requestHash,
            cancellationToken);
        if (durableResult is not null)
        {
            return durableResult;
        }

        // Step 1: Bounded idempotency key acquisition, replay classification, Lease recovery, or Atomic Reclaim
        var (acquiredClaim, immediateResult) = await AcquireOrClassifyAsync(
            storeId,
            customerId,
            normalizedKey,
            command,
            cartSignature,
            requestHash,
            now,
            cancellationToken);

        if (immediateResult is not null)
        {
            return immediateResult;
        }

        var activeClaim = acquiredClaim!.Value;

        // Step 2: Prepare domain mutations before transaction, then execute single atomic transaction
        // (Touch Cart & SaveChangesAsync #1 -> Add Order / RemoveRange CartItems & SaveChangesAsync #2 -> Fenced CheckoutRequest completion -> CommitAsync).
        var txStarted = false;
        var commitAttempted = false;
        var commitConfirmed = false;
        var rollbackAttempted = false;
        var rollbackConfirmed = false;
        var leaseLost = false;
        var transactionCleanupUnconfirmed = false;
        try
        {
            if (cart is null || cart.Items.Count == 0)
            {
                await TryMarkClaimFailedInNewScopeIfOwnedAsync(storeId, activeClaim.ClaimId, activeClaim.ClaimToken, 422, cancellationToken);
                return new CheckoutResult(CheckoutOutcomeStatus.BusinessRuleFailed, null, "Cart is empty.");
            }

            var store = await _dbContext.Stores
                .AsNoTracking()
                .Include(s => s.Settings)
                .ThenInclude(ss => ss!.Currency)
                .SingleOrDefaultAsync(s => s.Id == storeId, cancellationToken);

            if (store?.Settings?.Currency is null || !store.IsPubliclyAccessible)
            {
                await TryMarkClaimFailedInNewScopeIfOwnedAsync(storeId, activeClaim.ClaimId, activeClaim.ClaimToken, 422, cancellationToken);
                return new CheckoutResult(CheckoutOutcomeStatus.BusinessRuleFailed, null, "Store is not active.");
            }

            decimal deliveryFee = 0m;
            string? zoneName = null;
            if (command.FulfillmentMode == FulfillmentMode.Delivery)
            {
                if (!command.DeliveryZoneId.HasValue)
                {
                    await TryMarkClaimFailedInNewScopeIfOwnedAsync(storeId, activeClaim.ClaimId, activeClaim.ClaimToken, 400, cancellationToken);
                    return new CheckoutResult(CheckoutOutcomeStatus.ValidationFailed, null, "DeliveryZoneId is required.");
                }

                var zone = await _dbContext.DeliveryZones
                    .AsNoTracking()
                    .SingleOrDefaultAsync(
                        z => z.Id == command.DeliveryZoneId.Value && z.StoreId == storeId && z.IsEnabled,
                        cancellationToken);

                if (zone is null)
                {
                    await TryMarkClaimFailedInNewScopeIfOwnedAsync(storeId, activeClaim.ClaimId, activeClaim.ClaimToken, 422, cancellationToken);
                    return new CheckoutResult(CheckoutOutcomeStatus.BusinessRuleFailed, null, "Selected delivery zone is unavailable.");
                }

                deliveryFee = zone.FlatFee;
                zoneName = zone.Name;
            }

            var productIds = cart.Items.Select(i => i.ProductId).Distinct().ToList();
            var products = await _dbContext.Products
                .Include(p => p.InventoryItems)
                .Include(p => p.Category)
                .Where(p => p.StoreId == storeId && productIds.Contains(p.Id))
                .ToDictionaryAsync(p => p.Id, cancellationToken);

            var variantIds = cart.Items
                .Where(i => i.VariantId.HasValue)
                .Select(i => i.VariantId!.Value)
                .Distinct()
                .ToList();

            var variants = variantIds.Count == 0
                ? new Dictionary<Guid, RetailFlow.Domain.Catalog.ProductVariant>()
                : await _dbContext.ProductVariants
                    .Include(v => v.InventoryItem)
                    .Where(v => v.StoreId == storeId && variantIds.Contains(v.Id))
                    .ToDictionaryAsync(v => v.Id, cancellationToken);

            var orderId = Guid.NewGuid();
            var orderItems = new List<OrderItem>(cart.Items.Count);
            var inventoryTargets = new List<(Guid ProductId, Guid? VariantId)>(cart.Items.Count);
            foreach (var cartItem in cart.Items)
            {
                if (!products.TryGetValue(cartItem.ProductId, out var product) ||
                    product.Status != ProductStatus.Published ||
                    product.Category is null ||
                    !product.Category.IsActive)
                {
                    await TryMarkClaimFailedInNewScopeIfOwnedAsync(storeId, activeClaim.ClaimId, activeClaim.ClaimToken, 422, cancellationToken);
                    return new CheckoutResult(
                        CheckoutOutcomeStatus.BusinessRuleFailed,
                        null,
                        "One or more items in your cart are unavailable. Please review your cart and retry.");
                }

                RetailFlow.Domain.Inventory.InventoryItem? targetInventory;
                decimal unitPrice;
                string? skuSnapshot;
                string? variantSummary = null;

                if (product.HasVariants)
                {
                    if (!cartItem.VariantId.HasValue ||
                        !variants.TryGetValue(cartItem.VariantId.Value, out var variant) ||
                        variant.ProductId != product.Id ||
                        !variant.IsActive ||
                        variant.InventoryItem is null)
                    {
                        await TryMarkClaimFailedInNewScopeIfOwnedAsync(storeId, activeClaim.ClaimId, activeClaim.ClaimToken, 422, cancellationToken);
                        return new CheckoutResult(
                            CheckoutOutcomeStatus.BusinessRuleFailed,
                            null,
                            "One or more selected product variants in your cart are unavailable. Please review your cart and retry.");
                    }

                    targetInventory = variant.InventoryItem;
                    unitPrice = variant.ResolveEffectivePrice(product.Price);
                    skuSnapshot = variant.Sku ?? product.Sku;
                    variantSummary = variant.OptionSummary;
                }
                else
                {
                    targetInventory = product.InventoryItems.FirstOrDefault(i => i.VariantId == null);
                    if (cartItem.VariantId.HasValue || targetInventory is null)
                    {
                        await TryMarkClaimFailedInNewScopeIfOwnedAsync(storeId, activeClaim.ClaimId, activeClaim.ClaimToken, 422, cancellationToken);
                        return new CheckoutResult(
                            CheckoutOutcomeStatus.BusinessRuleFailed,
                            null,
                            "One or more items in your cart are unavailable. Please review your cart and retry.");
                    }

                    unitPrice = product.Price;
                    skuSnapshot = product.Sku;
                }

                inventoryTargets.Add((product.Id, targetInventory.VariantId));

                try
                {
                    targetInventory.Reserve(cartItem.Quantity);
                    orderItems.Add(OrderItem.Create(
                        Guid.NewGuid(),
                        storeId,
                        orderId,
                        product.Id,
                        product.Name,
                        skuSnapshot,
                        unitPrice,
                        cartItem.Quantity,
                        store.Settings.Currency,
                        cartItem.VariantId,
                        variantSummary));
                }
                catch (Exception ex) when (ex is InvalidOperationException or ArgumentException)
                {
                    _logger.LogWarning(
                        ex,
                        "Checkout domain rule rejected before transaction for StoreId={StoreId} ClaimId={ClaimId}.",
                        storeId,
                        activeClaim.ClaimId);

                    await TryMarkClaimFailedInNewScopeIfOwnedAsync(storeId, activeClaim.ClaimId, activeClaim.ClaimToken, 422, cancellationToken);
                    return new CheckoutResult(
                        CheckoutOutcomeStatus.BusinessRuleFailed,
                        null,
                        "Checkout could not be completed because order preconditions or item availability were not satisfied.");
                }
            }

            if (command.CustomerPhone is not null && command.CustomerPhone.Trim().Length > 24)
            {
                await TryMarkClaimFailedInNewScopeIfOwnedAsync(storeId, activeClaim.ClaimId, activeClaim.ClaimToken, 400, cancellationToken);
                return new CheckoutResult(CheckoutOutcomeStatus.ValidationFailed, null, "CustomerPhone cannot exceed 24 characters.");
            }

            if (command.DeliveryAddress is not null && command.DeliveryAddress.Trim().Length > 500)
            {
                await TryMarkClaimFailedInNewScopeIfOwnedAsync(storeId, activeClaim.ClaimId, activeClaim.ClaimToken, 400, cancellationToken);
                return new CheckoutResult(CheckoutOutcomeStatus.ValidationFailed, null, "DeliveryAddress cannot exceed 500 characters.");
            }

            Order order;
            try
            {
                var orderNumber = $"RF-{now:yyyyMMdd}-{orderId.ToString("N")[..8].ToUpperInvariant()}";
                order = Order.Create(
                    orderId,
                    store,
                    store.Settings,
                    store.Settings.Currency,
                    customerId,
                    orderNumber,
                    command.FulfillmentMode,
                    orderItems,
                    deliveryFee,
                    command.DeliveryZoneId,
                    zoneName,
                    command.DeliveryAddress,
                    now,
                    command.CustomerPhone,
                    normalizedKey,
                    requestHash);
            }
            catch (Exception ex) when (ex is InvalidOperationException or ArgumentException)
            {
                _logger.LogWarning(
                    ex,
                    "Checkout order creation rejected before transaction for StoreId={StoreId} ClaimId={ClaimId}.",
                    storeId,
                    activeClaim.ClaimId);

                await TryMarkClaimFailedInNewScopeIfOwnedAsync(storeId, activeClaim.ClaimId, activeClaim.ClaimToken, 422, cancellationToken);
                return new CheckoutResult(
                    CheckoutOutcomeStatus.BusinessRuleFailed,
                    null,
                    "Checkout could not be completed because order preconditions or item availability were not satisfied.");
            }

            if (_finalizationHook is not null)
            {
                await _finalizationHook.OnBeforeFinalizationAsync(activeClaim.ClaimId, activeClaim.ClaimToken, cancellationToken);
            }

            var tx = await _dbContext.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted, cancellationToken);
            txStarted = true;
            _logger.LogInformation(
                "Checkout transaction started for StoreId={StoreId} ClaimId={ClaimId}.",
                storeId,
                activeClaim.ClaimId);

            Exception? primaryTxException = null;
            try
            {
                await InventoryCountLockGuard.AcquireLocksAndEnsureNoActiveCountLockAsync(
                    _dbContext,
                    storeId,
                    inventoryTargets,
                    _timeProvider.GetUtcNow(),
                    cancellationToken);

                // Persist Cart parent mutation first so SQL Server acquires the Cart U/X lock and advances RowVersion
                // before Order insertion and CartItem deletion.
                cart.Touch(_timeProvider.GetUtcNow());
                _dbContext.Entry(cart).Property(c => c.UpdatedAtUtc).IsModified = true;
                await _dbContext.SaveChangesAsync(cancellationToken);

                _dbContext.Orders.Add(order);
                new Notifications.MerchantNotificationOutboxWriter(_dbContext).EnqueueOrderPlaced(
                    storeId,
                    order.Id,
                    order.OrderNumber,
                    order.Total,
                    order.CurrencyCode,
                    now);
                _dbContext.CartItems.RemoveRange(cart.Items);
                await _dbContext.SaveChangesAsync(cancellationToken);

                var completionNow = _timeProvider.GetUtcNow();
                var completedRetention = completionNow.Add(CheckoutRequest.DefaultRetentionDuration);
                var fencedRows = await _dbContext.CheckoutRequests
                    .Where(r =>
                        r.Id == activeClaim.ClaimId &&
                        r.StoreId == storeId &&
                        r.ClaimToken == activeClaim.ClaimToken &&
                        r.Status == CheckoutRequestStatus.InProgress &&
                        r.LeaseExpiresAtUtc > completionNow)
                    .ExecuteUpdateAsync(
                        s => s
                            .SetProperty(r => r.OrderId, order.Id)
                            .SetProperty(r => r.ResponseStatusCode, 201)
                            .SetProperty(r => r.Status, CheckoutRequestStatus.Completed)
                            .SetProperty(r => r.CompletedAtUtc, completionNow)
                            .SetProperty(r => r.ExpiresAtUtc, completedRetention),
                        cancellationToken);

                _logger.LogInformation(
                    "Checkout finalization fence executed for StoreId={StoreId} ClaimId={ClaimId} RowsAffected={RowsAffected}.",
                    storeId,
                    activeClaim.ClaimId,
                    fencedRows);

                if (fencedRows == 1)
                {
                    commitAttempted = true;
                    await tx.CommitAsync(cancellationToken);
                    commitConfirmed = true;
                }
                else if (fencedRows == 0)
                {
                    leaseLost = true;
                    rollbackAttempted = true;
                    await tx.RollbackAsync(CancellationToken.None);
                    rollbackConfirmed = true;
                }
                else
                {
                    throw new InvalidOperationException(
                        $"Checkout finalization affected an unexpected number of rows ({fencedRows}) for ClaimId={activeClaim.ClaimId}.");
                }
            }
            catch (Exception ex)
            {
                if (!commitAttempted && !rollbackAttempted)
                {
                    rollbackAttempted = true;
                    try
                    {
                        await tx.RollbackAsync(CancellationToken.None);
                        rollbackConfirmed = true;
                    }
                    catch (Exception rollbackEx)
                    {
                        rollbackConfirmed = false;
                        _logger.LogError(
                            rollbackEx,
                            "Checkout explicit rollback failed for StoreId={StoreId} ClaimId={ClaimId} after {OriginalExceptionType}.",
                            storeId,
                            activeClaim.ClaimId,
                            ex.GetType().Name);
                        primaryTxException = new AggregateException(
                            "Checkout transaction failed and explicit rollback also failed.",
                            ex,
                            rollbackEx);
                        throw primaryTxException;
                    }
                }

                primaryTxException = ex;
                throw;
            }
            finally
            {
                try
                {
                    await tx.DisposeAsync();
                }
                catch (Exception disposeEx)
                {
                    if (primaryTxException is not null)
                    {
                        _logger.LogError(
                            disposeEx,
                            "Checkout transaction disposal failed for StoreId={StoreId} ClaimId={ClaimId} after {PrimaryExceptionType}.",
                            storeId,
                            activeClaim.ClaimId,
                            primaryTxException.GetType().Name);
                        primaryTxException.Data["TransactionDisposeException"] = disposeEx.ToString();
                    }
                    else
                    {
                        _logger.LogError(
                            disposeEx,
                            "Checkout transaction disposal failed for StoreId={StoreId} ClaimId={ClaimId}.",
                            storeId,
                            activeClaim.ClaimId);
                    }

                    try
                    {
                        await _dbContext.Database.CloseConnectionAsync();
                    }
                    catch (Exception closeEx)
                    {
                        _logger.LogError(
                            closeEx,
                            "Checkout fallback connection close failed for StoreId={StoreId} ClaimId={ClaimId} after transaction disposal failure.",
                            storeId,
                            activeClaim.ClaimId);
                        var targetException = primaryTxException ?? disposeEx;
                        targetException.Data["TransactionCloseException"] = closeEx.ToString();
                    }

                    transactionCleanupUnconfirmed =
                        _dbContext.Database.CurrentTransaction is not null ||
                        _dbContext.Database.GetDbConnection().State != ConnectionState.Closed;

                    if (primaryTxException is null)
                    {
                        throw;
                    }
                }
            }

            if (commitConfirmed)
            {
                return new CheckoutResult(CheckoutOutcomeStatus.Created, OrderService.Map(order));
            }

            // Lease lost (fencedRows == 0) and explicit rollback confirmed after transaction disposal: reconcile in a fresh scope.
            var leaseLostReconciled = await ReconcileInNewScopeAsync(storeId, activeClaim.ClaimId);
            if (leaseLostReconciled.Status == ReconciliationStatus.Completed && leaseLostReconciled.Order is not null)
            {
                return new CheckoutResult(CheckoutOutcomeStatus.Replayed, leaseLostReconciled.Order);
            }

            return new CheckoutResult(
                CheckoutOutcomeStatus.ConcurrentInFlight,
                null,
                "Checkout lease expired or was reclaimed by another request.");
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            if (transactionCleanupUnconfirmed)
            {
                throw;
            }

            // When the caller cancelled the request, still return Replayed if the transaction actually committed;
            // otherwise propagate cancellation without marking an uncertain claim Failed or retrying Order/Inventory.
            var reconciled = await ReconcileInNewScopeAsync(storeId, activeClaim.ClaimId);
            if (reconciled.Status == ReconciliationStatus.Completed && reconciled.Order is not null)
            {
                return new CheckoutResult(CheckoutOutcomeStatus.Replayed, reconciled.Order);
            }

            throw;
        }
        catch (DbUpdateConcurrencyException ex)
        {
            if (transactionCleanupUnconfirmed)
            {
                _logger.LogError(
                    ex,
                    "Checkout transaction cleanup unconfirmed after DbUpdateConcurrencyException for StoreId={StoreId} ClaimId={ClaimId}; skipping reconciliation.",
                    storeId,
                    activeClaim.ClaimId);
                throw;
            }

            var isExpectedBusinessConflict = ex.Entries.Count > 0 &&
                ex.Entries.All(e => e.Entity is InventoryItem or Cart or CartItem);

            var reconciled = await ReconcileInNewScopeAsync(storeId, activeClaim.ClaimId);
            if (reconciled.Status == ReconciliationStatus.Completed && reconciled.Order is not null)
            {
                return new CheckoutResult(CheckoutOutcomeStatus.Replayed, reconciled.Order);
            }

            if (TryResolvePendingOutcome(txStarted, commitAttempted, leaseLost, rollbackConfirmed, reconciled, out var pendingResult))
            {
                return pendingResult;
            }

            if (isExpectedBusinessConflict)
            {
                _logger.LogWarning(
                    ex,
                    "Checkout concurrency conflict for StoreId={StoreId} ClaimId={ClaimId}.",
                    storeId,
                    activeClaim.ClaimId);

                if (CanMarkClaimFailed(txStarted, commitAttempted, rollbackConfirmed))
                {
                    await TryMarkClaimFailedInNewScopeIfOwnedAsync(storeId, activeClaim.ClaimId, activeClaim.ClaimToken, 409, cancellationToken);
                }

                return new CheckoutResult(
                    CheckoutOutcomeStatus.ConcurrencyConflict,
                    null,
                    "Checkout could not be completed because item availability or cart state changed concurrently. Please review your cart and retry.");
            }

            _logger.LogError(
                ex,
                "Unexpected DbUpdateConcurrencyException during checkout for StoreId={StoreId} ClaimId={ClaimId}.",
                storeId,
                activeClaim.ClaimId);

            if (CanMarkClaimFailed(txStarted, commitAttempted, rollbackConfirmed))
            {
                await TryMarkClaimFailedInNewScopeIfOwnedAsync(storeId, activeClaim.ClaimId, activeClaim.ClaimToken, 500, CancellationToken.None);
            }
            throw;
        }
        catch (Exception ex)
        {
            _logger.LogError(
                ex,
                "Unexpected persistence or system failure during checkout for StoreId={StoreId} ClaimId={ClaimId}.",
                storeId,
                activeClaim.ClaimId);

            if (transactionCleanupUnconfirmed)
            {
                throw;
            }

            var reconciled = await ReconcileInNewScopeAsync(storeId, activeClaim.ClaimId);
            if (reconciled.Status == ReconciliationStatus.Completed && reconciled.Order is not null)
            {
                return new CheckoutResult(CheckoutOutcomeStatus.Replayed, reconciled.Order);
            }

            if (TryResolvePendingOutcome(txStarted, commitAttempted, leaseLost, rollbackConfirmed, reconciled, out var pendingResult))
            {
                return pendingResult;
            }

            if (CanMarkClaimFailed(txStarted, commitAttempted, rollbackConfirmed))
            {
                await TryMarkClaimFailedInNewScopeIfOwnedAsync(storeId, activeClaim.ClaimId, activeClaim.ClaimToken, 500, CancellationToken.None);
            }
            throw;
        }
    }
}
