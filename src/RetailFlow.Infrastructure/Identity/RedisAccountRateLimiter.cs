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

    private const int CircuitFailureThreshold = 3;
    private static readonly TimeSpan CircuitBreakDuration = TimeSpan.FromSeconds(15);
    private static readonly TimeSpan OperationTimeout = TimeSpan.FromMilliseconds(1500);

    private readonly IConnectionMultiplexer? _multiplexer;
    private readonly bool _ownsMultiplexer;
    private readonly IOptionsMonitor<AccountRateLimitingOptions> _options;
    private readonly ILogger<RedisAccountRateLimiter> _logger;
    private readonly TimeProvider _timeProvider;
    private readonly byte[] _hmacKey;
    private readonly object _circuitLock = new();
    private int _consecutiveFailures;
    private DateTimeOffset _openUntilUtc = DateTimeOffset.MinValue;
    private bool _halfOpenProbeInFlight;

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

        EnsureCircuitAllowsExecution(out var isHalfOpenProbe);

        var probeCompleted = false;
        try
        {
            if (_multiplexer is null || !_multiplexer.IsConnected)
            {
                RecordCircuitFailure(isHalfOpenProbe);
                probeCompleted = true;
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

            var db = _multiplexer.GetDatabase();

            var ipResult = await EvaluateWindowAsync(db, ipKey, nowMs, windowMs, ipLimit).WaitAsync(OperationTimeout, cancellationToken);
            if (!ipResult.Allowed)
            {
                RecordCircuitSuccess(isHalfOpenProbe);
                probeCompleted = true;
                _logger.LogWarning("Audit: AccountIpRateLimitExceeded Operation={Operation} Scope={Scope}", operation, scopeKey);
                throw new RateLimitExceededException(ipResult.RetryAfterSeconds);
            }

            var globalResult = await EvaluateWindowAsync(db, globalKey, nowMs, windowMs, globalLimit).WaitAsync(OperationTimeout, cancellationToken);
            if (!globalResult.Allowed)
            {
                RecordCircuitSuccess(isHalfOpenProbe);
                probeCompleted = true;
                _logger.LogWarning("Audit: AccountRateLimitExceeded Operation={Operation} Scope={Scope}", operation, scopeKey);
                throw new RateLimitExceededException(globalResult.RetryAfterSeconds);
            }

            RecordCircuitSuccess(isHalfOpenProbe);
            probeCompleted = true;
        }
        catch (RateLimitExceededException)
        {
            throw;
        }
        catch (RateLimitServiceUnavailableException)
        {
            throw;
        }
        catch (Exception ex) when (ex is RedisException or TimeoutException)
        {
            RecordCircuitFailure(isHalfOpenProbe);
            probeCompleted = true;
            _logger.LogError(ex, "Audit: DistributedRateLimiterUnavailable Operation={Operation} Scope={Scope}", operation, scopeKey);
            throw new RateLimitServiceUnavailableException(innerException: ex);
        }
        finally
        {
            if (isHalfOpenProbe && !probeCompleted)
            {
                ReleaseHalfOpenProbe();
            }
        }
    }

    public bool IsConnected => _multiplexer is not null && _multiplexer.IsConnected;

    public string CircuitState
    {
        get
        {
            lock (_circuitLock)
            {
                if (_consecutiveFailures < CircuitFailureThreshold)
                {
                    return "Closed";
                }

                if (_timeProvider.GetUtcNow() < _openUntilUtc)
                {
                    return "Open";
                }

                return "HalfOpen";
            }
        }
    }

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
        EnsureCircuitAllowsExecution(out var isHalfOpenProbe);

        var probeCompleted = false;
        try
        {
            if (_multiplexer is null || !_multiplexer.IsConnected)
            {
                RecordCircuitFailure(isHalfOpenProbe);
                probeCompleted = true;
                _logger.LogError("Audit: DistributedHttpRateLimiterUnavailable Reason=NotConnected");
                throw new RateLimitServiceUnavailableException();
            }

            var safeLimit = Math.Max(1, permitLimit);
            var windowMs = Math.Max(1, windowSeconds) * 1000L;
            var nowMs = _timeProvider.GetUtcNow().ToUnixTimeMilliseconds();
            var hmacPartition = ComputeHmacTag($"http:{partitionKey}");
            var key = (RedisKey)$"rl:http:{hmacPartition}";

            var db = _multiplexer.GetDatabase();
            var result = await EvaluateWindowAsync(db, key, nowMs, windowMs, safeLimit).WaitAsync(OperationTimeout, cancellationToken);
            RecordCircuitSuccess(isHalfOpenProbe);
            probeCompleted = true;
            return result;
        }
        catch (RateLimitServiceUnavailableException)
        {
            throw;
        }
        catch (Exception ex) when (ex is RedisException or TimeoutException)
        {
            RecordCircuitFailure(isHalfOpenProbe);
            probeCompleted = true;
            _logger.LogError(ex, "Audit: DistributedHttpRateLimiterUnavailable");
            throw new RateLimitServiceUnavailableException(innerException: ex);
        }
        finally
        {
            if (isHalfOpenProbe && !probeCompleted)
            {
                ReleaseHalfOpenProbe();
            }
        }
    }

    private void EnsureCircuitAllowsExecution(out bool isHalfOpenProbe)
    {
        lock (_circuitLock)
        {
            if (_consecutiveFailures < CircuitFailureThreshold)
            {
                isHalfOpenProbe = false;
                return;
            }

            var now = _timeProvider.GetUtcNow();
            if (now < _openUntilUtc)
            {
                throw new RateLimitServiceUnavailableException();
            }

            if (_halfOpenProbeInFlight)
            {
                throw new RateLimitServiceUnavailableException();
            }

            _halfOpenProbeInFlight = true;
            isHalfOpenProbe = true;
        }
    }

    private void ReleaseHalfOpenProbe()
    {
        lock (_circuitLock)
        {
            _halfOpenProbeInFlight = false;
        }
    }

    private void RecordCircuitSuccess(bool isHalfOpenProbe)
    {
        lock (_circuitLock)
        {
            var wasOpenOrDegraded = isHalfOpenProbe || _consecutiveFailures > 0;
            _consecutiveFailures = 0;
            _openUntilUtc = DateTimeOffset.MinValue;
            _halfOpenProbeInFlight = false;
            if (wasOpenOrDegraded)
            {
                _logger.LogInformation("Audit: RedisRateLimiterCircuitClosed");
            }
        }
    }

    private void RecordCircuitFailure(bool isHalfOpenProbe)
    {
        lock (_circuitLock)
        {
            _halfOpenProbeInFlight = false;
            _consecutiveFailures = isHalfOpenProbe
                ? CircuitFailureThreshold
                : Math.Min(CircuitFailureThreshold, _consecutiveFailures + 1);

            if (_consecutiveFailures >= CircuitFailureThreshold)
            {
                _openUntilUtc = _timeProvider.GetUtcNow().Add(CircuitBreakDuration);
                _logger.LogWarning(
                    "Audit: RedisRateLimiterCircuitOpened BreakSeconds={BreakSeconds}",
                    (int)CircuitBreakDuration.TotalSeconds);
            }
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
