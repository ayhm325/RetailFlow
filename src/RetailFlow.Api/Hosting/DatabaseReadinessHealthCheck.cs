using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Diagnostics.HealthChecks;

using RetailFlow.Infrastructure.Persistence;

namespace RetailFlow.Api.Hosting;

/// <summary>
/// Verifies SQL Server connectivity and checks for pending migrations for /health/ready.
/// </summary>
public sealed class DatabaseReadinessHealthCheck : IHealthCheck
{
    private readonly RetailFlowDbContext _dbContext;

    public DatabaseReadinessHealthCheck(RetailFlowDbContext dbContext)
    {
        _dbContext = dbContext;
    }

    public async Task<HealthCheckResult> CheckHealthAsync(
        HealthCheckContext context,
        CancellationToken cancellationToken = default)
    {
        try
        {
            var canConnect = await _dbContext.Database.CanConnectAsync(cancellationToken);
            if (!canConnect)
            {
                return HealthCheckResult.Unhealthy("Database readiness check failed.");
            }

            if (_dbContext.Database.IsSqlServer())
            {
                var pending = (await _dbContext.Database.GetPendingMigrationsAsync(cancellationToken)).ToList();
                if (pending.Count > 0)
                {
                    return HealthCheckResult.Degraded(
                        "Database connection succeeded, but pending migrations were detected.",
                        data: new Dictionary<string, object> { ["pendingMigrationsCount"] = pending.Count });
                }
            }

            return HealthCheckResult.Healthy("Database connection succeeded.");
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch
        {
            return HealthCheckResult.Unhealthy("Database readiness check failed.");
        }
    }
}
