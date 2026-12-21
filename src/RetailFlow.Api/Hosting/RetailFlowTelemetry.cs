using System.Diagnostics;
using System.Diagnostics.Metrics;

namespace RetailFlow.Api.Hosting;

/// <summary>
/// Built-in .NET 10 ActivitySource and Meter instrumentation for security and operational events (GAP-015).
/// Compatible with OpenTelemetry exporters when configured at deployment time without introducing external runtime dependencies.
/// </summary>
public static class RetailFlowTelemetry
{
    public const string ServiceName = "RetailFlow.Api";
    public static readonly ActivitySource ActivitySource = new(ServiceName, "1.0.0");
    public static readonly Meter SecurityMeter = new("RetailFlow.Security", "1.0.0");

    public static readonly Counter<long> AuthFailures =
        SecurityMeter.CreateCounter<long>("retailflow.auth.failures", unit: "{attempt}");

    public static readonly Counter<long> RateLimitRejections =
        SecurityMeter.CreateCounter<long>("retailflow.ratelimit.rejections", unit: "{request}");

    public static readonly Counter<long> RateLimitDegradedFallbacks =
        SecurityMeter.CreateCounter<long>("retailflow.ratelimit.degraded_fallbacks", unit: "{request}");

    public static readonly Counter<long> RateLimitServiceUnavailable =
        SecurityMeter.CreateCounter<long>("retailflow.ratelimit.service_unavailable", unit: "{request}");

    public static readonly Histogram<double> RedisLimiterDurationMs =
        SecurityMeter.CreateHistogram<double>("retailflow.redis.limiter.duration_ms", unit: "ms");

    public static readonly Counter<long> TenantBoundaryViolations =
        SecurityMeter.CreateCounter<long>("retailflow.tenant.violations", unit: "{request}");

    public static readonly Counter<long> CsrfRejections =
        SecurityMeter.CreateCounter<long>("retailflow.csrf.rejections", unit: "{request}");

    public static readonly Counter<long> EmailDeliveryFailures =
        SecurityMeter.CreateCounter<long>("retailflow.email.delivery_failures", unit: "{event}");

    public static readonly Counter<long> MaintenanceTaskFailures =
        SecurityMeter.CreateCounter<long>("retailflow.maintenance.task_failures", unit: "{failure}");

    private static readonly HashSet<string> SensitiveKeys = new(StringComparer.OrdinalIgnoreCase)
    {
        "password",
        "token",
        "secret",
        "cookie",
        "authorization",
        "connectionstring",
        "note",
        "email",
        "code",
        "recoverycode"
    };

    public static string RedactValue(string key, string? value)
    {
        if (string.IsNullOrEmpty(value))
        {
            return string.Empty;
        }

        if (SensitiveKeys.Contains(key))
        {
            return "[REDACTED]";
        }

        return value.Length > 128 ? $"{value[..128]}..." : value;
    }

    public static Activity? StartSecurityActivity(string operationName, Guid? storeId = null)
    {
        var activity = ActivitySource.StartActivity(operationName, ActivityKind.Internal);
        if (activity is not null && storeId.HasValue)
        {
            activity.SetTag("retailflow.store_id", storeId.Value.ToString("D"));
        }

        return activity;
    }
}
