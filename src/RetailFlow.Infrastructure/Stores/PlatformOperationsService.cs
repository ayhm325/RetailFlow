using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using Microsoft.Extensions.Hosting;
using RetailFlow.Application.Stores;
using RetailFlow.Domain.Identity;
using RetailFlow.Infrastructure.Persistence;

namespace RetailFlow.Infrastructure.Stores;

public sealed class PlatformOperationsService : IPlatformOperationsService
{
    private readonly HealthCheckService _healthCheckService;
    private readonly RetailFlowDbContext _dbContext;
    private readonly IHostEnvironment _environment;
    private readonly TimeProvider _timeProvider;

    public PlatformOperationsService(
        HealthCheckService healthCheckService,
        RetailFlowDbContext dbContext,
        IHostEnvironment environment,
        TimeProvider timeProvider)
    {
        ArgumentNullException.ThrowIfNull(healthCheckService);
        ArgumentNullException.ThrowIfNull(dbContext);
        ArgumentNullException.ThrowIfNull(environment);
        ArgumentNullException.ThrowIfNull(timeProvider);
        _healthCheckService = healthCheckService;
        _dbContext = dbContext;
        _environment = environment;
        _timeProvider = timeProvider;
    }

    public async Task<PlatformOperationsHealthDto> GetHealthAsync(CancellationToken cancellationToken)
    {
        var report = await _healthCheckService.CheckHealthAsync(cancellationToken);

        var components = report.Entries
            .OrderBy(e => e.Key, StringComparer.OrdinalIgnoreCase)
            .Select(e => new PlatformHealthComponentDto(
                Name: e.Key,
                Status: e.Value.Status.ToString(),
                DurationMs: Math.Round(e.Value.Duration.TotalMilliseconds, 1),
                Description: RedactDescription(e.Value.Status)))
            .ToList();

        var pendingCount = await _dbContext.EmailOutboxMessages
            .AsNoTracking()
            .CountAsync(m => m.Status == EmailOutboxStatus.Pending, cancellationToken);

        var failedCount = await _dbContext.EmailOutboxMessages
            .AsNoTracking()
            .CountAsync(m => m.Status == EmailOutboxStatus.DeadLettered, cancellationToken);

        var oldestPendingAtUtc = pendingCount > 0
            ? await _dbContext.EmailOutboxMessages
                .AsNoTracking()
                .Where(m => m.Status == EmailOutboxStatus.Pending)
                .OrderBy(m => m.CreatedAtUtc)
                .Select(m => (DateTimeOffset?)m.CreatedAtUtc)
                .FirstOrDefaultAsync(cancellationToken)
            : null;

        var apiVersion = typeof(PlatformOperationsService).Assembly.GetName().Version?.ToString(3) ?? "1.0.0";

        return new PlatformOperationsHealthDto(
            Status: report.Status.ToString(),
            CheckedAtUtc: _timeProvider.GetUtcNow(),
            EnvironmentName: _environment.EnvironmentName,
            ApiVersion: apiVersion,
            Components: components,
            EmailOutbox: new PlatformEmailOutboxSummaryDto(
                PendingCount: pendingCount,
                FailedCount: failedCount,
                OldestPendingAtUtc: oldestPendingAtUtc));
    }

    // Never leak raw exception messages, stack traces, connection strings, or hostnames.
    private static string RedactDescription(HealthStatus status) => status switch
    {
        HealthStatus.Healthy => "Component is responding normally.",
        HealthStatus.Degraded => "Component reported degraded status.",
        _ => "Component health check failed."
    };
}
