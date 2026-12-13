using System.Net;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text.Json;

using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;

using RetailFlow.Application.Identity;
using RetailFlow.Domain.Currencies;
using RetailFlow.Domain.Stores;
using RetailFlow.Infrastructure.Identity;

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
                ["RateLimiting:RedisConnectionString"] = "127.0.0.1:6399,abortConnect=false,connectTimeout=100"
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
                            ["PlatformBootstrap:RequireAdminInProduction"] = "false"
                        };
                        TestDataProtectionCertHelper.ApplyTestCertificate(values);
                        config.AddInMemoryCollection(values);
                    });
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
                        ["RateLimiting:RedisConnectionString"] = "127.0.0.1:6399,abortConnect=false"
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
}
