namespace RetailFlow.Application.Stores;

public sealed record PlatformHealthComponentDto(
    string Name,
    string Status,
    double DurationMs,
    string? Description);

public sealed record PlatformEmailOutboxSummaryDto(
    int PendingCount,
    int FailedCount,
    DateTimeOffset? OldestPendingAtUtc);

public sealed record PlatformOperationsHealthDto(
    string Status,
    DateTimeOffset CheckedAtUtc,
    string EnvironmentName,
    string ApiVersion,
    IReadOnlyList<PlatformHealthComponentDto> Components,
    PlatformEmailOutboxSummaryDto EmailOutbox);

public interface IPlatformOperationsService
{
    Task<PlatformOperationsHealthDto> GetHealthAsync(
        CancellationToken cancellationToken);
}
