namespace RetailFlow.Application.Stores;

public sealed record PlatformAuditLogDto(
    Guid Id,
    Guid? ActorUserId,
    string? ActorEmail,
    string Action,
    Guid? TargetStoreId,
    string? TargetStoreSlug,
    string Summary,
    string? MetadataJson,
    DateTimeOffset CreatedAtUtc,
    string? Reason = null,
    string? CorrelationId = null,
    string? IpAddress = null,
    string? TargetType = null,
    string? TargetId = null,
    string Outcome = "Succeeded");

public sealed record PlatformAuditLogQuery(
    string? Action = null,
    Guid? TargetStoreId = null,
    DateTimeOffset? FromUtc = null,
    DateTimeOffset? ToUtc = null,
    int Page = 1,
    int PageSize = 20,
    string? ActorEmail = null,
    string? TargetType = null,
    string? TargetId = null,
    string? Outcome = null,
    string? Search = null);

public sealed record PagedPlatformAuditLogsDto(
    IReadOnlyList<PlatformAuditLogDto> Items,
    int TotalCount,
    int Page,
    int PageSize);

public sealed record RecordPlatformAuditLogCommand(
    string Action,
    string Summary,
    Guid? ActorUserId = null,
    string? ActorEmail = null,
    Guid? TargetStoreId = null,
    string? TargetStoreSlug = null,
    string? MetadataJson = null,
    string? Reason = null,
    string? CorrelationId = null,
    string? IpAddress = null,
    string? TargetType = null,
    string? TargetId = null,
    string? Outcome = null);

public interface IPlatformAuditLogService
{
    Task RecordAsync(
        RecordPlatformAuditLogCommand command,
        CancellationToken cancellationToken);

    Task<PagedPlatformAuditLogsDto> ListAsync(
        PlatformAuditLogQuery query,
        CancellationToken cancellationToken);

    Task<byte[]> ExportCsvAsync(
        PlatformAuditLogQuery query,
        CancellationToken cancellationToken);
}
