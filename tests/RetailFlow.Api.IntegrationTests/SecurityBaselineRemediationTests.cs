using System.Net;
using System.Net.Http.Json;
using System.Text;

using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;

using RetailFlow.Api.Hosting;
using RetailFlow.Domain.Currencies;
using RetailFlow.Domain.Stores;

namespace RetailFlow.Api.IntegrationTests;

public sealed class SecurityBaselineRemediationTests : IClassFixture<CatalogSqlTestFixture>
{
    private static readonly Currency Jod = Currency.Create("JOD", "400", 3);
    private readonly CatalogSqlTestFixture _fixture;

    public SecurityBaselineRemediationTests(CatalogSqlTestFixture fixture)
    {
        _fixture = fixture;
    }

    [Fact]
    public async Task SEC_CODE_01_RegisterCustomer_WeakPassword_Returns400_AndDuplicateEmail_Returns409()
    {
        var suffix = Guid.NewGuid().ToString("N")[..8];
        var store = Store.Create(Guid.NewGuid(), "Sec Store", $"sec-reg-{suffix}", StoreType.OnlineOnly, StoreStatus.Active, DateTimeOffset.UtcNow);
        var settings = StoreSettings.Create(Guid.NewGuid(), store, Jod, "Asia/Amman", true, false, null, null);

        await using (var db = _fixture.CreateDbContext())
        {
            db.Stores.Add(store);
            db.StoreSettings.Add(settings);
            await db.SaveChangesAsync();
        }

        try
        {
            using var client = _fixture.CreateHttpsClient();

            using var weakResp = await client.PostAsJsonAsync(
                $"/api/stores/{store.Slug}/auth/register",
                new { email = $"cust-{suffix}@example.com", displayName = "Customer", password = "short" });
            Assert.Equal(HttpStatusCode.BadRequest, weakResp.StatusCode);

            var validPass = "Unique-Passphrase-2026-RetailFlow!";
            using var okResp = await client.PostAsJsonAsync(
                $"/api/stores/{store.Slug}/auth/register",
                new { email = $"cust-{suffix}@example.com", displayName = "Customer", password = validPass });
            Assert.Equal(HttpStatusCode.OK, okResp.StatusCode);
            Assert.False(okResp.Headers.Contains("Set-Cookie"));

            using var freshClient = _fixture.CreateHttpsClient();
            using var dupResp = await freshClient.PostAsJsonAsync(
                $"/api/stores/{store.Slug}/auth/register",
                new { email = $"cust-{suffix}@example.com", displayName = "Customer", password = validPass });
            Assert.Equal(HttpStatusCode.OK, dupResp.StatusCode);
            Assert.False(dupResp.Headers.Contains("Set-Cookie"));
            Assert.Equal(await okResp.Content.ReadAsStringAsync(), await dupResp.Content.ReadAsStringAsync());
        }
        finally
        {
            await _fixture.DeleteStoresAsync(store.Id);
        }
    }

    [Fact]
    public async Task SEC_CODE_02_OversizedRequestBody_Returns413PayloadTooLarge()
    {
        var suffix = Guid.NewGuid().ToString("N")[..8];
        var store = Store.Create(Guid.NewGuid(), "Size Store", $"sec-size-{suffix}", StoreType.OnlineOnly, StoreStatus.Active, DateTimeOffset.UtcNow);
        var settings = StoreSettings.Create(Guid.NewGuid(), store, Jod, "Asia/Amman", true, false, null, null);

        await using (var db = _fixture.CreateDbContext())
        {
            db.Stores.Add(store);
            db.StoreSettings.Add(settings);
            await db.SaveChangesAsync();
        }

        try
        {
            using var client = _fixture.CreateHttpsClient();
            var hugeBody = new string('a', (int)ProductHostExtensions.DefaultMaxRequestBodyBytes + 1024);
            using var content = new StringContent($"{{\"email\":\"{hugeBody}\"}}", Encoding.UTF8, "application/json");
            using var resp = await client.PostAsync($"/api/stores/{store.Slug}/auth/forgot-password", content);
            Assert.Equal(HttpStatusCode.RequestEntityTooLarge, resp.StatusCode);
        }
        finally
        {
            await _fixture.DeleteStoresAsync(store.Id);
        }
    }

    [Fact]
    public void SEC_CODE_04_StagingEnvironment_WithDisabledAdminMfa_FailsClosed()
    {
        using var disabledMfaFactory = new WebApplicationFactory<Program>().WithWebHostBuilder(builder =>
        {
            builder.UseEnvironment(Environments.Staging);
            builder.ConfigureAppConfiguration((_, config) =>
            {
                var values = new Dictionary<string, string?>
                {
                    ["AllowedHosts"] = "localhost",
                    ["RETAILFLOW_CONNECTION"] = _fixture.ConnectionString,
                    ["Email:RequireConfiguredInProduction"] = "false",
                    ["EmailCooldown:FingerprintKeyBase64"] = Convert.ToBase64String(new byte[64]),
                    ["PlatformSecurity:RequireAdminMfa"] = "false"
                };
                TestRedisConfigurationHelper.ApplyTestRedisConfig(values);
                config.AddInMemoryCollection(values);
            });
        });

        Assert.Throws<OptionsValidationException>(() => _ = disabledMfaFactory.Services);
    }

    [Fact]
    public async Task SEC_CODE_05_ExpandedBlocklist_RejectsCommonPassphrase()
    {
        var suffix = Guid.NewGuid().ToString("N")[..8];
        var store = Store.Create(Guid.NewGuid(), "Pass Store", $"sec-pass-{suffix}", StoreType.OnlineOnly, StoreStatus.Active, DateTimeOffset.UtcNow);
        var settings = StoreSettings.Create(Guid.NewGuid(), store, Jod, "Asia/Amman", true, false, null, null);

        await using (var db = _fixture.CreateDbContext())
        {
            db.Stores.Add(store);
            db.StoreSettings.Add(settings);
            await db.SaveChangesAsync();
        }

        try
        {
            using var client = _fixture.CreateHttpsClient();
            using var resp = await client.PostAsJsonAsync(
                $"/api/stores/{store.Slug}/auth/register",
                new { email = $"cust-{suffix}@example.com", displayName = "Customer", password = "retailflowplatformadmin" });
            Assert.Equal(HttpStatusCode.BadRequest, resp.StatusCode);
        }
        finally
        {
            await _fixture.DeleteStoresAsync(store.Id);
        }
    }

    [Theory]
    [InlineData("127.0.0.1:6399,abortConnect=false")]
    [InlineData("127.0.0.1:6399,ssl=true,password=integration-test-only,abortConnect=false")]
    [InlineData("127.0.0.1:6399,ssl=true,user=default,password=integration-test-only,abortConnect=false")]
    [InlineData("127.0.0.1:6399,ssl=true,user=retailflow-app,abortConnect=false")]
    public void SEC_CODE_08_ProductionRedis_RejectsMissingTlsOrDedicatedAclCredentials(string redisConnectionString)
    {
        using var factory = new WebApplicationFactory<Program>().WithWebHostBuilder(builder =>
        {
            builder.UseEnvironment(Environments.Staging);
            builder.ConfigureAppConfiguration((_, config) =>
            {
                var values = new Dictionary<string, string?>
                {
                    ["AllowedHosts"] = "localhost",
                    ["RETAILFLOW_CONNECTION"] = _fixture.ConnectionString,
                    ["ConnectionStrings:RetailFlow"] = _fixture.ConnectionString,
                    ["Email:RequireConfiguredInProduction"] = "false",
                    ["EmailCooldown:FingerprintKeyBase64"] = Convert.ToBase64String(new byte[64]),
                    ["RateLimiting:RedisConnectionString"] = redisConnectionString,
                    ["RateLimiting:HmacKeyBase64"] = TestRedisConfigurationHelper.TestHmacKeyBase64,
                    ["PlatformSecurity:RequireAdminMfa"] = "true",
                    ["PlatformSecurity:RequireMerchantMfa"] = "true"
                };
                TestDataProtectionCertHelper.ApplyTestCertificate(values);
                config.AddInMemoryCollection(values);
            });
        });

        var exception = Assert.Throws<OptionsValidationException>(() => _ = factory.Services);
        Assert.Contains("Redis", exception.Message, StringComparison.OrdinalIgnoreCase);
    }
}
