using Microsoft.EntityFrameworkCore;
using RetailFlow.Application.Stores;
using RetailFlow.Domain.Stores;
using RetailFlow.Infrastructure.Persistence;

namespace RetailFlow.Infrastructure.Stores;

public sealed class PlatformAuditLogService : IPlatformAuditLogService
{
    private const int DefaultPageSize = 20;
    private const int MaxPageSize = 100;

    private readonly RetailFlowDbContext _dbContext;
    private readonly TimeProvider _timeProvider;

    public PlatformAuditLogService(
        RetailFlowDbContext dbContext,
        TimeProvider timeProvider)
    {
        ArgumentNullException.ThrowIfNull(dbContext);
        ArgumentNullException.ThrowIfNull(timeProvider);
        _dbContext = dbContext;
        _timeProvider = timeProvider;
    }

    public async Task RecordAsync(
        RecordPlatformAuditLogCommand command,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);

        var entry = PlatformAuditLog.Create(
            id: Guid.NewGuid(),
            action: command.Action,
            summary: command.Summary,
            createdAtUtc: _timeProvider.GetUtcNow(),
            actorUserId: command.ActorUserId,
            actorEmail: command.ActorEmail,
            targetStoreId: command.TargetStoreId,
            targetStoreSlug: command.TargetStoreSlug,
            metadataJson: command.MetadataJson,
            reason: command.Reason,
            correlationId: command.CorrelationId,
            ipAddress: command.IpAddress);

        _dbContext.PlatformAuditLogs.Add(entry);
        await _dbContext.SaveChangesAsync(cancellationToken);
    }

    public async Task<PagedPlatformAuditLogsDto> ListAsync(
        PlatformAuditLogQuery query,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);

        var page = query.Page < 1 ? 1 : query.Page;
        var pageSize = query.PageSize switch
        {
            < 1 => DefaultPageSize,
            > MaxPageSize => MaxPageSize,
            _ => query.PageSize,
        };

        var dbQuery = _dbContext.PlatformAuditLogs.AsNoTracking();

        if (!string.IsNullOrWhiteSpace(query.Action))
        {
            var action = query.Action.Trim();
            dbQuery = dbQuery.Where(x => x.Action == action);
        }

        if (query.TargetStoreId.HasValue && query.TargetStoreId.Value != Guid.Empty)
        {
            var storeId = query.TargetStoreId.Value;
            dbQuery = dbQuery.Where(x => x.TargetStoreId == storeId);
        }

        if (query.FromUtc.HasValue)
        {
            var fromUtc = query.FromUtc.Value.ToUniversalTime();
            dbQuery = dbQuery.Where(x => x.CreatedAtUtc >= fromUtc);
        }

        if (query.ToUtc.HasValue)
        {
            var toUtc = query.ToUtc.Value.ToUniversalTime();
            dbQuery = dbQuery.Where(x => x.CreatedAtUtc <= toUtc);
        }

        if (!string.IsNullOrWhiteSpace(query.ActorEmail))
        {
            var actorEmail = query.ActorEmail.Trim();
            dbQuery = dbQuery.Where(x => x.ActorEmail != null && x.ActorEmail.Contains(actorEmail));
        }

        var totalCount = await dbQuery.CountAsync(cancellationToken);
        var items = await dbQuery
            .OrderByDescending(x => x.CreatedAtUtc)
            .ThenByDescending(x => x.Id)
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .Select(x => new PlatformAuditLogDto(
                x.Id,
                x.ActorUserId,
                x.ActorEmail,
                x.Action,
                x.TargetStoreId,
                x.TargetStoreSlug,
                x.Summary,
                x.MetadataJson,
                x.CreatedAtUtc,
                x.Reason,
                x.CorrelationId,
                x.IpAddress))
            .ToListAsync(cancellationToken);

        return new PagedPlatformAuditLogsDto(items, totalCount, page, pageSize);
    }
}
