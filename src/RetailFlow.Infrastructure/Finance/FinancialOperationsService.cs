using Microsoft.EntityFrameworkCore;
using Microsoft.Data.SqlClient;
using RetailFlow.Application.Common;
using RetailFlow.Application.Finance;
using RetailFlow.Domain.Finance;
using RetailFlow.Domain.Orders;
using RetailFlow.Infrastructure.Persistence;

namespace RetailFlow.Infrastructure.Finance;

public sealed class FinancialOperationsService : IFinancialOperationsService
{
    public const int DefaultPageSize = 20;
    public const int MaxPageSize = 50;

    private readonly RetailFlowDbContext _dbContext;
    private readonly TimeProvider _timeProvider;

    public FinancialOperationsService(RetailFlowDbContext dbContext, TimeProvider timeProvider)
    {
        _dbContext = dbContext;
        _timeProvider = timeProvider;
    }

    public async Task<FinancialOverviewDto> GetOverviewAsync(Guid storeId, CancellationToken cancellationToken = default)
    {
        var settings = await _dbContext.StoreSettings
            .AsNoTracking()
            .Include(ss => ss.Currency)
            .SingleOrDefaultAsync(ss => ss.StoreId == storeId, cancellationToken)
            ?? throw new InvalidOperationException($"StoreSettings not found for store '{storeId}'.");

        var expectedCodUncollected = await _dbContext.Orders
            .AsNoTracking()
            .Where(o => o.StoreId == storeId
                        && o.OrderStatus == OrderStatus.Confirmed
                        && o.PaymentStatus == PaymentStatus.Pending)
            .SumAsync(o => (decimal?)o.Total, cancellationToken) ?? 0m;

        var totalLedgerCollected = await _dbContext.CodCollectionLedgerEntries
            .AsNoTracking()
            .Where(e => e.StoreId == storeId)
            .SumAsync(e => (decimal?)e.CollectedAmount, cancellationToken) ?? 0m;

        var unsettledCollected = await _dbContext.CodCollectionLedgerEntries
            .AsNoTracking()
            .Where(e => e.StoreId == storeId && e.CashSessionId == null)
            .SumAsync(e => (decimal?)e.CollectedAmount, cancellationToken) ?? 0m;

        var sessionAggs = await _dbContext.CashReconciliationSessions
            .AsNoTracking()
            .Where(s => s.StoreId == storeId)
            .GroupBy(s => s.Status)
            .Select(g => new
            {
                Status = g.Key,
                Count = g.Count(),
                SettledSum = g.Sum(x => x.CountedRemittedAmount),
                VarianceSum = g.Sum(x => x.VarianceAmount)
            })
            .ToListAsync(cancellationToken);

        var openCount = sessionAggs.Where(a => a.Status == CashSessionStatus.Open).Sum(a => a.Count);
        var discrepancyCount = sessionAggs.Where(a => a.Status == CashSessionStatus.ClosedWithVariance).Sum(a => a.Count);
        var totalSettled = sessionAggs
            .Where(a => a.Status is CashSessionStatus.Closed or CashSessionStatus.ClosedWithVariance)
            .Sum(a => a.SettledSum);
        var netVariance = sessionAggs
            .Where(a => a.Status is CashSessionStatus.Closed or CashSessionStatus.ClosedWithVariance)
            .Sum(a => a.VarianceSum);

        return new FinancialOverviewDto(
            settings.Currency?.Code ?? "JOD",
            settings.Currency?.MinorUnit ?? 3,
            expectedCodUncollected,
            totalLedgerCollected,
            unsettledCollected,
            totalSettled,
            netVariance,
            openCount,
            discrepancyCount);
    }

    public async Task<PagedCodLedgerResponse> GetLedgerAsync(
        Guid storeId,
        Guid? orderId,
        int page,
        int pageSize,
        CancellationToken cancellationToken = default)
    {
        var safePage = Math.Max(1, page);
        var safePageSize = Math.Clamp(pageSize <= 0 ? DefaultPageSize : pageSize, 1, MaxPageSize);

        var query = from e in _dbContext.CodCollectionLedgerEntries.AsNoTracking()
                    join o in _dbContext.Orders.AsNoTracking() on e.OrderId equals o.Id
                    where e.StoreId == storeId
                    select new { Entry = e, o.OrderNumber };

        if (orderId.HasValue && orderId.Value != Guid.Empty)
        {
            query = query.Where(x => x.Entry.OrderId == orderId.Value);
        }

        var totalCount = await query.CountAsync(cancellationToken);
        var totalPages = totalCount == 0 ? 0 : (int)Math.Ceiling(totalCount / (double)safePageSize);

        var rows = await query
            .OrderByDescending(x => x.Entry.OccurredAtUtc)
            .ThenByDescending(x => x.Entry.Id)
            .Skip((safePage - 1) * safePageSize)
            .Take(safePageSize)
            .ToListAsync(cancellationToken);

        var items = rows.Select(r => MapEntry(r.Entry, r.OrderNumber)).ToList();
        return new PagedCodLedgerResponse(items, totalCount, safePage, safePageSize, totalPages);
    }

    public async Task<CodLedgerEntryDto> RecordAdjustmentAsync(
        Guid storeId,
        Guid actorUserId,
        RecordCodAdjustmentCommand command,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(command);

        var idempotencyKey = string.IsNullOrWhiteSpace(command.IdempotencyKey)
            ? null
            : command.IdempotencyKey.Trim();

        if (idempotencyKey is not null)
        {
            var existing = await (
                from e in _dbContext.CodCollectionLedgerEntries.AsNoTracking()
                join o in _dbContext.Orders.AsNoTracking() on e.OrderId equals o.Id
                where e.StoreId == storeId && e.IdempotencyKey == idempotencyKey
                select new { Entry = e, o.OrderNumber })
                .SingleOrDefaultAsync(cancellationToken);

            if (existing is not null)
            {
                return ResolveAdjustmentReplay(existing.Entry, existing.OrderNumber, command);
            }
        }

        var order = await _dbContext.Orders
            .AsNoTracking()
            .Where(o => o.StoreId == storeId && o.Id == command.OrderId)
            .Select(o => new { o.Id, o.OrderNumber, o.CurrencyCode })
            .SingleOrDefaultAsync(cancellationToken)
            ?? throw new KeyNotFoundException($"Order '{command.OrderId}' was not found in store.");

        if (command.ParentEntryId.HasValue)
        {
            var parentExists = await _dbContext.CodCollectionLedgerEntries
                .AsNoTracking()
                .AnyAsync(
                    e => e.StoreId == storeId && e.Id == command.ParentEntryId.Value && e.OrderId == order.Id,
                    cancellationToken);
            if (!parentExists)
            {
                throw new InvalidOperationException("ParentEntryId does not belong to the specified order in this store.");
            }
        }

        var now = _timeProvider.GetUtcNow();
        var id = Guid.NewGuid();
        var refCode = $"ADJ-{order.OrderNumber}-{id.ToString("N")[..6].ToUpperInvariant()}";

        var entry = CodCollectionLedgerEntry.CreateCorrection(
            id,
            storeId,
            order.Id,
            command.ParentEntryId,
            command.EntryType,
            command.AmountDelta,
            order.CurrencyCode,
            refCode,
            actorUserId,
            command.Reason,
            now,
            idempotencyKey);

        _dbContext.CodCollectionLedgerEntries.Add(entry);
        try
        {
            await _dbContext.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException ex) when (
            idempotencyKey is not null && IsCodAdjustmentIdempotencyUniqueViolation(ex))
        {
            _dbContext.Entry(entry).State = EntityState.Detached;

            var winner = await (
                from e in _dbContext.CodCollectionLedgerEntries.AsNoTracking()
                join o in _dbContext.Orders.AsNoTracking() on e.OrderId equals o.Id
                where e.StoreId == storeId && e.IdempotencyKey == idempotencyKey
                select new { Entry = e, o.OrderNumber })
                .SingleOrDefaultAsync(cancellationToken);

            if (winner is null)
            {
                throw;
            }

            return ResolveAdjustmentReplay(winner.Entry, winner.OrderNumber, command);
        }

        return MapEntry(entry, order.OrderNumber);
    }

    public async Task<PagedCashSessionsResponse> GetSessionsAsync(
        Guid storeId,
        int page,
        int pageSize,
        CancellationToken cancellationToken = default)
    {
        var safePage = Math.Max(1, page);
        var safePageSize = Math.Clamp(pageSize <= 0 ? DefaultPageSize : pageSize, 1, MaxPageSize);

        var query = _dbContext.CashReconciliationSessions
            .AsNoTracking()
            .Where(s => s.StoreId == storeId);

        var totalCount = await query.CountAsync(cancellationToken);
        var totalPages = totalCount == 0 ? 0 : (int)Math.Ceiling(totalCount / (double)safePageSize);

        var sessions = await query
            .OrderByDescending(s => s.OpenedAtUtc)
            .ThenByDescending(s => s.Id)
            .Skip((safePage - 1) * safePageSize)
            .Take(safePageSize)
            .ToListAsync(cancellationToken);

        var sessionIds = sessions.Select(s => s.Id).ToList();
        var counts = sessionIds.Count == 0
            ? new Dictionary<Guid, int>()
            : await _dbContext.CodCollectionLedgerEntries
                .AsNoTracking()
                .Where(e => e.StoreId == storeId && e.CashSessionId != null && sessionIds.Contains(e.CashSessionId.Value))
                .GroupBy(e => e.CashSessionId!.Value)
                .Select(g => new { SessionId = g.Key, Count = g.Count() })
                .ToDictionaryAsync(x => x.SessionId, x => x.Count, cancellationToken);

        return new PagedCashSessionsResponse(
            sessions.Select(s => MapSession(s, counts.GetValueOrDefault(s.Id))).ToList(),
            totalCount,
            safePage,
            safePageSize,
            totalPages);
    }

    public async Task<CashReconciliationSessionDto?> GetSessionByIdAsync(
        Guid storeId,
        Guid sessionId,
        CancellationToken cancellationToken = default)
    {
        var session = await _dbContext.CashReconciliationSessions
            .AsNoTracking()
            .SingleOrDefaultAsync(s => s.StoreId == storeId && s.Id == sessionId, cancellationToken);

        if (session is null) return null;

        var count = await _dbContext.CodCollectionLedgerEntries
            .AsNoTracking()
            .CountAsync(e => e.StoreId == storeId && e.CashSessionId == sessionId, cancellationToken);

        return MapSession(session, count);
    }

    public async Task<CashReconciliationSessionDto> OpenSessionAsync(
        Guid storeId,
        Guid actorUserId,
        OpenCashSessionCommand command,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(command);

        var settings = await _dbContext.StoreSettings
            .AsNoTracking()
            .Include(ss => ss.Currency)
            .SingleOrDefaultAsync(ss => ss.StoreId == storeId, cancellationToken)
            ?? throw new InvalidOperationException($"StoreSettings not found for store '{storeId}'.");

        var now = _timeProvider.GetUtcNow();
        var sessionId = Guid.NewGuid();
        var reference = string.IsNullOrWhiteSpace(command.SessionReference)
            ? $"CS-{now:yyyyMMdd}-{sessionId.ToString("N")[..6].ToUpperInvariant()}"
            : command.SessionReference.Trim();

        if (_dbContext.Database.IsRelational())
        {
            await using var tx = await _dbContext.Database.BeginTransactionAsync(cancellationToken);

            // The store-scoped transaction lock must be held before selecting unallocated ledger rows.
            // This serializes automatic and explicit session allocation across independent DbContexts.
            await AcquireCashAllocationLockAsync(storeId, cancellationToken);

            var result = await CreateAndAttachSessionAsync();
            await tx.CommitAsync(cancellationToken);
            return result;
        }

        return await CreateAndAttachSessionAsync();

        async Task<CashReconciliationSessionDto> CreateAndAttachSessionAsync()
        {
            List<CodCollectionLedgerEntry> entriesToAttach;
            if (command.LedgerEntryIds is { Count: > 0 })
            {
                var requestedIds = command.LedgerEntryIds.Distinct().ToList();
                entriesToAttach = await _dbContext.CodCollectionLedgerEntries
                    .Where(e => e.StoreId == storeId && requestedIds.Contains(e.Id) && e.CashSessionId == null)
                    .OrderBy(e => e.OccurredAtUtc)
                    .ThenBy(e => e.Id)
                    .ToListAsync(cancellationToken);

                if (entriesToAttach.Count != requestedIds.Count)
                {
                    throw new InvalidOperationException("One or more requested ledger entries are missing, belong to another store, or are already attached to a session.");
                }
            }
            else
            {
                entriesToAttach = await _dbContext.CodCollectionLedgerEntries
                    .Where(e => e.StoreId == storeId && e.CashSessionId == null)
                    .OrderBy(e => e.OccurredAtUtc)
                    .ThenBy(e => e.Id)
                    .Take(200)
                    .ToListAsync(cancellationToken);
            }

            if (entriesToAttach.Count == 0)
            {
                throw new InvalidOperationException("No unsettled COD ledger entries are available to open a reconciliation session.");
            }

            var expectedAmount = entriesToAttach.Sum(e => e.CollectedAmount);
            var session = CashReconciliationSession.Open(
                sessionId,
                storeId,
                reference,
                settings.Currency?.Code ?? "JOD",
                expectedAmount,
                actorUserId,
                now);

            _dbContext.CashReconciliationSessions.Add(session);
            foreach (var entry in entriesToAttach)
            {
                entry.AttachToSession(sessionId);
            }

            await _dbContext.SaveChangesAsync(cancellationToken);
            return MapSession(session, entriesToAttach.Count);
        }
    }

    public async Task<CashReconciliationSessionDto?> CloseSessionAsync(
        Guid storeId,
        Guid actorUserId,
        Guid sessionId,
        CloseCashSessionCommand command,
        IfMatchPrecondition ifMatch,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(command);
        ArgumentNullException.ThrowIfNull(ifMatch);

        var session = await _dbContext.CashReconciliationSessions
            .SingleOrDefaultAsync(s => s.StoreId == storeId && s.Id == sessionId, cancellationToken);
        if (session is null)
        {
            return null;
        }

        ifMatch.EnsureMatches(session.RowVersion, "cash reconciliation session");
        session.Close(command.CountedRemittedAmount, command.VarianceReason, actorUserId, _timeProvider.GetUtcNow());

        await _dbContext.SaveChangesAsync(cancellationToken);

        var count = await _dbContext.CodCollectionLedgerEntries
            .AsNoTracking()
            .CountAsync(e => e.StoreId == storeId && e.CashSessionId == sessionId, cancellationToken);

        return MapSession(session, count);
    }

    private async Task AcquireCashAllocationLockAsync(Guid storeId, CancellationToken cancellationToken)
    {
        if (!string.Equals(
                _dbContext.Database.ProviderName,
                "Microsoft.EntityFrameworkCore.SqlServer",
                StringComparison.Ordinal))
        {
            return;
        }

        if (_dbContext.Database.CurrentTransaction is null)
        {
            throw new InvalidOperationException("COD cash-session allocation requires an active transaction.");
        }

        var resource = $"RetailFlow:CashAllocation:{storeId:N}";
        await _dbContext.Database.ExecuteSqlInterpolatedAsync($"""
            DECLARE @lockResult int;
            EXEC @lockResult = sys.sp_getapplock
                @Resource = {resource},
                @LockMode = N'Exclusive',
                @LockOwner = N'Transaction',
                @LockTimeout = 15000,
                @DbPrincipal = N'public';
            IF @lockResult < 0
                THROW 51021, 'Unable to acquire the store COD allocation lock.', 1;
            """, cancellationToken);
    }

    private static CodLedgerEntryDto ResolveAdjustmentReplay(
        CodCollectionLedgerEntry existing,
        string orderNumber,
        RecordCodAdjustmentCommand command)
    {
        var reason = command.Reason.Trim();
        if (existing.OrderId != command.OrderId ||
            existing.ParentEntryId != command.ParentEntryId ||
            existing.EntryType != command.EntryType ||
            existing.CollectedAmount != command.AmountDelta ||
            !string.Equals(existing.Reason, reason, StringComparison.Ordinal))
        {
            throw new IdempotencyPayloadMismatchException(
                "Idempotency-Key was already used with a different COD ledger adjustment payload.");
        }

        return MapEntry(existing, orderNumber);
    }

    private static bool IsCodAdjustmentIdempotencyUniqueViolation(DbUpdateException exception)
    {
        for (Exception? current = exception; current is not null; current = current.InnerException)
        {
            if (current is SqlException sqlException &&
                sqlException.Number is 2601 or 2627 &&
                sqlException.Message.Contains(
                    "UX_CodCollectionLedger_StoreId_IdempotencyKey",
                    StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }
        }

        return false;
    }

    private static CodLedgerEntryDto MapEntry(CodCollectionLedgerEntry e, string orderNumber) =>
        new(
            e.Id,
            e.OrderId,
            orderNumber,
            e.EntryType,
            e.ExpectedAmount,
            e.CollectedAmount,
            e.CurrencyCode,
            e.CollectionReference,
            e.ParentEntryId,
            e.CashSessionId,
            e.ActorUserId,
            e.Reason,
            e.OccurredAtUtc);

    private static CashReconciliationSessionDto MapSession(CashReconciliationSession s, int attachedCount) =>
        new(
            s.Id,
            s.SessionReference,
            s.Status,
            s.CurrencyCode,
            s.ExpectedAmount,
            s.CountedRemittedAmount,
            s.VarianceAmount,
            s.VarianceReason,
            s.OpenedByUserId,
            s.OpenedAtUtc,
            s.ClosedByUserId,
            s.ClosedAtUtc,
            attachedCount,
            Convert.ToBase64String(s.RowVersion));
}
