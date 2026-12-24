using System.Text;
using Microsoft.EntityFrameworkCore;
using RetailFlow.Application.Stores;
using RetailFlow.Domain.Stores;
using RetailFlow.Infrastructure.Persistence;

namespace RetailFlow.Infrastructure.Stores;

public sealed class PlatformAuditLogService : IPlatformAuditLogService
{
    public const int MaxExportRows = 5000;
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
            ipAddress: command.IpAddress,
            targetType: command.TargetType,
            targetId: command.TargetId,
            outcome: command.Outcome);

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

        var dbQuery = BuildFilteredQuery(query);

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
                x.IpAddress,
                x.TargetType,
                x.TargetId,
                x.Outcome))
            .ToListAsync(cancellationToken);

        return new PagedPlatformAuditLogsDto(items, totalCount, page, pageSize);
    }

    public async Task<byte[]> ExportCsvAsync(
        PlatformAuditLogQuery query,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);

        var rows = await BuildFilteredQuery(query)
            .OrderByDescending(x => x.CreatedAtUtc)
            .ThenByDescending(x => x.Id)
            .Take(MaxExportRows)
            .Select(x => new
            {
                x.CreatedAtUtc,
                x.Action,
                x.Outcome,
                x.TargetType,
                x.TargetId,
                x.ActorEmail,
                x.ActorUserId,
                x.TargetStoreSlug,
                x.TargetStoreId,
                x.Summary,
                x.Reason,
                x.CorrelationId,
                x.IpAddress,
            })
            .ToListAsync(cancellationToken);

        var sb = new StringBuilder();
        sb.Append('\uFEFF');
        sb.AppendLine("TimestampUtc,Action,Outcome,TargetType,TargetId,ActorEmail,ActorUserId,TargetStoreSlug,TargetStoreId,Summary,Reason,CorrelationId,IpAddress");
        foreach (var r in rows)
        {
            sb.Append(SanitizeCsvCell(r.CreatedAtUtc.ToString("O"))).Append(',');
            sb.Append(SanitizeCsvCell(r.Action)).Append(',');
            sb.Append(SanitizeCsvCell(r.Outcome)).Append(',');
            sb.Append(SanitizeCsvCell(r.TargetType)).Append(',');
            sb.Append(SanitizeCsvCell(r.TargetId)).Append(',');
            sb.Append(SanitizeCsvCell(r.ActorEmail)).Append(',');
            sb.Append(SanitizeCsvCell(r.ActorUserId?.ToString())).Append(',');
            sb.Append(SanitizeCsvCell(r.TargetStoreSlug)).Append(',');
            sb.Append(SanitizeCsvCell(r.TargetStoreId?.ToString())).Append(',');
            sb.Append(SanitizeCsvCell(r.Summary)).Append(',');
            sb.Append(SanitizeCsvCell(r.Reason)).Append(',');
            sb.Append(SanitizeCsvCell(r.CorrelationId)).Append(',');
            sb.Append(SanitizeCsvCell(r.IpAddress));
            sb.AppendLine();
        }

        return Encoding.UTF8.GetBytes(sb.ToString());
    }

    public static string SanitizeCsvCell(string? value)
    {
        var raw = value ?? string.Empty;
        if (raw.Length > 0 && raw[0] is '=' or '+' or '-' or '@' or '\t' or '\r')
        {
            raw = "'" + raw;
        }

        return "\"" + raw.Replace("\"", "\"\"", StringComparison.Ordinal) + "\"";
    }

    private IQueryable<PlatformAuditLog> BuildFilteredQuery(PlatformAuditLogQuery query)
    {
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

        if (!string.IsNullOrWhiteSpace(query.TargetType))
        {
            var targetType = query.TargetType.Trim();
            dbQuery = dbQuery.Where(x => x.TargetType == targetType);
        }

        if (!string.IsNullOrWhiteSpace(query.TargetId))
        {
            var targetId = query.TargetId.Trim();
            dbQuery = dbQuery.Where(x => x.TargetId == targetId);
        }

        if (!string.IsNullOrWhiteSpace(query.Outcome))
        {
            var outcome = query.Outcome.Trim();
            dbQuery = dbQuery.Where(x => x.Outcome == outcome);
        }

        if (!string.IsNullOrWhiteSpace(query.Search))
        {
            var search = query.Search.Trim();
            dbQuery = dbQuery.Where(x =>
                (x.ActorEmail != null && x.ActorEmail.Contains(search)) ||
                (x.TargetStoreSlug != null && x.TargetStoreSlug.Contains(search)) ||
                (x.Reason != null && x.Reason.Contains(search)) ||
                x.Summary.Contains(search));
        }

        return dbQuery;
    }
}
