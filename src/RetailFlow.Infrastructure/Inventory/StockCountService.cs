using Microsoft.EntityFrameworkCore;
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
            .Skip((safePage - 1) * safePageSize)
            .Take(safePageSize)
            .ToListAsync(cancellationToken);

        return new PagedStockCountsResponse(rows.Select(Map).ToList(), totalCount, safePage, safePageSize, totalPages);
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

        return session is null ? null : Map(session);
    }

    public async Task<StockCountSessionDto> CreateSessionAsync(
        Guid storeId,
        Guid actorUserId,
        CreateStockCountCommand command,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(command);

        var invQuery = from i in _dbContext.InventoryItems.AsNoTracking()
                       join p in _dbContext.Products.AsNoTracking() on i.ProductId equals p.Id
                       where i.StoreId == storeId && p.StoreId == storeId
                       select new { Item = i, p.Name, p.Sku };

        if (command.ProductIds is { Count: > 0 })
        {
            var ids = command.ProductIds.Distinct().ToList();
            invQuery = invQuery.Where(x => ids.Contains(x.Item.ProductId));
        }

        var rows = await invQuery
            .OrderBy(x => x.Name)
            .Take(200)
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

        return Map(session);
    }

    public async Task<StockCountSessionDto?> SubmitCountsAsync(
        Guid storeId,
        Guid sessionId,
        SubmitStockCountQuantitiesCommand command,
        IfMatchPrecondition ifMatch,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(command);
        var session = await _dbContext.StockCountSessions
            .Include(s => s.Lines)
            .SingleOrDefaultAsync(s => s.StoreId == storeId && s.Id == sessionId, cancellationToken);
        if (session is null) return null;

        ifMatch.EnsureMatches(session.RowVersion, "stock count session");
        var map = command.Items.ToDictionary(i => i.LineId, i => i.CountedOnHand);
        session.SubmitCounts(map);
        await _dbContext.SaveChangesAsync(cancellationToken);
        return Map(session);
    }

    public async Task<StockCountSessionDto?> ReconcileAndCompleteAsync(
        Guid storeId,
        Guid actorUserId,
        Guid sessionId,
        ReconcileStockCountCommand command,
        IfMatchPrecondition ifMatch,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(command);
        var session = await _dbContext.StockCountSessions
            .Include(s => s.Lines)
            .SingleOrDefaultAsync(s => s.StoreId == storeId && s.Id == sessionId, cancellationToken);
        if (session is null) return null;

        ifMatch.EnsureMatches(session.RowVersion, "stock count session");
        var decisionMap = command.Decisions.ToDictionary(d => d.LineId);
        var now = _timeProvider.GetUtcNow();

        if (_dbContext.Database.IsRelational())
        {
            await using var tx = await _dbContext.Database.BeginTransactionAsync(cancellationToken);
            await ApplyReconciliationAsync(storeId, actorUserId, session, decisionMap, now, cancellationToken);
            await tx.CommitAsync(cancellationToken);
        }
        else
        {
            await ApplyReconciliationAsync(storeId, actorUserId, session, decisionMap, now, cancellationToken);
        }

        return Map(session);
    }

    private async Task ApplyReconciliationAsync(
        Guid storeId,
        Guid actorUserId,
        StockCountSession session,
        Dictionary<Guid, ReconcileStockCountLineInput> decisionMap,
        DateTimeOffset now,
        CancellationToken cancellationToken)
    {
        foreach (var line in session.Lines)
        {
            if (!decisionMap.TryGetValue(line.Id, out var decision))
            {
                continue;
            }

            if (!decision.Approve)
            {
                line.MarkRejected(decision.Note);
                continue;
            }

            if (!line.CountedOnHand.HasValue)
            {
                throw new InvalidOperationException($"Line '{line.ProductName}' cannot be approved before a physical count is recorded.");
            }

            var invItem = await _dbContext.InventoryItems
                .SingleOrDefaultAsync(
                    i => i.StoreId == storeId && i.ProductId == line.ProductId && i.VariantId == line.VariantId,
                    cancellationToken)
                ?? throw new InvalidOperationException($"InventoryItem not found for '{line.ProductName}'.");

            var varianceDelta = line.CountedOnHand.Value - line.SnapshotOnHand;
            Guid? adjustmentId = null;

            if (varianceDelta != 0)
            {
                // Apply variance delta relative to LIVE OnHand so concurrent orders/reservations are never overwritten by a stale snapshot!
                if (invItem.OnHand + varianceDelta < invItem.Reserved)
                {
                    throw new InvalidOperationException(
                        $"Cannot apply stock count variance ({varianceDelta}) for '{line.ProductName}' because live reserved units ({invItem.Reserved}) would exceed resulting OnHand ({invItem.OnHand + varianceDelta}).");
                }

                invItem.AdjustOnHand(varianceDelta);
                adjustmentId = Guid.NewGuid();
                _dbContext.InventoryAdjustments.Add(InventoryAdjustment.CreateManualAdjustment(
                    adjustmentId.Value,
                    storeId,
                    line.ProductId,
                    varianceDelta,
                    actorUserId,
                    now,
                    $"Stock count reconciliation {session.CountReference}: {decision.Note ?? "Physical variance applied"}",
                    line.VariantId));
            }

            line.MarkApprovedApplied(invItem.OnHand, varianceDelta, adjustmentId, decision.Note);
        }

        session.Complete(actorUserId, now);
        await _dbContext.SaveChangesAsync(cancellationToken);
    }

    private static StockCountSessionDto Map(StockCountSession s) =>
        new(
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
                l.DecisionNote)).ToList(),
            Convert.ToBase64String(s.RowVersion));
}
