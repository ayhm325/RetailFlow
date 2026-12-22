using System.Threading.RateLimiting;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.Extensions.Options;
using RetailFlow.Application.Identity;
using RetailFlow.Infrastructure.Identity;

namespace RetailFlow.Api.Hosting;

public static partial class ProductHostExtensions
{
    private static void ConfigureRateLimiting(
        IServiceCollection services,
        IConfiguration configuration,
        IHostEnvironment environment)
    {
        services.Configure<RateLimitingOptions>(configuration.GetSection("RateLimiting"));
        services.AddSingleton<IValidateOptions<RateLimitingOptions>, RateLimitingOptionsValidator>();
        services.AddOptions<RateLimitingOptions>().ValidateOnStart();
        services.AddRateLimiter();
        services.AddOptions<RateLimiterOptions>()
            .Configure<IOptions<RateLimitingOptions>>((options, rateLimitOptions) =>
            {
                var settings = rateLimitOptions.Value;
                options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
                options.OnRejected = async (context, cancellationToken) =>
                {
                    RetailFlowTelemetry.RateLimitRejections.Add(1);
                    var loggerFactory = context.HttpContext.RequestServices.GetService<ILoggerFactory>();
                    loggerFactory?.CreateLogger("RetailFlow.Audit.Security")
                        .LogWarning("Audit: RateLimitExceeded Path={Path}", context.HttpContext.Request.Path.Value);

                    context.HttpContext.Response.StatusCode = StatusCodes.Status429TooManyRequests;
                    if (context.Lease.TryGetMetadata(MetadataName.RetryAfter, out var retryAfter))
                    {
                        context.HttpContext.Response.Headers.RetryAfter =
                            ((int)Math.Ceiling(retryAfter.TotalSeconds)).ToString();
                    }

                    var problemDetailsService = context.HttpContext.RequestServices.GetService<IProblemDetailsService>();
                    if (problemDetailsService is not null)
                    {
                        await problemDetailsService.WriteAsync(new ProblemDetailsContext
                        {
                            HttpContext = context.HttpContext,
                            ProblemDetails = new ProblemDetails
                            {
                                Status = StatusCodes.Status429TooManyRequests,
                                Title = "Too Many Requests",
                                Detail = "Rate limit exceeded. Please retry later."
                            }
                        });
                    }
                };

                var degradedCatalogLimiter = PartitionedRateLimiter.Create<string, string>(key =>
                {
                    var degradedLimit = Math.Max(1, Math.Min(settings.PermitLimit, settings.DegradedPublicPermitLimit));
                    var degradedWindow = TimeSpan.FromSeconds(Math.Max(1, settings.WindowSeconds));
                    return RateLimitPartition.GetTokenBucketLimiter(
                        key,
                        _ => new TokenBucketRateLimiterOptions
                        {
                            TokenLimit = degradedLimit,
                            TokensPerPeriod = degradedLimit,
                            ReplenishmentPeriod = degradedWindow,
                            QueueLimit = 0,
                            AutoReplenishment = true
                        });
                });

                options.GlobalLimiter = PartitionedRateLimiter.Create<HttpContext, string>(httpContext =>
                {
                    var requestPath = httpContext.Request.Path;
                    if (requestPath.StartsWithSegments("/health/live", StringComparison.OrdinalIgnoreCase))
                    {
                        // Liveness must remain cheap and independent of dependency availability.
                        return RateLimitPartition.GetNoLimiter("health-live");
                    }

                    if (requestPath.StartsWithSegments("/health", StringComparison.OrdinalIgnoreCase))
                    {
                        var healthIp = httpContext.Connection.RemoteIpAddress?.ToString() ?? "unknown";
                        var healthPartition = $"health-ready:ip:{healthIp}";
                        return RateLimitPartition.GetFixedWindowLimiter(
                            healthPartition,
                            _ => new FixedWindowRateLimiterOptions
                            {
                                PermitLimit = settings.HealthPermitLimit,
                                Window = TimeSpan.FromSeconds(settings.HealthWindowSeconds),
                                QueueLimit = 0,
                                AutoReplenishment = true
                            });
                    }

                    var ip = httpContext.Connection.RemoteIpAddress?.ToString() ?? "unknown";
                    var windowSeconds = Math.Max(1, settings.WindowSeconds);
                    var window = TimeSpan.FromSeconds(windowSeconds);

                    if (IsStaticOrSpaAssetRequest(httpContext.Request))
                    {
                        // SPA HTML/static assets remain locally rate-limited without depending on Redis.
                        var staticLimit = Math.Max(1, settings.PermitLimit);
                        return RateLimitPartition.GetTokenBucketLimiter(
                            $"static:ip:{ip}",
                            _ => new TokenBucketRateLimiterOptions
                            {
                                TokenLimit = staticLimit,
                                TokensPerPeriod = staticLimit,
                                ReplenishmentPeriod = window,
                                QueueLimit = 0,
                                AutoReplenishment = true
                            });
                    }

                    var isSensitiveAuth = IsSensitiveAuthPath(httpContext.Request.Path);
                    var isPublicCatalogRead = IsPublicCatalogReadPath(httpContext.Request);
                    var partitionKey = isSensitiveAuth
                        ? $"auth:ip:{ip}"
                        : isPublicCatalogRead
                            ? $"catalog:ip:{ip}"
                            : BuildRateLimitPartitionKey(httpContext.Request.Path, ip);

                    var limit = isSensitiveAuth
                        ? Math.Min(Math.Max(1, settings.AuthPermitLimit), Math.Max(1, settings.PermitLimit))
                        : Math.Max(1, settings.PermitLimit);

                    var limiterService = httpContext.RequestServices.GetService<IAccountRateLimiter>();
                    if (limiterService is RedisAccountRateLimiter redisLimiter &&
                        (!environment.IsDevelopment() || redisLimiter.IsConnected))
                    {
                        var logger = httpContext.RequestServices.GetService<ILoggerFactory>()?.CreateLogger("RetailFlow.Security.RateLimiter");
                        return RateLimitPartition.Get(
                            partitionKey,
                            key => new RedisHttpPartitionRateLimiter(
                                redisLimiter,
                                key,
                                limit,
                                windowSeconds,
                                isPublicCatalogRead ? degradedCatalogLimiter : null,
                                $"degraded:ip:{ip}",
                                logger));
                    }

                    if (!environment.IsDevelopment() && limiterService is not InMemoryAccountRateLimiter)
                    {
                        if (isPublicCatalogRead)
                        {
                            RetailFlowTelemetry.RateLimitDegradedFallbacks.Add(1);
                            return RateLimitPartition.Get(
                                $"degraded:ip:{ip}",
                                key => new DegradedFallbackRateLimiter(degradedCatalogLimiter, key));
                        }

                        return RateLimitPartition.Get(
                            partitionKey,
                            _ => new FailClosedRateLimiter());
                    }

                    if (isSensitiveAuth)
                    {
                        return RateLimitPartition.GetSlidingWindowLimiter(
                            partitionKey,
                            _ => new SlidingWindowRateLimiterOptions
                            {
                                PermitLimit = limit,
                                Window = window,
                                SegmentsPerWindow = Math.Min(4, limit),
                                QueueLimit = 0,
                                AutoReplenishment = true
                            });
                    }

                    return RateLimitPartition.GetTokenBucketLimiter(
                        partitionKey,
                        _ => new TokenBucketRateLimiterOptions
                        {
                            TokenLimit = limit,
                            TokensPerPeriod = limit,
                            ReplenishmentPeriod = window,
                            QueueLimit = 0,
                            AutoReplenishment = true
                        });
                });

                options.AddConcurrencyLimiter("expensive-order", concurrency =>
                {
                    concurrency.PermitLimit = Math.Max(1, settings.ExpensiveConcurrencyLimit);
                    concurrency.QueueLimit = 0;
                    concurrency.QueueProcessingOrder = QueueProcessingOrder.OldestFirst;
                });
            });
    }

    private static string BuildRateLimitPartitionKey(PathString path, string ip)
    {
        // SEC-002: GlobalLimiter executes before store resolution; never partition by raw untrusted URL slugs
        // to prevent high-cardinality Redis key exhaustion and per-IP rate-limit bypasses.
        return $"global:ip:{ip}";
    }

    private sealed class RateLimitingOptions
    {
        public int PermitLimit { get; set; } = 120;
        public int AuthPermitLimit { get; set; } = 20;
        public int DegradedPublicPermitLimit { get; set; } = 30;
        public int WindowSeconds { get; set; } = 60;
        public int HealthPermitLimit { get; set; } = 30;
        public int HealthWindowSeconds { get; set; } = 60;
        public int ExpensiveConcurrencyLimit { get; set; } = 20;
    }

    private sealed class RateLimitingOptionsValidator : IValidateOptions<RateLimitingOptions>
    {
        public ValidateOptionsResult Validate(string? name, RateLimitingOptions options)
        {
            if (options.PermitLimit < 1 ||
                options.AuthPermitLimit < 1 ||
                options.WindowSeconds < 1 ||
                options.HealthPermitLimit < 1 ||
                options.HealthWindowSeconds < 1 ||
                options.ExpensiveConcurrencyLimit < 1)
            {
                return ValidateOptionsResult.Fail("RateLimiting limits and window seconds must be at least 1.");
            }

            return ValidateOptionsResult.Success;
        }
    }

    private sealed class RedisHttpPartitionRateLimiter(
        RedisAccountRateLimiter redisLimiter,
        string partitionKey,
        int permitLimit,
        int windowSeconds,
        PartitionedRateLimiter<string>? degradedFallback = null,
        string? degradedPartitionKey = null,
        ILogger? logger = null) : RateLimiter
    {
        public override TimeSpan? IdleDuration => null;

        public override RateLimiterStatistics? GetStatistics() => null;

        protected override RateLimitLease AttemptAcquireCore(int permitCount) =>
            new SimpleRateLimitLease(isAcquired: false, retryAfterSeconds: null);

        protected override async ValueTask<RateLimitLease> AcquireAsyncCore(
            int permitCount,
            CancellationToken cancellationToken)
        {
            var sw = System.Diagnostics.Stopwatch.StartNew();
            try
            {
                var (allowed, retryAfterSeconds) = await redisLimiter.TryAcquireHttpPartitionAsync(
                    partitionKey,
                    permitLimit,
                    windowSeconds,
                    cancellationToken);
                sw.Stop();
                RetailFlowTelemetry.RedisLimiterDurationMs.Record(sw.Elapsed.TotalMilliseconds);

                return allowed
                    ? new SimpleRateLimitLease(isAcquired: true, retryAfterSeconds: null)
                    : new SimpleRateLimitLease(isAcquired: false, retryAfterSeconds: retryAfterSeconds);
            }
            catch (RateLimitServiceUnavailableException) when (degradedFallback is not null && !string.IsNullOrWhiteSpace(degradedPartitionKey))
            {
                sw.Stop();
                RetailFlowTelemetry.RedisLimiterDurationMs.Record(sw.Elapsed.TotalMilliseconds);
                RetailFlowTelemetry.RateLimitDegradedFallbacks.Add(1);
                logger?.LogWarning("Audit: PublicCatalogDegradedRateLimiterActive CircuitState={CircuitState}", redisLimiter.CircuitState);
                return await degradedFallback.AcquireAsync(degradedPartitionKey, permitCount, cancellationToken);
            }
        }

        private sealed class SimpleRateLimitLease(bool isAcquired, int? retryAfterSeconds) : RateLimitLease
        {
            public override bool IsAcquired => isAcquired;

            public override IEnumerable<string> MetadataNames =>
                retryAfterSeconds.HasValue ? [MetadataName.RetryAfter.Name] : [];

            public override bool TryGetMetadata(string metadataName, out object? metadata)
            {
                if (retryAfterSeconds.HasValue &&
                    string.Equals(metadataName, MetadataName.RetryAfter.Name, StringComparison.Ordinal))
                {
                    metadata = TimeSpan.FromSeconds(retryAfterSeconds.Value);
                    return true;
                }

                metadata = null;
                return false;
            }
        }
    }

    private sealed class DegradedFallbackRateLimiter(
        PartitionedRateLimiter<string> fallback,
        string partitionKey) : RateLimiter
    {
        public override TimeSpan? IdleDuration => null;
        public override RateLimiterStatistics? GetStatistics() => null;

        protected override RateLimitLease AttemptAcquireCore(int permitCount) =>
            fallback.AttemptAcquire(partitionKey, permitCount);

        protected override ValueTask<RateLimitLease> AcquireAsyncCore(int permitCount, CancellationToken cancellationToken) =>
            fallback.AcquireAsync(partitionKey, permitCount, cancellationToken);
    }

    private sealed class FailClosedRateLimiter : RateLimiter
    {
        public override TimeSpan? IdleDuration => null;
        public override RateLimiterStatistics? GetStatistics() => null;

        protected override RateLimitLease AttemptAcquireCore(int permitCount) =>
            throw new RateLimitServiceUnavailableException();

        protected override ValueTask<RateLimitLease> AcquireAsyncCore(int permitCount, CancellationToken cancellationToken) =>
            throw new RateLimitServiceUnavailableException();
    }
}
