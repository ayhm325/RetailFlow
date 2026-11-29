using Microsoft.Extensions.Options;

namespace RetailFlow.Infrastructure.Identity;

public sealed class EmailOutboxOptions
{
    public const string SectionName = "EmailOutbox";

    public int PollIntervalMilliseconds { get; set; } = 2000;

    public int MaxConcurrentDeliveries { get; set; } = 4;

    public int MaxAttempts { get; set; } = 5;

    public int LeaseSeconds { get; set; } = 150;

    public int MinimumResponseMilliseconds { get; set; } = 100;

    public int[] RetryDelaySeconds { get; set; } = [30, 120, 600, 1800];
}

internal sealed class EmailOutboxOptionsValidator(
    IOptions<EmailSettings> emailSettings,
    bool isDevelopment)
    : IValidateOptions<EmailOutboxOptions>
{
    public ValidateOptionsResult Validate(string? name, EmailOutboxOptions options)
    {
        if (options.PollIntervalMilliseconds is < 10 or > 60000)
        {
            return ValidateOptionsResult.Fail(
                "EmailOutbox:PollIntervalMilliseconds must be between 10 and 60000.");
        }

        if (options.MaxConcurrentDeliveries is < 1 or > 32)
        {
            return ValidateOptionsResult.Fail(
                "EmailOutbox:MaxConcurrentDeliveries must be between 1 and 32.");
        }

        if (options.MaxAttempts is < 1 or > 20)
        {
            return ValidateOptionsResult.Fail(
                "EmailOutbox:MaxAttempts must be between 1 and 20.");
        }

        var smtpTimeout = Math.Clamp(emailSettings.Value.TimeoutSeconds, 1, 120);
        var minLease = smtpTimeout + 15;
        if (options.LeaseSeconds < minLease || options.LeaseSeconds > 3600)
        {
            return ValidateOptionsResult.Fail(
                $"EmailOutbox:LeaseSeconds must be between {minLease} (Email:TimeoutSeconds + 15) and 3600.");
        }

        var minFloor = isDevelopment ? 0 : 100;
        if (options.MinimumResponseMilliseconds < minFloor || options.MinimumResponseMilliseconds > 5000)
        {
            return ValidateOptionsResult.Fail(
                $"EmailOutbox:MinimumResponseMilliseconds must be between {minFloor} and 5000.");
        }

        if (options.RetryDelaySeconds is null || options.RetryDelaySeconds.Length == 0)
        {
            return ValidateOptionsResult.Fail(
                "EmailOutbox:RetryDelaySeconds must contain at least one delay value.");
        }

        foreach (var delay in options.RetryDelaySeconds)
        {
            if (delay is < 1 or > 86400)
            {
                return ValidateOptionsResult.Fail(
                    "EmailOutbox:RetryDelaySeconds entries must be between 1 and 86400 seconds.");
            }
        }

        return ValidateOptionsResult.Success;
    }
}
