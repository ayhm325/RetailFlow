using System.Security.Cryptography;
using System.Text;

using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

using RetailFlow.Application.Identity;

using StackExchange.Redis;

namespace RetailFlow.Infrastructure.Identity;

/// <summary>
/// Distributed Redis-backed per-account and account+IP sliding-window rate limiter (D-01).
/// Executes an atomic Lua script with explicit key TTL and HMAC-SHA256 pseudonymized keys.
/// Fails closed (throws RateLimitServiceUnavailableException) when Redis is unavailable.
/// </summary>
public sealed class RedisAccountRateLimiter : IAccountRateLimiter, IDisposable
{
    internal const string SlidingWindowLuaScript = """
        local key = KEYS[1]
        local now = tonumber(ARGV[1])
        local windowMs = tonumber(ARGV[2])
        local limit = tonumber(ARGV[3])
        local member = ARGV[4]
        local ttlMs = windowMs + 1000
        local cutoff = now - windowMs
        redis.call('ZREMRANGEBYSCORE', key, '-inf', cutoff)
        local count = redis.call('ZCARD', key)
        if count >= limit then
            local oldest = redis.call('ZRANGE', key, 0, 0, 'WITHSCORES')
            local retryAfterMs = windowMs
            if oldest[2] ~= nil then
                retryAfterMs = math.max(1000, (tonumber(oldest[2]) + windowMs) - now)
            end
            redis.call('PEXPIRE', key, ttlMs)
            return {0, math.ceil(retryAfterMs / 1000)}
        end
        redis.call('ZADD', key, now, member)
        redis.call('PEXPIRE', key, ttlMs)
        return {1, 0}
        """;

    private readonly IConnectionMultiplexer? _multiplexer;
    private readonly bool _ownsMultiplexer;
    private readonly IOptionsMonitor<AccountRateLimitingOptions> _options;
    private readonly ILogger<RedisAccountRateLimiter> _logger;
    private readonly TimeProvider _timeProvider;
    private readonly byte[] _hmacKey;

    public RedisAccountRateLimiter(
        IConnectionMultiplexer? multiplexer,
        IOptionsMonitor<AccountRateLimitingOptions> options,
        ILogger<RedisAccountRateLimiter> logger,
        TimeProvider? timeProvider = null,
        bool ownsMultiplexer = false)
    {
        _multiplexer = multiplexer;
        _ownsMultiplexer = ownsMultiplexer;
        _options = options;
        _logger = logger;
        _timeProvider = timeProvider ?? TimeProvider.System;

        var configuredKey = options.CurrentValue.HmacKeyBase64;
        _hmacKey = !string.IsNullOrWhiteSpace(configuredKey)
            ? Convert.FromBase64String(configuredKey)
            : RandomNumberGenerator.GetBytes(32);
    }

    public async ValueTask EnforceAsync(
        string operation,
        string scopeKey,
        string? accountIdentifier,
        string? clientIp,
        CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();

        if (string.IsNullOrWhiteSpace(accountIdentifier))
        {
            return;
        }

        if (_multiplexer is null || !_multiplexer.IsConnected)
        {
            _logger.LogError("Audit: DistributedRateLimiterUnavailable Operation={Operation} Scope={Scope} Reason=NotConnected", operation, scopeKey);
            throw new RateLimitServiceUnavailableException();
        }

        var current = _options.CurrentValue;
        var ipLimit = Math.Max(1, current.AccountAuthPermitLimit);
        var globalLimit = Math.Max(Math.Max(1, current.AccountGlobalPermitLimit), ipLimit);
        var windowMs = Math.Max(1, current.WindowSeconds) * 1000L;
        var nowMs = _timeProvider.GetUtcNow().ToUnixTimeMilliseconds();

        var normalizedAccount = accountIdentifier.Trim().ToLowerInvariant();
        var hmacAccount = ComputeHmacTag($"{operation}:{scopeKey}:{normalizedAccount}");
        var normalizedIp = string.IsNullOrWhiteSpace(clientIp) ? "unknown" : clientIp.Trim();
        var hmacIp = ComputeHmacTag($"client-ip:{normalizedIp}");

        // Never persist raw client IP addresses in Redis key names.
        var ipKey = (RedisKey)$"rl:acct_ip:{operation}:{scopeKey}:{hmacAccount}:{hmacIp}";
        var globalKey = (RedisKey)$"rl:acct:{operation}:{scopeKey}:{hmacAccount}";

        try
        {
            var db = _multiplexer.GetDatabase();

            var ipResult = await EvaluateWindowAsync(db, ipKey, nowMs, windowMs, ipLimit);
            if (!ipResult.Allowed)
            {
                _logger.LogWarning("Audit: AccountIpRateLimitExceeded Operation={Operation} Scope={Scope}", operation, scopeKey);
                throw new RateLimitExceededException(ipResult.RetryAfterSeconds);
            }

            var globalResult = await EvaluateWindowAsync(db, globalKey, nowMs, windowMs, globalLimit);
            if (!globalResult.Allowed)
            {
                _logger.LogWarning("Audit: AccountRateLimitExceeded Operation={Operation} Scope={Scope}", operation, scopeKey);
                throw new RateLimitExceededException(globalResult.RetryAfterSeconds);
            }
        }
        catch (RateLimitExceededException)
        {
            throw;
        }
        catch (Exception ex) when (ex is RedisException or TimeoutException)
        {
            _logger.LogError(ex, "Audit: DistributedRateLimiterUnavailable Operation={Operation} Scope={Scope}", operation, scopeKey);
            throw new RateLimitServiceUnavailableException(innerException: ex);
        }
    }

    public bool IsConnected => _multiplexer is not null && _multiplexer.IsConnected;

    /// <summary>
    /// Evaluates a distributed HTTP/IP rate limit partition using the same atomic Redis Lua sliding window
    /// and HMAC-SHA256 pseudonymized keys so no raw client IP PII is stored in Redis.
    /// </summary>
    public async ValueTask<(bool Allowed, int RetryAfterSeconds)> TryAcquireHttpPartitionAsync(
        string partitionKey,
        int permitLimit,
        int windowSeconds,
        CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();

        if (_multiplexer is null || !_multiplexer.IsConnected)
        {
            _logger.LogError("Audit: DistributedHttpRateLimiterUnavailable Reason=NotConnected");
            throw new RateLimitServiceUnavailableException();
        }

        var safeLimit = Math.Max(1, permitLimit);
        var windowMs = Math.Max(1, windowSeconds) * 1000L;
        var nowMs = _timeProvider.GetUtcNow().ToUnixTimeMilliseconds();
        var hmacPartition = ComputeHmacTag($"http:{partitionKey}");
        var key = (RedisKey)$"rl:http:{hmacPartition}";

        try
        {
            var db = _multiplexer.GetDatabase();
            return await EvaluateWindowAsync(db, key, nowMs, windowMs, safeLimit);
        }
        catch (Exception ex) when (ex is RedisException or TimeoutException)
        {
            _logger.LogError(ex, "Audit: DistributedHttpRateLimiterUnavailable");
            throw new RateLimitServiceUnavailableException(innerException: ex);
        }
    }

    private static async Task<(bool Allowed, int RetryAfterSeconds)> EvaluateWindowAsync(
        IDatabase db,
        RedisKey key,
        long nowMs,
        long windowMs,
        int limit)
    {
        var member = (RedisValue)$"{nowMs}:{Guid.NewGuid():N}";
        var raw = await db.ScriptEvaluateAsync(
            SlidingWindowLuaScript,
            [key],
            [(RedisValue)nowMs, (RedisValue)windowMs, (RedisValue)limit, member]);

        var arr = (RedisResult[]?)raw;
        if (arr is null || arr.Length < 2)
        {
            throw new RedisException("Unexpected Redis Lua script result.");
        }

        var allowed = (long)arr[0] == 1;
        var retryAfter = Math.Max(1, (int)(long)arr[1]);
        return (allowed, retryAfter);
    }

    private string ComputeHmacTag(string value)
    {
        var bytes = Encoding.UTF8.GetBytes(value);
        var hash = HMACSHA256.HashData(_hmacKey, bytes);
        return Convert.ToHexString(hash)[..24];
    }

    public async Task<(bool IsReady, string Reason)> CheckConnectivityAsync(CancellationToken cancellationToken)
    {
        if (_multiplexer is null || !_multiplexer.IsConnected)
        {
            return (false, "Redis rate limiter multiplexer is disconnected.");
        }

        try
        {
            var db = _multiplexer.GetDatabase();
            await db.PingAsync().WaitAsync(cancellationToken);
            return (true, "Redis rate limiter connection succeeded.");
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            return (false, "Redis rate limiter connectivity check timed out or was cancelled.");
        }
        catch (Exception ex) when (ex is RedisException or TimeoutException)
        {
            return (false, "Redis rate limiter connectivity check failed.");
        }
    }

    public void Dispose()
    {
        if (_ownsMultiplexer)
        {
            _multiplexer?.Dispose();
        }
    }
}
