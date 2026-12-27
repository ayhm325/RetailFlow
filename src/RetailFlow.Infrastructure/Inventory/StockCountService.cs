using Microsoft.EntityFrameworkCore;
using RetailFlow.Application.Catalog;
using RetailFlow.Application.Common;
using RetailFlow.Application.Inventory;
using RetailFlow.Domain.Inventory;
using RetailFlow.Infrastructure.Persistence;

namespace RetailFlow.Infrastructure.Inventory;

public sealed class StockCountService : IStockCountService
{
    public const int DefaultPageSize = 20;
    public const int MaxPageSize = 50;

    private readonly RetailFlowDbContext _dbContext;
    private readonly TimeProvider _timeProvider;

    public StockCountService(RetailFlowDbContext dbContext, TimeProvider timeProvider)
    {
        _dbContext = dbContext;
        _timeProvider = timeProvider;
    }

    public async Task<PagedStockCountsResponse> GetSessionsAsync(
        Guid storeId,
        int page,
        int pageSize,
        CancellationToken cancellationToken = default)
    {
        var safePage = Math.Max(1, page);
        var safePageSize = Math.Clamp(pageSize <= 0 ? DefaultPageSize : pageSize, 1, MaxPageSize);

        var query = _dbContext.StockCountSessions
            .AsNoTracking()
            .Include(s => s.Lines)
            .Where(s => s.StoreId == storeId);

        var totalCount = await query.CountAsync(cancellationToken);
        var totalPages = totalCount == 0 ? 0 : (int)Math.Ceiling(totalCount / (double)safePageSize);

        var rows = await query
            .OrderByDescending(s => s.CreatedAtUtc)
            .ThenByDescending(s => s.Id)
            .Skip((safePage - 1) * safePageSize)
            .Take(safePageSize)
            .ToListAsync(cancellationToken);

        var totalEligible = await _dbContext.InventoryItems
            .AsNoTracking()
            .CountAsync(i => i.StoreId == storeId, cancellationToken);

        return new PagedStockCountsResponse(
            rows.Select(s => Map(s, totalEligible)).ToList(),
            totalCount,
            safePage,
            safePageSize,
            totalPages);
    }

    public async Task<StockCountSessionDto?> GetSessionByIdAsync(
        Guid storeId,
        Guid sessionId,
        CancellationToken cancellationToken = default)
    {
        var session = await _dbContext.StockCountSessions
            .AsNoTracking()
            .Include(s => s.Lines)
            .SingleOrDefaultAsync(s => s.StoreId == storeId && s.Id == sessionId, cancellationToken);

        if (session is null) return null;

        var totalEligible = await _dbContext.InventoryItems
            .AsNoTracking()
            .CountAsync(i => i.StoreId == storeId, cancellationToken);

        return Map(session, totalEligible);
    }

    public async Task<StockCountSessionDto> CreateSessionAsync(
        Guid storeId,
        Guid actorUserId,
        CreateStockCountCommand command,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(command);

        var baseQuery = from i in _dbContext.InventoryItems.AsNoTracking()
                        join p in _dbContext.Products.AsNoTracking() on i.ProductId equals p.Id
                        where i.StoreId == storeId && p.StoreId == storeId
                        select new { Item = i, p.Name, p.Sku };

        if (command.ProductIds is { Count: > 0 })
        {
            var ids = command.ProductIds.Distinct().ToList();
            baseQuery = baseQuery.Where(x => ids.Contains(x.Item.ProductId));
        }

        var totalEligible = await baseQuery.CountAsync(cancellationToken);
        var invQuery = baseQuery;

        if (command.AfterInventoryItemId.HasValue)
        {
            var cursor = await baseQuery
                .Where(x => x.Item.Id == command.AfterInventoryItemId.Value)
                .Select(x => new { x.Name, x.Item.Id })
                .SingleOrDefaultAsync(cancellationToken);

            if (cursor is not null)
            {
                invQuery = invQuery.Where(x =>
                    string.Compare(x.Name, cursor.Name) > 0 ||
                    (x.Name == cursor.Name && x.Item.Id.CompareTo(cursor.Id) > 0));
            }
        }

        var rows = await invQuery
            .OrderBy(x => x.Name)
            .ThenBy(x => x.Item.Id)
            .Take(StockCountSession.MaxPerSession)
            .ToListAsync(cancellationToken);

        if (rows.Count == 0)
        {
            throw new InvalidOperationException("No eligible inventory items found to include in the stock count.");
        }

        var now = _timeProvider.GetUtcNow();
        var sessionId = Guid.NewGuid();
        var reference = string.IsNullOrWhiteSpace(command.CountReference)
            ? $"CNT-{now:yyyyMMdd}-{sessionId.ToString("N")[..6].ToUpperInvariant()}"
            : command.CountReference.Trim();

        var lines = rows.Select(r => StockCountLine.Create(
            Guid.NewGuid(),
            storeId,
            sessionId,
            r.Item.ProductId,
            r.Item.VariantId,
            r.Name,
            r.Sku,
            r.Item.OnHand,
            r.Item.Reserved)).ToList();

        var session = StockCountSession.Create(sessionId, storeId, reference, command.Note, actorUserId, lines, now);
        _dbContext.StockCountSessions.Add(session);
        await _dbContext.SaveChangesAsync(cancellationToken);

        Guid? nextCursor = rows.Count == StockCountSession.MaxPerSession && totalEligible > rows.Count
            ? rows[^1].Item.Id
            : null;

        return Map(session, totalEligible, nextCursor);
    }

    public async Task<StockCountSessionDto?> BeginLineCountAsync(
        Guid storeId,
        Guid actorUserId,
        Guid sessionId,
        Guid lineId,
        IfMatchPrecondition ifMatch,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(ifMatch);
        var now = _timeProvider.GetUtcNow();
        var leaseDuration = TimeSpan.FromMinutes(StockCountSession.DefaultLeaseMinutes);

        if (_dbContext.Database.IsRelational())
        {
            await using var tx = await _dbContext.Database.BeginTransactionAsync(cancellationToken);
            var dto = await BeginLineCountCoreAsync(storeId, actorUserId, sessionId, lineId, ifMatch, now, leaseDuration, cancellationToken);
            await tx.CommitAsync(cancellationToken);
            return dto;
        }

        return await BeginLineCountCoreAsync(storeId, actorUserId, sessionId, lineId, ifMatch, now, leaseDuration, cancellationToken);
    }

    private async Task<StockCountSessionDto?> BeginLineCountCoreAsync(
        Guid storeId,
        Guid actorUserId,
        Guid sessionId,
        Guid lineId,
        IfMatchPrecondition ifMatch,
        DateTimeOffset now,
        TimeSpan leaseDuration,
        CancellationToken cancellationToken)
    {
        var session = await _dbContext.StockCountSessions
            .Include(s => s.Lines)
            .SingleOrDefaultAsync(s => s.StoreId == storeId && s.Id == sessionId, cancellationToken);
        if (session is null) return null;

        ifMatch.EnsureMatches(session.RowVersion, "stock count session");
        if (session.Status is StockCountStatus.Completed or StockCountStatus.CompletedWithExceptions or StockCountStatus.Cancelled)
        {
            throw new InvalidOperationException($"Cannot begin line count when session status is '{session.Status}'.");
        }

        var line = session.Lines.SingleOrDefault(l => l.Id == lineId)
            ?? throw new KeyNotFoundException($"Stock count line '{lineId}' was not found.");

        await InventoryCountLockGuard.AcquireInventoryItemLocksAsync(
            _dbContext,
            storeId,
            [(line.ProductId, line.VariantId)],
            cancellationToken);

        // Recover any expired leases for the same inventory item across sessions, or reject if an active non-expired lease exists elsewhere
        var competingLines = await _dbContext.StockCountLines
            .Where(l => l.StoreId == storeId
                && l.ProductId == line.ProductId
                && l.VariantId == line.VariantId
                && l.HasActiveLease
                && l.Id != line.Id)
            .ToListAsync(cancellationToken);

        foreach (var competing in competingLines)
        {
            if (competing.LeaseExpiresAtUtc.HasValue && competing.LeaseExpiresAtUtc.Value > now)
            {
                throw new InventoryCountLockActiveException(storeId, line.ProductId, line.VariantId, competing.LeaseExpiresAtUtc.Value);
            }

            competing.ReleaseLease();
        }

        var invItem = await _dbContext.InventoryItems
            .AsNoTracking()
            .SingleOrDefaultAsync(
                i => i.StoreId == storeId && i.ProductId == line.ProductId && i.VariantId == line.VariantId,
                cancellationToken)
            ?? throw new InvalidOperationException($"InventoryItem not found for '{line.ProductName}'.");

        line.BeginCount(actorUserId, invItem.OnHand, invItem.Reserved, invItem.RowVersion, now, leaseDuration);
        await _dbContext.SaveChangesAsync(cancellationToken);

        var totalEligible = await _dbContext.InventoryItems.AsNoTracking().CountAsync(i => i.StoreId == storeId, cancellationToken);
        return Map(session, totalEligible);
    }

    public Task<StockCountSessionDto?> RenewLineCountAsync(
        Guid storeId, Guid actorUserId, Guid sessionId, Guid lineId,
        IfMatchPrecondition ifMatch, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(ifMatch);
        return ExecuteWithItemLeaseLockAsync(storeId, sessionId, lineId, async token =>
        {
            var session = await _dbContext.StockCountSessions.Include(s => s.Lines)
                .SingleOrDefaultAsync(s => s.StoreId == storeId && s.Id == sessionId, token);
            if (session is null) return null;
            ifMatch.EnsureMatches(session.RowVersion, "stock count session");
            var line = session.Lines.SingleOrDefault(l => l.Id == lineId)
                ?? throw new KeyNotFoundException($"Stock count line '{lineId}' was not found.");
            line.RenewLease(actorUserId, _timeProvider.GetUtcNow(),
                TimeSpan.FromMinutes(StockCountSession.DefaultLeaseMinutes));
            await _dbContext.SaveChangesAsync(token);
            var totalEligible = await _dbContext.InventoryItems.AsNoTracking()
                .CountAsync(i => i.StoreId == storeId, token);
            return Map(session, totalEligible);
        }, cancellationToken);
    }

    public Task<StockCountSessionDto?> SubmitLineCountAsync(
        Guid storeId, Guid actorUserId, Guid sessionId, Guid lineId,
        SubmitLineCountCommand command, IfMatchPrecondition ifMatch,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(command);
        ArgumentNullException.ThrowIfNull(ifMatch);
        return ExecuteWithItemLeaseLockAsync(storeId, sessionId, lineId, async token =>
        {
            var session = await _dbContext.StockCountSessions.Include(s => s.Lines)
                .SingleOrDefaultAsync(s => s.StoreId == storeId && s.Id == sessionId, token);
            if (session is null) return null;
            ifMatch.EnsureMatches(session.RowVersion, "stock count session");
            var line = session.Lines.SingleOrDefault(l => l.Id == lineId)
                ?? throw new KeyNotFoundException($"Stock count line '{lineId}' was not found.");
            var invItem = await _dbContext.InventoryItems.AsNoTracking()
                .SingleOrDefaultAsync(
                    i => i.StoreId == storeId && i.ProductId == line.ProductId && i.VariantId == line.VariantId,
                    token)
                ?? throw new InvalidOperationException($"InventoryItem not found for '{line.ProductName}'.");
            line.SubmitObservedCount(
                actorUserId, command.CountedOnHand, invItem.RowVersion,
                command.ReasonCode, command.Note, _timeProvider.GetUtcNow());
            session.MarkPendingReviewIfCounting();
            await _dbContext.SaveChangesAsync(token);
            var totalEligible = await _dbContext.InventoryItems.AsNoTracking()
                .CountAsync(i => i.StoreId == storeId, token);
            return Map(session, totalEligible);
        }, cancellationToken);
    }

    public Task<StockCountSessionDto?> CancelLineCountAsync(
        Guid storeId, Guid actorUserId, Guid sessionId, Guid lineId,
        IfMatchPrecondition ifMatch, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(ifMatch);
        return ExecuteWithItemLeaseLockAsync(storeId, sessionId, lineId, async token =>
        {
            var session = await _dbContext.StockCountSessions.Include(s => s.Lines)
                .SingleOrDefaultAsync(s => s.StoreId == storeId && s.Id == sessionId, token);
            if (session is null) return null;
            ifMatch.EnsureMatches(session.RowVersion, "stock count session");
            var line = session.Lines.SingleOrDefault(l => l.Id == lineId)
                ?? throw new KeyNotFoundException($"Stock count line '{lineId}' was not found.");
            var now = _timeProvider.GetUtcNow();
            if (line.HasActiveLease && line.LeaseExpiresAtUtc > now && line.LeaseOwnerUserId != actorUserId)
            {
                throw new InvalidOperationException("Only the lease owner can cancel an active physical count lock before expiration.");
            }
            line.ReleaseLease();
            await _dbContext.SaveChangesAsync(token);
            var totalEligible = await _dbContext.InventoryItems.AsNoTracking()
                .CountAsync(i => i.StoreId == storeId, token);
            return Map(session, totalEligible);
        }, cancellationToken);
    }

    public Task<StockCountSessionDto?> SubmitCountsAsync(
        Guid storeId,
        Guid sessionId,
        SubmitStockCountQuantitiesCommand command,
        IfMatchPrecondition ifMatch,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(command);
        throw new InvalidOperationException(
            "Bulk un-leased stock count submission is disabled under ADR-013. Acquire a per-item count lock via BeginLineCount and submit via SubmitLineCount.");
    }

    public async Task<StockCountSessionDto?> ReconcileAndCompleteAsync(
        Guid storeId, Guid actorUserId, Guid sessionId, ReconcileStockCountCommand command,
        IfMatchPrecondition ifMatch, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(command);
        ArgumentNullException.ThrowIfNull(ifMatch);
        if (_dbContext.Database.IsRelational())
        {
            await using var tx = await _dbContext.Database.BeginTransactionAsync(cancellationToken);
            var result = await ReconcileAndCompleteCoreAsync(
                storeId, actorUserId, sessionId, command, ifMatch, cancellationToken);
            await tx.CommitAsync(cancellationToken);
            return result;
        }
        return await ReconcileAndCompleteCoreAsync(
            storeId, actorUserId, sessionId, command, ifMatch, cancellationToken);
    }

    private async Task<StockCountSessionDto?> ReconcileAndCompleteCoreAsync(
        Guid storeId, Guid actorUserId, Guid sessionId, ReconcileStockCountCommand command,
        IfMatchPrecondition ifMatch, CancellationToken cancellationToken)
    {
        var session = await _dbContext.StockCountSessions.Include(s => s.Lines)
            .SingleOrDefaultAsync(s => s.StoreId == storeId && s.Id == sessionId, cancellationToken);
        if (session is null) return null;

        var targetItems = session.Lines
            .Select(line => (line.ProductId, line.VariantId))
            .Distinct()
            .ToArray();
        await InventoryCountLockGuard.AcquireInventoryItemLocksAsync(
            _dbContext, storeId, targetItems, cancellationToken);

        ifMatch.EnsureMatches(session.RowVersion, "stock count session");
        var decisionMap = command.Decisions.ToDictionary(d => d.LineId);
        var now = _timeProvider.GetUtcNow();
        if (session.Lines.Any(l => l.HasActiveLease && l.LeaseExpiresAtUtc > now))
        {
            throw new InvalidOperationException("Cannot reconcile session while one or more lines still have an active counting lock.");
        }

        await InventoryCountLockGuard.EnsureNoActiveCountLockAsync(
            _dbContext, storeId, targetItems, now, cancellationToken);

        foreach (var line in session.Lines.Where(l => l.HasActiveLease))
        {
            line.ReleaseLease();
        }

        try
        {
            await ApplyReconciliationAsync(storeId, actorUserId, session, decisionMap, now, cancellationToken);
        }
        catch (DbUpdateConcurrencyException ex) when (ex.Entries.Any(e => e.Entity is InventoryItem))
        {
            var entry = ex.Entries.First(e => e.Entity is InventoryItem);
            var item = (InventoryItem)entry.Entity;
            throw new InventoryConcurrencyConflictException(
                storeId, item.ProductId, nameof(ReconcileAndCompleteAsync), ex);
        }

        var totalEligible = await _dbContext.InventoryItems.AsNoTracking()
            .CountAsync(i => i.StoreId == storeId, cancellationToken);
        return Map(session, totalEligible);
    }

    public async Task<StockCountSessionDto?> CancelSessionAsync(
        Guid storeId, Guid actorUserId, Guid sessionId, IfMatchPrecondition ifMatch,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(ifMatch);
        if (_dbContext.Database.IsRelational())
        {
            await using var tx = await _dbContext.Database.BeginTransactionAsync(cancellationToken);
            var result = await CancelSessionCoreAsync(storeId, sessionId, ifMatch, cancellationToken);
            await tx.CommitAsync(cancellationToken);
            return result;
        }
        return await CancelSessionCoreAsync(storeId, sessionId, ifMatch, cancellationToken);
    }

    private async Task<StockCountSessionDto?> CancelSessionCoreAsync(
        Guid storeId, Guid sessionId, IfMatchPrecondition ifMatch, CancellationToken cancellationToken)
    {
        var session = await _dbContext.StockCountSessions.Include(s => s.Lines)
            .SingleOrDefaultAsync(s => s.StoreId == storeId && s.Id == sessionId, cancellationToken);
        if (session is null) return null;

        var targets = session.Lines.Select(line => (line.ProductId, line.VariantId)).Distinct().ToArray();
        await InventoryCountLockGuard.AcquireInventoryItemLocksAsync(
            _dbContext, storeId, targets, cancellationToken);
        ifMatch.EnsureMatches(session.RowVersion, "stock count session");
        session.Cancel(_timeProvider.GetUtcNow());
        await _dbContext.SaveChangesAsync(cancellationToken);
        var totalEligible = await _dbContext.InventoryItems.AsNoTracking()
            .CountAsync(i => i.StoreId == storeId, cancellationToken);
        return Map(session, totalEligible);
    }

    private async Task<T> ExecuteWithItemLeaseLockAsync<T>(
        Guid storeId,
        Guid sessionId,
        Guid lineId,
        Func<CancellationToken, Task<T>> operation,
        CancellationToken cancellationToken)
    {
        if (!_dbContext.Database.IsRelational())
        {
            return await operation(cancellationToken);
        }

        await using var tx = await _dbContext.Database.BeginTransactionAsync(cancellationToken);
        var target = await _dbContext.StockCountLines
            .AsNoTracking()
            .Where(line => line.StoreId == storeId &&
                           line.StockCountSessionId == sessionId &&
                           line.Id == lineId)
            .Select(line => new { line.ProductId, line.VariantId })
            .SingleOrDefaultAsync(cancellationToken);

        if (target is not null)
        {
            await InventoryCountLockGuard.AcquireInventoryItemLocksAsync(
                _dbContext, storeId, [(target.ProductId, target.VariantId)], cancellationToken);
        }

        var result = await operation(cancellationToken);
        await tx.CommitAsync(cancellationToken);
        return result;
    }

    private async Task ApplyReconciliationAsync(
        Guid storeId,
        Guid actorUserId,
        StockCountSession session,
        Dictionary<Guid, ReconcileStockCountLineInput> decisionMap,
        DateTimeOffset now,
        CancellationToken cancellationToken)
    {
        var approvedLines = session.Lines
            .Where(line => decisionMap.TryGetValue(line.Id, out var decision) && decision.Approve)
            .ToList();

        // Load all inventory targets once for the approved lines. The store predicate and
        // (ProductId, VariantId) identity are kept exact so variant-managed stock cannot be mixed.
        Dictionary<(Guid ProductId, Guid? VariantId), InventoryItem> inventoryByTarget = [];
        if (approvedLines.Count > 0)
        {
            var simpleProductIds = approvedLines
                .Where(line => line.VariantId is null)
                .Select(line => line.ProductId)
                .Distinct()
                .ToArray();
            var variantIds = approvedLines
                .Where(line => line.VariantId.HasValue)
                .Select(line => line.VariantId!.Value)
                .Distinct()
                .ToArray();

            var inventoryItems = await _dbContext.InventoryItems
                .Where(item => item.StoreId == storeId &&
                    ((item.VariantId == null && simpleProductIds.Contains(item.ProductId)) ||
                     (item.VariantId != null && variantIds.Contains(item.VariantId.Value))))
                .ToListAsync(cancellationToken);

            inventoryByTarget = inventoryItems.ToDictionary(
                item => (item.ProductId, item.VariantId));
        }

        foreach (var line in session.Lines)
        {
            if (!decisionMap.TryGetValue(line.Id, out var decision))
            {
                continue;
            }

            if (!decision.Approve)
            {
                line.MarkRejected(decision.Note, actorUserId, now);
                continue;
            }

            if (!line.CountedOnHand.HasValue)
            {
                throw new InvalidOperationException($"Line '{line.ProductName}' cannot be approved before a physical count is recorded.");
            }

            if (!inventoryByTarget.TryGetValue((line.ProductId, line.VariantId), out var invItem))
            {
                throw new InvalidOperationException($"InventoryItem not found for '{line.ProductName}'.");
            }

            var baseline = line.ObservedOnHand ?? line.SnapshotOnHand;
            var varianceDelta = line.CountedOnHand.Value - baseline;
            if (varianceDelta != 0
                && (!line.VarianceReasonCode.HasValue || line.VarianceReasonCode.Value == VarianceReasonCode.None)
                && string.IsNullOrWhiteSpace(decision.Note))
            {
                throw new InvalidOperationException($"A variance reason code or note is required for '{line.ProductName}' when variance is non-zero.");
            }

            Guid? adjustmentId = null;

            if (varianceDelta != 0)
            {
                if (invItem.OnHand + varianceDelta < invItem.Reserved)
                {
                    throw new InvalidOperationException(
                        $"Cannot apply stock count variance ({varianceDelta}) for '{line.ProductName}' because live reserved units ({invItem.Reserved}) would exceed resulting OnHand ({invItem.OnHand + varianceDelta}).");
                }

                invItem.AdjustOnHand(varianceDelta);
                adjustmentId = Guid.NewGuid();
                var reasonLabel = line.VarianceReasonCode is { } rc && rc != VarianceReasonCode.None ? $"[{rc}] " : string.Empty;
                _dbContext.InventoryAdjustments.Add(InventoryAdjustment.CreateManualAdjustment(
                    adjustmentId.Value,
                    storeId,
                    line.ProductId,
                    varianceDelta,
                    actorUserId,
                    now,
                    $"Stock count reconciliation {session.CountReference}: {reasonLabel}{decision.Note ?? line.DecisionNote ?? "Physical variance applied"}",
                    line.VariantId));
            }

            line.MarkApprovedApplied(invItem.OnHand, varianceDelta, adjustmentId, decision.Note, actorUserId, now);
        }

        session.Complete(actorUserId, now);
        await _dbContext.SaveChangesAsync(cancellationToken);
    }

    private static StockCountSessionDto Map(StockCountSession s, int totalEligibleItems = 0, Guid? nextCursor = null)
    {
        var included = s.Lines.Count;
        var resolvedTotal = Math.Max(totalEligibleItems, included);
        return new StockCountSessionDto(
            s.Id,
            s.CountReference,
            s.Status,
            s.Note,
            s.CreatedByUserId,
            s.CreatedAtUtc,
            s.CompletedByUserId,
            s.CompletedAtUtc,
            s.Lines.Select(l => new StockCountLineDto(
                l.Id,
                l.ProductId,
                l.VariantId,
                l.ProductName,
                l.Sku,
                l.SnapshotOnHand,
                l.SnapshotReserved,
                l.CountedOnHand,
                l.VarianceAtCount,
                l.LiveOnHandAtReconciliation,
                l.AppliedAdjustmentDelta,
                l.InventoryAdjustmentId,
                l.LineStatus,
                l.DecisionNote,
                l.ObservedOnHand,
                l.ObservedReserved,
                l.CountObservedAtUtc,
                l.HasActiveLease,
                l.LeaseOwnerUserId,
                l.LeaseExpiresAtUtc,
                l.VarianceReasonCode,
                l.ReconciledByUserId,
                l.ReconciledAtUtc)).ToList(),
            Convert.ToBase64String(s.RowVersion),
            resolvedTotal,
            included,
            Math.Max(0, resolvedTotal - included),
            nextCursor);
    }
}
