using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Diagnostics.HealthChecks;

using RetailFlow.Infrastructure.Persistence;

namespace RetailFlow.Api.Hosting;

/// <summary>
/// Reports degraded health when email outbox messages are dead-lettered or stale in Pending state.
/// </summary>
public sealed class EmailOutboxHealthCheck : IHealthCheck
{
    private static readonly TimeSpan StalePendingThreshold = TimeSpan.FromMinutes(15);

    private readonly RetailFlowDbContext _dbContext;
    private readonly TimeProvider _timeProvider;

    public EmailOutboxHealthCheck(RetailFlowDbContext dbContext, TimeProvider timeProvider)
    {
        _dbContext = dbContext;
        _timeProvider = timeProvider;
    }

    public async Task<HealthCheckResult> CheckHealthAsync(
        HealthCheckContext context,
        CancellationToken cancellationToken = default)
    {
        try
        {
            var staleCutoff = _timeProvider.GetUtcNow() - StalePendingThreshold;
            var stalePendingCount = await _dbContext.EmailOutboxMessages
                .AsNoTracking()
                .CountAsync(
                    m => m.Status == EmailOutboxStatus.Pending && m.CreatedAtUtc < staleCutoff,
                    cancellationToken);

            var deadLetterCount = await _dbContext.EmailOutboxMessages
                .AsNoTracking()
                .CountAsync(m => m.Status == EmailOutboxStatus.DeadLettered, cancellationToken);

            var data = new Dictionary<string, object>
            {
                ["stalePendingCount"] = stalePendingCount,
                ["deadLetterCount"] = deadLetterCount
            };

            if (stalePendingCount > 0 || deadLetterCount > 0)
            {
                return HealthCheckResult.Degraded(
                    "Email outbox has stale pending or dead-lettered messages.",
                    data: data);
            }

            return HealthCheckResult.Healthy("Email outbox is healthy.", data: data);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch
        {
            return HealthCheckResult.Degraded("Email outbox health check could not be evaluated.");
        }
    }
}
