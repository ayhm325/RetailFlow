using System.Security.Cryptography;
using System.Text;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using RetailFlow.Application.Catalog;
using RetailFlow.Application.Common;
using RetailFlow.Application.Returns;
using RetailFlow.Domain.Finance;
using RetailFlow.Domain.Fulfillment;
using RetailFlow.Domain.Inventory;
using RetailFlow.Domain.Orders;
using RetailFlow.Domain.Returns;
using RetailFlow.Infrastructure.Inventory;
using RetailFlow.Infrastructure.Persistence;

namespace RetailFlow.Infrastructure.Returns;

public sealed class CustomerReturnService : ICustomerReturnService
{
    public const int DefaultPageSize = 20;
    public const int MaxPageSize = 50;

    private readonly RetailFlowDbContext _dbContext;
    private readonly TimeProvider _timeProvider;

    public CustomerReturnService(RetailFlowDbContext dbContext, TimeProvider timeProvider)
    {
        _dbContext = dbContext;
        _timeProvider = timeProvider;
    }

    public async Task<PagedCustomerReturnsResponse> GetReturnsAsync(
        Guid storeId,
        ReturnRequestStatus? status,
        int page,
        int pageSize,
        CancellationToken cancellationToken = default)
    {
        var safePage = Math.Max(1, page);
        var safePageSize = Math.Clamp(pageSize <= 0 ? DefaultPageSize : pageSize, 1, MaxPageSize);

        var query = from r in _dbContext.CustomerReturns.AsNoTracking().Include(x => x.Items)
                    join o in _dbContext.Orders.AsNoTracking() on r.OrderId equals o.Id
                    where r.StoreId == storeId
                    select new { Return = r, o.OrderNumber };

        if (status.HasValue)
        {
            query = query.Where(x => x.Return.Status == status.Value);
        }

        var totalCount = await query.CountAsync(cancellationToken);
        var totalPages = totalCount == 0 ? 0 : (int)Math.Ceiling(totalCount / (double)safePageSize);

        var rows = await query
            .OrderByDescending(x => x.Return.CreatedAtUtc)
            .ThenByDescending(x => x.Return.Id)
            .Skip((safePage - 1) * safePageSize)
            .Take(safePageSize)
            .ToListAsync(cancellationToken);

        var enrichment = await LoadRestockEnrichmentAsync(
            storeId,
            rows.Select(x => x.Return).ToList(),
            cancellationToken);

        return new PagedCustomerReturnsResponse(
            rows.Select(x => Map(x.Return, x.OrderNumber, enrichment)).ToList(),
            totalCount,
            safePage,
            safePageSize,
            totalPages);
    }

    public async Task<CustomerReturnDto?> GetReturnByIdAsync(
        Guid storeId,
        Guid returnId,
        CancellationToken cancellationToken = default)
    {
        var row = await (
            from r in _dbContext.CustomerReturns.AsNoTracking().Include(x => x.Items)
            join o in _dbContext.Orders.AsNoTracking() on r.OrderId equals o.Id
            where r.StoreId == storeId && r.Id == returnId
            select new { Return = r, o.OrderNumber })
            .SingleOrDefaultAsync(cancellationToken);

        if (row is null)
        {
            return null;
        }

        var enrichment = await LoadRestockEnrichmentAsync(storeId, [row.Return], cancellationToken);
        return Map(row.Return, row.OrderNumber, enrichment);
    }

    public async Task<CustomerReturnDto> CreateReturnAsync(
        Guid storeId,
        CreateCustomerReturnCommand command,
        string idempotencyKey,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(command);

        if (string.IsNullOrWhiteSpace(idempotencyKey))
        {
            throw new ArgumentException("Idempotency-Key header is required.", nameof(idempotencyKey));
        }

        var normalizedIdempotencyKey = idempotencyKey.Trim();
        if (normalizedIdempotencyKey.Length > CustomerReturn.MaxIdempotencyKeyLength)
        {
            throw new ArgumentException(
                $"Idempotency-Key header must not exceed {CustomerReturn.MaxIdempotencyKeyLength} characters.",
                nameof(idempotencyKey));
        }

        if (command.Items is null || command.Items.Count == 0)
        {
            throw new InvalidOperationException("At least one item is required for a return request.");
        }

        var requestedByItem = new Dictionary<Guid, int>();
        foreach (var req in command.Items)
        {
            if (req.Quantity <= 0)
            {
                throw new ArgumentOutOfRangeException(nameof(command.Items), "Return quantity must be positive.");
            }
            requestedByItem[req.OrderItemId] = checked(requestedByItem.GetValueOrDefault(req.OrderItemId) + req.Quantity);
        }

        var normalizedReason = command.Reason?.Trim() ?? string.Empty;
        var requestHash = ComputeCreateReturnRequestHash(storeId, command.OrderId, normalizedReason, requestedByItem);

        // Serialize return creation per order. The existing quantity check is a read-then-insert
        // invariant; without a database lock two requests can both observe the same remaining
        // quantity and over-allocate it. SQL Server holds this update lock until commit.
        Microsoft.EntityFrameworkCore.Storage.IDbContextTransaction? transaction = null;
        if (string.Equals(
                _dbContext.Database.ProviderName,
                "Microsoft.EntityFrameworkCore.SqlServer",
                StringComparison.Ordinal))
        {
            transaction = await _dbContext.Database.BeginTransactionAsync(cancellationToken);
        }

        await using var transactionScope = transaction;

        try
        {
            if (transaction is not null)
            {
                await _dbContext.Orders
                    .FromSqlInterpolated($"""
                        SELECT * FROM dbo.Orders WITH (UPDLOCK, HOLDLOCK)
                        WHERE StoreId = {storeId} AND Id = {command.OrderId}
                        """)
                    .AsNoTracking()
                    .SingleOrDefaultAsync(cancellationToken);
            }

            var order = await _dbContext.Orders
                .AsNoTracking()
                .Include(o => o.Items)
                .SingleOrDefaultAsync(o => o.StoreId == storeId && o.Id == command.OrderId, cancellationToken)
                ?? throw new KeyNotFoundException($"Order '{command.OrderId}' was not found in store.");

            // Replay lookup MUST occur before order eligibility and quantity-allocation checks
            // so retries still replay cleanly even after the order's business state changed.
            var existingReturn = await _dbContext.CustomerReturns
                .AsNoTracking()
                .Include(r => r.Items)
                .SingleOrDefaultAsync(
                    r => r.StoreId == storeId
                         && r.OrderId == command.OrderId
                         && r.CreateIdempotencyKey == normalizedIdempotencyKey,
                    cancellationToken);

            if (existingReturn is not null)
            {
                if (!string.Equals(existingReturn.CreateRequestHash, requestHash, StringComparison.Ordinal))
                {
                    throw new IdempotencyPayloadMismatchException(
                        "Idempotency-Key was already used with a different return request payload.");
                }

                if (transaction is not null)
                {
                    await transaction.CommitAsync(cancellationToken);
                }

                var replayEnrichment = await LoadRestockEnrichmentAsync(storeId, [existingReturn], cancellationToken);
                return Map(existingReturn, order.OrderNumber, replayEnrichment);
            }

            if (order.OrderStatus is not (OrderStatus.Confirmed or OrderStatus.Completed))
            {
                throw new InvalidOperationException($"Returns are only eligible for Confirmed or Completed orders (current: '{order.OrderStatus}').");
            }

            if (order.FulfillmentStatus is not (FulfillmentStatus.Delivered or FulfillmentStatus.PickedUp))
            {
                throw new InvalidOperationException($"Returns are only eligible after Delivered or PickedUp (current: '{order.FulfillmentStatus}').");
            }

            var orderItemMap = order.Items.ToDictionary(i => i.Id);
            foreach (var orderItemId in requestedByItem.Keys)
            {
                if (!orderItemMap.ContainsKey(orderItemId))
                {
                    throw new InvalidOperationException($"OrderItem '{orderItemId}' does not belong to order '{order.OrderNumber}'.");
                }
            }

            // Prevent over-return across all existing non-Rejected returns for the same order items.
            var orderItemIds = requestedByItem.Keys.ToList();
            var alreadyReturnedMap = await (
                from ri in _dbContext.CustomerReturnItems.AsNoTracking()
                join r in _dbContext.CustomerReturns.AsNoTracking() on ri.CustomerReturnId equals r.Id
                where r.StoreId == storeId
                      && r.OrderId == order.Id
                      && r.Status != ReturnRequestStatus.Rejected
                      && orderItemIds.Contains(ri.OrderItemId)
                group ri by ri.OrderItemId into g
                select new { OrderItemId = g.Key, Qty = g.Sum(x => x.Quantity) })
                .ToDictionaryAsync(x => x.OrderItemId, x => x.Qty, cancellationToken);

            var now = _timeProvider.GetUtcNow();
            var returnId = Guid.NewGuid();
            var returnNumber = $"RET-{order.OrderNumber}-{returnId.ToString("N")[..6].ToUpperInvariant()}";

            var returnItems = new List<CustomerReturnItem>(requestedByItem.Count);
            foreach (var (orderItemId, reqQty) in requestedByItem)
            {
                var oi = orderItemMap[orderItemId];
                var already = alreadyReturnedMap.GetValueOrDefault(orderItemId);
                if (already + reqQty > oi.Quantity)
                {
                    throw new InvalidOperationException(
                        $"Cannot return {reqQty} of '{oi.ProductName}'; already returned {already} of {oi.Quantity}.");
                }

                returnItems.Add(CustomerReturnItem.Create(
                    Guid.NewGuid(),
                    storeId,
                    returnId,
                    oi.Id,
                    oi.ProductId,
                    oi.VariantId,
                    oi.ProductName,
                    oi.UnitPrice,
                    reqQty));
            }

            var entity = CustomerReturn.CreateRequest(
                returnId,
                storeId,
                order.Id,
                order.CustomerId,
                returnNumber,
                normalizedReason,
                order.CurrencyCode,
                returnItems,
                now,
                normalizedIdempotencyKey,
                requestHash);

            _dbContext.CustomerReturns.Add(entity);
            await _dbContext.SaveChangesAsync(cancellationToken);

            if (transaction is not null)
            {
                await transaction.CommitAsync(cancellationToken);
            }

            return Map(entity, order.OrderNumber);
        }
        catch (DbUpdateException ex) when (IsCreateIdempotencyUniqueViolation(ex))
        {
            if (transaction is not null)
            {
                try
                {
                    await transaction.RollbackAsync(CancellationToken.None);
                }
                catch
                {
                    // Transaction may already be aborted by SQL Server.
                }
            }

            _dbContext.ChangeTracker.Clear();

            var winner = await (
                from r in _dbContext.CustomerReturns.AsNoTracking().Include(x => x.Items)
                join o in _dbContext.Orders.AsNoTracking() on r.OrderId equals o.Id
                where r.StoreId == storeId
                      && r.OrderId == command.OrderId
                      && r.CreateIdempotencyKey == normalizedIdempotencyKey
                select new { Return = r, o.OrderNumber })
                .SingleOrDefaultAsync(cancellationToken);

            if (winner is null)
            {
                throw;
            }

            if (!string.Equals(winner.Return.CreateRequestHash, requestHash, StringComparison.Ordinal))
            {
                throw new IdempotencyPayloadMismatchException(
                    "Idempotency-Key was already used with a different return request payload.");
            }

            var replayEnrichment = await LoadRestockEnrichmentAsync(storeId, [winner.Return], cancellationToken);
            return Map(winner.Return, winner.OrderNumber, replayEnrichment);
        }
    }

    private static string ComputeCreateReturnRequestHash(
        Guid storeId,
        Guid orderId,
        string normalizedReason,
        IReadOnlyDictionary<Guid, int> aggregatedItems)
    {
        var sb = new StringBuilder();
        sb.Append(storeId.ToString("N")).Append('|');
        sb.Append(orderId.ToString("N")).Append('|');
        sb.Append(normalizedReason.Length).Append(':').Append(normalizedReason).Append('|');
        foreach (var (orderItemId, quantity) in aggregatedItems.OrderBy(kvp => kvp.Key))
        {
            sb.Append(orderItemId.ToString("N")).Append(':').Append(quantity).Append(';');
        }

        var hashBytes = SHA256.HashData(Encoding.UTF8.GetBytes(sb.ToString()));
        return Convert.ToHexString(hashBytes).ToLowerInvariant();
    }

    private static bool IsCreateIdempotencyUniqueViolation(DbUpdateException ex)
    {
        if (ex.InnerException is SqlException sqlEx
            && (sqlEx.Number == 2601 || sqlEx.Number == 2627)
            && sqlEx.Message.Contains("UX_CustomerReturns_StoreId_OrderId_CreateIdempotencyKey", StringComparison.OrdinalIgnoreCase))
        {
            return true;
        }

        return false;
    }

    public async Task<CustomerReturnDto?> ApproveAsync(
        Guid storeId,
        Guid returnId,
        IfMatchPrecondition ifMatch,
        CancellationToken cancellationToken = default)
    {
        var (entity, orderNumber) = await LoadTrackedReturnAsync(storeId, returnId, cancellationToken);
        if (entity is null) return null;
        ifMatch.EnsureMatches(entity.RowVersion, "customer return");
        entity.Approve(_timeProvider.GetUtcNow());
        await _dbContext.SaveChangesAsync(cancellationToken);
        return Map(entity, orderNumber!);
    }

    public async Task<CustomerReturnDto?> RejectAsync(
        Guid storeId,
        Guid returnId,
        RejectReturnCommand command,
        IfMatchPrecondition ifMatch,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(command);
        var (entity, orderNumber) = await LoadTrackedReturnAsync(storeId, returnId, cancellationToken);
        if (entity is null) return null;
        ifMatch.EnsureMatches(entity.RowVersion, "customer return");
        entity.Reject(command.Reason, _timeProvider.GetUtcNow());
        await _dbContext.SaveChangesAsync(cancellationToken);
        return Map(entity, orderNumber!);
    }

    public async Task<CustomerReturnDto?> MarkReceivedAsync(
        Guid storeId,
        Guid returnId,
        IfMatchPrecondition ifMatch,
        CancellationToken cancellationToken = default)
    {
        var (entity, orderNumber) = await LoadTrackedReturnAsync(storeId, returnId, cancellationToken);
        if (entity is null) return null;
        ifMatch.EnsureMatches(entity.RowVersion, "customer return");
        entity.MarkReceived(_timeProvider.GetUtcNow());
        await _dbContext.SaveChangesAsync(cancellationToken);
        return Map(entity, orderNumber!);
    }

    public async Task<CustomerReturnDto?> InspectAsync(
        Guid storeId,
        Guid actorUserId,
        Guid returnId,
        InspectReturnCommand command,
        IfMatchPrecondition ifMatch,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(command);
        var (entity, orderNumber) = await LoadTrackedReturnAsync(storeId, returnId, cancellationToken);
        if (entity is null) return null;

        ifMatch.EnsureMatches(entity.RowVersion, "customer return");
        var dispositions = command.Items.ToDictionary(i => i.ReturnItemId, i => i.Disposition);
        var targetVariants = command.Items.ToDictionary(i => i.ReturnItemId, i => i.TargetVariantId);
        var now = _timeProvider.GetUtcNow();

        if (_dbContext.Database.IsRelational())
        {
            await using var tx = await _dbContext.Database.BeginTransactionAsync(cancellationToken);
            await ApplyInspectionAndRestockAsync(storeId, actorUserId, entity, orderNumber!, dispositions, targetVariants, now, cancellationToken);
            await tx.CommitAsync(cancellationToken);
        }
        else
        {
            await ApplyInspectionAndRestockAsync(storeId, actorUserId, entity, orderNumber!, dispositions, targetVariants, now, cancellationToken);
        }

        return Map(entity, orderNumber!);
    }

    public async Task<CustomerReturnDto?> RecordManualCodRefundAsync(
        Guid storeId,
        Guid actorUserId,
        Guid returnId,
        RecordManualCodRefundCommand command,
        IfMatchPrecondition ifMatch,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(command);
        var (entity, orderNumber) = await LoadTrackedReturnAsync(storeId, returnId, cancellationToken);
        if (entity is null) return null;

        var idempotencyKey = command.IdempotencyKey.Trim();
        var refundReference = command.RefundReference.Trim();

        // A replay is valid only when the complete external refund request matches.
        if (entity.RefundStatus == ReturnRefundStatus.Completed &&
            string.Equals(entity.RefundIdempotencyKey, idempotencyKey, StringComparison.Ordinal))
        {
            if (!string.Equals(entity.RefundReference, refundReference, StringComparison.Ordinal))
            {
                throw new IdempotencyPayloadMismatchException(
                    "Idempotency-Key was already used with a different COD refund reference.");
            }

            return Map(entity, orderNumber!);
        }

        ifMatch.EnsureMatches(entity.RowVersion, "customer return");

        var order = await _dbContext.Orders
            .AsNoTracking()
            .Where(o => o.StoreId == storeId && o.Id == entity.OrderId)
            .Select(o => new { o.Id, o.OrderNumber, o.PaymentStatus, o.CurrencyCode })
            .SingleAsync(cancellationToken);

        if (order.PaymentStatus != PaymentStatus.Collected)
        {
            throw new InvalidOperationException("Manual COD refund can only be recorded for orders whose COD payment was collected.");
        }

        var now = _timeProvider.GetUtcNow();
        entity.RecordManualCodRefund(refundReference, idempotencyKey, now);

        var ledgerId = Guid.NewGuid();
        var reversalRef = $"REF-{entity.ReturnNumber}-{ledgerId.ToString("N")[..6].ToUpperInvariant()}";
        _dbContext.CodCollectionLedgerEntries.Add(CodCollectionLedgerEntry.CreateCorrection(
            ledgerId,
            storeId,
            order.Id,
            null,
            CodLedgerEntryType.Reversal,
            -entity.EligibleRefundAmount,
            order.CurrencyCode,
            reversalRef,
            actorUserId,
            $"Manual COD refund for return {entity.ReturnNumber}: {refundReference}",
            now,
            $"ret-refund:{entity.Id:N}:{idempotencyKey}"));

        await _dbContext.SaveChangesAsync(cancellationToken);
        return Map(entity, orderNumber!);
    }

    private async Task ApplyInspectionAndRestockAsync(
        Guid storeId,
        Guid actorUserId,
        CustomerReturn entity,
        string orderNumber,
        Dictionary<Guid, ReturnItemDisposition> dispositions,
        Dictionary<Guid, Guid?> targetVariants,
        DateTimeOffset now,
        CancellationToken cancellationToken)
    {
        entity.RecordInspection(dispositions, now);

        foreach (var nonRestockable in entity.Items.Where(i => i.Disposition != ReturnItemDisposition.Restockable))
        {
            if (targetVariants.TryGetValue(nonRestockable.Id, out var unexpectedTarget) && unexpectedTarget.HasValue)
            {
                throw new InvalidOperationException(
                    $"TargetVariantId cannot be specified for non-restockable return item '{nonRestockable.Id}'.");
            }

            nonRestockable.SetRestockedVariantId(null);
        }

        // Load all affected inventory rows in one query to avoid one inventory + lock query per return line.
        var restockableItems = entity.Items
            .Where(i => i.Disposition == ReturnItemDisposition.Restockable)
            .ToList();

        if (restockableItems.Count > 0)
        {
            var resolvedTargets = new List<(CustomerReturnItem Item, Guid? TargetVariantId)>(restockableItems.Count);
            foreach (var item in restockableItems)
            {
                Guid? resolvedVariantId;
                if (targetVariants.TryGetValue(item.Id, out var requestedTarget) && requestedTarget.HasValue)
                {
                    if (requestedTarget.Value == Guid.Empty)
                    {
                        throw new InvalidOperationException($"TargetVariantId cannot be empty for return item '{item.Id}'.");
                    }

                    if (item.VariantId.HasValue && requestedTarget.Value != item.VariantId.Value)
                    {
                        throw new InvalidOperationException(
                            $"Return item '{item.Id}' is bound to variant '{item.VariantId.Value}' and cannot be restocked to a different variant.");
                    }

                    resolvedVariantId = requestedTarget.Value;
                }
                else
                {
                    resolvedVariantId = item.VariantId;
                }

                resolvedTargets.Add((item, resolvedVariantId));
            }

            var simpleProductIds = resolvedTargets
                .Where(t => t.TargetVariantId is null)
                .Select(t => t.Item.ProductId)
                .Distinct()
                .ToArray();
            var variantIds = resolvedTargets
                .Where(t => t.TargetVariantId.HasValue)
                .Select(t => t.TargetVariantId!.Value)
                .Distinct()
                .ToArray();

            await InventoryCountLockGuard.AcquireLocksAndEnsureNoActiveCountLockAsync(
                _dbContext,
                storeId,
                resolvedTargets.Select(t => (t.Item.ProductId, t.TargetVariantId)),
                now,
                cancellationToken);

            var inventoryItems = await _dbContext.InventoryItems
                .Where(i => i.StoreId == storeId &&
                    ((i.VariantId == null && simpleProductIds.Contains(i.ProductId)) ||
                     (i.VariantId != null && variantIds.Contains(i.VariantId.Value))))
                .ToListAsync(cancellationToken);

            var inventoryByTarget = inventoryItems.ToDictionary(i => (i.ProductId, i.VariantId));

            foreach (var (item, targetVariantId) in resolvedTargets)
            {
                if (!inventoryByTarget.ContainsKey((item.ProductId, targetVariantId)))
                {
                    if (targetVariantId is null)
                    {
                        throw new InvalidOperationException(
                            $"Cannot restock return item '{item.Id}' ('{item.ProductName}') without specifying a valid TargetVariantId because simple-product inventory is no longer active.");
                    }

                    throw new InvalidOperationException(
                        $"Cannot restock return item '{item.Id}' ('{item.ProductName}'): no active inventory record exists for target variant '{targetVariantId}' in this store/product.");
                }
            }

            foreach (var (item, targetVariantId) in resolvedTargets)
            {
                var invItem = inventoryByTarget[(item.ProductId, targetVariantId)];
                invItem.AdjustOnHand(item.Quantity);
                item.SetRestockedVariantId(targetVariantId);
                _dbContext.InventoryAdjustments.Add(InventoryAdjustment.CreateManualAdjustment(
                    Guid.NewGuid(),
                    storeId,
                    item.ProductId,
                    item.Quantity,
                    actorUserId,
                    now,
                    $"Restocked from customer return {entity.ReturnNumber} (Order {orderNumber})",
                    targetVariantId));
            }
        }

        try
        {
            await _dbContext.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateConcurrencyException ex) when (ex.Entries.FirstOrDefault(e => e.Entity is InventoryItem)?.Entity is InventoryItem conflictItem)
        {
            throw new InventoryConcurrencyConflictException(
                storeId,
                conflictItem.ProductId,
                "Inventory changed concurrently while restocking the return. Refresh and retry.",
                ex);
        }
    }

    private async Task<(CustomerReturn? Entity, string? OrderNumber)> LoadTrackedReturnAsync(
        Guid storeId,
        Guid returnId,
        CancellationToken cancellationToken)
    {
        var entity = await _dbContext.CustomerReturns
            .Include(x => x.Items)
            .SingleOrDefaultAsync(r => r.StoreId == storeId && r.Id == returnId, cancellationToken);
        if (entity is null)
        {
            return (null, null);
        }

        var orderNumber = await _dbContext.Orders
            .AsNoTracking()
            .Where(o => o.StoreId == storeId && o.Id == entity.OrderId)
            .Select(o => o.OrderNumber)
            .SingleOrDefaultAsync(cancellationToken);

        return (entity, orderNumber);
    }

    private async Task<RestockEnrichment> LoadRestockEnrichmentAsync(
        Guid storeId,
        IReadOnlyList<CustomerReturn> returns,
        CancellationToken cancellationToken)
    {
        var candidateProductIds = returns
            .Where(r => r.Status is ReturnRequestStatus.Requested or ReturnRequestStatus.Approved or ReturnRequestStatus.Received)
            .SelectMany(r => r.Items)
            .Where(i => i.VariantId is null)
            .Select(i => i.ProductId)
            .Distinct()
            .ToArray();

        if (candidateProductIds.Length == 0)
        {
            return RestockEnrichment.Empty;
        }

        var activeSimpleProductIds = await _dbContext.InventoryItems
            .AsNoTracking()
            .Where(i => i.StoreId == storeId && i.VariantId == null && candidateProductIds.Contains(i.ProductId))
            .Select(i => i.ProductId)
            .Distinct()
            .ToListAsync(cancellationToken);

        var activeSimpleSet = activeSimpleProductIds.ToHashSet();
        var convertedProductIds = candidateProductIds.Where(id => !activeSimpleSet.Contains(id)).ToArray();

        if (convertedProductIds.Length == 0)
        {
            return RestockEnrichment.Empty;
        }

        var variantRows = await (
            from v in _dbContext.ProductVariants.AsNoTracking()
            join inv in _dbContext.InventoryItems.AsNoTracking()
                on new { v.StoreId, v.ProductId, VariantId = (Guid?)v.Id }
                equals new { inv.StoreId, inv.ProductId, inv.VariantId }
            where v.StoreId == storeId && convertedProductIds.Contains(v.ProductId)
            orderby v.SortOrder, v.Id
            select new { v.ProductId, Target = new RestockTargetVariantDto(v.Id, v.Sku, v.OptionSummary) })
            .ToListAsync(cancellationToken);

        var targetsByProduct = variantRows
            .GroupBy(x => x.ProductId)
            .ToDictionary(g => g.Key, g => (IReadOnlyList<RestockTargetVariantDto>)g.Select(x => x.Target).ToList());

        return new RestockEnrichment(convertedProductIds.ToHashSet(), targetsByProduct);
    }

    private sealed record RestockEnrichment(
        HashSet<Guid> ConvertedSimpleProductIds,
        Dictionary<Guid, IReadOnlyList<RestockTargetVariantDto>> TargetsByProduct)
    {
        public static readonly RestockEnrichment Empty = new([], []);
    }

    private static CustomerReturnDto Map(CustomerReturn r, string orderNumber, RestockEnrichment? enrichment = null) =>
        new(
            r.Id,
            r.OrderId,
            orderNumber,
            r.CustomerId,
            r.ReturnNumber,
            r.Status,
            r.Reason,
            r.RejectionReason,
            r.CurrencyCode,
            r.EligibleRefundAmount,
            r.RefundStatus,
            r.RefundReference,
            r.CreatedAtUtc,
            r.UpdatedAtUtc,
            r.CompletedAtUtc,
            r.Items.Select(i =>
            {
                var needsTarget = enrichment is not null &&
                    r.Status is ReturnRequestStatus.Requested or ReturnRequestStatus.Approved or ReturnRequestStatus.Received &&
                    i.VariantId is null &&
                    enrichment.ConvertedSimpleProductIds.Contains(i.ProductId);
                var targets = needsTarget && enrichment!.TargetsByProduct.TryGetValue(i.ProductId, out var list)
                    ? list
                    : Array.Empty<RestockTargetVariantDto>();
                return new CustomerReturnItemDto(
                    i.Id,
                    i.OrderItemId,
                    i.ProductId,
                    i.VariantId,
                    i.ProductName,
                    i.UnitPrice,
                    i.Quantity,
                    i.Disposition,
                    i.RestockedVariantId,
                    needsTarget,
                    targets);
            }).ToList(),
            Convert.ToBase64String(r.RowVersion));
}
