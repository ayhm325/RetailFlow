using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

using RetailFlow.Infrastructure.Identity;
using RetailFlow.Infrastructure.Telemetry;

namespace RetailFlow.Api.Hosting;

internal sealed class EmailOutboxBackgroundService : BackgroundService
{
    private readonly EmailOutboxProcessor _processor;
    private readonly EmailOutboxOptions _options;
    private readonly TimeProvider _timeProvider;
    private readonly ILogger<EmailOutboxBackgroundService> _logger;

    public EmailOutboxBackgroundService(
        EmailOutboxProcessor processor,
        IOptions<EmailOutboxOptions> options,
        TimeProvider timeProvider,
        ILogger<EmailOutboxBackgroundService> logger)
    {
        _processor = processor;
        _options = options.Value;
        _timeProvider = timeProvider;
        _logger = logger;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(
            TimeSpan.FromMilliseconds(_options.PollIntervalMilliseconds),
            _timeProvider);

        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                await _processor.ProcessDueBatchAsync(stoppingToken);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                break;
            }
            catch (Exception ex)
            {
                RetailFlowInfrastructureTelemetry.EmailOutboxPollFailures.Add(1);
                _logger.LogError(ex, "EmailOutboxBackgroundService poll iteration failed.");
            }

            try
            {
                if (!await timer.WaitForNextTickAsync(stoppingToken))
                {
                    break;
                }
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                break;
            }
        }
    }
}
