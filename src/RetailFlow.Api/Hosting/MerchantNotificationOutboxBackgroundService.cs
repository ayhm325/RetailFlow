using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using RetailFlow.Application.Notifications;
using RetailFlow.Infrastructure.Notifications;

namespace RetailFlow.Api.Hosting;

public sealed class MerchantNotificationOutboxBackgroundService : BackgroundService
{
    private readonly MerchantNotificationOutboxProcessor _processor;
    private readonly MerchantNotificationOutboxOptions _options;
    private readonly ILogger<MerchantNotificationOutboxBackgroundService> _logger;
    private DateTimeOffset _lastCleanupUtc = DateTimeOffset.MinValue;

    public MerchantNotificationOutboxBackgroundService(
        MerchantNotificationOutboxProcessor processor,
        IOptions<MerchantNotificationOutboxOptions> options,
        ILogger<MerchantNotificationOutboxBackgroundService> logger)
    {
        _processor = processor;
        _options = options.Value;
        _logger = logger;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        var interval = TimeSpan.FromSeconds(Math.Clamp(_options.PollingIntervalSeconds, 1, 60));

        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                await _processor.ProcessDueBatchAsync(stoppingToken);

                var now = DateTimeOffset.UtcNow;
                if (now - _lastCleanupUtc >= TimeSpan.FromHours(6))
                {
                    await _processor.CleanupExpiredAsync(now, stoppingToken);
                    _lastCleanupUtc = now;
                }
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                break;
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "Merchant notification outbox worker iteration failed.");
            }

            try
            {
                await Task.Delay(interval, stoppingToken);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                break;
            }
        }
    }
}
