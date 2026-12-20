using System.Data;
using System.Security.Cryptography;
using System.Text;

using Microsoft.Data.SqlClient;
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
public sealed class CheckoutService : ICheckoutService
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
                await TryMarkClaimFailedInNewScopeIfOwnedAsync(activeClaim.ClaimId, activeClaim.ClaimToken, 422, cancellationToken);
                return new CheckoutResult(CheckoutOutcomeStatus.BusinessRuleFailed, null, "Cart is empty.");
            }

            var store = await _dbContext.Stores
                .AsNoTracking()
                .Include(s => s.Settings)
                .ThenInclude(ss => ss!.Currency)
                .SingleOrDefaultAsync(s => s.Id == storeId, cancellationToken);

            if (store?.Settings?.Currency is null || !store.IsPubliclyAccessible)
            {
                await TryMarkClaimFailedInNewScopeIfOwnedAsync(activeClaim.ClaimId, activeClaim.ClaimToken, 422, cancellationToken);
                return new CheckoutResult(CheckoutOutcomeStatus.BusinessRuleFailed, null, "Store is not active.");
            }

            decimal deliveryFee = 0m;
            string? zoneName = null;
            if (command.FulfillmentMode == FulfillmentMode.Delivery)
            {
                if (!command.DeliveryZoneId.HasValue)
                {
                    await TryMarkClaimFailedInNewScopeIfOwnedAsync(activeClaim.ClaimId, activeClaim.ClaimToken, 400, cancellationToken);
                    return new CheckoutResult(CheckoutOutcomeStatus.ValidationFailed, null, "DeliveryZoneId is required.");
                }

                var zone = await _dbContext.DeliveryZones
                    .AsNoTracking()
                    .SingleOrDefaultAsync(
                        z => z.Id == command.DeliveryZoneId.Value && z.StoreId == storeId && z.IsEnabled,
                        cancellationToken);

                if (zone is null)
                {
                    await TryMarkClaimFailedInNewScopeIfOwnedAsync(activeClaim.ClaimId, activeClaim.ClaimToken, 422, cancellationToken);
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
                    await TryMarkClaimFailedInNewScopeIfOwnedAsync(activeClaim.ClaimId, activeClaim.ClaimToken, 422, cancellationToken);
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
                        await TryMarkClaimFailedInNewScopeIfOwnedAsync(activeClaim.ClaimId, activeClaim.ClaimToken, 422, cancellationToken);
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
                        await TryMarkClaimFailedInNewScopeIfOwnedAsync(activeClaim.ClaimId, activeClaim.ClaimToken, 422, cancellationToken);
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

                    await TryMarkClaimFailedInNewScopeIfOwnedAsync(activeClaim.ClaimId, activeClaim.ClaimToken, 422, cancellationToken);
                    return new CheckoutResult(
                        CheckoutOutcomeStatus.BusinessRuleFailed,
                        null,
                        "Checkout could not be completed because order preconditions or item availability were not satisfied.");
                }
            }

            if (command.CustomerPhone is not null && command.CustomerPhone.Trim().Length > 24)
            {
                await TryMarkClaimFailedInNewScopeIfOwnedAsync(activeClaim.ClaimId, activeClaim.ClaimToken, 400, cancellationToken);
                return new CheckoutResult(CheckoutOutcomeStatus.ValidationFailed, null, "CustomerPhone cannot exceed 24 characters.");
            }

            if (command.DeliveryAddress is not null && command.DeliveryAddress.Trim().Length > 500)
            {
                await TryMarkClaimFailedInNewScopeIfOwnedAsync(activeClaim.ClaimId, activeClaim.ClaimToken, 400, cancellationToken);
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

                await TryMarkClaimFailedInNewScopeIfOwnedAsync(activeClaim.ClaimId, activeClaim.ClaimToken, 422, cancellationToken);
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
                    await TryMarkClaimFailedInNewScopeIfOwnedAsync(activeClaim.ClaimId, activeClaim.ClaimToken, 409, cancellationToken);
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
                await TryMarkClaimFailedInNewScopeIfOwnedAsync(activeClaim.ClaimId, activeClaim.ClaimToken, 500, CancellationToken.None);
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
                await TryMarkClaimFailedInNewScopeIfOwnedAsync(activeClaim.ClaimId, activeClaim.ClaimToken, 500, CancellationToken.None);
            }
            throw;
        }
    }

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
                .Where(r => r.Id == claimId && r.ClaimToken == claimToken && r.Status == CheckoutRequestStatus.InProgress)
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

    private async Task<ReconciliationResult> ReconcileInNewScopeAsync(
        Guid storeId,
        Guid claimId)
    {
        try
        {
            using var cts = new CancellationTokenSource(ReconciliationTimeout);
            await using var scope = _scopeFactory.CreateAsyncScope();
            var freshDb = scope.ServiceProvider.GetRequiredService<RetailFlowDbContext>();

            var freshClaim = await freshDb.CheckoutRequests
                .AsNoTracking()
                .SingleOrDefaultAsync(r => r.Id == claimId, cts.Token);

            if (freshClaim is null)
            {
                return new ReconciliationResult(ReconciliationStatus.NotCompleted, null);
            }

            if (freshClaim.Status == CheckoutRequestStatus.Completed && freshClaim.OrderId.HasValue)
            {
                var order = await LoadOrderDtoAsync(freshDb, storeId, freshClaim.OrderId.Value, cts.Token);
                if (order is not null)
                {
                    return new ReconciliationResult(ReconciliationStatus.Completed, order);
                }
            }

            if (freshClaim.Status == CheckoutRequestStatus.InProgress)
            {
                return new ReconciliationResult(ReconciliationStatus.StillInProgress, null);
            }

            return new ReconciliationResult(ReconciliationStatus.NotCompleted, null);
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Read-After-Error reconciliation failed for ClaimId={ClaimId}.", claimId);
            return new ReconciliationResult(ReconciliationStatus.Inconclusive, null);
        }
    }

    private static async Task<OrderDto?> LoadOrderDtoAsync(
        RetailFlowDbContext db,
        Guid storeId,
        Guid orderId,
        CancellationToken cancellationToken)
    {
        var order = await db.Orders
            .AsNoTracking()
            .Include(o => o.Items)
            .SingleOrDefaultAsync(o => o.StoreId == storeId && o.Id == orderId, cancellationToken);

        return order is null ? null : OrderService.Map(order);
    }

    private static string ComputeRequestHash(
        Guid storeId,
        Guid customerId,
        CheckoutCommand command,
        string cartSignature)
    {
        var canonical = $"{storeId:N}|{customerId:N}|{(int)command.FulfillmentMode}|{command.DeliveryZoneId:N}|{command.DeliveryAddress?.Trim()}|{command.CustomerPhone?.Trim()}|{cartSignature}";
        var bytes = SHA256.HashData(Encoding.UTF8.GetBytes(canonical));
        return Convert.ToHexString(bytes);
    }

    private static bool IsCheckoutRequestUniqueViolation(DbUpdateException ex, CheckoutRequest pendingClaim)
    {
        if (ex.InnerException is not SqlException sqlEx || sqlEx.Number is not (2601 or 2627))
        {
            return false;
        }

        if (ex.Entries.Count != 1 || !ReferenceEquals(ex.Entries[0].Entity, pendingClaim))
        {
            return false;
        }

        return sqlEx.Message.Contains(
            "UX_CheckoutRequests_StoreId_CustomerId_IdempotencyKey",
            StringComparison.OrdinalIgnoreCase);
    }
}
