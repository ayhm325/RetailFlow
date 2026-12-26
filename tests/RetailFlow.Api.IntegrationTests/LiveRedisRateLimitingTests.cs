using System.Net;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;

using RetailFlow.Application.Identity;
using RetailFlow.Domain.Currencies;
using RetailFlow.Domain.Stores;
using RetailFlow.Infrastructure.Identity;

using StackExchange.Redis;

namespace RetailFlow.Api.IntegrationTests;

/// <summary>
/// Reusable integration test fixture backed by a real Redis 8 server (e.g. local retailflow-redis at 127.0.0.1:6379).
/// Requires RETAILFLOW_TEST_REDIS_CONNECTION to be configured; fails fast with an explicit prerequisite error if missing
/// or unreachable so tests never silently pass without real Redis connectivity.
/// </summary>
public sealed class LiveRedisTestFixture : IAsyncLifetime
{
    public const string RedisConnectionEnvVar = "RETAILFLOW_TEST_REDIS_CONNECTION";

    private readonly List<RedisKey> _trackedKeys = [];
    private readonly object _keyLock = new();
    private ConnectionMultiplexer? _multiplexer;

    public string ConnectionString { get; private set; } = string.Empty;
    public IConnectionMultiplexer Multiplexer =>
        _multiplexer ?? throw new InvalidOperationException("LiveRedisTestFixture has not been initialized.");
    public IDatabase Database => Multiplexer.GetDatabase();
    public string HmacKeyBase64 { get; } = Convert.ToBase64String(RandomNumberGenerator.GetBytes(64));

    public async Task InitializeAsync()
    {
        var rawConnection = Environment.GetEnvironmentVariable(RedisConnectionEnvVar);
        if (string.IsNullOrWhiteSpace(rawConnection))
        {
            throw new InvalidOperationException(
                $"Live Redis integration tests require environment variable '{RedisConnectionEnvVar}' " +
                "(for local Docker Redis 8: '127.0.0.1:6379').");
        }

        var options = ConfigurationOptions.Parse(rawConnection);
        // Keep the multiplexer available for automatic reconnection during the outage/recovery test.
        // The explicit PING below still fails fixture initialization when Redis is unavailable.
        options.AbortOnConnectFail = false;
        if (options.ConnectTimeout < 3000)
        {
            options.ConnectTimeout = 3000;
        }

        _multiplexer = await ConnectionMultiplexer.ConnectAsync(options);
        var latency = await _multiplexer.GetDatabase().PingAsync().WaitAsync(TimeSpan.FromSeconds(3));
        if (latency < TimeSpan.Zero)
        {
            throw new InvalidOperationException("Redis PING returned an invalid negative latency.");
        }

        ConnectionString = rawConnection;
    }

    public RedisKey TrackKey(RedisKey key)
    {
        lock (_keyLock)
        {
            _trackedKeys.Add(key);
        }

        return key;
    }

    public async Task DeleteKeysAsync(params RedisKey[] keys)
    {
        if (_multiplexer is null || keys.Length == 0)
        {
            return;
        }

        await Database.KeyDeleteAsync(keys);
    }

    public async Task DisposeAsync()
    {
        if (_multiplexer is not null)
        {
            RedisKey[] keysToDelete;
            lock (_keyLock)
            {
                keysToDelete = _trackedKeys.Distinct().ToArray();
                _trackedKeys.Clear();
            }

            if (keysToDelete.Length > 0 && _multiplexer.IsConnected)
            {
                await _multiplexer.GetDatabase().KeyDeleteAsync(keysToDelete);
            }

            await _multiplexer.DisposeAsync();
            _multiplexer = null;
        }
    }
}

[Trait("Category", "LiveRedis")]
public sealed class LiveRedisRateLimitingTests :
    IClassFixture<CatalogSqlTestFixture>,
    IClassFixture<LiveRedisTestFixture>
{
    private static readonly Currency Jod = Currency.Create("JOD", "400", 3);

    private readonly CatalogSqlTestFixture _sqlFixture;
    private readonly LiveRedisTestFixture _redisFixture;

    public LiveRedisRateLimitingTests(
        CatalogSqlTestFixture sqlFixture,
        LiveRedisTestFixture redisFixture)
    {
        _sqlFixture = sqlFixture;
        _redisFixture = redisFixture;
    }

    [Fact]
    public async Task LiveRedis_Connection_EstablishesAndExecutesPingAndLuaScript()
    {
        Assert.True(_redisFixture.Multiplexer.IsConnected);
        var pingLatency = await _redisFixture.Database.PingAsync().WaitAsync(TimeSpan.FromSeconds(3));
        Assert.True(pingLatency >= TimeSpan.Zero);

        var scopeKey = $"wp02-ping-{Guid.NewGuid():N}";
        const string operation = "login";
        const string email = "live-redis-ping@retailflow.test";
        const string clientIp = "198.51.100.1";
        const int windowSeconds = 30;

        var hmacKeyBase64 = Convert.ToBase64String(RandomNumberGenerator.GetBytes(32));
        var opts = new TestOptionsMonitor<AccountRateLimitingOptions>(new AccountRateLimitingOptions
        {
            AccountAuthPermitLimit = 2,
            AccountGlobalPermitLimit = 5,
            WindowSeconds = windowSeconds,
            HmacKeyBase64 = hmacKeyBase64,
            UseRedis = true
        });

        using var limiter = new RedisAccountRateLimiter(
            _redisFixture.Multiplexer,
            opts,
            NullLogger<RedisAccountRateLimiter>.Instance,
            ownsMultiplexer: false);

        var (ipKey, globalKey) = ComputeExpectedKeys(hmacKeyBase64, operation, scopeKey, email, clientIp);
        Assert.DoesNotContain(clientIp, ipKey.ToString(), StringComparison.Ordinal);
        _redisFixture.TrackKey(ipKey);
        _redisFixture.TrackKey(globalKey);

        try
        {
            await limiter.EnforceAsync(operation, scopeKey, email, clientIp);

            Assert.True(await _redisFixture.Database.KeyExistsAsync(ipKey));
            Assert.True(await _redisFixture.Database.KeyExistsAsync(globalKey));
            Assert.Equal(1, await _redisFixture.Database.SortedSetLengthAsync(ipKey));
            Assert.Equal(1, await _redisFixture.Database.SortedSetLengthAsync(globalKey));

            var ipTtl = await _redisFixture.Database.KeyTimeToLiveAsync(ipKey);
            var globalTtl = await _redisFixture.Database.KeyTimeToLiveAsync(globalKey);
            Assert.NotNull(ipTtl);
            Assert.NotNull(globalTtl);
            Assert.InRange(ipTtl!.Value, TimeSpan.FromMilliseconds(1), TimeSpan.FromSeconds(windowSeconds + 2));
            Assert.InRange(globalTtl!.Value, TimeSpan.FromMilliseconds(1), TimeSpan.FromSeconds(windowSeconds + 2));
        }
        finally
        {
            await _redisFixture.DeleteKeysAsync(ipKey, globalKey);
        }
    }

    [Fact]
    public async Task LiveRedis_EnforceAsync_ExhaustsQuota_ThrowsRateLimitExceeded_WithRetryAfter_AndExpires()
    {
        var scopeKey = $"wp02-ttl-{Guid.NewGuid():N}";
        const string operation = "login";
        const string email = "live-redis-ttl@retailflow.test";
        const string clientIp = "198.51.100.2";
        const int windowSeconds = 2;

        var hmacKeyBase64 = Convert.ToBase64String(RandomNumberGenerator.GetBytes(32));
        var opts = new TestOptionsMonitor<AccountRateLimitingOptions>(new AccountRateLimitingOptions
        {
            AccountAuthPermitLimit = 2,
            AccountGlobalPermitLimit = 5,
            WindowSeconds = windowSeconds,
            HmacKeyBase64 = hmacKeyBase64,
            UseRedis = true
        });

        using var limiter = new RedisAccountRateLimiter(
            _redisFixture.Multiplexer,
            opts,
            NullLogger<RedisAccountRateLimiter>.Instance,
            ownsMultiplexer: false);

        var (ipKey, globalKey) = ComputeExpectedKeys(hmacKeyBase64, operation, scopeKey, email, clientIp);
        _redisFixture.TrackKey(ipKey);
        _redisFixture.TrackKey(globalKey);

        try
        {
            await limiter.EnforceAsync(operation, scopeKey, email, clientIp);
            await limiter.EnforceAsync(operation, scopeKey, email, clientIp);

            var exceeded = await Assert.ThrowsAsync<RateLimitExceededException>(async () =>
                await limiter.EnforceAsync(operation, scopeKey, email, clientIp));
            Assert.NotNull(exceeded.RetryAfterSeconds);
            Assert.InRange(exceeded.RetryAfterSeconds!.Value, 1, windowSeconds + 1);

            Assert.Equal(2, await _redisFixture.Database.SortedSetLengthAsync(ipKey));
            var ttl = await _redisFixture.Database.KeyTimeToLiveAsync(ipKey);
            Assert.NotNull(ttl);
            Assert.True(ttl!.Value > TimeSpan.Zero);

            // Wait deterministically for PEXPIRE / sliding window expiration (windowSeconds = 2, ttlMs = 3000)
            var deadline = DateTimeOffset.UtcNow.AddSeconds(5);
            while (DateTimeOffset.UtcNow < deadline && await _redisFixture.Database.KeyExistsAsync(ipKey))
            {
                await Task.Delay(150);
            }

            Assert.False(await _redisFixture.Database.KeyExistsAsync(ipKey));
            await limiter.EnforceAsync(operation, scopeKey, email, clientIp);
            Assert.Equal(1, await _redisFixture.Database.SortedSetLengthAsync(ipKey));
        }
        finally
        {
            await _redisFixture.DeleteKeysAsync(ipKey, globalKey);
        }
    }

    [Fact]
    public async Task LiveRedis_EnforceAsync_GlobalAccountLimit_AppliesAcrossDistinctIps()
    {
        var scopeKey = $"wp02-global-{Guid.NewGuid():N}";
        const string operation = "forgot_password";
        const string email = "live-redis-global@retailflow.test";
        const string ip1 = "198.51.100.10";
        const string ip2 = "198.51.100.11";

        var hmacKeyBase64 = Convert.ToBase64String(RandomNumberGenerator.GetBytes(32));
        var opts = new TestOptionsMonitor<AccountRateLimitingOptions>(new AccountRateLimitingOptions
        {
            AccountAuthPermitLimit = 2,
            AccountGlobalPermitLimit = 3,
            WindowSeconds = 30,
            HmacKeyBase64 = hmacKeyBase64,
            UseRedis = true
        });

        using var limiter = new RedisAccountRateLimiter(
            _redisFixture.Multiplexer,
            opts,
            NullLogger<RedisAccountRateLimiter>.Instance,
            ownsMultiplexer: false);

        var (ip1Key, globalKey) = ComputeExpectedKeys(hmacKeyBase64, operation, scopeKey, email, ip1);
        var (ip2Key, _) = ComputeExpectedKeys(hmacKeyBase64, operation, scopeKey, email, ip2);
        _redisFixture.TrackKey(ip1Key);
        _redisFixture.TrackKey(ip2Key);
        _redisFixture.TrackKey(globalKey);

        try
        {
            await limiter.EnforceAsync(operation, scopeKey, email, ip1);
            await limiter.EnforceAsync(operation, scopeKey, email, ip1);
            await limiter.EnforceAsync(operation, scopeKey, email, ip2);

            Assert.Equal(2, await _redisFixture.Database.SortedSetLengthAsync(ip1Key));
            Assert.Equal(1, await _redisFixture.Database.SortedSetLengthAsync(ip2Key));
            Assert.Equal(3, await _redisFixture.Database.SortedSetLengthAsync(globalKey));

            var exceeded = await Assert.ThrowsAsync<RateLimitExceededException>(async () =>
                await limiter.EnforceAsync(operation, scopeKey, email, ip2));
            Assert.NotNull(exceeded.RetryAfterSeconds);
            Assert.True(exceeded.RetryAfterSeconds!.Value >= 1);
        }
        finally
        {
            await _redisFixture.DeleteKeysAsync(ip1Key, ip2Key, globalKey);
        }
    }

    [Fact]
    public async Task LiveRedis_AuthLoginEndpoint_WithRealRedis_Returns429AndRetryAfter_WhenQuotaExhausted()
    {
        var suffix = Guid.NewGuid().ToString("N")[..8];
        var slug = $"wp02-live-{suffix}";
        var email = $"live-http-{suffix}@retailflow.test";

        var store = Store.Create(
            Guid.NewGuid(),
            "Live Redis Store",
            slug,
            StoreType.OnlineOnly,
            StoreStatus.Active,
            DateTimeOffset.UtcNow);
        var settings = StoreSettings.Create(Guid.NewGuid(), store, Jod, "Asia/Amman", true, false, null, null);

        await using (var db = _sqlFixture.CreateDbContext())
        {
            db.Stores.Add(store);
            db.StoreSettings.Add(settings);
            await db.SaveChangesAsync();
        }

        var (ipUnknownKey, globalKey) = ComputeExpectedKeys(_redisFixture.HmacKeyBase64, "login", slug, email, "unknown");
        var (ipLoopbackKey, _) = ComputeExpectedKeys(_redisFixture.HmacKeyBase64, "login", slug, email, "127.0.0.1");
        _redisFixture.TrackKey(ipUnknownKey);
        _redisFixture.TrackKey(ipLoopbackKey);
        _redisFixture.TrackKey(globalKey);

        try
        {
            await using var factory = new WebApplicationFactory<Program>().WithWebHostBuilder(builder =>
            {
                builder.UseEnvironment(Environments.Development);
                builder.ConfigureAppConfiguration((_, config) =>
                {
                    var values = new Dictionary<string, string?>
                    {
                        ["AllowedHosts"] = "localhost",
                        ["RETAILFLOW_CONNECTION"] = _sqlFixture.ConnectionString,
                        ["ConnectionStrings:RetailFlow"] = _sqlFixture.ConnectionString,
                        ["Email:RequireConfiguredInProduction"] = "false",
                        ["EmailCooldown:FingerprintKeyBase64"] = TestDataProtectionCertHelper.TestEmailCooldownKeyBase64,
                        ["RateLimiting:UseRedis"] = "true",
                        ["RateLimiting:RedisConnectionString"] = $"{_redisFixture.ConnectionString},abortConnect=false",
                        ["RateLimiting:HmacKeyBase64"] = _redisFixture.HmacKeyBase64,
                        ["RateLimiting:AccountAuthPermitLimit"] = "2",
                        ["RateLimiting:AccountGlobalPermitLimit"] = "10",
                        ["RateLimiting:WindowSeconds"] = "30",
                        ["RateLimiting:PermitLimit"] = "500",
                        ["RateLimiting:AuthPermitLimit"] = "500"
                    };
                    TestDataProtectionCertHelper.ApplyTestCertificate(values);
                    config.AddInMemoryCollection(values);
                });
            });

            using var client = factory.CreateClient(new WebApplicationFactoryClientOptions
            {
                BaseAddress = new Uri("https://localhost")
            });

            var payload = new { email, password = "WrongPassword!123" };

            using var first = await client.PostAsJsonAsync($"/api/stores/{slug}/auth/login", payload);
            Assert.Equal(HttpStatusCode.Unauthorized, first.StatusCode);

            using var second = await client.PostAsJsonAsync($"/api/stores/{slug}/auth/login", payload);
            Assert.Equal(HttpStatusCode.Unauthorized, second.StatusCode);

            using var third = await client.PostAsJsonAsync($"/api/stores/{slug}/auth/login", payload);
            Assert.Equal(HttpStatusCode.TooManyRequests, third.StatusCode);

            Assert.True(third.Headers.TryGetValues("Retry-After", out var retryAfterValues));
            var retryAfterRaw = Assert.Single(retryAfterValues);
            Assert.True(int.TryParse(retryAfterRaw, out var retryAfterSeconds) && retryAfterSeconds >= 1);

            var problem = await third.Content.ReadFromJsonAsync<JsonElement>();
            Assert.Equal("rate_limit_exceeded", problem.GetProperty("code").GetString());

            Assert.True(await _redisFixture.Database.KeyExistsAsync(globalKey));
            Assert.Equal(2, await _redisFixture.Database.SortedSetLengthAsync(globalKey));
            var globalTtl = await _redisFixture.Database.KeyTimeToLiveAsync(globalKey);
            Assert.NotNull(globalTtl);
            Assert.True(globalTtl!.Value > TimeSpan.Zero);
        }
        finally
        {
            await _redisFixture.DeleteKeysAsync(ipUnknownKey, ipLoopbackKey, globalKey);
            await _sqlFixture.DeleteStoresAsync(store.Id);
        }
    }

    [Fact]
    public async Task LiveRedis_TwoInstances_ShareAccountQuota_AndEnforceCrossInstance_BothDirections()
    {
        await AssertTwoInstanceCrossDirectionAsync(consumeFirstOnA: true);
        await AssertTwoInstanceCrossDirectionAsync(consumeFirstOnA: false);
    }

    private async Task AssertTwoInstanceCrossDirectionAsync(bool consumeFirstOnA)
    {
        var suffix = Guid.NewGuid().ToString("N")[..8];
        var slug = $"wp02-2inst-{(consumeFirstOnA ? "ab" : "ba")}-{suffix}";
        var email = $"two-inst-{suffix}@retailflow.test";

        var store = Store.Create(
            Guid.NewGuid(),
            "Two Instance Store",
            slug,
            StoreType.OnlineOnly,
            StoreStatus.Active,
            DateTimeOffset.UtcNow);
        var settings = StoreSettings.Create(Guid.NewGuid(), store, Jod, "Asia/Amman", true, false, null, null);

        await using (var db = _sqlFixture.CreateDbContext())
        {
            db.Stores.Add(store);
            db.StoreSettings.Add(settings);
            await db.SaveChangesAsync();
        }

        var (ipUnknownKey, globalKey) = ComputeExpectedKeys(_redisFixture.HmacKeyBase64, "login", slug, email, "unknown");
        var (ipLoopbackKey, _) = ComputeExpectedKeys(_redisFixture.HmacKeyBase64, "login", slug, email, "127.0.0.1");
        _redisFixture.TrackKey(ipUnknownKey);
        _redisFixture.TrackKey(ipLoopbackKey);
        _redisFixture.TrackKey(globalKey);

        try
        {
            await using var factoryA = CreateProductionHostFactory(authPermitLimit: 3, globalPermitLimit: 10);
            await using var factoryB = CreateProductionHostFactory(authPermitLimit: 3, globalPermitLimit: 10);

            Assert.NotSame(factoryA.Services, factoryB.Services);
            var limiterA = factoryA.Services.GetRequiredService<IAccountRateLimiter>();
            var limiterB = factoryB.Services.GetRequiredService<IAccountRateLimiter>();
            Assert.IsType<RedisAccountRateLimiter>(limiterA);
            Assert.IsType<RedisAccountRateLimiter>(limiterB);
            Assert.NotSame(limiterA, limiterB);

            using var clientA = factoryA.CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = new Uri("https://localhost") });
            using var clientB = factoryB.CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = new Uri("https://localhost") });

            var firstClient = consumeFirstOnA ? clientA : clientB;
            var secondClient = consumeFirstOnA ? clientB : clientA;
            var payload = new { email, password = "WrongPassword!123" };

            // Consume 2 of 3 permits on first instance
            using var req1 = await firstClient.PostAsJsonAsync($"/api/stores/{slug}/auth/login", payload);
            Assert.Equal(HttpStatusCode.Unauthorized, req1.StatusCode);

            using var req2 = await firstClient.PostAsJsonAsync($"/api/stores/{slug}/auth/login", payload);
            Assert.Equal(HttpStatusCode.Unauthorized, req2.StatusCode);

            // Consume 3rd (final) permit on second instance
            using var req3 = await secondClient.PostAsJsonAsync($"/api/stores/{slug}/auth/login", payload);
            Assert.Equal(HttpStatusCode.Unauthorized, req3.StatusCode);

            // 4th request on second instance must be rejected (shared quota exhausted)
            using var req4 = await secondClient.PostAsJsonAsync($"/api/stores/{slug}/auth/login", payload);
            Assert.Equal(HttpStatusCode.TooManyRequests, req4.StatusCode);

            Assert.True(req4.Headers.TryGetValues("Retry-After", out var retryAfterValues));
            var retryAfterRaw = Assert.Single(retryAfterValues);
            Assert.True(int.TryParse(retryAfterRaw, out var retryAfterSeconds) && retryAfterSeconds >= 1);

            var problem = await req4.Content.ReadFromJsonAsync<JsonElement>();
            Assert.Equal("rate_limit_exceeded", problem.GetProperty("code").GetString());

            Assert.True(await _redisFixture.Database.KeyExistsAsync(globalKey));
            Assert.Equal(3, await _redisFixture.Database.SortedSetLengthAsync(globalKey));
            var ttl = await _redisFixture.Database.KeyTimeToLiveAsync(globalKey);
            Assert.NotNull(ttl);
            Assert.True(ttl!.Value > TimeSpan.Zero);
        }
        finally
        {
            await _redisFixture.DeleteKeysAsync(ipUnknownKey, ipLoopbackKey, globalKey);
            await _sqlFixture.DeleteStoresAsync(store.Id);
        }
    }

    [Fact]
    public async Task LiveRedis_TwoInstances_ShareGlobalAccountQuota_AcrossDistinctIps()
    {
        var scopeKey = $"wp02-2inst-ip-{Guid.NewGuid():N}";
        const string operation = "forgot_password";
        const string email = "two-inst-ip@retailflow.test";
        const string ip1 = "198.51.100.20";
        const string ip2 = "198.51.100.21";
        const string ip3 = "198.51.100.22";

        var (ip1Key, globalKey) = ComputeExpectedKeys(_redisFixture.HmacKeyBase64, operation, scopeKey, email, ip1);
        var (ip2Key, _) = ComputeExpectedKeys(_redisFixture.HmacKeyBase64, operation, scopeKey, email, ip2);
        var (ip3Key, _) = ComputeExpectedKeys(_redisFixture.HmacKeyBase64, operation, scopeKey, email, ip3);
        _redisFixture.TrackKey(ip1Key);
        _redisFixture.TrackKey(ip2Key);
        _redisFixture.TrackKey(ip3Key);
        _redisFixture.TrackKey(globalKey);

        try
        {
            await using var factoryA = CreateProductionHostFactory(authPermitLimit: 2, globalPermitLimit: 3);
            await using var factoryB = CreateProductionHostFactory(authPermitLimit: 2, globalPermitLimit: 3);

            Assert.NotSame(factoryA.Services, factoryB.Services);
            var limiterA = factoryA.Services.GetRequiredService<IAccountRateLimiter>();
            var limiterB = factoryB.Services.GetRequiredService<IAccountRateLimiter>();
            Assert.IsType<RedisAccountRateLimiter>(limiterA);
            Assert.IsType<RedisAccountRateLimiter>(limiterB);
            Assert.NotSame(limiterA, limiterB);

            // Instance A consumes 2 global permits from IP1
            await limiterA.EnforceAsync(operation, scopeKey, email, ip1);
            await limiterA.EnforceAsync(operation, scopeKey, email, ip1);

            // Instance B consumes 3rd (final) global permit from IP2
            await limiterB.EnforceAsync(operation, scopeKey, email, ip2);

            Assert.Equal(3, await _redisFixture.Database.SortedSetLengthAsync(globalKey));

            // Both Instance B (on IP2) and Instance A (on a fresh IP3) must now be rejected by shared global account quota
            var exB = await Assert.ThrowsAsync<RateLimitExceededException>(async () =>
                await limiterB.EnforceAsync(operation, scopeKey, email, ip2));
            Assert.True(exB.RetryAfterSeconds >= 1);

            var exA = await Assert.ThrowsAsync<RateLimitExceededException>(async () =>
                await limiterA.EnforceAsync(operation, scopeKey, email, ip3));
            Assert.True(exA.RetryAfterSeconds >= 1);
        }
        finally
        {
            await _redisFixture.DeleteKeysAsync(ip1Key, ip2Key, ip3Key, globalKey);
        }
    }

    private WebApplicationFactory<Program> CreateProductionHostFactory(int authPermitLimit, int globalPermitLimit)
    {
        return new WebApplicationFactory<Program>().WithWebHostBuilder(builder =>
        {
            builder.UseEnvironment(Environments.Production);
            builder.ConfigureAppConfiguration((_, config) =>
            {
                var values = new Dictionary<string, string?>
                {
                    ["AllowedHosts"] = "localhost",
                    ["RETAILFLOW_CONNECTION"] = _sqlFixture.ConnectionString,
                    ["ConnectionStrings:RetailFlow"] = _sqlFixture.ConnectionString,
                    ["Email:RequireConfiguredInProduction"] = "false",
                    ["EmailCooldown:FingerprintKeyBase64"] = TestDataProtectionCertHelper.TestEmailCooldownKeyBase64,
                    ["RateLimiting:UseRedis"] = "true",
                    ["RateLimiting:RedisConnectionString"] = $"{_redisFixture.ConnectionString},abortConnect=false",
                    ["RateLimiting:HmacKeyBase64"] = _redisFixture.HmacKeyBase64,
                    ["RateLimiting:AccountAuthPermitLimit"] = authPermitLimit.ToString(),
                    ["RateLimiting:AccountGlobalPermitLimit"] = globalPermitLimit.ToString(),
                    ["RateLimiting:WindowSeconds"] = "30",
                    ["RateLimiting:PermitLimit"] = "500",
                    ["RateLimiting:AuthPermitLimit"] = "500"
                };
                TestDataProtectionCertHelper.ApplyTestCertificate(values);
                config.AddInMemoryCollection(values);
            });
            TestPlatformAuditLogPermissionHelper.UseAuthorizedGateForTestOnly(builder);
        });
    }

    private static (RedisKey IpKey, RedisKey GlobalKey) ComputeExpectedKeys(
        string hmacKeyBase64,
        string operation,
        string scopeKey,
        string accountIdentifier,
        string clientIp)
    {
        var hmacKey = Convert.FromBase64String(hmacKeyBase64);
        var normalizedAccount = accountIdentifier.Trim().ToLowerInvariant();
        var hash = HMACSHA256.HashData(hmacKey, Encoding.UTF8.GetBytes($"{operation}:{scopeKey}:{normalizedAccount}"));
        var hmacAccount = Convert.ToHexString(hash)[..24];
        var normalizedIp = string.IsNullOrWhiteSpace(clientIp) ? "unknown" : clientIp.Trim();
        var ipHash = HMACSHA256.HashData(hmacKey, Encoding.UTF8.GetBytes($"client-ip:{normalizedIp}"));
        var hmacIp = Convert.ToHexString(ipHash)[..24];

        return (
            (RedisKey)$"rl:acct_ip:{operation}:{scopeKey}:{hmacAccount}:{hmacIp}",
            (RedisKey)$"rl:acct:{operation}:{scopeKey}:{hmacAccount}");
    }

    private sealed class TestOptionsMonitor<T>(T currentValue) : IOptionsMonitor<T>
    {
        public T CurrentValue => currentValue;
        public T Get(string? name) => currentValue;
        public IDisposable? OnChange(Action<T, string?> listener) => null;
    }
}
