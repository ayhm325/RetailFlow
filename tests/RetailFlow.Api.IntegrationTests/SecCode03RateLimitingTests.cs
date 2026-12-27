using System.Net;
using System.Net.Http.Json;
using System.Reflection;
using System.Security.Cryptography;
using System.Text.Json;

using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using Microsoft.Extensions.FileProviders;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;

using RetailFlow.Api.Hosting;
using RetailFlow.Application.Identity;
using RetailFlow.Domain.Currencies;
using RetailFlow.Domain.Stores;
using RetailFlow.Infrastructure.Identity;

using StackExchange.Redis;

namespace RetailFlow.Api.IntegrationTests;

public sealed class SecCode03RateLimitingTests : IClassFixture<CatalogSqlTestFixture>
{
    private static readonly Currency Jod = Currency.Create("JOD", "400", 3);
    private readonly CatalogSqlTestFixture _fixture;

    public SecCode03RateLimitingTests(CatalogSqlTestFixture fixture)
    {
        _fixture = fixture;
    }

    private WebApplicationFactory<Program> CreateFactory(Dictionary<string, string?> extraConfig)
    {
        return new WebApplicationFactory<Program>()
            .WithWebHostBuilder(builder =>
            {
                builder.UseEnvironment("Development");
                builder.ConfigureAppConfiguration((_, config) =>
                {
                    var values = new Dictionary<string, string?>
                    {
                        ["AllowedHosts"] = "localhost",
                        ["RETAILFLOW_CONNECTION"] = _fixture.ConnectionString,
                        ["ConnectionStrings:RetailFlow"] = _fixture.ConnectionString,
                        ["PlatformSecurity:RequireAdminMfa"] = "false",
                        ["Email:RequireConfiguredInProduction"] = "false"
                    };
                    TestDataProtectionCertHelper.ApplyTestCertificate(values);
                    foreach (var kv in extraConfig)
                    {
                        values[kv.Key] = kv.Value;
                    }
                    config.AddInMemoryCollection(values);
                });
            });
    }

    private async Task<Store> SeedActiveStoreAsync(string prefix)
    {
        var suffix = Guid.NewGuid().ToString("N")[..8];
        var store = Store.Create(Guid.NewGuid(), $"{prefix} Store", $"{prefix}-{suffix}", StoreType.OnlineOnly, StoreStatus.Active, DateTimeOffset.UtcNow);
        var settings = StoreSettings.Create(Guid.NewGuid(), store, Jod, "Asia/Amman", true, false);
        await using var db = _fixture.CreateDbContext();
        db.Stores.Add(store);
        db.StoreSettings.Add(settings);
        await db.SaveChangesAsync();
        return store;
    }

    [Fact]
    public async Task UntrustedForwardedForHeader_IsIgnored_ByRateLimiter()
    {
        var store = await SeedActiveStoreAsync("untrusted-xff");
        try
        {
            await using var factory = CreateFactory(new Dictionary<string, string?>
            {
                ["RateLimiting:PermitLimit"] = "100",
                ["RateLimiting:AuthPermitLimit"] = "2",
                ["RateLimiting:WindowSeconds"] = "60"
            });

            using var client = factory.CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = new Uri("https://localhost") });

            for (var i = 1; i <= 2; i++)
            {
                using var req = new HttpRequestMessage(HttpMethod.Post, $"/api/stores/{store.Slug}/auth/forgot-password");
                req.Headers.Add("X-Forwarded-For", $"203.0.113.{i}");
                req.Content = JsonContent.Create(new ForgotPasswordCommand($"user{i}@retailflow.test"));
                using var resp = await client.SendAsync(req);
                Assert.NotEqual(HttpStatusCode.TooManyRequests, resp.StatusCode);
            }

            // 3rd request spoofing a new X-Forwarded-For must STILL be throttled because proxy is untrusted
            using var req3 = new HttpRequestMessage(HttpMethod.Post, $"/api/stores/{store.Slug}/auth/forgot-password");
            req3.Headers.Add("X-Forwarded-For", "203.0.113.99");
            req3.Content = JsonContent.Create(new ForgotPasswordCommand("user3@retailflow.test"));
            using var resp3 = await client.SendAsync(req3);
            Assert.Equal(HttpStatusCode.TooManyRequests, resp3.StatusCode);
        }
        finally
        {
            await _fixture.DeleteStoresAsync(store.Id);
        }
    }

    [Fact]
    public async Task ResetPassword_SameAccount_ThrottledIndependentlyOfIp()
    {
        var store = await SeedActiveStoreAsync("acct-rl");
        try
        {
            await using var factory = CreateFactory(new Dictionary<string, string?>
            {
                ["RateLimiting:PermitLimit"] = "500",
                ["RateLimiting:AuthPermitLimit"] = "500",
                ["RateLimiting:AccountAuthPermitLimit"] = "2",
                ["RateLimiting:WindowSeconds"] = "60"
            });

            using var client = factory.CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = new Uri("https://localhost") });
            var targetEmail = $"target-{Guid.NewGuid():N}@retailflow.test";

            for (var i = 1; i <= 2; i++)
            {
                using var resp = await client.PostAsJsonAsync(
                    $"/api/stores/{store.Slug}/auth/reset-password",
                    new ResetPasswordCommand(targetEmail, $"bad-token-{i}", "Str0ngPassphrase!2026"));
                Assert.NotEqual(HttpStatusCode.TooManyRequests, resp.StatusCode);
            }

            // 3rd attempt on same account must be throttled with 429 rate_limit_exceeded
            using var resp3 = await client.PostAsJsonAsync(
                $"/api/stores/{store.Slug}/auth/reset-password",
                new ResetPasswordCommand(targetEmail, "bad-token-3", "Str0ngPassphrase!2026"));
            Assert.Equal(HttpStatusCode.TooManyRequests, resp3.StatusCode);
            Assert.True(resp3.Headers.Contains("Retry-After"));

            // A different account in the same store is NOT blocked by targetEmail's account limit
            using var otherResp = await client.PostAsJsonAsync(
                $"/api/stores/{store.Slug}/auth/reset-password",
                new ResetPasswordCommand($"other-{Guid.NewGuid():N}@retailflow.test", "bad-token", "Str0ngPassphrase!2026"));
            Assert.NotEqual(HttpStatusCode.TooManyRequests, otherResp.StatusCode);
        }
        finally
        {
            await _fixture.DeleteStoresAsync(store.Id);
        }
    }

    private sealed class FakeOptionsMonitor<T>(T value) : IOptionsMonitor<T>
    {
        public T CurrentValue => value;
        public T Get(string? name) => value;
        public IDisposable? OnChange(Action<T, string?> listener) => null;
    }

    [Fact]
    public async Task RedisAccountRateLimiter_WhenDisconnected_FailsClosedWithServiceUnavailable()
    {
        var opts = new FakeOptionsMonitor<AccountRateLimitingOptions>(new AccountRateLimitingOptions
        {
            AccountAuthPermitLimit = 2,
            AccountGlobalPermitLimit = 5,
            WindowSeconds = 60,
            HmacKeyBase64 = Convert.ToBase64String(RandomNumberGenerator.GetBytes(32))
        });

        using var limiter = new RedisAccountRateLimiter(
            multiplexer: null,
            opts,
            NullLogger<RedisAccountRateLimiter>.Instance);

        await Assert.ThrowsAsync<RateLimitServiceUnavailableException>(async () =>
            await limiter.EnforceAsync("login", "demo", "user@retailflow.test", "127.0.0.1"));
    }

    [Fact]
    public void RedisAccountRateLimiter_LuaScript_EnforcesAtomicSlidingWindowWithTtl()
    {
        Assert.Contains("ZREMRANGEBYSCORE", RedisAccountRateLimiter.SlidingWindowLuaScript, StringComparison.Ordinal);
        Assert.Contains("ZCARD", RedisAccountRateLimiter.SlidingWindowLuaScript, StringComparison.Ordinal);
        Assert.Contains("ZADD", RedisAccountRateLimiter.SlidingWindowLuaScript, StringComparison.Ordinal);
        Assert.Contains("PEXPIRE", RedisAccountRateLimiter.SlidingWindowLuaScript, StringComparison.Ordinal);
    }

    [Fact]
    public async Task AuthEndpoint_WithUseRedisAndUnavailableRedis_FailsClosedWith503()
    {
        var store = await SeedActiveStoreAsync("redis-failclosed");
        try
        {
            using var factory = CreateFactory(new Dictionary<string, string?>
            {
                ["RateLimiting:UseRedis"] = "true",
                ["RateLimiting:RedisConnectionString"] = "127.0.0.1:6399,user=retailflow-test,password=integration-test-only,ssl=true,abortConnect=false,connectTimeout=100"
            });

            using var client = factory.CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = new Uri("https://localhost") });
            client.DefaultRequestHeaders.Add("X-CSRF", "1");
            using var resp = await client.PostAsJsonAsync(
                $"/api/stores/{store.Slug}/auth/reset-password",
                new ResetPasswordCommand($"redis-test-{Guid.NewGuid():N}@retailflow.test", "bad-token", "Str0ngPassphrase!2026"));

            Assert.Equal(HttpStatusCode.ServiceUnavailable, resp.StatusCode);
            Assert.True(resp.Headers.Contains("Retry-After"));
            var json = await resp.Content.ReadFromJsonAsync<JsonElement>();
            Assert.Equal("rate_limit_unavailable", json.GetProperty("code").GetString());
        }
        finally
        {
            await _fixture.DeleteStoresAsync(store.Id);
        }
    }

    [Fact]
    public async Task Production_WithUseRedisOmitted_DoesNotFallBackToInMemory_AndFailsClosedWith503()
    {
        var store = await SeedActiveStoreAsync("prod-redis-default");
        try
        {
            using var factory = new WebApplicationFactory<Program>()
                .WithWebHostBuilder(builder =>
                {
                    builder.UseEnvironment("Production");
                    builder.ConfigureAppConfiguration((_, config) =>
                    {
                        var values = new Dictionary<string, string?>
                        {
                            ["AllowedHosts"] = "localhost",
                            ["RETAILFLOW_CONNECTION"] = _fixture.ConnectionString,
                            ["ConnectionStrings:RetailFlow"] = _fixture.ConnectionString,
                            ["Email:RequireConfiguredInProduction"] = "false",
                            ["PlatformBootstrap:RequireAdminInProduction"] = "false",
                            ["RateLimiting:RedisConnectionString"] = "127.0.0.1:6399,user=retailflow-test,password=integration-test-only,ssl=true,abortConnect=false",
                            ["RateLimiting:HmacKeyBase64"] = TestDataProtectionCertHelper.TestEmailCooldownKeyBase64
                        };
                        TestDataProtectionCertHelper.ApplyTestCertificate(values);
                        config.AddInMemoryCollection(values);
                    });
                    TestPlatformAuditLogPermissionHelper.UseAuthorizedGateForTestOnly(builder);
                });

            using var client = factory.CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = new Uri("https://localhost") });
            client.DefaultRequestHeaders.Add("X-CSRF", "1");
            using var resp = await client.PostAsJsonAsync(
                $"/api/stores/{store.Slug}/auth/reset-password",
                new ResetPasswordCommand($"prod-redis-{Guid.NewGuid():N}@retailflow.test", "bad-token", "Str0ngPassphrase!2026"));

            Assert.Equal(HttpStatusCode.ServiceUnavailable, resp.StatusCode);
            var json = await resp.Content.ReadFromJsonAsync<JsonElement>();
            Assert.Equal("rate_limit_unavailable", json.GetProperty("code").GetString());
        }
        finally
        {
            await _fixture.DeleteStoresAsync(store.Id);
        }
    }

    [Fact]
    public async Task HealthReadiness_IsRateLimitedPerIp_WhileLivenessRemainsExempt()
    {
        await using var factory = CreateFactory(new Dictionary<string, string?>
        {
            ["RateLimiting:PermitLimit"] = "500",
            ["RateLimiting:AuthPermitLimit"] = "500",
            ["RateLimiting:HealthPermitLimit"] = "1",
            ["RateLimiting:HealthWindowSeconds"] = "60"
        });

        using var client = factory.CreateClient(new WebApplicationFactoryClientOptions
        {
            BaseAddress = new Uri("https://localhost")
        });

        using var firstReady = await client.GetAsync("/health/ready");
        Assert.NotEqual(HttpStatusCode.TooManyRequests, firstReady.StatusCode);

        using var secondReady = await client.GetAsync("/health/ready");
        Assert.Equal(HttpStatusCode.TooManyRequests, secondReady.StatusCode);
        Assert.True(secondReady.Headers.Contains("Retry-After"));

        using var live = await client.GetAsync("/health/live");
        Assert.Equal(HttpStatusCode.OK, live.StatusCode);
    }

    [Fact]
    public void Production_WithRedisConnectionWithoutHmacKey_FailsStartupValidation()
    {
        using var factory = new WebApplicationFactory<Program>()
            .WithWebHostBuilder(builder =>
            {
                builder.UseEnvironment("Production");
                builder.ConfigureAppConfiguration((_, config) =>
                {
                    var values = new Dictionary<string, string?>
                    {
                        ["AllowedHosts"] = "retail.example.com",
                        ["RETAILFLOW_CONNECTION"] = _fixture.ConnectionString,
                        ["ConnectionStrings:RetailFlow"] = _fixture.ConnectionString,
                        ["Email:RequireConfiguredInProduction"] = "false",
                        ["PlatformBootstrap:RequireAdminInProduction"] = "false",
                        ["RateLimiting:RedisConnectionString"] = "127.0.0.1:6399,user=retailflow-test,password=integration-test-only,ssl=true,abortConnect=false"
                    };
                    TestDataProtectionCertHelper.ApplyTestCertificate(values);
                    config.AddInMemoryCollection(values);
                });
            });

        Assert.Throws<OptionsValidationException>(() => factory.CreateClient());
    }

    [Fact]
    public async Task RotatingUnvalidatedStoreSlugs_DoesNotBypassPerIpAuthRateLimit()
    {
        await using var factory = CreateFactory(new Dictionary<string, string?>
        {
            ["RateLimiting:PermitLimit"] = "100",
            ["RateLimiting:AuthPermitLimit"] = "2",
            ["RateLimiting:WindowSeconds"] = "60"
        });

        using var client = factory.CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = new Uri("https://localhost") });

        for (var i = 1; i <= 2; i++)
        {
            using var resp = await client.PostAsJsonAsync(
                $"/api/stores/nonexistent-slug-{i}/auth/forgot-password",
                new ForgotPasswordCommand($"user{i}@retailflow.test"));
            Assert.NotEqual(HttpStatusCode.TooManyRequests, resp.StatusCode);
        }

        using var resp3 = await client.PostAsJsonAsync(
            "/api/stores/nonexistent-slug-3/auth/forgot-password",
            new ForgotPasswordCommand("user3@retailflow.test"));
        Assert.Equal(HttpStatusCode.TooManyRequests, resp3.StatusCode);
    }

    [Fact]
    public async Task PublicOrderTracking_ExhaustingOneOrderNumber_DoesNotBlockOtherOrders()
    {
        var store = await SeedActiveStoreAsync("track-rl");
        try
        {
            await using var factory = CreateFactory(new Dictionary<string, string?>
            {
                ["RateLimiting:PermitLimit"] = "500",
                ["RateLimiting:AuthPermitLimit"] = "500",
                ["RateLimiting:AccountAuthPermitLimit"] = "2",
                ["RateLimiting:AccountGlobalPermitLimit"] = "2",
                ["RateLimiting:WindowSeconds"] = "60"
            });

            using var client = factory.CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = new Uri("https://localhost") });

            for (var i = 1; i <= 2; i++)
            {
                using var resp = await client.PostAsJsonAsync(
                    $"/api/stores/{store.Slug}/orders/track",
                    new { orderNumber = "ORD-TARGET-1", phoneNumber = "0790000001" });
                Assert.NotEqual(HttpStatusCode.TooManyRequests, resp.StatusCode);
            }

            using var throttled = await client.PostAsJsonAsync(
                $"/api/stores/{store.Slug}/orders/track",
                new { orderNumber = "ORD-TARGET-1", phoneNumber = "0790000001" });
            Assert.Equal(HttpStatusCode.TooManyRequests, throttled.StatusCode);

            using var otherOrder = await client.PostAsJsonAsync(
                $"/api/stores/{store.Slug}/orders/track",
                new { orderNumber = "ORD-OTHER-2", phoneNumber = "0790000002" });
            Assert.NotEqual(HttpStatusCode.TooManyRequests, otherOrder.StatusCode);
        }
        finally
        {
            await _fixture.DeleteStoresAsync(store.Id);
        }
    }

    private WebApplicationFactory<Program> CreateEnvironmentFactory(
        string environmentName,
        Dictionary<string, string?> extraConfig)
    {
        return new WebApplicationFactory<Program>()
            .WithWebHostBuilder(builder =>
            {
                builder.UseEnvironment(environmentName);
                builder.ConfigureAppConfiguration((_, config) =>
                {
                    var values = new Dictionary<string, string?>
                    {
                        ["AllowedHosts"] = "retail.example.com",
                        ["RETAILFLOW_CONNECTION"] = _fixture.ConnectionString,
                        ["ConnectionStrings:RetailFlow"] = _fixture.ConnectionString,
                        ["Email:RequireConfiguredInProduction"] = "false",
                        ["PlatformBootstrap:RequireAdminInProduction"] = "false"
                    };
                    TestDataProtectionCertHelper.ApplyTestCertificate(values);
                    foreach (var kv in extraConfig)
                    {
                        values[kv.Key] = kv.Value;
                    }
                    config.AddInMemoryCollection(values);
                });
                TestPlatformAuditLogPermissionHelper.UseAuthorizedGateForTestOnly(builder);
            });
    }

    [Theory]
    [InlineData("Production")]
    [InlineData("Staging")]
    [InlineData("QA")]
    public void NonDevelopment_WithMissingRedisConnectionString_FailsStartupValidation(string environmentName)
    {
        using var factory = CreateEnvironmentFactory(environmentName, new Dictionary<string, string?>
        {
            ["RateLimiting:HmacKeyBase64"] = TestDataProtectionCertHelper.TestEmailCooldownKeyBase64
        });

        Assert.Throws<OptionsValidationException>(() => factory.CreateClient());
    }

    [Theory]
    [InlineData("Production")]
    [InlineData("Staging")]
    public void NonDevelopment_WithMalformedRedisConnectionString_FailsStartupValidationWithoutLeakingSecret(string environmentName)
    {
        const string secretConn = "invalid=redis;password=SuperSecretRedisPassword!123";
        using var factory = CreateEnvironmentFactory(environmentName, new Dictionary<string, string?>
        {
            ["RateLimiting:RedisConnectionString"] = secretConn,
            ["RateLimiting:HmacKeyBase64"] = TestDataProtectionCertHelper.TestEmailCooldownKeyBase64
        });

        var ex = Assert.Throws<OptionsValidationException>(() => factory.CreateClient());
        Assert.DoesNotContain("SuperSecretRedisPassword!123", ex.Message, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("Production")]
    [InlineData("Staging")]
    [InlineData("QA")]
    public void NonDevelopment_WithUseRedisFalse_FailsStartupValidation(string environmentName)
    {
        using var factory = CreateEnvironmentFactory(environmentName, new Dictionary<string, string?>
        {
            ["RateLimiting:UseRedis"] = "false",
            ["RateLimiting:RedisConnectionString"] = "127.0.0.1:6399,user=retailflow-test,password=integration-test-only,ssl=true,abortConnect=false",
            ["RateLimiting:HmacKeyBase64"] = TestDataProtectionCertHelper.TestEmailCooldownKeyBase64
        });

        Assert.Throws<OptionsValidationException>(() => factory.CreateClient());
    }

    [Theory]
    [InlineData("Production")]
    [InlineData("Staging")]
    public void NonDevelopment_WithMissingOrInvalidHmacKey_FailsStartupValidation(string environmentName)
    {
        using var fMissing = CreateEnvironmentFactory(environmentName, new Dictionary<string, string?>
        {
            ["RateLimiting:RedisConnectionString"] = "127.0.0.1:6399,user=retailflow-test,password=integration-test-only,ssl=true,abortConnect=false"
        });
        Assert.Throws<OptionsValidationException>(() => fMissing.CreateClient());

        using var fBadBase64 = CreateEnvironmentFactory(environmentName, new Dictionary<string, string?>
        {
            ["RateLimiting:RedisConnectionString"] = "127.0.0.1:6399,user=retailflow-test,password=integration-test-only,ssl=true,abortConnect=false",
            ["RateLimiting:HmacKeyBase64"] = "not-valid-base64!!!"
        });
        Assert.Throws<OptionsValidationException>(() => fBadBase64.CreateClient());
    }

    [Theory]
    [InlineData("Production")]
    [InlineData("Staging")]
    public void NonDevelopment_WithValidRedisConfig_ResolvesRedisAccountRateLimiter(string environmentName)
    {
        using var factory = CreateEnvironmentFactory(environmentName, new Dictionary<string, string?>
        {
            ["RateLimiting:RedisConnectionString"] = "127.0.0.1:6399,user=retailflow-test,password=integration-test-only,ssl=true,abortConnect=false",
            ["RateLimiting:HmacKeyBase64"] = TestDataProtectionCertHelper.TestEmailCooldownKeyBase64
        });

        using var _ = factory.CreateClient();
        var limiter = factory.Services.GetRequiredService<IAccountRateLimiter>();
        Assert.IsType<RedisAccountRateLimiter>(limiter);
        Assert.IsNotType<InMemoryAccountRateLimiter>(limiter);
    }

    [Fact]
    public void Development_AllowsInMemoryWhenDisabled_AndRedisWhenEnabled()
    {
        using var devInMemory = CreateEnvironmentFactory("Development", new Dictionary<string, string?>
        {
            ["RateLimiting:UseRedis"] = "false"
        });
        using (var _ = devInMemory.CreateClient())
        {
            Assert.IsType<InMemoryAccountRateLimiter>(devInMemory.Services.GetRequiredService<IAccountRateLimiter>());
        }

        using var devRedis = CreateEnvironmentFactory("Development", new Dictionary<string, string?>
        {
            ["RateLimiting:UseRedis"] = "true",
            ["RateLimiting:RedisConnectionString"] = "127.0.0.1:6399,user=retailflow-test,password=integration-test-only,ssl=true,abortConnect=false",
            ["RateLimiting:HmacKeyBase64"] = TestDataProtectionCertHelper.TestEmailCooldownKeyBase64
        });
        using (var _ = devRedis.CreateClient())
        {
            Assert.IsType<RedisAccountRateLimiter>(devRedis.Services.GetRequiredService<IAccountRateLimiter>());
        }
    }

    [Fact]
    public async Task HealthEndpoints_ReflectRedisReadinessInProduction_WhileLivenessRemainsHealthy()
    {
        using var prodUnavailable = CreateEnvironmentFactory("Production", new Dictionary<string, string?>
        {
            ["AllowedHosts"] = "localhost",
            ["RateLimiting:RedisConnectionString"] = "127.0.0.1:6399,user=retailflow-test,password=integration-test-only,ssl=true,abortConnect=false,connectTimeout=100",
            ["RateLimiting:HmacKeyBase64"] = TestDataProtectionCertHelper.TestEmailCooldownKeyBase64
        });

        using var client = prodUnavailable.CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = new Uri("https://localhost") });
        using var liveResp = await client.GetAsync("/health/live");
        Assert.Equal(HttpStatusCode.OK, liveResp.StatusCode);

        using var readyResp = await client.GetAsync("/health/ready");
        Assert.Equal(HttpStatusCode.ServiceUnavailable, readyResp.StatusCode);
    }

    [Fact]
    public async Task RedisRateLimiterHealthCheck_CoversHealthyDisconnectedTimeoutAndDevInMemory()
    {
        var opts = new FakeOptionsMonitor<AccountRateLimitingOptions>(new AccountRateLimitingOptions
        {
            AccountAuthPermitLimit = 2,
            AccountGlobalPermitLimit = 5,
            WindowSeconds = 60,
            HmacKeyBase64 = Convert.ToBase64String(RandomNumberGenerator.GetBytes(32))
        });

        var isConnected = true;
        Func<Task<TimeSpan>> pingBehavior = () => Task.FromResult(TimeSpan.FromMilliseconds(2));
        var dbProxy = FakeRedisDbProxy.Create(() => pingBehavior(), () => Task.FromResult(RedisResult.Create(new RedisValue[] { 1, 0 })));
        var muxProxy = FakeMuxProxy.Create(() => isConnected, dbProxy);

        using var redisLimiter = new RedisAccountRateLimiter(muxProxy, opts, NullLogger<RedisAccountRateLimiter>.Instance);
        var prodEnv = new StubHostEnvironment("Production");
        var devEnv = new StubHostEnvironment("Development");

        var hcProd = new RedisRateLimiterHealthCheck(redisLimiter, prodEnv);
        var reg = new HealthCheckRegistration("redis_rate_limiter", hcProd, HealthStatus.Unhealthy, ["ready"], TimeSpan.FromMilliseconds(200));
        var hcContext = new HealthCheckContext { Registration = reg };

        // 16. Healthy when connected and PING responds
        var healthyResult = await hcProd.CheckHealthAsync(hcContext);
        Assert.Equal(HealthStatus.Healthy, healthyResult.Status);

        // 17. Unhealthy when multiplexer is disconnected
        isConnected = false;
        var disconnectedResult = await hcProd.CheckHealthAsync(hcContext);
        Assert.Equal(HealthStatus.Unhealthy, disconnectedResult.Status);

        // 18a. Unhealthy when PING throws RedisException
        isConnected = true;
        pingBehavior = () => throw new RedisException("Simulated Redis failure");
        var failedResult = await hcProd.CheckHealthAsync(hcContext);
        Assert.Equal(HealthStatus.Unhealthy, failedResult.Status);

        // 18b. Unhealthy when PING times out
        pingBehavior = async () =>
        {
            await Task.Delay(TimeSpan.FromSeconds(5));
            return TimeSpan.FromSeconds(5);
        };
        var timeoutResult = await hcProd.CheckHealthAsync(hcContext);
        Assert.Equal(HealthStatus.Unhealthy, timeoutResult.Status);

        // 19. Development InMemory mode does not require Redis readiness
        using var inMemoryLimiter = new InMemoryAccountRateLimiter(opts, NullLogger<InMemoryAccountRateLimiter>.Instance);
        var hcDevInMemory = new RedisRateLimiterHealthCheck(inMemoryLimiter, devEnv);
        var devResult = await hcDevInMemory.CheckHealthAsync(hcContext);
        Assert.Equal(HealthStatus.Healthy, devResult.Status);
    }

    [Fact]
    public async Task RedisAccountRateLimiter_RecoversAfterReconnectWithoutRestart()
    {
        var opts = new FakeOptionsMonitor<AccountRateLimitingOptions>(new AccountRateLimitingOptions
        {
            AccountAuthPermitLimit = 2,
            AccountGlobalPermitLimit = 5,
            WindowSeconds = 60,
            HmacKeyBase64 = Convert.ToBase64String(RandomNumberGenerator.GetBytes(32))
        });

        var isConnected = false;
        var dbProxy = FakeRedisDbProxy.Create(
            () => Task.FromResult(TimeSpan.FromMilliseconds(1)),
            () => Task.FromResult(RedisResult.Create(new RedisValue[] { 1, 0 })));
        var muxProxy = FakeMuxProxy.Create(() => isConnected, dbProxy);

        using var limiter = new RedisAccountRateLimiter(muxProxy, opts, NullLogger<RedisAccountRateLimiter>.Instance);

        // Outage -> fails closed
        await Assert.ThrowsAsync<RateLimitServiceUnavailableException>(async () =>
            await limiter.EnforceAsync("login", "demo", "user@retailflow.test", "127.0.0.1"));

        // Simulated multiplexer reconnect -> recovers without restarting limiter
        isConnected = true;
        await limiter.EnforceAsync("login", "demo", "user@retailflow.test", "127.0.0.1");
    }

    [Fact]
    public void TestHelpers_DataProtectionCertHelper_DoesNotInjectRedisConfig()
    {
        var dpOnly = new Dictionary<string, string?>();
        TestDataProtectionCertHelper.ApplyTestCertificate(dpOnly);

        Assert.False(dpOnly.ContainsKey("RateLimiting:RedisConnectionString"));
        Assert.False(dpOnly.ContainsKey("RateLimiting:HmacKeyBase64"));
        Assert.True(dpOnly.ContainsKey("DataProtection:CertificatePath"));

        var redisOnly = new Dictionary<string, string?>();
        TestRedisConfigurationHelper.ApplyTestRedisConfig(redisOnly);

        Assert.True(redisOnly.ContainsKey("RateLimiting:RedisConnectionString"));
        Assert.True(redisOnly.ContainsKey("RateLimiting:HmacKeyBase64"));
        Assert.False(redisOnly.ContainsKey("DataProtection:CertificatePath"));
    }

    [Fact]
    public async Task RedisHttpPartitionRateLimit_FailsClosedWhenDisconnected_AndEvaluatesSlidingWindowWhenConnected()
    {
        var opts = new FakeOptionsMonitor<AccountRateLimitingOptions>(new AccountRateLimitingOptions
        {
            AccountAuthPermitLimit = 5,
            AccountGlobalPermitLimit = 10,
            WindowSeconds = 60,
            HmacKeyBase64 = Convert.ToBase64String(RandomNumberGenerator.GetBytes(64))
        });

        var isConnected = false;
        var allowNext = true;
        var dbProxy = FakeRedisDbProxy.Create(
            () => Task.FromResult(TimeSpan.FromMilliseconds(1)),
            () => Task.FromResult(RedisResult.Create(
                allowNext ? new RedisValue[] { 1, 0 } : new RedisValue[] { 0, 42 })));
        var muxProxy = FakeMuxProxy.Create(() => isConnected, dbProxy);

        using var limiter = new RedisAccountRateLimiter(muxProxy, opts, NullLogger<RedisAccountRateLimiter>.Instance);

        await Assert.ThrowsAsync<RateLimitServiceUnavailableException>(async () =>
            await limiter.TryAcquireHttpPartitionAsync("auth:ip:198.51.100.77", 10, 60));

        isConnected = true;
        var allowed = await limiter.TryAcquireHttpPartitionAsync("auth:ip:198.51.100.77", 10, 60);
        Assert.True(allowed.Allowed);

        allowNext = false;
        var rejected = await limiter.TryAcquireHttpPartitionAsync("auth:ip:198.51.100.77", 10, 60);
        Assert.False(rejected.Allowed);
        Assert.Equal(42, rejected.RetryAfterSeconds);
    }

    [Fact]
    public async Task GlobalLimiter_WhenRedisDisconnected_IsolatesPublicCatalogAndStaticAssets_WhileKeepingAuthAndMutationsFailClosed()
    {
        using var factory = CreateEnvironmentFactory("Staging", new Dictionary<string, string?>
        {
            ["AllowedHosts"] = "localhost",
            ["RETAILFLOW_CONNECTION"] = "Server=localhost;Database=RetailFlowTest;User Id=sa;Password=Test123!;Encrypt=True;TrustServerCertificate=False",
            ["ConnectionStrings:RetailFlow"] = "Server=localhost;Database=RetailFlowTest;User Id=sa;Password=Test123!;Encrypt=True;TrustServerCertificate=False",
            ["PlatformSecurity:RequireAdminInProduction"] = "false",
            ["Email:RequireConfiguredInProduction"] = "false",
            ["BreachedPassword:Enabled"] = "false",
            ["RateLimiting:UseRedis"] = "true",
            ["RateLimiting:RedisConnectionString"] = "127.0.0.1:6399,user=retailflow-test,password=integration-test-only,ssl=true,abortConnect=false,connectTimeout=100",
            ["RateLimiting:HmacKeyBase64"] = TestDataProtectionCertHelper.TestEmailCooldownKeyBase64,
            ["RateLimiting:PermitLimit"] = "10",
            ["RateLimiting:DegradedPublicPermitLimit"] = "2",
            ["RateLimiting:AuthPermitLimit"] = "5"
        });

        using var client = factory.CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = new Uri("https://localhost") });

        // 1. Health live -> 200 OK
        using var liveResp = await client.GetAsync("/health/live");
        Assert.Equal(HttpStatusCode.OK, liveResp.StatusCode);

        // 2. Health ready -> 503 Service Unavailable
        using var readyResp = await client.GetAsync("/health/ready");
        Assert.Equal(HttpStatusCode.ServiceUnavailable, readyResp.StatusCode);

        // 3. Auth login -> must remain Fail-Closed (503)
        using var authResp = await client.PostAsJsonAsync("/api/stores/nonexistent-store/auth/login", new { email = "a@b.c", password = "Password123456789!" });
        Assert.Equal(HttpStatusCode.ServiceUnavailable, authResp.StatusCode);

        // 4. Checkout mutation -> must remain Fail-Closed (503)
        using var checkoutResp = await client.PostAsJsonAsync("/api/stores/nonexistent-store/checkout", new { });
        Assert.Equal(HttpStatusCode.ServiceUnavailable, checkoutResp.StatusCode);

        // 5. Public catalog GET -> Controlled Degraded Mode (passes rate limiter, not 503, and enforces DegradedPublicPermitLimit=2 -> 429 on 3rd)
        using var catalogResp1 = await client.GetAsync("/api/stores/nonexistent-store/catalog/products");
        Assert.NotEqual(HttpStatusCode.ServiceUnavailable, catalogResp1.StatusCode);
        Assert.NotEqual(HttpStatusCode.TooManyRequests, catalogResp1.StatusCode);

        using var catalogResp2 = await client.GetAsync("/api/stores/nonexistent-store/catalog/products");
        Assert.NotEqual(HttpStatusCode.ServiceUnavailable, catalogResp2.StatusCode);

        using var catalogResp3 = await client.GetAsync("/api/stores/nonexistent-store/catalog/products");
        Assert.Equal(HttpStatusCode.TooManyRequests, catalogResp3.StatusCode);

        // 6. SPA Root / Static Assets -> must NOT fail with 503
        using var rootResp = await client.GetAsync("/");
        Assert.NotEqual(HttpStatusCode.ServiceUnavailable, rootResp.StatusCode);
    }

    [Fact]
    public async Task RedisAccountRateLimiter_CircuitBreaker_OpensOnConsecutiveFailures_ShortCircuits_AndRecoversAfterBreak()
    {
        var opts = new FakeOptionsMonitor<AccountRateLimitingOptions>(new AccountRateLimitingOptions
        {
            AccountAuthPermitLimit = 5,
            AccountGlobalPermitLimit = 10,
            WindowSeconds = 60,
            HmacKeyBase64 = Convert.ToBase64String(RandomNumberGenerator.GetBytes(64))
        });

        var isConnected = true;
        var scriptCalls = 0;
        var shouldThrow = true;
        var dbProxy = FakeRedisDbProxy.Create(
            () => Task.FromResult(TimeSpan.FromMilliseconds(1)),
            () =>
            {
                Interlocked.Increment(ref scriptCalls);
                if (shouldThrow)
                {
                    throw new RedisException("Simulated Redis failure");
                }
                return Task.FromResult(RedisResult.Create(new RedisValue[] { 1, 0 }));
            });
        var muxProxy = FakeMuxProxy.Create(() => isConnected, dbProxy);
        var timeProvider = new MutableTimeProvider(new DateTimeOffset(2026, 12, 19, 13, 0, 0, TimeSpan.Zero));

        using var limiter = new RedisAccountRateLimiter(muxProxy, opts, NullLogger<RedisAccountRateLimiter>.Instance, timeProvider);
        Assert.Equal("Closed", limiter.CircuitState);

        // 3 consecutive failures open the circuit
        for (var i = 0; i < 3; i++)
        {
            await Assert.ThrowsAsync<RateLimitServiceUnavailableException>(() =>
                limiter.TryAcquireHttpPartitionAsync("catalog:ip:1.2.3.4", 10, 60).AsTask());
        }

        Assert.Equal(3, scriptCalls);
        Assert.Equal("Open", limiter.CircuitState);

        // While Open, requests fail fast WITHOUT calling Redis
        await Assert.ThrowsAsync<RateLimitServiceUnavailableException>(() =>
            limiter.TryAcquireHttpPartitionAsync("catalog:ip:1.2.3.4", 10, 60).AsTask());
        await Assert.ThrowsAsync<RateLimitServiceUnavailableException>(() =>
            limiter.EnforceAsync("login", "demo", "user@retailflow.test", "1.2.3.4").AsTask());
        Assert.Equal(3, scriptCalls);

        // Advance past break duration (15s) -> HalfOpen probe succeeds and closes circuit
        shouldThrow = false;
        timeProvider.Advance(TimeSpan.FromSeconds(16));
        Assert.Equal("HalfOpen", limiter.CircuitState);

        var recovered = await limiter.TryAcquireHttpPartitionAsync("catalog:ip:1.2.3.4", 10, 60);
        Assert.True(recovered.Allowed);
        Assert.Equal(4, scriptCalls);
        Assert.Equal("Closed", limiter.CircuitState);
    }

    private sealed class MutableTimeProvider(DateTimeOffset utcNow) : TimeProvider
    {
        private DateTimeOffset _utcNow = utcNow;
        public override DateTimeOffset GetUtcNow() => _utcNow;
        public void Advance(TimeSpan delta) => _utcNow = _utcNow.Add(delta);
    }

    private sealed class StubHostEnvironment(string environmentName) : IHostEnvironment
    {
        public string EnvironmentName { get; set; } = environmentName;
        public string ApplicationName { get; set; } = "RetailFlow.Api";
        public string ContentRootPath { get; set; } = AppContext.BaseDirectory;
        public IFileProvider ContentRootFileProvider { get; set; } = new NullFileProvider();
    }

    private class FakeMuxProxy : DispatchProxy
    {
        private Func<bool> _isConnected = () => false;
        private IDatabase _db = null!;

        public static IConnectionMultiplexer Create(Func<bool> isConnected, IDatabase db)
        {
            var proxy = Create<IConnectionMultiplexer, FakeMuxProxy>();
            var impl = (FakeMuxProxy)(object)proxy;
            impl._isConnected = isConnected;
            impl._db = db;
            return proxy;
        }

        protected override object? Invoke(MethodInfo? targetMethod, object?[]? args)
        {
            return targetMethod?.Name switch
            {
                "get_IsConnected" => _isConnected(),
                "GetDatabase" => _db,
                "Dispose" => null,
                _ => throw new NotSupportedException($"Unexpected IConnectionMultiplexer call: {targetMethod?.Name}")
            };
        }
    }

    private class FakeRedisDbProxy : DispatchProxy
    {
        private Func<Task<TimeSpan>> _ping = () => Task.FromResult(TimeSpan.Zero);
        private Func<Task<RedisResult>> _scriptEvaluate = () => Task.FromResult(RedisResult.Create(new RedisValue[] { 1, 0 }));

        public static IDatabase Create(Func<Task<TimeSpan>> ping, Func<Task<RedisResult>> scriptEvaluate)
        {
            var proxy = Create<IDatabase, FakeRedisDbProxy>();
            var impl = (FakeRedisDbProxy)(object)proxy;
            impl._ping = ping;
            impl._scriptEvaluate = scriptEvaluate;
            return proxy;
        }

        protected override object? Invoke(MethodInfo? targetMethod, object?[]? args)
        {
            return targetMethod?.Name switch
            {
                "PingAsync" => _ping(),
                "ScriptEvaluateAsync" => _scriptEvaluate(),
                _ => throw new NotSupportedException($"Unexpected IDatabase call: {targetMethod?.Name}")
            };
        }
    }
}
