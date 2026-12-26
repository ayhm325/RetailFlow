using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using RetailFlow.Domain.Currencies;
using RetailFlow.Domain.Stores;

namespace RetailFlow.Api.IntegrationTests;

public sealed class GlobalRateLimiterSecurityTests : IClassFixture<CatalogSqlTestFixture>
{
    private static readonly Currency Jod = Currency.Create("JOD", "400", 3);
    private readonly CatalogSqlTestFixture _fixture;

    public GlobalRateLimiterSecurityTests(CatalogSqlTestFixture fixture)
    {
        _fixture = fixture;
    }

    private async Task<Store> SeedActiveStoreAsync(string slugPrefix)
    {
        var suffix = Guid.NewGuid().ToString("N")[..8];
        var store = Store.Create(
            Guid.NewGuid(),
            $"Store {slugPrefix}",
            $"{slugPrefix}-{suffix}",
            StoreType.OnlineOnly,
            StoreStatus.Active,
            DateTimeOffset.UtcNow);
        var settings = StoreSettings.Create(Guid.NewGuid(), store, Jod, "Asia/Amman", true, false);
        await using var db = _fixture.CreateDbContext();
        db.Stores.Add(store);
        db.StoreSettings.Add(settings);
        await db.SaveChangesAsync();
        return store;
    }

    [Fact]
    public async Task RotatingRandomStoreSlugs_FromSameIp_SharesGlobalPartitionAndHits429()
    {
        using var factory = new WebApplicationFactory<Program>()
            .WithWebHostBuilder(builder =>
            {
                builder.UseEnvironment(Environments.Development);
                builder.ConfigureAppConfiguration((_, config) =>
                {
                    config.AddInMemoryCollection(new Dictionary<string, string?>
                    {
                        ["AllowedHosts"] = "localhost",
                        ["RETAILFLOW_CONNECTION"] = _fixture.ConnectionString,
                        ["ConnectionStrings:RetailFlow"] = _fixture.ConnectionString,
                        ["RateLimiting:UseRedis"] = "false",
                        ["RateLimiting:PermitLimit"] = "4",
                        ["RateLimiting:WindowSeconds"] = "60",
                        ["EmailCooldown:FingerprintKeyBase64"] = TestDataProtectionCertHelper.TestEmailCooldownKeyBase64
                    });
                });
            });

        using var client = factory.CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = new Uri("https://localhost") });

        for (var i = 0; i < 4; i++)
        {
            using var resp = await client.GetAsync($"/api/stores/random-slug-{Guid.NewGuid():N}/catalog/products");
            Assert.NotEqual(HttpStatusCode.TooManyRequests, resp.StatusCode);
        }

        using var throttled = await client.GetAsync($"/api/stores/random-slug-{Guid.NewGuid():N}/catalog/products");
        Assert.Equal(HttpStatusCode.TooManyRequests, throttled.StatusCode);
    }

    [Fact]
    public async Task ValidatedStoreSlug_AndUnknownSlug_ShareBoundedGlobalIpPartition()
    {
        var store = await SeedActiveStoreAsync("bounded-rl");
        try
        {
            using var factory = new WebApplicationFactory<Program>()
                .WithWebHostBuilder(builder =>
                {
                    builder.UseEnvironment(Environments.Development);
                    builder.ConfigureAppConfiguration((_, config) =>
                    {
                        config.AddInMemoryCollection(new Dictionary<string, string?>
                        {
                            ["AllowedHosts"] = "localhost",
                            ["RETAILFLOW_CONNECTION"] = _fixture.ConnectionString,
                            ["ConnectionStrings:RetailFlow"] = _fixture.ConnectionString,
                            ["RateLimiting:UseRedis"] = "false",
                            ["RateLimiting:PermitLimit"] = "3",
                            ["RateLimiting:WindowSeconds"] = "60",
                            ["EmailCooldown:FingerprintKeyBase64"] = TestDataProtectionCertHelper.TestEmailCooldownKeyBase64
                        });
                    });
                });

            using var client = factory.CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = new Uri("https://localhost") });

            using (var r1 = await client.GetAsync($"/api/stores/{store.Slug}/catalog/products"))
                Assert.Equal(HttpStatusCode.OK, r1.StatusCode);
            using (var r2 = await client.GetAsync($"/api/stores/unknown-{Guid.NewGuid():N}/catalog/products"))
                Assert.Equal(HttpStatusCode.NotFound, r2.StatusCode);
            using (var r3 = await client.GetAsync($"/api/stores/{store.Slug}/catalog/products"))
                Assert.Equal(HttpStatusCode.OK, r3.StatusCode);

            using var throttled = await client.GetAsync($"/api/stores/{store.Slug}/catalog/products");
            Assert.Equal(HttpStatusCode.TooManyRequests, throttled.StatusCode);
        }
        finally
        {
            await _fixture.DeleteStoresAsync(store.Id);
        }
    }

    [Theory]
    [InlineData("Production")]
    [InlineData("Staging")]
    public async Task NonDevelopment_WithDisconnectedRedis_FailsClosedWith503_OnGlobalHttpRoute(string environmentName)
    {
        using var factory = new WebApplicationFactory<Program>()
            .WithWebHostBuilder(builder =>
            {
                builder.UseEnvironment(environmentName);
                builder.ConfigureAppConfiguration((_, config) =>
                {
                    var values = new Dictionary<string, string?>
                    {
                        ["AllowedHosts"] = "localhost",
                        ["RETAILFLOW_CONNECTION"] = _fixture.ConnectionString,
                        ["ConnectionStrings:RetailFlow"] = _fixture.ConnectionString,
                        ["Email:RequireConfiguredInProduction"] = "false",
                        ["BreachedPassword:Enabled"] = "false",
                        ["PlatformSecurity:RequireAdminInProduction"] = "false",
                        ["RateLimiting:UseRedis"] = "true",
                        ["RateLimiting:RedisConnectionString"] = "127.0.0.1:6399,user=retailflow-test,password=integration-test-only,ssl=true,abortConnect=false",
                        ["RateLimiting:HmacKeyBase64"] = TestDataProtectionCertHelper.TestEmailCooldownKeyBase64,
                        ["EmailCooldown:FingerprintKeyBase64"] = TestDataProtectionCertHelper.TestEmailCooldownKeyBase64
                    };
                    TestDataProtectionCertHelper.ApplyTestCertificate(values);
                    config.AddInMemoryCollection(values);
                });
                TestPlatformAuditLogPermissionHelper.UseAuthorizedGateForTestOnly(builder);
            });

        using var client = factory.CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = new Uri("https://localhost") });
        using var resp = await client.PostAsJsonAsync("/api/stores/any-store/checkout", new { });

        Assert.Equal(HttpStatusCode.ServiceUnavailable, resp.StatusCode);
        var json = await resp.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal("rate_limit_unavailable", json.GetProperty("code").GetString());
        Assert.DoesNotContain("127.0.0.1", json.ToString(), StringComparison.Ordinal);
        Assert.DoesNotContain("6399", json.ToString(), StringComparison.Ordinal);

        using var catalogResp = await client.GetAsync("/api/stores/any-store/catalog/products");
        Assert.Equal(HttpStatusCode.NotFound, catalogResp.StatusCode);
    }

    [Fact]
    public async Task Development_WithDisconnectedRedis_FallsBackToLocalInMemoryLimiter()
    {
        using var factory = new WebApplicationFactory<Program>()
            .WithWebHostBuilder(builder =>
            {
                builder.UseEnvironment(Environments.Development);
                builder.ConfigureAppConfiguration((_, config) =>
                {
                    config.AddInMemoryCollection(new Dictionary<string, string?>
                    {
                        ["AllowedHosts"] = "localhost",
                        ["RETAILFLOW_CONNECTION"] = _fixture.ConnectionString,
                        ["ConnectionStrings:RetailFlow"] = _fixture.ConnectionString,
                        ["RateLimiting:UseRedis"] = "true",
                        ["RateLimiting:RedisConnectionString"] = "127.0.0.1:6399,user=retailflow-test,password=integration-test-only,ssl=true,abortConnect=false",
                        ["RateLimiting:HmacKeyBase64"] = TestDataProtectionCertHelper.TestEmailCooldownKeyBase64,
                        ["EmailCooldown:FingerprintKeyBase64"] = TestDataProtectionCertHelper.TestEmailCooldownKeyBase64
                    });
                });
            });

        using var client = factory.CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = new Uri("https://localhost") });
        using var resp = await client.GetAsync($"/api/stores/nonexistent-{Guid.NewGuid():N}/catalog/products");

        Assert.Equal(HttpStatusCode.NotFound, resp.StatusCode);
    }
}
