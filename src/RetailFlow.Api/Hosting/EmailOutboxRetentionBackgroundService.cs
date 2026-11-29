using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

using RetailFlow.Infrastructure.Identity;

namespace RetailFlow.Api.Hosting;

/// <summary>
/// Dedicated daily retention worker for terminal <c>dbo.EmailOutboxMessages</c> rows.
/// Runs one bounded sweep at startup and then once every 24 hours.
/// </summary>
public sealed class EmailOutboxRetentionBackgroundService : BackgroundService
{
    public static readonly TimeSpan SweepInterval = TimeSpan.FromHours(24);

    private readonly EmailOutboxRetentionProcessor _processor;
    private readonly TimeProvider _timeProvider;
    private readonly ILogger<EmailOutboxRetentionBackgroundService> _logger;

    public EmailOutboxRetentionBackgroundService(
        EmailOutboxRetentionProcessor processor,
        TimeProvider timeProvider,
        ILogger<EmailOutboxRetentionBackgroundService> logger)
    {
        _processor = processor;
        _timeProvider = timeProvider;
        _logger = logger;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(SweepInterval, _timeProvider);

        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                await _processor.RunSweepAsync(stoppingToken);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                break;
            }
            catch (Exception ex)
            {
                _logger.LogError(
                    "Audit: EmailOutboxRetentionSweepFailed ExceptionType={ExceptionType}",
                    ex.GetType().Name);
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
