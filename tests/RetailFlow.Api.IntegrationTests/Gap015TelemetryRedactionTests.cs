using System.Diagnostics;
using System.Diagnostics.Metrics;

using RetailFlow.Api.Hosting;

namespace RetailFlow.Api.IntegrationTests;

public sealed class Gap015TelemetryRedactionTests
{
    [Theory]
    [InlineData("password", "Str0ngPass!2026", "[REDACTED]")]
    [InlineData("token", "eyJhbGciOi...", "[REDACTED]")]
    [InlineData("cookie", "__Host-RetailFlow.Session=abc", "[REDACTED]")]
    [InlineData("note", "Sensitive retry metadata", "[REDACTED]")]
    [InlineData("email", "user@retailflow.test", "[REDACTED]")]
    [InlineData("path", "/api/stores/demo/orders", "/api/stores/demo/orders")]
    public void RedactValue_MasksSensitiveAttributes_PreservesSafeTags(string key, string raw, string expected)
    {
        Assert.Equal(expected, RetailFlowTelemetry.RedactValue(key, raw));
    }

    [Fact]
    public void SecurityMeter_And_ActivitySource_EmitStructuredEvents()
    {
        var observedActivities = new List<string>();
        using var activityListener = new ActivityListener
        {
            ShouldListenTo = source => source.Name == RetailFlowTelemetry.ServiceName,
            Sample = (ref ActivityCreationOptions<ActivityContext> _) => ActivitySamplingResult.AllData,
            ActivityStarted = a => observedActivities.Add(a.OperationName)
        };
        ActivitySource.AddActivityListener(activityListener);

        long observedMetricSum = 0;
        using var meterListener = new MeterListener();
        meterListener.InstrumentPublished = (instrument, listener) =>
        {
            if (instrument.Meter.Name == RetailFlowTelemetry.SecurityMeter.Name)
            {
                listener.EnableMeasurementEvents(instrument);
            }
        };
        meterListener.SetMeasurementEventCallback<long>((_, measurement, _, _) => observedMetricSum += measurement);
        meterListener.Start();

        var storeId = Guid.NewGuid();
        using var act = RetailFlowTelemetry.StartSecurityActivity("security.test", storeId);
        Assert.NotNull(act);
        Assert.Equal(storeId.ToString("D"), act!.GetTagItem("retailflow.store_id"));

        RetailFlowTelemetry.RateLimitRejections.Add(1);
        Assert.Contains("security.test", observedActivities);
        Assert.True(observedMetricSum >= 1);
    }
}
