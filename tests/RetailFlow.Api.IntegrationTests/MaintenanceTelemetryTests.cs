using System.Diagnostics.Metrics;

using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;

using RetailFlow.Api.Hosting;

namespace RetailFlow.Api.IntegrationTests;

public sealed class MaintenanceTelemetryTests
{
    [Fact]
    public async Task RunIsolatedTaskAsync_RecordsLowCardinalityTaskFailure_AndContinues()
    {
        var measurements = new List<(long Value, string? Task)>();
        using var listener = new MeterListener
        {
            InstrumentPublished = (instrument, meterListener) =>
            {
                if (instrument.Meter.Name == RetailFlowTelemetry.SecurityMeter.Name &&
                    instrument.Name == "retailflow.maintenance.task_failures")
                {
                    meterListener.EnableMeasurementEvents(instrument);
                }
            }
        };
        listener.SetMeasurementEventCallback<long>((_, value, tags, _) =>
        {
            string? task = null;
            foreach (var tag in tags)
            {
                if (tag.Key == "task")
                {
                    task = tag.Value?.ToString();
                }
            }

            measurements.Add((value, task));
        });
        listener.Start();

        using var provider = new ServiceCollection().BuildServiceProvider();
        var service = new MaintenanceBackgroundService(
            provider.GetRequiredService<IServiceScopeFactory>(),
            NullLogger<MaintenanceBackgroundService>.Instance);

        var result = await service.RunIsolatedTaskAsync(
            "TestMaintenanceFailure",
            _ => Task.FromException<int>(new InvalidOperationException("test-only failure")),
            CancellationToken.None);

        Assert.Equal(0, result);
        Assert.Contains(measurements, item => item.Value == 1 && item.Task == "TestMaintenanceFailure");
    }
}
