using RetailFlow.Api.IntegrationTests.Helpers;
using System.Net;
using System.Net.Http.Json;
using System.Text.Json;

using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

using RetailFlow.Application.Catalog;
using RetailFlow.Application.Identity;
using RetailFlow.Application.Orders;
using RetailFlow.Application.Stores;
using RetailFlow.Domain.Catalog;
using RetailFlow.Domain.Currencies;
using RetailFlow.Domain.Fulfillment;
using RetailFlow.Domain.Identity;
using RetailFlow.Domain.Inventory;
using RetailFlow.Domain.Orders;
using RetailFlow.Domain.Stores;
using RetailFlow.Infrastructure.Identity;
using RetailFlow.Infrastructure.Persistence;

namespace RetailFlow.Api.IntegrationTests;

public sealed class BackendGapCompletionTests : IClassFixture<CatalogSqlTestFixture>
{
    private static readonly Currency Jod = Currency.Create("JOD", "400", 3);
    private readonly CatalogSqlTestFixture _fixture;

    public BackendGapCompletionTests(CatalogSqlTestFixture fixture)
    {
        _fixture = fixture;
    }

    private WebApplicationFactory<Program> CreateFactory(int accountAuthPermitLimit = 10)
    {
        return new WebApplicationFactory<Program>()
            .WithWebHostBuilder(builder =>
            {
                builder.UseEnvironment(Microsoft.Extensions.Hosting.Environments.Development);
                builder.ConfigureAppConfiguration((_, config) =>
                {
                    var values = new Dictionary<string, string?>
                    {
                        ["AllowedHosts"] = "localhost",
                        ["RETAILFLOW_CONNECTION"] = _fixture.ConnectionString,
                        ["ConnectionStrings:RetailFlow"] = _fixture.ConnectionString,
                        ["RateLimiting:AccountAuthPermitLimit"] = accountAuthPermitLimit.ToString(),
                        ["RateLimiting:AccountGlobalPermitLimit"] = "30",
                        ["RateLimiting:PermitLimit"] = "200",
                        ["RateLimiting:AuthPermitLimit"] = "200",
                        ["PlatformSecurity:RequireAdminMfa"] = "false",
                        ["PlatformSecurity:RequireMerchantMfa"] = "false",
                        ["Email:RequireConfiguredInProduction"] = "false",
                        ["PlatformBootstrap:RequireAdminInProduction"] = "false",
                        ["BreachedPassword:Enabled"] = "false"
                    };
                    TestDataProtectionCertHelper.ApplyTestCertificate(values);
                    config.AddInMemoryCollection(values);
                });
            });
    }

    private static HttpClient CreateCookieClient(WebApplicationFactory<Program> factory)
    {
        var client = factory.CreateClient(new WebApplicationFactoryClientOptions
        {
            BaseAddress = new Uri("https://localhost"),
            HandleCookies = true,
            AllowAutoRedirect = false
        });
        client.DefaultRequestHeaders.Add("X-CSRF", "1");
        return client;
    }

    [Fact]
    public async Task DatabaseIntegrity_EnforcesOrderItemProductFk_AndOrderDeliveryZoneFk_And200CharZoneName()
    {
        var suffix = Guid.NewGuid().ToString("N")[..8];
        var now = DateTimeOffset.UtcNow;
        var storeA = Store.Create(Guid.NewGuid(), "Shop A", $"dba-{suffix}", StoreType.Physical, StoreStatus.Active, now);
        var storeB = Store.Create(Guid.NewGuid(), "Shop B", $"dbb-{suffix}", StoreType.Physical, StoreStatus.Active, now);
        var settingsA = StoreSettings.Create(Guid.NewGuid(), storeA, Jod, "Asia/Amman", true, true);
        var settingsB = StoreSettings.Create(Guid.NewGuid(), storeB, Jod, "Asia/Amman", true, true);
        var catB = Category.Create(Guid.NewGuid(), storeB.Id, "Cat B", "cat-b", true, 1);
        var prodB = Product.Create(Guid.NewGuid(), storeB.Id, catB.Id, "Prod B", 5.000m, settingsB, Jod, ProductStatus.Published, now);
        var longZoneName = new string('Z', 200);
        var zoneA = DeliveryZone.Create(Guid.NewGuid(), storeA.Id, longZoneName, 2.000m, settingsA, Jod, now);
        var catA = Category.Create(Guid.NewGuid(), storeA.Id, "Cat A", "cat-a", true, 1);
        var prodA = Product.Create(Guid.NewGuid(), storeA.Id, catA.Id, "Prod A", 5.000m, settingsA, Jod, ProductStatus.Published, now);

        await using (var db = _fixture.CreateDbContext())
        {
            db.Stores.AddRange(storeA, storeB);
            db.StoreSettings.AddRange(settingsA, settingsB);
            db.Categories.AddRange(catA, catB);
            db.Products.AddRange(prodA, prodB);
            db.DeliveryZones.Add(zoneA);
            await db.SaveChangesAsync();
        }

        try
        {
            // 1. 200-char DeliveryZoneName succeeds on Order
            await using (var db = _fixture.CreateDbContext())
            {
                var okOrderId = Guid.NewGuid();
                var okOrder = Order.Create(
                    okOrderId,
                    storeA,
                    settingsA,
                    Jod,
                    Guid.NewGuid(),
                    $"ORD-OK-{suffix}",
                    FulfillmentMode.Delivery,
                    [OrderItem.Create(Guid.NewGuid(), storeA.Id, okOrderId, prodA.Id, prodA.Name, prodA.Sku, prodA.Price, 1, Jod)],
                    zoneA.FlatFee,
                    zoneA.Id,
                    zoneA.Name,
                    "Street 1",
                    now);
                db.Orders.Add(okOrder);
                await db.SaveChangesAsync();
            }

            // 2. Cross-store OrderItem.ProductId -> Products(StoreId, Id) fails with FK 547
            await using (var db = _fixture.CreateDbContext())
            {
                var badOrderId = Guid.NewGuid();
                var badOrder = Order.Create(
                    badOrderId,
                    storeA,
                    settingsA,
                    Jod,
                    Guid.NewGuid(),
                    $"ORD-BADP-{suffix}",
                    FulfillmentMode.Pickup,
                    [OrderItem.Create(Guid.NewGuid(), storeA.Id, badOrderId, prodB.Id, prodB.Name, prodB.Sku, prodB.Price, 1, Jod)],
                    0m,
                    null,
                    null,
                    null,
                    now);
                db.Orders.Add(badOrder);
                await Assert.ThrowsAsync<DbUpdateException>(() => db.SaveChangesAsync());
            }

            // 3. Unknown DeliveryZoneId -> DeliveryZones(StoreId, Id) fails with FK 547
            await using (var db = _fixture.CreateDbContext())
            {
                var badZoneOrderId = Guid.NewGuid();
                var badZoneOrder = Order.Create(
                    badZoneOrderId,
                    storeA,
                    settingsA,
                    Jod,
                    Guid.NewGuid(),
                    $"ORD-BADZ-{suffix}",
                    FulfillmentMode.Delivery,
                    [OrderItem.Create(Guid.NewGuid(), storeA.Id, badZoneOrderId, prodA.Id, prodA.Name, prodA.Sku, prodA.Price, 1, Jod)],
                    2.000m,
                    Guid.NewGuid(),
                    "Missing Zone",
                    "Street 2",
                    now);
                db.Orders.Add(badZoneOrder);
                await Assert.ThrowsAsync<DbUpdateException>(() => db.SaveChangesAsync());
            }
        }
        finally
        {
            await _fixture.DeleteStoresAsync(storeA.Id, storeB.Id);
        }
    }

    [Fact]
    public async Task MerchantCatalog_ReadDraftZoneFulfillment_AndIfMatchPreconditions_AndProblemDetailsWork()
    {
        var suffix = Guid.NewGuid().ToString("N")[..8];
        var now = DateTimeOffset.UtcNow;
        var store = Store.Create(Guid.NewGuid(), "Merch Shop", $"ms-{suffix}", StoreType.Physical, StoreStatus.Active, now);
        var settings = StoreSettings.Create(Guid.NewGuid(), store, Jod, "Asia/Amman", true, true);
        var cat = Category.Create(Guid.NewGuid(), store.Id, "Drinks", "drinks", true, 1);
        var prod = Product.Create(Guid.NewGuid(), store.Id, cat.Id, "Tea", 3.000m, settings, Jod, ProductStatus.Published, now);
        var inv = InventoryItem.Create(Guid.NewGuid(), store.Id, prod.Id, onHand: 10, reserved: 0);
        var zone1 = DeliveryZone.Create(Guid.NewGuid(), store.Id, "North", 2.000m, settings, Jod, now);
        var zone2 = DeliveryZone.Create(Guid.NewGuid(), store.Id, "South", 3.000m, settings, Jod, now);

        await using (var db = _fixture.CreateDbContext())
        {
            db.Stores.Add(store);
            db.StoreSettings.Add(settings);
            db.Categories.Add(cat);
            db.Products.Add(prod);
            db.InventoryItems.Add(inv);
            db.DeliveryZones.AddRange(zone1, zone2);
            await db.SaveChangesAsync();
        }

        await using var factory = CreateFactory();
        var ownerEmail = $"owner-{suffix}@retailflow.test";
        var ownerPass = "StrongOwnerPass!2026#Secure";
        using (var scope = factory.Services.CreateScope())
        {
            var auth = scope.ServiceProvider.GetRequiredService<IAuthService>();
            await TestIdentityProvisioner.CreateMerchantOwnerAsync(scope.ServiceProvider,
                store.Id,
                new CreateMerchantUserCommand(ownerEmail, "Owner", ownerPass),
                CancellationToken.None);
            await TestAuthRegistrationHelper.ConfirmEmailByAddressAsync(factory.Services, store.Id, ownerEmail);
        }

        try
        {
            using var client = CreateCookieClient(factory);
            var loginResp = await client.PostAsJsonAsync(
                $"/api/stores/{store.Slug}/merchant/auth/login",
                new LoginCommand(ownerEmail, ownerPass));
            Assert.Equal(HttpStatusCode.OK, loginResp.StatusCode);

            // Observability & Security Headers check
            Assert.True(loginResp.Headers.Contains("X-Correlation-ID"));
            Assert.Equal("same-origin", loginResp.Headers.GetValues("Cross-Origin-Opener-Policy").Single());
            Assert.Equal("same-origin", loginResp.Headers.GetValues("Cross-Origin-Resource-Policy").Single());
            Assert.Equal("none", loginResp.Headers.GetValues("X-Permitted-Cross-Domain-Policies").Single());

            // Read endpoints
            var catsResp = await client.GetAsync($"/api/stores/{store.Slug}/merchant/categories");
            Assert.Equal(HttpStatusCode.OK, catsResp.StatusCode);
            var cats = await catsResp.Content.ReadFromJsonAsync<List<MerchantCategoryDto>>();
            Assert.Single(cats!);

            var catByIdResp = await client.GetAsync($"/api/stores/{store.Slug}/merchant/categories/{cat.Id}");
            Assert.Equal(HttpStatusCode.OK, catByIdResp.StatusCode);

            // Duplicate slug maps to 409 Conflict instead of 500
            var dupCatResp = await client.PostAsJsonAsync(
                $"/api/stores/{store.Slug}/merchant/categories",
                new CreateCategoryCommand("Drinks 2", "drinks", 2, true));
            Assert.Equal(HttpStatusCode.Conflict, dupCatResp.StatusCode);

            var prodsResp = await client.GetAsync($"/api/stores/{store.Slug}/merchant/products");
            Assert.Equal(HttpStatusCode.OK, prodsResp.StatusCode);
            var pagedProds = await prodsResp.Content.ReadFromJsonAsync<MerchantPagedProductsDto>();
            Assert.Single(pagedProds!.Items);
            Assert.False(string.IsNullOrWhiteSpace(pagedProds.Items[0].InventoryVersion));

            // Stale If-Match on inventory -> 412 Precondition Failed
            using (var staleInvReq = new HttpRequestMessage(HttpMethod.Put, $"/api/stores/{store.Slug}/merchant/products/{prod.Id}/inventory"))
            {
                staleInvReq.Headers.TryAddWithoutValidation("If-Match", "\"AAAAAAAAAAE=\"");
                staleInvReq.Content = JsonContent.Create(new { OnHand = 15 });
                var staleInvResp = await client.SendAsync(staleInvReq);
                Assert.Equal(HttpStatusCode.PreconditionFailed, staleInvResp.StatusCode);
            }

            // Move to draft
            using var draftReq = new HttpRequestMessage(HttpMethod.Post, $"/api/stores/{store.Slug}/merchant/products/{prod.Id}/move-to-draft");
            draftReq.Headers.TryAddWithoutValidation("If-Match", $"\"{pagedProds.Items[0].ProductVersion}\"");
            var draftResp = await client.SendAsync(draftReq);
            Assert.Equal(HttpStatusCode.NoContent, draftResp.StatusCode);

            var prodByIdResp = await client.GetAsync($"/api/stores/{store.Slug}/merchant/products/{prod.Id}");
            Assert.Equal(HttpStatusCode.OK, prodByIdResp.StatusCode);
            var prodDto = await prodByIdResp.Content.ReadFromJsonAsync<MerchantProductDto>();
            Assert.Equal(ProductStatus.Draft, prodDto!.Status);

            // Delivery zones read & rename
            var zonesResp = await client.GetAsync($"/api/stores/{store.Slug}/merchant/delivery-zones");
            Assert.Equal(HttpStatusCode.OK, zonesResp.StatusCode);
            var zones = await zonesResp.Content.ReadFromJsonAsync<List<MerchantDeliveryZoneDto>>();
            Assert.Equal(2, zones!.Count);

            using var renameZoneReq = new HttpRequestMessage(
                HttpMethod.Put,
                $"/api/stores/{store.Slug}/merchant/delivery-zones/{zone1.Id}")
            {
                Content = JsonContent.Create(new UpdateDeliveryZoneCommand(2.500m, true, "North Updated"))
            };
            renameZoneReq.Headers.TryAddWithoutValidation("If-Match", $"\"{zones.Single(z => z.Id == zone1.Id).Version}\"");
            var renameZoneResp = await client.SendAsync(renameZoneReq);
            Assert.Equal(HttpStatusCode.OK, renameZoneResp.StatusCode);
            var updatedZone = await renameZoneResp.Content.ReadFromJsonAsync<MerchantDeliveryZoneDto>();
            Assert.Equal("North Updated", updatedZone!.Name);

            // Fulfillment options update (If-Match required)
            var currentSettings = await client.GetFromJsonAsync<MerchantStoreSettingsDto>($"/api/stores/{store.Slug}/merchant/settings");
            Assert.NotNull(currentSettings);
            using var fulfReq = new HttpRequestMessage(
                HttpMethod.Put,
                $"/api/stores/{store.Slug}/merchant/fulfillment-options")
            {
                Content = JsonContent.Create(new UpdateFulfillmentOptionsCommand(true, false))
            };
            fulfReq.Headers.TryAddWithoutValidation("If-Match", $"\"{currentSettings!.SettingsVersion}\"");
            var fulfResp = await client.SendAsync(fulfReq);
            Assert.Equal(HttpStatusCode.OK, fulfResp.StatusCode);

            // Unmatched /api route returns ProblemDetails 404
            var notFoundResp = await client.GetAsync($"/api/stores/{store.Slug}/merchant/does-not-exist");
            Assert.Equal(HttpStatusCode.NotFound, notFoundResp.StatusCode);
            Assert.Equal("application/problem+json", notFoundResp.Content.Headers.ContentType?.MediaType);

            // Public readiness remains a coarse status; dependency diagnostics require PlatformAdmin MFA.
            var healthResp = await client.GetAsync("/health/ready");
            Assert.Equal(HttpStatusCode.OK, healthResp.StatusCode);
            Assert.Equal("Healthy", await healthResp.Content.ReadAsStringAsync());

            var healthDetailsResp = await client.GetAsync("/health/ready/details");
            Assert.Equal(HttpStatusCode.Forbidden, healthDetailsResp.StatusCode);
        }
        finally
        {
            await _fixture.DeleteStoresAsync(store.Id);
        }
    }

    [Fact]
    public async Task Auth_ChangePassword_Sessions_AndLoginRateLimit_WorkEndToEnd()
    {
        var suffix = Guid.NewGuid().ToString("N")[..8];
        var now = DateTimeOffset.UtcNow;
        var store = Store.Create(Guid.NewGuid(), "Auth Shop", $"as-{suffix}", StoreType.Physical, StoreStatus.Active, now);
        var settings = StoreSettings.Create(Guid.NewGuid(), store, Jod, "Asia/Amman", true, true);

        await using (var db = _fixture.CreateDbContext())
        {
            db.Stores.Add(store);
            db.StoreSettings.Add(settings);
            await db.SaveChangesAsync();
        }

        await using var factory = CreateFactory(accountAuthPermitLimit: 3);
        var email = $"cust-{suffix}@retailflow.test";
        var pass1 = "InitialCustomerPass!2026#1";
        var pass2 = "UpdatedCustomerPass!2026#2";

        try
        {
            using var client = CreateCookieClient(factory);
            await TestAuthRegistrationHelper.RegisterConfirmAndLoginCustomerAsync(
                factory.Services,
                client,
                store.Slug,
                store.Id,
                email,
                "Cust",
                pass1);

            // List sessions
            var sessionsResp = await client.GetAsync($"/api/stores/{store.Slug}/auth/sessions");
            Assert.Equal(HttpStatusCode.OK, sessionsResp.StatusCode);
            var sessions = await sessionsResp.Content.ReadFromJsonAsync<List<UserSessionDto>>();
            Assert.Single(sessions!);
            Assert.Equal(16, sessions![0].SessionId.Length);

            // Change password revokes active session
            var cpResp = await client.PostAsJsonAsync(
                $"/api/stores/{store.Slug}/auth/change-password",
                new ChangePasswordCommand(pass1, pass2));
            Assert.Equal(HttpStatusCode.NoContent, cpResp.StatusCode);

            var meAfterCp = await client.GetAsync($"/api/stores/{store.Slug}/auth/me");
            Assert.Equal(HttpStatusCode.Unauthorized, meAfterCp.StatusCode);

            // Old password rejected, new password succeeds
            var badLogin = await client.PostAsJsonAsync(
                $"/api/stores/{store.Slug}/auth/login",
                new LoginCommand(email, pass1));
            Assert.Equal(HttpStatusCode.Unauthorized, badLogin.StatusCode);

            var goodLogin = await client.PostAsJsonAsync(
                $"/api/stores/{store.Slug}/auth/login",
                new LoginCommand(email, pass2));
            Assert.Equal(HttpStatusCode.OK, goodLogin.StatusCode);

            // Revoke all sessions
            var revokeResp = await client.PostAsync($"/api/stores/{store.Slug}/auth/sessions/revoke-all", null);
            Assert.Equal(HttpStatusCode.OK, revokeResp.StatusCode);

            var meAfterRevoke = await client.GetAsync($"/api/stores/{store.Slug}/auth/me");
            Assert.Equal(HttpStatusCode.Unauthorized, meAfterRevoke.StatusCode);

            // Per-account login rate limit triggers 429 after 3 attempts
            var rlEmail = $"rl-{suffix}@retailflow.test";
            for (var i = 0; i < 3; i++)
            {
                var attempt = await client.PostAsJsonAsync(
                    $"/api/stores/{store.Slug}/auth/login",
                    new LoginCommand(rlEmail, "WrongPassword!2026#99"));
                Assert.Equal(HttpStatusCode.Unauthorized, attempt.StatusCode);
            }

            var blockedAttempt = await client.PostAsJsonAsync(
                $"/api/stores/{store.Slug}/auth/login",
                new LoginCommand(rlEmail, "WrongPassword!2026#99"));
            Assert.Equal(HttpStatusCode.TooManyRequests, blockedAttempt.StatusCode);
        }
        finally
        {
            await _fixture.DeleteStoresAsync(store.Id);
        }
    }
}
