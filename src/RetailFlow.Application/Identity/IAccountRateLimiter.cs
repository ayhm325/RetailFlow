namespace RetailFlow.Application.Identity;

public interface IAccountRateLimiter
{
    ValueTask EnforceAsync(
        string operation,
        string scopeKey,
        string? accountIdentifier,
        string? clientIp,
        CancellationToken cancellationToken = default);
}

public sealed class RateLimitExceededException : Exception
{
    public RateLimitExceededException(int? retryAfterSeconds, string message = "Rate limit exceeded. Please retry later.")
        : base(message)
    {
        RetryAfterSeconds = retryAfterSeconds;
    }

    public int? RetryAfterSeconds { get; }
}

public sealed class RateLimitServiceUnavailableException : Exception
{
    public RateLimitServiceUnavailableException(
        string message = "Rate limiting protection is temporarily unavailable. Please retry shortly.",
        Exception? innerException = null)
        : base(message, innerException)
    {
    }
}
