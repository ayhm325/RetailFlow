using Microsoft.Extensions.Options;
using OpenTelemetry.Logs;
using OpenTelemetry.Metrics;
using OpenTelemetry.Resources;
using OpenTelemetry.Trace;
using RetailFlow.Infrastructure.Telemetry;

namespace RetailFlow.Api.Hosting;

public sealed class ObservabilityOptions
{
    public const string SectionName = "Observability";

    public string? OtlpEndpoint { get; set; }
    public bool AllowInsecureCollector { get; set; }
}

internal sealed class ObservabilityOptionsValidator : IValidateOptions<ObservabilityOptions>
{
    private readonly IHostEnvironment _environment;

    public ObservabilityOptionsValidator(IHostEnvironment environment)
    {
        _environment = environment;
    }

    public ValidateOptionsResult Validate(string? name, ObservabilityOptions options)
    {
        if (string.IsNullOrWhiteSpace(options.OtlpEndpoint))
        {
            return ValidateOptionsResult.Success;
        }

        if (!Uri.TryCreate(options.OtlpEndpoint.Trim(), UriKind.Absolute, out var uri))
        {
            return ValidateOptionsResult.Fail("Observability:OtlpEndpoint must be an absolute URI when configured.");
        }

        if (!_environment.IsDevelopment()
            && !string.Equals(uri.Scheme, Uri.UriSchemeHttps, StringComparison.OrdinalIgnoreCase)
            && !options.AllowInsecureCollector)
        {
            return ValidateOptionsResult.Fail(
                "Observability:OtlpEndpoint must use HTTPS outside Development unless Observability:AllowInsecureCollector=true for an internal sidecar.");
        }

        return ValidateOptionsResult.Success;
    }
}

internal static class ObservabilitySetup
{
    internal static Uri? ResolveOtlpEndpoint(IConfiguration configuration)
    {
        ArgumentNullException.ThrowIfNull(configuration);

        var configuredEndpoint = configuration[$"{ObservabilityOptions.SectionName}:OtlpEndpoint"];
        if (string.IsNullOrWhiteSpace(configuredEndpoint))
        {
            configuredEndpoint = configuration["OTEL_EXPORTER_OTLP_ENDPOINT"];
        }

        return Uri.TryCreate(configuredEndpoint?.Trim(), UriKind.Absolute, out var endpoint)
            ? endpoint
            : null;
    }

    internal static bool ShouldExportAuditLog(string? category, Microsoft.Extensions.Logging.LogLevel level)
    {
        return category switch
        {
            "RetailFlow.Audit.Security" => level >= Microsoft.Extensions.Logging.LogLevel.Warning,
            "RetailFlow.Audit.Auth" or "RetailFlow.Audit.Platform" =>
                level >= Microsoft.Extensions.Logging.LogLevel.Information,
            _ => false
        };
    }

    public static IServiceCollection AddRetailFlowObservability(
        this IServiceCollection services,
        IConfiguration configuration,
        IHostEnvironment environment)
    {
        services.AddOptions<ObservabilityOptions>()
            .Bind(configuration.GetSection(ObservabilityOptions.SectionName))
            .PostConfigure(options =>
            {
                if (string.IsNullOrWhiteSpace(options.OtlpEndpoint))
                {
                    var envEndpoint = configuration["OTEL_EXPORTER_OTLP_ENDPOINT"];
                    if (!string.IsNullOrWhiteSpace(envEndpoint))
                    {
                        options.OtlpEndpoint = envEndpoint.Trim();
                    }
                }
            });

        services.AddSingleton<IValidateOptions<ObservabilityOptions>>(
            _ => new ObservabilityOptionsValidator(environment));
        services.AddOptions<ObservabilityOptions>().ValidateOnStart();

        var otlpUri = ResolveOtlpEndpoint(configuration);

        // Export explicit audit allowlists only. Auth and platform events carry operational
        // security value; merchant audit events remain local until their wider payload/volume
        // receives a separate PII and retention review. Formatted messages and scopes stay off.
        services.AddLogging(logging =>
        {
            logging.AddFilter<OpenTelemetryLoggerProvider>(ShouldExportAuditLog);

            logging.AddOpenTelemetry(options =>
            {
                options.IncludeFormattedMessage = false;
                options.IncludeScopes = false;

                if (otlpUri is not null)
                {
                    options.AddOtlpExporter(exporter => exporter.Endpoint = otlpUri);
                }
            });
        });

        services.AddOpenTelemetry()
            .ConfigureResource(resource => resource.AddService(
                serviceName: RetailFlowTelemetry.ServiceName,
                serviceVersion: "1.0.0"))
            .WithTracing(tracing =>
            {
                tracing
                    .AddSource(RetailFlowTelemetry.ActivitySource.Name)
                    .AddAspNetCoreInstrumentation(asp =>
                    {
                        // Never emit raw exception details or health-probe noise into distributed traces.
                        asp.RecordException = false;
                        asp.Filter = context =>
                            !context.Request.Path.StartsWithSegments("/health/live")
                            && !context.Request.Path.StartsWithSegments("/health/ready");
                    });

                if (otlpUri is not null)
                {
                    tracing.AddOtlpExporter(otlp => otlp.Endpoint = otlpUri);
                }
            })
            .WithMetrics(metrics =>
            {
                metrics
                    .AddMeter(RetailFlowTelemetry.SecurityMeter.Name)
                    .AddMeter(RetailFlowInfrastructureTelemetry.MeterName)
                    .AddAspNetCoreInstrumentation();

                if (otlpUri is not null)
                {
                    metrics.AddOtlpExporter(otlp => otlp.Endpoint = otlpUri);
                }
            });

        return services;
    }
}
