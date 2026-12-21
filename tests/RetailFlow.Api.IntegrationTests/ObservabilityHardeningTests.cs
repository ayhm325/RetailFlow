using System.Diagnostics.Metrics;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.FileProviders;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;
using RetailFlow.Api.Hosting;
using RetailFlow.Infrastructure.Telemetry;

namespace RetailFlow.Api.IntegrationTests;

public sealed class ObservabilityHardeningTests
{
    private sealed class FakeHostEnvironment(string environmentName) : IHostEnvironment
    {
        public string EnvironmentName { get; set; } = environmentName;
        public string ApplicationName { get; set; } = "RetailFlow.Api";
        public string ContentRootPath { get; set; } = AppContext.BaseDirectory;
        public IFileProvider ContentRootFileProvider { get; set; } = new NullFileProvider();
    }

    [Fact]
    public void ObservabilityValidator_RejectsHttpOtlpEndpoint_InProduction_WithoutExplicitOptIn()
    {
        var validator = new ObservabilityOptionsValidator(new FakeHostEnvironment(Environments.Production));
        var result = validator.Validate(Options.DefaultName, new ObservabilityOptions
        {
            OtlpEndpoint = "http://collector.internal:4317",
            AllowInsecureCollector = false
        });

        Assert.True(result.Failed);
        Assert.Contains("HTTPS", result.FailureMessage, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void ObservabilityValidator_AllowsHttpsOtlpEndpoint_AndSidecarOptIn_InProduction()
    {
        var validator = new ObservabilityOptionsValidator(new FakeHostEnvironment(Environments.Production));

        var httpsResult = validator.Validate(Options.DefaultName, new ObservabilityOptions
        {
            OtlpEndpoint = "https://otel.example.com:4317"
        });
        Assert.True(httpsResult.Succeeded);

        var sidecarResult = validator.Validate(Options.DefaultName, new ObservabilityOptions
        {
            OtlpEndpoint = "http://otel-collector:4317",
            AllowInsecureCollector = true
        });
        Assert.True(sidecarResult.Succeeded);
    }

    [Fact]
    public void ObservabilitySetup_UsesEnvironmentEndpointWhenSectionValueIsBlank()
    {
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["Observability:OtlpEndpoint"] = " ",
                ["OTEL_EXPORTER_OTLP_ENDPOINT"] = "https://otel.example.com:4318"
            })
            .Build();

        Assert.Equal(
            new Uri("https://otel.example.com:4318"),
            ObservabilitySetup.ResolveOtlpEndpoint(configuration));
    }

    [Fact]
    public void ObservabilitySetup_ReturnsNullWhenNoEndpointIsConfigured()
    {
        var configuration = new ConfigurationBuilder().Build();

        Assert.Null(ObservabilitySetup.ResolveOtlpEndpoint(configuration));
    }

    [Theory]
    [InlineData("RetailFlow.Audit.Security", Microsoft.Extensions.Logging.LogLevel.Warning, true)]
    [InlineData("RetailFlow.Audit.Security", Microsoft.Extensions.Logging.LogLevel.Information, false)]
    [InlineData("RetailFlow.Audit.Auth", Microsoft.Extensions.Logging.LogLevel.Information, true)]
    [InlineData("RetailFlow.Audit.Platform", Microsoft.Extensions.Logging.LogLevel.Information, true)]
    [InlineData("RetailFlow.Audit.Merchant", Microsoft.Extensions.Logging.LogLevel.Critical, false)]
    [InlineData("Microsoft.AspNetCore.Hosting.Diagnostics", Microsoft.Extensions.Logging.LogLevel.Critical, false)]
    [InlineData(null, Microsoft.Extensions.Logging.LogLevel.Critical, false)]
    public void ObservabilitySetup_ExportsOnlyApprovedAuditCategories(
        string? category,
        Microsoft.Extensions.Logging.LogLevel level,
        bool expected)
    {
        Assert.Equal(expected, ObservabilitySetup.ShouldExportAuditLog(category, level));
    }

    [Fact]
    public void RetailFlowTelemetry_RecordsSecurityCountersAndRedactsSensitiveKeys()
    {
        var recorded = new List<string>();
        using var listener = new MeterListener
        {
            InstrumentPublished = (instrument, meterListener) =>
            {
                if (instrument.Meter.Name == RetailFlowTelemetry.SecurityMeter.Name ||
                    instrument.Meter.Name == RetailFlowInfrastructureTelemetry.Meter.Name)
                {
                    meterListener.EnableMeasurementEvents(instrument);
                }
            }
        };
        listener.SetMeasurementEventCallback<long>((instrument, value, _, _) =>
        {
            recorded.Add($"{instrument.Name}:{value}");
        });
        listener.Start();

        RetailFlowTelemetry.AuthFailures.Add(1);
        RetailFlowTelemetry.CsrfRejections.Add(1);
        RetailFlowTelemetry.RateLimitRejections.Add(1);
        RetailFlowTelemetry.EmailDeliveryFailures.Add(1);
        RetailFlowTelemetry.MaintenanceTaskFailures.Add(1, new KeyValuePair<string, object?>("task", "test"));
        RetailFlowInfrastructureTelemetry.EmailOutboxProcessingFailures.Add(1, new KeyValuePair<string, object?>("stage", "provider"));
        RetailFlowInfrastructureTelemetry.EmailOutboxDeadLettered.Add(1, new KeyValuePair<string, object?>("reason_class", "attempt_limit"));
        RetailFlowInfrastructureTelemetry.HibpLookupFailures.Add(1, new KeyValuePair<string, object?>("reason", "timeout"));

        Assert.Contains("retailflow.auth.failures:1", recorded);
        Assert.Contains("retailflow.csrf.rejections:1", recorded);
        Assert.Contains("retailflow.ratelimit.rejections:1", recorded);
        Assert.Contains("retailflow.email.delivery_failures:1", recorded);
        Assert.Contains("retailflow.maintenance.task_failures:1", recorded);
        Assert.Contains("retailflow.email.outbox.processing_failures:1", recorded);
        Assert.Contains("retailflow.email.outbox.dead_lettered:1", recorded);
        Assert.Contains("retailflow.hibp.lookup_failures:1", recorded);

        Assert.Equal("[REDACTED]", RetailFlowTelemetry.RedactValue("password", "secret123"));
        Assert.Equal("[REDACTED]", RetailFlowTelemetry.RedactValue("token", "abc"));
        Assert.Equal("msg-42", RetailFlowTelemetry.RedactValue("messageId", "msg-42"));
    }
}
