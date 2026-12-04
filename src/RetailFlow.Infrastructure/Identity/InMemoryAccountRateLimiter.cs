using System.Security.Cryptography;
using System.Text;
using System.Threading.RateLimiting;

using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

using RetailFlow.Application.Identity;

namespace RetailFlow.Infrastructure.Identity;

public sealed class AccountRateLimitingOptions
{
    public int AccountAuthPermitLimit { get; set; } = 10;
    public int AccountGlobalPermitLimit { get; set; } = 30;
    public int WindowSeconds { get; set; } = 60;
    public string? HmacKeyBase64 { get; set; }
    public bool UseRedis { get; set; }
    public string? RedisConnectionString { get; set; }
}

/// <summary>
/// Single-instance, in-memory per-account and account+IP rate limiter using HMAC-SHA256 pseudonymized keys.
/// Distributed cross-instance enforcement requires a shared store (e.g. Redis) when multi-instance hosting is provisioned.
/// </summary>
public sealed class InMemoryAccountRateLimiter : IAccountRateLimiter, IDisposable
{
    private readonly IOptionsMonitor<AccountRateLimitingOptions> _options;
    private readonly ILogger<InMemoryAccountRateLimiter> _logger;
    private readonly byte[] _hmacKey;
    private readonly PartitionedRateLimiter<string> _accountIpLimiter;
    private readonly PartitionedRateLimiter<string> _accountGlobalLimiter;

    public InMemoryAccountRateLimiter(
        IOptionsMonitor<AccountRateLimitingOptions> options,
        ILogger<InMemoryAccountRateLimiter> logger)
    {
        _options = options;
        _logger = logger;

        var configuredKey = options.CurrentValue.HmacKeyBase64;
        if (!string.IsNullOrWhiteSpace(configuredKey))
        {
            _hmacKey = Convert.FromBase64String(configuredKey);
        }
        else
        {
            _hmacKey = RandomNumberGenerator.GetBytes(32);
        }

        _accountIpLimiter = PartitionedRateLimiter.Create<string, string>(partitionKey =>
        {
            var current = _options.CurrentValue;
            var limit = Math.Max(1, current.AccountAuthPermitLimit);
            var window = TimeSpan.FromSeconds(Math.Max(1, current.WindowSeconds));
            return RateLimitPartition.GetSlidingWindowLimiter(
                partitionKey,
                _ => new SlidingWindowRateLimiterOptions
                {
                    PermitLimit = limit,
                    Window = window,
                    SegmentsPerWindow = Math.Min(4, limit),
                    QueueLimit = 0,
                    AutoReplenishment = true
                });
        });

        _accountGlobalLimiter = PartitionedRateLimiter.Create<string, string>(partitionKey =>
        {
            var current = _options.CurrentValue;
            var limit = Math.Max(Math.Max(1, current.AccountGlobalPermitLimit), Math.Max(1, current.AccountAuthPermitLimit));
            var window = TimeSpan.FromSeconds(Math.Max(1, current.WindowSeconds));
            return RateLimitPartition.GetSlidingWindowLimiter(
                partitionKey,
                _ => new SlidingWindowRateLimiterOptions
                {
                    PermitLimit = limit,
                    Window = window,
                    SegmentsPerWindow = Math.Min(4, limit),
                    QueueLimit = 0,
                    AutoReplenishment = true
                });
        });
    }

    public async ValueTask EnforceAsync(
        string operation,
        string scopeKey,
        string? accountIdentifier,
        string? clientIp,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(accountIdentifier))
        {
            return;
        }

        var normalizedAccount = accountIdentifier.Trim().ToLowerInvariant();
        var hmacAccount = ComputeHmacTag($"{operation}:{scopeKey}:{normalizedAccount}");
        var normalizedIp = string.IsNullOrWhiteSpace(clientIp) ? "unknown" : clientIp.Trim();

        using var ipLease = await _accountIpLimiter.AcquireAsync($"acct_ip:{operation}:{scopeKey}:{hmacAccount}:{normalizedIp}", 1, cancellationToken);
        if (!ipLease.IsAcquired)
        {
            var retryAfter = ipLease.TryGetMetadata(MetadataName.RetryAfter, out var ts)
                ? Math.Max(1, (int)Math.Ceiling(ts.TotalSeconds))
                : Math.Max(1, _options.CurrentValue.WindowSeconds);
            _logger.LogWarning("Audit: AccountIpRateLimitExceeded Operation={Operation} Scope={Scope}", operation, scopeKey);
            throw new RateLimitExceededException(retryAfter);
        }

        using var globalLease = await _accountGlobalLimiter.AcquireAsync($"acct:{operation}:{scopeKey}:{hmacAccount}", 1, cancellationToken);
        if (!globalLease.IsAcquired)
        {
            var retryAfter = globalLease.TryGetMetadata(MetadataName.RetryAfter, out var ts)
                ? Math.Max(1, (int)Math.Ceiling(ts.TotalSeconds))
                : Math.Max(1, _options.CurrentValue.WindowSeconds);
            _logger.LogWarning("Audit: AccountRateLimitExceeded Operation={Operation} Scope={Scope}", operation, scopeKey);
            throw new RateLimitExceededException(retryAfter);
        }
    }

    private string ComputeHmacTag(string value)
    {
        var bytes = Encoding.UTF8.GetBytes(value);
        var hash = HMACSHA256.HashData(_hmacKey, bytes);
        return Convert.ToHexString(hash)[..24];
    }

    public void Dispose()
    {
        _accountIpLimiter.Dispose();
        _accountGlobalLimiter.Dispose();
    }
}
