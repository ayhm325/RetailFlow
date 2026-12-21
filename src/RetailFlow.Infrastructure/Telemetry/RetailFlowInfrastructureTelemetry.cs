using System.Diagnostics.Metrics;

namespace RetailFlow.Infrastructure.Telemetry;

/// <summary>
/// Low-cardinality infrastructure metrics for durable background work and external dependencies.
/// Never attach message IDs, tenant identifiers, email addresses, hashes, tokens, or exception text.
/// </summary>
public static class RetailFlowInfrastructureTelemetry
{
    public const string MeterName = "RetailFlow.Infrastructure";

    public static readonly Meter Meter = new(MeterName, "1.0.0");

    public static readonly Counter<long> EmailOutboxProcessingFailures =
        Meter.CreateCounter<long>("retailflow.email.outbox.processing_failures", unit: "{failure}");

    public static readonly Counter<long> EmailOutboxDeadLettered =
        Meter.CreateCounter<long>("retailflow.email.outbox.dead_lettered", unit: "{message}");

    public static readonly Counter<long> EmailOutboxPollFailures =
        Meter.CreateCounter<long>("retailflow.email.outbox.poll_failures", unit: "{failure}");

    public static readonly Counter<long> EmailOutboxTransitionFailures =
        Meter.CreateCounter<long>("retailflow.email.outbox.transition_failures", unit: "{failure}");

    public static readonly Counter<long> HibpLookupFailures =
        Meter.CreateCounter<long>("retailflow.hibp.lookup_failures", unit: "{failure}");

    public static readonly Counter<long> HibpCircuitOpened =
        Meter.CreateCounter<long>("retailflow.hibp.circuit_opened", unit: "{event}");

    public static readonly Counter<long> HibpCircuitOpenRejections =
        Meter.CreateCounter<long>("retailflow.hibp.circuit_open_rejections", unit: "{request}");
}
