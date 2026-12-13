using Microsoft.Extensions.Diagnostics.HealthChecks;

using RetailFlow.Application.Identity;
using RetailFlow.Infrastructure.Identity;

namespace RetailFlow.Api.Hosting;

/// <summary>
/// Verifies distributed Redis rate-limiter connectivity for /health/ready outside Development
/// (or in Development when Redis rate limiting is explicitly enabled).
/// </summary>
public sealed class RedisRateLimiterHealthCheck : IHealthCheck
{
    private static readonly TimeSpan DefaultPingTimeout = TimeSpan.FromSeconds(3);

    private readonly IAccountRateLimiter _rateLimiter;
    private readonly IHostEnvironment _environment;

    public RedisRateLimiterHealthCheck(
        IAccountRateLimiter rateLimiter,
        IHostEnvironment environment)
    {
        _rateLimiter = rateLimiter;
        _environment = environment;
    }

    public async Task<HealthCheckResult> CheckHealthAsync(
        HealthCheckContext context,
        CancellationToken cancellationToken = default)
    {
        if (_rateLimiter is not RedisAccountRateLimiter redisLimiter)
        {
            return _environment.IsDevelopment()
                ? HealthCheckResult.Healthy("Redis rate limiting is disabled in Development (InMemory active).")
                : HealthCheckResult.Unhealthy("Distributed Redis rate limiter is not active outside Development.");
        }

        var timeout = context.Registration.Timeout > TimeSpan.Zero && context.Registration.Timeout < DefaultPingTimeout
            ? context.Registration.Timeout
            : DefaultPingTimeout;

        using var timeoutCts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeoutCts.CancelAfter(timeout);

        var (isReady, reason) = await redisLimiter.CheckConnectivityAsync(timeoutCts.Token);
        return isReady
            ? HealthCheckResult.Healthy(reason)
            : HealthCheckResult.Unhealthy(reason);
    }
}
