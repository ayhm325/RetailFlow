using RetailFlow.Api.IntegrationTests.Helpers;
using System.Net;
using System.Net.Http.Json;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using RetailFlow.Application.Common;
using RetailFlow.Application.Identity;
using RetailFlow.Application.Orders;
using RetailFlow.Application.Stores;
using RetailFlow.Domain.Stores;
using RetailFlow.Infrastructure.Stores;
using Xunit;

namespace RetailFlow.Api.IntegrationTests;

public sealed class MerchantStoreSettingsSqlIntegrationTests : IClassFixture<CatalogSqlTestFixture>
{
    private readonly CatalogSqlTestFixture _fixture;

    public MerchantStoreSettingsSqlIntegrationTests(CatalogSqlTestFixture fixture)
    {
        _fixture = fixture;
    }

    private WebApplicationFactory<Program> CreateFactory()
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
                        ["PlatformSecurity:RequireMerchantMfa"] = "false",
                        ["Email:RequireConfiguredInProduction"] = "false"
                    };
                    TestDataProtectionCertHelper.ApplyTestCertificate(values);
                    config.AddInMemoryCollection(values);
                });
            });
    }

    [Fact]
    public async Task MerchantSettings_Get_Put_IfMatch_TenantIsolation_And_ConcurrentUpdates_On_SqlServer()
    {
        var now = DateTimeOffset.UtcNow;
        var suffix = Guid.NewGuid().ToString("N")[..8];
        var storeA = Store.Create(Guid.NewGuid(), "Settings Alpha", $"settings-alpha-{suffix}", StoreType.Physical, StoreStatus.Active, now);
        var storeB = Store.Create(Guid.NewGuid(), "Settings Beta", $"settings-beta-{suffix}", StoreType.OnlineOnly, StoreStatus.Active, now);

        await using (var db = _fixture.CreateDbContext())
        {
            var currency = await db.Currencies.SingleAsync(c => c.Code == "JOD");
            var settingsA = StoreSettings.Create(Guid.NewGuid(), storeA, currency, "Asia/Amman", deliveryEnabled: true, pickupEnabled: true, publicAddress: "Amman Public", fulfillmentAddress: "Amman Warehouse A");
            var settingsB = StoreSettings.Create(Guid.NewGuid(), storeB, currency, "UTC", deliveryEnabled: true, pickupEnabled: false, publicAddress: null, fulfillmentAddress: "Secret Warehouse B");
            db.Stores.AddRange(storeA, storeB);
            db.StoreSettings.AddRange(settingsA, settingsB);
            await db.SaveChangesAsync();
        }

        try
        {
            using var factory = CreateFactory();
            using var client = factory.CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = new Uri("https://localhost") });
            client.DefaultRequestHeaders.Add("X-CSRF", "1");

            var merchantEmail = $"owner-{suffix}@retailflow.test";
            const string merchantPass = "MerchantPass-Audit-2026!";
            await using (var seedScope = factory.Services.CreateAsyncScope())
            {
                var authService = seedScope.ServiceProvider.GetRequiredService<IAuthService>();
                await TestIdentityProvisioner.CreateMerchantOwnerAsync(seedScope.ServiceProvider,
                    storeA.Id,
                    new CreateMerchantUserCommand(merchantEmail, "Alpha Owner", merchantPass),
                    CancellationToken.None);
            }
            await TestAuthRegistrationHelper.ConfirmEmailByAddressAsync(factory.Services, storeA.Id, merchantEmail);

            using var loginResp = await client.PostAsJsonAsync(
                $"/api/stores/{storeA.Slug}/merchant/auth/login",
                new LoginCommand(merchantEmail, merchantPass));
            Assert.Equal(HttpStatusCode.OK, loginResp.StatusCode);

            // 1. Read Store A settings -> FulfillmentAddress, TimeZoneId, CurrencyCode, LowStockThreshold, ETag
            using var getResp = await client.GetAsync($"/api/stores/{storeA.Slug}/merchant/settings");
            Assert.Equal(HttpStatusCode.OK, getResp.StatusCode);
            Assert.NotNull(getResp.Headers.ETag);
            var dtoA = await getResp.Content.ReadFromJsonAsync<MerchantStoreSettingsDto>();
            Assert.NotNull(dtoA);
            Assert.Equal(storeA.Id, dtoA!.StoreId);
            Assert.Equal("Amman Warehouse A", dtoA.FulfillmentAddress);
            Assert.Equal("Amman Public", dtoA.PublicAddress);
            Assert.Equal("Asia/Amman", dtoA.TimeZoneId);
            Assert.Equal("JOD", dtoA.CurrencyCode);
            Assert.Equal(5, dtoA.LowStockThreshold);
            Assert.False(string.IsNullOrWhiteSpace(dtoA.StoreVersion));
            Assert.False(string.IsNullOrWhiteSpace(dtoA.SettingsVersion));

            // 2. Cross-tenant: Merchant A cannot read or update Store B settings
            using var crossGetResp = await client.GetAsync($"/api/stores/{storeB.Slug}/merchant/settings");
            Assert.Equal(HttpStatusCode.Forbidden, crossGetResp.StatusCode);

            // 3. Missing If-Match rejected with 428 Precondition Required
            using var missingIfMatchResp = await client.PutAsJsonAsync(
                $"/api/stores/{storeA.Slug}/merchant/addresses",
                new UpdateStoreAddressesCommand("New Public", "New Warehouse"));
            Assert.Equal(HttpStatusCode.PreconditionRequired, missingIfMatchResp.StatusCode);

            // 4. Stale If-Match rejected with 412 Precondition Failed without overwriting DB
            using var staleReq = new HttpRequestMessage(HttpMethod.Put, $"/api/stores/{storeA.Slug}/merchant/addresses")
            {
                Content = JsonContent.Create(new UpdateStoreAddressesCommand("Stale Public", "Stale Warehouse"))
            };
            staleReq.Headers.TryAddWithoutValidation("If-Match", "\"AAAAAAAA\"");
            using var staleResp = await client.SendAsync(staleReq);
            Assert.Equal(HttpStatusCode.PreconditionFailed, staleResp.StatusCode);

            // 5. Valid If-Match updates FulfillmentAddress, rotates SettingsVersion & ETag, and persists
            using var validAddrReq = new HttpRequestMessage(HttpMethod.Put, $"/api/stores/{storeA.Slug}/merchant/addresses")
            {
                Content = JsonContent.Create(new UpdateStoreAddressesCommand("Amman Updated", "Warehouse A2"))
            };
            validAddrReq.Headers.TryAddWithoutValidation("If-Match", $"\"{dtoA.SettingsVersion}\"");
            using var validAddrResp = await client.SendAsync(validAddrReq);
            Assert.Equal(HttpStatusCode.OK, validAddrResp.StatusCode);
            var afterAddr = await validAddrResp.Content.ReadFromJsonAsync<MerchantStoreSettingsDto>();
            Assert.NotNull(afterAddr);
            Assert.Equal("Warehouse A2", afterAddr!.FulfillmentAddress);
            Assert.NotEqual(dtoA.SettingsVersion, afterAddr.SettingsVersion);

            // Re-using old SettingsVersion must now fail with 412
            using var replayOldReq = new HttpRequestMessage(HttpMethod.Put, $"/api/stores/{storeA.Slug}/merchant/inventory-policy")
            {
                Content = JsonContent.Create(new UpdateStoreInventoryPolicyCommand(12))
            };
            replayOldReq.Headers.TryAddWithoutValidation("If-Match", $"\"{dtoA.SettingsVersion}\"");
            using var replayOldResp = await client.SendAsync(replayOldReq);
            Assert.Equal(HttpStatusCode.PreconditionFailed, replayOldResp.StatusCode);

            // 6. Real concurrent updates on two independent DbContexts sharing the same SettingsVersion
            var sharedVersion = afterAddr.SettingsVersion;
            async Task<bool> TryUpdateAddressesAsync(string fulfillmentAddr)
            {
                await using var db = _fixture.CreateDbContext();
                var svc = new MerchantStoreService(db);
                try
                {
                    await svc.UpdateAddressesAsync(
                        storeA.Id,
                        new UpdateStoreAddressesCommand("Amman Concurrent", fulfillmentAddr),
                        IfMatchPrecondition.FromVersion(sharedVersion),
                        CancellationToken.None);
                    return true;
                }
                catch (Exception ex) when (ex is OrderPreconditionException or DbUpdateConcurrencyException)
                {
                    return false;
                }
            }

            async Task<bool> TryUpdateInventoryPolicyAsync(int threshold)
            {
                await using var db = _fixture.CreateDbContext();
                var svc = new MerchantStoreService(db);
                try
                {
                    await svc.UpdateInventoryPolicyAsync(
                        storeA.Id,
                        new UpdateStoreInventoryPolicyCommand(threshold),
                        IfMatchPrecondition.FromVersion(sharedVersion),
                        CancellationToken.None);
                    return true;
                }
                catch (Exception ex) when (ex is OrderPreconditionException or DbUpdateConcurrencyException)
                {
                    return false;
                }
            }

            var concurrentResults = await Task.WhenAll(
                TryUpdateAddressesAsync("Warehouse Concurrent Winner"),
                TryUpdateInventoryPolicyAsync(19));
            Assert.Equal(1, concurrentResults.Count(r => r));

            // 7. Branding uses StoreVersion independently
            using var brandReq = new HttpRequestMessage(HttpMethod.Put, $"/api/stores/{storeA.Slug}/merchant/branding")
            {
                Content = JsonContent.Create(new UpdateStoreBrandingCommand("Settings Alpha Renamed", null, null, "alpha2@retailflow.test", null))
            };
            brandReq.Headers.TryAddWithoutValidation("If-Match", $"\"{afterAddr.StoreVersion}\"");
            using var brandResp = await client.SendAsync(brandReq);
            Assert.Equal(HttpStatusCode.OK, brandResp.StatusCode);
            var afterBrand = await brandResp.Content.ReadFromJsonAsync<MerchantStoreSettingsDto>();
            Assert.NotNull(afterBrand);
            Assert.Equal("Settings Alpha Renamed", afterBrand!.StoreName);
            Assert.NotEqual(afterAddr.StoreVersion, afterBrand.StoreVersion);
        }
        finally
        {
            await _fixture.DeleteStoresAsync(storeA.Id, storeB.Id);
        }
    }
}
