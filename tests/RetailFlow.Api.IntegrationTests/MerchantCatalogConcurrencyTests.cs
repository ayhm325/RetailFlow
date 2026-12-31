using RetailFlow.Api.IntegrationTests.Helpers;
using System.Net;
using System.Net.Http.Json;

using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Hosting;

using RetailFlow.Application.Catalog;
using RetailFlow.Application.Common;
using RetailFlow.Application.Identity;
using RetailFlow.Application.Orders;
using RetailFlow.Application.Stores;
using RetailFlow.Domain.Catalog;
using RetailFlow.Domain.Currencies;
using RetailFlow.Domain.Fulfillment;
using RetailFlow.Domain.Identity;
using RetailFlow.Domain.Stores;
using RetailFlow.Infrastructure.Catalog;
using RetailFlow.Infrastructure.Identity;
using RetailFlow.Infrastructure.Persistence;
using RetailFlow.Infrastructure.Stores;

namespace RetailFlow.Api.IntegrationTests;

public sealed class MerchantCatalogConcurrencyTests : IClassFixture<CatalogSqlTestFixture>
{
    private static readonly Currency Jod = Currency.Create("JOD", "400", 3);
    private readonly CatalogSqlTestFixture _fixture;

    public MerchantCatalogConcurrencyTests(CatalogSqlTestFixture fixture)
    {
        _fixture = fixture;
    }

    private sealed class CompetingRowSaveInterceptor<TEntity> : SaveChangesInterceptor where TEntity : class
    {
        private readonly Func<CancellationToken, Task> _beforeSave;
        private int _triggered;

        public CompetingRowSaveInterceptor(Func<CancellationToken, Task> beforeSave)
        {
            _beforeSave = beforeSave;
        }

        public override async ValueTask<InterceptionResult<int>> SavingChangesAsync(
            DbContextEventData eventData,
            InterceptionResult<int> result,
            CancellationToken cancellationToken = default)
        {
            if (eventData.Context is not null &&
                eventData.Context.ChangeTracker.Entries<TEntity>().Any(e => e.State == EntityState.Modified) &&
                Interlocked.CompareExchange(ref _triggered, 1, 0) == 0)
            {
                await _beforeSave(cancellationToken);
            }

            return result;
        }
    }

    private async Task<(Guid AdminId, Guid StoreId, string StoreSlug, HttpClient MerchantClient)> SetupMerchantStoreAsync()
    {
        var suffix = Guid.NewGuid().ToString("N")[..8];
        var adminId = Guid.NewGuid();
        var adminEmail = $"admin-conc-{suffix}@retailflow.test";

        await using (var scope = _fixture.CreateAsyncScope())
        {
            var scopeAccessor = scope.ServiceProvider.GetRequiredService<IIdentityLookupScopeAccessor>();
            scopeAccessor.SetCurrent(IdentityLookupScope.ForSystemProvisioning());
            var roleManager = scope.ServiceProvider.GetRequiredService<RoleManager<RetailFlowIdentityRole>>();
            if (!await roleManager.RoleExistsAsync(IdentityRoleNames.PlatformAdmin))
            {
                await roleManager.CreateAsync(new RetailFlowIdentityRole
                {
                    Id = RetailFlowIdentityRole.PlatformAdminRoleId,
                    Name = IdentityRoleNames.PlatformAdmin,
                    NormalizedName = IdentityRoleNames.PlatformAdmin.ToUpperInvariant()
                });
            }

            var userManager = scope.ServiceProvider.GetRequiredService<UserManager<RetailFlowIdentityUser>>();
            var admin = new RetailFlowIdentityUser
            {
                Id = adminId,
                UserName = adminId.ToString("N"),
                Email = adminEmail,
                DisplayName = "Platform Admin",
                StoreId = null,
                IdentityCategory = IdentityCategory.PlatformAdmin,
                IsActive = true,
                EmailConfirmed = true,
                CreatedAtUtc = DateTimeOffset.UtcNow
            };
            Assert.True((await userManager.CreateAsync(admin, "Adm1nPassphrase!99")).Succeeded);
            Assert.True((await userManager.AddToRoleAsync(admin, IdentityRoleNames.PlatformAdmin)).Succeeded);
        }

        using var adminClient = _fixture.CreateHttpsClient();
        adminClient.DefaultRequestHeaders.Add("X-CSRF", "1");
        using var adminLogin = await adminClient.PostAsJsonAsync(
            "/api/platform/auth/login",
            new LoginCommand(adminEmail, "Adm1nPassphrase!99"));
        Assert.Equal(HttpStatusCode.OK, adminLogin.StatusCode);

        var slug = $"conc-{suffix}";
        using var createStoreResp = await adminClient.PostAsJsonAsync(
            "/api/platform/stores",
            new CreateStoreCommand("Concurrency Store", slug, StoreType.Physical, Jod.Code, "Asia/Amman", true, true));
        Assert.Equal(HttpStatusCode.Created, createStoreResp.StatusCode);
        var store = (await createStoreResp.Content.ReadFromJsonAsync<PlatformStoreDto>())!;
        Assert.Equal(HttpStatusCode.NoContent, (await adminClient.PostAsync($"/api/platform/stores/{store.Id}/approve", null)).StatusCode);

        var merchantEmail = $"merch-conc-{suffix}@retailflow.test";
        await using (var provisionScope = _fixture.CreateAsyncScope())
        {
            var auth = provisionScope.ServiceProvider.GetRequiredService<IAuthService>();
            await TestIdentityProvisioner.CreateMerchantOwnerAsync(provisionScope.ServiceProvider,
                store.Id,
                new CreateMerchantUserCommand(merchantEmail, "Merchant Owner", "MerchPassphrase!1"),
                CancellationToken.None);
            await TestAuthRegistrationHelper.ConfirmEmailByAddressAsync(provisionScope.ServiceProvider, store.Id, merchantEmail);
        }

        var merchantClient = _fixture.CreateHttpsClient();
        merchantClient.DefaultRequestHeaders.Add("X-CSRF", "1");
        using var loginResp = await merchantClient.PostAsJsonAsync(
            $"/api/stores/{slug}/merchant/auth/login",
            new LoginCommand(merchantEmail, "MerchPassphrase!1"));
        Assert.Equal(HttpStatusCode.OK, loginResp.StatusCode);

        return (adminId, store.Id, slug, merchantClient);
    }

    [Fact]
    public async Task Category_IfMatch_Missing_Weak_Invalid_Stale_Multiple_And_Valid_Semantics()
    {
        var (adminId, storeId, slug, client) = await SetupMerchantStoreAsync();
        try
        {
            using var createResp = await client.PostAsJsonAsync(
                $"/api/stores/{slug}/merchant/categories",
                new CreateCategoryCommand("Beverages", "beverages", 1, true));
            Assert.Equal(HttpStatusCode.Created, createResp.StatusCode);
            var created = (await createResp.Content.ReadFromJsonAsync<MerchantCategoryDto>())!;
            Assert.False(string.IsNullOrWhiteSpace(created.Version));
            Assert.Equal($"\"{created.Version}\"", createResp.Headers.ETag?.ToString());

            var updateUrl = $"/api/stores/{slug}/merchant/categories/{created.Id}";

            // 1. Missing If-Match -> 428
            using var missingResp = await client.PutAsJsonAsync(updateUrl, new UpdateCategoryCommand("Beverages 2", "beverages", 1, true));
            Assert.Equal(HttpStatusCode.PreconditionRequired, missingResp.StatusCode);

            // 2. Weak ETag -> 412 (never stripped to strong)
            using var weakReq = new HttpRequestMessage(HttpMethod.Put, updateUrl)
            {
                Content = JsonContent.Create(new UpdateCategoryCommand("Beverages 2", "beverages", 1, true))
            };
            weakReq.Headers.TryAddWithoutValidation("If-Match", $"W/\"{created.Version}\"");
            using var weakResp = await client.SendAsync(weakReq);
            Assert.Equal(HttpStatusCode.PreconditionFailed, weakResp.StatusCode);

            // 3. Invalid unquoted If-Match -> 400
            using var invalidReq = new HttpRequestMessage(HttpMethod.Put, updateUrl)
            {
                Content = JsonContent.Create(new UpdateCategoryCommand("Beverages 2", "beverages", 1, true))
            };
            invalidReq.Headers.TryAddWithoutValidation("If-Match", "unquoted-token");
            using var invalidResp = await client.SendAsync(invalidReq);
            Assert.Equal(HttpStatusCode.BadRequest, invalidResp.StatusCode);

            // 4. Stale If-Match -> 412
            using var staleReq = new HttpRequestMessage(HttpMethod.Put, updateUrl)
            {
                Content = JsonContent.Create(new UpdateCategoryCommand("Beverages 2", "beverages", 1, true))
            };
            staleReq.Headers.TryAddWithoutValidation("If-Match", "\"AAAAAAAAAAE=\"");
            using var staleResp = await client.SendAsync(staleReq);
            Assert.Equal(HttpStatusCode.PreconditionFailed, staleResp.StatusCode);

            // 5. Multiple ETags including valid strong tag -> 200 + new Version & ETag
            using var multiReq = new HttpRequestMessage(HttpMethod.Put, updateUrl)
            {
                Content = JsonContent.Create(new UpdateCategoryCommand("Cold Drinks", "cold-drinks", 2, true))
            };
            multiReq.Headers.TryAddWithoutValidation("If-Match", $"W/\"stale\", \"AAAAAAAAAAE=\", \"{created.Version}\"");
            using var okResp = await client.SendAsync(multiReq);
            Assert.Equal(HttpStatusCode.OK, okResp.StatusCode);
            var updated = (await okResp.Content.ReadFromJsonAsync<MerchantCategoryDto>())!;
            Assert.NotEqual(created.Version, updated.Version);
            Assert.Equal($"\"{updated.Version}\"", okResp.Headers.ETag?.ToString());

            // 6. Resubmitting old version after successful update -> 412
            using var replayOldReq = new HttpRequestMessage(HttpMethod.Put, updateUrl)
            {
                Content = JsonContent.Create(new UpdateCategoryCommand("Lost Update", "lost-update", 3, false))
            };
            replayOldReq.Headers.TryAddWithoutValidation("If-Match", $"\"{created.Version}\"");
            using var replayOldResp = await client.SendAsync(replayOldReq);
            Assert.Equal(HttpStatusCode.PreconditionFailed, replayOldResp.StatusCode);
        }
        finally
        {
            client.Dispose();
            await _fixture.DeleteStoresAsync(storeId);
            await using var db = _fixture.CreateDbContext();
            await db.SessionTickets.Where(t => t.UserId == adminId).ExecuteDeleteAsync();
            await db.Users.Where(u => u.Id == adminId).ExecuteDeleteAsync();
        }
    }

    [Fact]
    public async Task Product_And_Inventory_Versions_Are_Independent_And_Transitions_Enforce_IfMatch()
    {
        var (adminId, storeId, slug, client) = await SetupMerchantStoreAsync();
        try
        {
            var cat = (await (await client.PostAsJsonAsync(
                $"/api/stores/{slug}/merchant/categories",
                new CreateCategoryCommand("Roasts", "roasts", 1, true))).Content.ReadFromJsonAsync<MerchantCategoryDto>())!;

            using var createProdResp = await client.PostAsJsonAsync(
                $"/api/stores/{slug}/merchant/products",
                new CreateProductCommand(cat.Id, "Espresso", "Rich", "ESP-1", 4.500m, ProductStatus.Draft, 10));
            Assert.Equal(HttpStatusCode.Created, createProdResp.StatusCode);
            var prod = (await createProdResp.Content.ReadFromJsonAsync<MerchantProductDto>())!;
            Assert.False(string.IsNullOrWhiteSpace(prod.ProductVersion));
            Assert.False(string.IsNullOrWhiteSpace(prod.InventoryVersion));
            Assert.Equal($"\"{prod.ProductVersion}\"", createProdResp.Headers.ETag?.ToString());

            // 1. Inventory update without If-Match -> 428, and with stale If-Match -> 412
            using var missingInvResp = await client.PutAsJsonAsync(
                $"/api/stores/{slug}/merchant/products/{prod.Id}/inventory",
                new { OnHand = 15 });
            Assert.Equal(HttpStatusCode.PreconditionRequired, missingInvResp.StatusCode);

            using var staleInvReq = new HttpRequestMessage(HttpMethod.Put, $"/api/stores/{slug}/merchant/products/{prod.Id}/inventory")
            {
                Content = JsonContent.Create(new { OnHand = 15 })
            };
            staleInvReq.Headers.TryAddWithoutValidation("If-Match", "\"AAAAAAAAAAE=\"");
            using var staleInvResp = await client.SendAsync(staleInvReq);
            Assert.Equal(HttpStatusCode.PreconditionFailed, staleInvResp.StatusCode);

            // 2. Inventory update with valid InventoryVersion -> 204 + new ETag, ProductVersion unchanged
            using var invReq = new HttpRequestMessage(HttpMethod.Put, $"/api/stores/{slug}/merchant/products/{prod.Id}/inventory")
            {
                Content = JsonContent.Create(new { OnHand = 15 })
            };
            invReq.Headers.TryAddWithoutValidation("If-Match", $"\"{prod.InventoryVersion}\"");
            using var invResp = await client.SendAsync(invReq);
            Assert.Equal(HttpStatusCode.NoContent, invResp.StatusCode);
            var newInvETag = invResp.Headers.ETag?.ToString();
            Assert.False(string.IsNullOrWhiteSpace(newInvETag));
            Assert.NotEqual($"\"{prod.InventoryVersion}\"", newInvETag);

            // 3. Product update still works with original ProductVersion (independent from InventoryVersion!), and stale ProductVersion -> 412
            using var updateProdMissing = await client.PutAsJsonAsync(
                $"/api/stores/{slug}/merchant/products/{prod.Id}",
                new UpdateProductCommand(cat.Id, "Espresso 2", "Rich", "ESP-1", 5.000m));
            Assert.Equal(HttpStatusCode.PreconditionRequired, updateProdMissing.StatusCode);

            using var updateProdStaleReq = new HttpRequestMessage(HttpMethod.Put, $"/api/stores/{slug}/merchant/products/{prod.Id}")
            {
                Content = JsonContent.Create(new UpdateProductCommand(cat.Id, "Espresso Stale", "Rich", "ESP-1", 5.000m))
            };
            updateProdStaleReq.Headers.TryAddWithoutValidation("If-Match", "\"AAAAAAAAAAE=\"");
            using var updateProdStaleResp = await client.SendAsync(updateProdStaleReq);
            Assert.Equal(HttpStatusCode.PreconditionFailed, updateProdStaleResp.StatusCode);

            using var updateProdReq = new HttpRequestMessage(HttpMethod.Put, $"/api/stores/{slug}/merchant/products/{prod.Id}")
            {
                Content = JsonContent.Create(new UpdateProductCommand(cat.Id, "Espresso Gold", "Rich", "ESP-1", 5.500m))
            };
            updateProdReq.Headers.TryAddWithoutValidation("If-Match", $"\"{prod.ProductVersion}\"");
            using var updateProdResp = await client.SendAsync(updateProdReq);
            Assert.Equal(HttpStatusCode.OK, updateProdResp.StatusCode);
            var updatedProd = (await updateProdResp.Content.ReadFromJsonAsync<MerchantProductDto>())!;
            Assert.NotEqual(prod.ProductVersion, updatedProd.ProductVersion);

            // 4. Publish with stale ProductVersion -> 412; missing -> 428; valid -> 204 + new ETag
            Assert.Equal(HttpStatusCode.PreconditionRequired, (await client.PostAsync($"/api/stores/{slug}/merchant/products/{prod.Id}/publish", null)).StatusCode);

            using var stalePubReq = new HttpRequestMessage(HttpMethod.Post, $"/api/stores/{slug}/merchant/products/{prod.Id}/publish");
            stalePubReq.Headers.TryAddWithoutValidation("If-Match", $"\"{prod.ProductVersion}\"");
            Assert.Equal(HttpStatusCode.PreconditionFailed, (await client.SendAsync(stalePubReq)).StatusCode);

            using var pubReq = new HttpRequestMessage(HttpMethod.Post, $"/api/stores/{slug}/merchant/products/{prod.Id}/publish");
            pubReq.Headers.TryAddWithoutValidation("If-Match", $"\"{updatedProd.ProductVersion}\"");
            using var pubResp = await client.SendAsync(pubReq);
            Assert.Equal(HttpStatusCode.NoContent, pubResp.StatusCode);
            var pubETag = pubResp.Headers.ETag!.ToString();

            // 5. MoveToDraft with stale -> 412; valid -> 204 + new ETag
            using var staleDraftReq = new HttpRequestMessage(HttpMethod.Post, $"/api/stores/{slug}/merchant/products/{prod.Id}/move-to-draft");
            staleDraftReq.Headers.TryAddWithoutValidation("If-Match", $"\"{updatedProd.ProductVersion}\"");
            Assert.Equal(HttpStatusCode.PreconditionFailed, (await client.SendAsync(staleDraftReq)).StatusCode);

            using var draftReq = new HttpRequestMessage(HttpMethod.Post, $"/api/stores/{slug}/merchant/products/{prod.Id}/move-to-draft");
            draftReq.Headers.TryAddWithoutValidation("If-Match", pubETag);
            using var draftResp = await client.SendAsync(draftReq);
            Assert.Equal(HttpStatusCode.NoContent, draftResp.StatusCode);
            var draftETag = draftResp.Headers.ETag!.ToString();

            // 6. Archive with stale -> 412; valid -> 204 + new ETag
            using var staleArchReq = new HttpRequestMessage(HttpMethod.Post, $"/api/stores/{slug}/merchant/products/{prod.Id}/archive");
            staleArchReq.Headers.TryAddWithoutValidation("If-Match", pubETag);
            Assert.Equal(HttpStatusCode.PreconditionFailed, (await client.SendAsync(staleArchReq)).StatusCode);

            using var archReq = new HttpRequestMessage(HttpMethod.Post, $"/api/stores/{slug}/merchant/products/{prod.Id}/archive");
            archReq.Headers.TryAddWithoutValidation("If-Match", draftETag);
            using var archResp = await client.SendAsync(archReq);
            Assert.Equal(HttpStatusCode.NoContent, archResp.StatusCode);
        }
        finally
        {
            client.Dispose();
            await _fixture.DeleteStoresAsync(storeId);
            await using var db = _fixture.CreateDbContext();
            await db.SessionTickets.Where(t => t.UserId == adminId).ExecuteDeleteAsync();
            await db.Users.Where(u => u.Id == adminId).ExecuteDeleteAsync();
        }
    }

    [Fact]
    public async Task DeliveryZone_IfMatch_Update_And_Toggle_And_ConcurrentSaveRace_PreventLostUpdate()
    {
        var (adminId, storeId, slug, client) = await SetupMerchantStoreAsync();
        try
        {
            using var createResp = await client.PostAsJsonAsync(
                $"/api/stores/{slug}/merchant/delivery-zones",
                new CreateDeliveryZoneCommand("Abdoun", 2.000m, true));
            Assert.Equal(HttpStatusCode.Created, createResp.StatusCode);
            var zone = (await createResp.Content.ReadFromJsonAsync<MerchantDeliveryZoneDto>())!;
            Assert.False(string.IsNullOrWhiteSpace(zone.Version));

            var zoneUrl = $"/api/stores/{slug}/merchant/delivery-zones/{zone.Id}";

            // Missing -> 428
            Assert.Equal(HttpStatusCode.PreconditionRequired, (await client.PutAsJsonAsync(zoneUrl, new UpdateDeliveryZoneCommand(3.000m, false, "Abdoun"))).StatusCode);

            // Toggle with valid version -> 200 + new Version
            using var toggleReq = new HttpRequestMessage(HttpMethod.Put, zoneUrl)
            {
                Content = JsonContent.Create(new UpdateDeliveryZoneCommand(zone.FlatFee, false, zone.Name))
            };
            toggleReq.Headers.TryAddWithoutValidation("If-Match", $"\"{zone.Version}\"");
            using var toggleResp = await client.SendAsync(toggleReq);
            Assert.Equal(HttpStatusCode.OK, toggleResp.StatusCode);
            var toggled = (await toggleResp.Content.ReadFromJsonAsync<MerchantDeliveryZoneDto>())!;
            Assert.False(toggled.IsEnabled);
            Assert.NotEqual(zone.Version, toggled.Version);

            // Stale version -> 412
            using var staleReq = new HttpRequestMessage(HttpMethod.Put, zoneUrl)
            {
                Content = JsonContent.Create(new UpdateDeliveryZoneCommand(5.000m, true, "Abdoun"))
            };
            staleReq.Headers.TryAddWithoutValidation("If-Match", $"\"{zone.Version}\"");
            Assert.Equal(HttpStatusCode.PreconditionFailed, (await client.SendAsync(staleReq)).StatusCode);

            // True concurrent race between initial check and SaveChangesAsync -> EF Core DbUpdateConcurrencyException -> 412, no Lost Update!
            var raceInterceptor = new CompetingRowSaveInterceptor<DeliveryZone>(async ct =>
            {
                await using var competingDb = _fixture.CreateDbContext();
                await competingDb.DeliveryZones
                    .Where(z => z.Id == zone.Id)
                    .ExecuteUpdateAsync(s => s.SetProperty(z => z.FlatFee, 9.500m), ct);
            });

            var options = new DbContextOptionsBuilder<RetailFlowDbContext>()
                .UseSqlServer(_fixture.ConnectionString)
                .AddInterceptors(raceInterceptor)
                .Options;
            await using var interceptedDb = new RetailFlowDbContext(options);
            var storeService = new MerchantStoreService(interceptedDb);

            var ex = await Assert.ThrowsAsync<OrderPreconditionException>(() =>
                storeService.UpdateDeliveryZoneAsync(
                    storeId,
                    zone.Id,
                    new UpdateDeliveryZoneCommand(1.000m, true, "Lost Zone"),
                    IfMatchPrecondition.FromVersion(toggled.Version),
                    CancellationToken.None));
            Assert.False(ex.IsMissingPrecondition);

            await using var verifyDb = _fixture.CreateDbContext();
            var dbZone = await verifyDb.DeliveryZones.AsNoTracking().SingleAsync(z => z.Id == zone.Id);
            Assert.Equal(9.500m, dbZone.FlatFee);
            Assert.Equal("Abdoun", dbZone.Name);
        }
        finally
        {
            client.Dispose();
            await _fixture.DeleteStoresAsync(storeId);
            await using var db = _fixture.CreateDbContext();
            await db.SessionTickets.Where(t => t.UserId == adminId).ExecuteDeleteAsync();
            await db.Users.Where(u => u.Id == adminId).ExecuteDeleteAsync();
        }
    }

    [Fact]
    public async Task Category_And_Product_ConcurrentSaveRace_And_CrossTenant_IfMatch_PreventLostUpdates()
    {
        var (adminIdA, storeIdA, slugA, clientA) = await SetupMerchantStoreAsync();
        var (adminIdB, storeIdB, slugB, clientB) = await SetupMerchantStoreAsync();
        try
        {
            var catA = (await (await clientA.PostAsJsonAsync(
                $"/api/stores/{slugA}/merchant/categories",
                new CreateCategoryCommand("Bakery", "bakery", 1, true))).Content.ReadFromJsonAsync<MerchantCategoryDto>())!;
            var prodA = (await (await clientA.PostAsJsonAsync(
                $"/api/stores/{slugA}/merchant/products",
                new CreateProductCommand(catA.Id, "Croissant", "Butter", "CRO-1", 2.500m, ProductStatus.Draft, 10))).Content.ReadFromJsonAsync<MerchantProductDto>())!;
            var zoneA = (await (await clientA.PostAsJsonAsync(
                $"/api/stores/{slugA}/merchant/delivery-zones",
                new CreateDeliveryZoneCommand("Sweifieh", 1.500m, true))).Content.ReadFromJsonAsync<MerchantDeliveryZoneDto>())!;

            // 1. Concurrent Category SaveChangesAsync race -> 412 (OrderPreconditionException), no Lost Update
            var catRace = new CompetingRowSaveInterceptor<Category>(async ct =>
            {
                await using var competingDb = _fixture.CreateDbContext();
                await competingDb.Categories
                    .Where(c => c.Id == catA.Id)
                    .ExecuteUpdateAsync(s => s.SetProperty(c => c.Name, "Winner Bakery"), ct);
            });
            await using (var interceptedCatDb = new RetailFlowDbContext(
                new DbContextOptionsBuilder<RetailFlowDbContext>().UseSqlServer(_fixture.ConnectionString).AddInterceptors(catRace).Options))
            {
                var svc = new MerchantCatalogService(interceptedCatDb);
                var ex = await Assert.ThrowsAsync<OrderPreconditionException>(() =>
                    svc.UpdateCategoryAsync(
                        storeIdA,
                        catA.Id,
                        new UpdateCategoryCommand("Lost Bakery", "bakery", 2, false),
                        IfMatchPrecondition.FromVersion(catA.Version),
                        CancellationToken.None));
                Assert.False(ex.IsMissingPrecondition);
            }

            // 2. Concurrent Product SaveChangesAsync race -> 412 (OrderPreconditionException), no Lost Update
            var prodRace = new CompetingRowSaveInterceptor<Product>(async ct =>
            {
                await using var competingDb = _fixture.CreateDbContext();
                await competingDb.Products
                    .Where(p => p.Id == prodA.Id)
                    .ExecuteUpdateAsync(s => s.SetProperty(p => p.Name, "Winner Croissant"), ct);
            });
            await using (var interceptedProdDb = new RetailFlowDbContext(
                new DbContextOptionsBuilder<RetailFlowDbContext>().UseSqlServer(_fixture.ConnectionString).AddInterceptors(prodRace).Options))
            {
                var svc = new MerchantCatalogService(interceptedProdDb);
                var ex = await Assert.ThrowsAsync<OrderPreconditionException>(() =>
                    svc.UpdateProductAsync(
                        storeIdA,
                        prodA.Id,
                        new UpdateProductCommand(catA.Id, "Lost Croissant", "Butter", "CRO-1", 9.000m),
                        IfMatchPrecondition.FromVersion(prodA.ProductVersion),
                        CancellationToken.None));
                Assert.False(ex.IsMissingPrecondition);
            }

            // 3. Cross-tenant resource IDs with Store A's valid If-Match must return 404 and not mutate Store A
            using var crossCatReq = new HttpRequestMessage(HttpMethod.Put, $"/api/stores/{slugB}/merchant/categories/{catA.Id}")
            {
                Content = JsonContent.Create(new UpdateCategoryCommand("Hacked", "hacked", 99, false))
            };
            crossCatReq.Headers.TryAddWithoutValidation("If-Match", $"\"{catA.Version}\"");
            Assert.Equal(HttpStatusCode.NotFound, (await clientB.SendAsync(crossCatReq)).StatusCode);

            using var crossProdReq = new HttpRequestMessage(HttpMethod.Put, $"/api/stores/{slugB}/merchant/products/{prodA.Id}")
            {
                Content = JsonContent.Create(new UpdateProductCommand(catA.Id, "Hacked", "Hacked", "HACK", 0.500m))
            };
            crossProdReq.Headers.TryAddWithoutValidation("If-Match", $"\"{prodA.ProductVersion}\"");
            Assert.Equal(HttpStatusCode.NotFound, (await clientB.SendAsync(crossProdReq)).StatusCode);

            using var crossZoneReq = new HttpRequestMessage(HttpMethod.Put, $"/api/stores/{slugB}/merchant/delivery-zones/{zoneA.Id}")
            {
                Content = JsonContent.Create(new UpdateDeliveryZoneCommand(0.100m, false, "Hacked"))
            };
            crossZoneReq.Headers.TryAddWithoutValidation("If-Match", $"\"{zoneA.Version}\"");
            Assert.Equal(HttpStatusCode.NotFound, (await clientB.SendAsync(crossZoneReq)).StatusCode);

            await using var verifyDb = _fixture.CreateDbContext();
            var dbCat = await verifyDb.Categories.AsNoTracking().SingleAsync(c => c.Id == catA.Id);
            var dbProd = await verifyDb.Products.AsNoTracking().SingleAsync(p => p.Id == prodA.Id);
            var dbZone = await verifyDb.DeliveryZones.AsNoTracking().SingleAsync(z => z.Id == zoneA.Id);
            Assert.Equal("Winner Bakery", dbCat.Name);
            Assert.Equal("Winner Croissant", dbProd.Name);
            Assert.Equal("Sweifieh", dbZone.Name);
        }
        finally
        {
            clientA.Dispose();
            clientB.Dispose();
            await _fixture.DeleteStoresAsync(storeIdA, storeIdB);
            await using var db = _fixture.CreateDbContext();
            await db.SessionTickets.Where(t => t.UserId == adminIdA || t.UserId == adminIdB).ExecuteDeleteAsync();
            await db.Users.Where(u => u.Id == adminIdA || u.Id == adminIdB).ExecuteDeleteAsync();
        }
    }

    [Fact]
    public async Task EO07_MalformedIfMatchHeader_Returns400InvalidIfMatchHeader_AcrossAllFiveFamilies()
    {
        var (adminId, storeId, slug, client) = await SetupMerchantStoreAsync();
        try
        {
            var catRes = await client.PostAsJsonAsync($"/api/stores/{slug}/merchant/categories",
                new CreateCategoryCommand("EO07 Cat", "eo07-cat", 1));
            catRes.EnsureSuccessStatusCode();
            var cat = (await catRes.Content.ReadFromJsonAsync<MerchantCategoryDto>())!;

            var brandRes = await client.PostAsJsonAsync($"/api/stores/{slug}/merchant/brands",
                new CreateBrandCommand("EO07 Brand", "eo07-brand"));
            brandRes.EnsureSuccessStatusCode();
            var brand = (await brandRes.Content.ReadFromJsonAsync<MerchantBrandDto>())!;

            var zoneRes = await client.PostAsJsonAsync($"/api/stores/{slug}/merchant/delivery-zones",
                new CreateDeliveryZoneCommand("EO07 Zone", 2.000m));
            zoneRes.EnsureSuccessStatusCode();
            var zone = (await zoneRes.Content.ReadFromJsonAsync<MerchantDeliveryZoneDto>())!;

            var prodRes = await client.PostAsJsonAsync($"/api/stores/{slug}/merchant/products",
                new CreateProductCommand(cat.Id, "EO07 Product", "Desc", "EO07-SKU", 10.000m, ProductStatus.Draft, 5, BrandId: brand.Id));
            prodRes.EnsureSuccessStatusCode();
            var prod = (await prodRes.Content.ReadFromJsonAsync<MerchantProductDto>())!;

            async Task AssertMalformed400Async(HttpMethod method, string path, object? body, string headerValue)
            {
                using var req = new HttpRequestMessage(method, path);
                if (body is not null)
                {
                    req.Content = JsonContent.Create(body);
                }
                req.Headers.TryAddWithoutValidation("If-Match", headerValue);
                using var resp = await client.SendAsync(req);
                Assert.Equal(HttpStatusCode.BadRequest, resp.StatusCode);
                var json = await resp.Content.ReadAsStringAsync();
                Assert.Contains("invalid_if_match_header", json, StringComparison.Ordinal);
            }

            // 1. Settings (5 endpoints)
            await AssertMalformed400Async(HttpMethod.Put, $"/api/stores/{slug}/merchant/branding",
                new UpdateStoreBrandingCommand("EO07 Store", "https://example.com/logo.png", "#112233", "a@b.test", "0790000000"), "not-quoted-etag");
            await AssertMalformed400Async(HttpMethod.Put, $"/api/stores/{slug}/merchant/addresses",
                new UpdateStoreAddressesCommand("Public", "Fulfillment"), "*, \"abc\"");
            await AssertMalformed400Async(HttpMethod.Put, $"/api/stores/{slug}/merchant/badge-policy",
                new UpdateStoreBadgePolicyCommand(7, 10), "not-quoted-etag");
            await AssertMalformed400Async(HttpMethod.Put, $"/api/stores/{slug}/merchant/inventory-policy",
                new UpdateStoreInventoryPolicyCommand(5), "not-quoted-etag");
            await AssertMalformed400Async(HttpMethod.Put, $"/api/stores/{slug}/merchant/fulfillment-options",
                new UpdateFulfillmentOptionsCommand(true, true), "not-quoted-etag");

            // 2. Categories & Brands (4 endpoints)
            await AssertMalformed400Async(HttpMethod.Put, $"/api/stores/{slug}/merchant/categories/{cat.Id}",
                new UpdateCategoryCommand("Mutated", "mutated", 2, false), "not-quoted-etag");
            await AssertMalformed400Async(HttpMethod.Delete, $"/api/stores/{slug}/merchant/categories/{cat.Id}",
                null, "*, \"abc\"");
            await AssertMalformed400Async(HttpMethod.Put, $"/api/stores/{slug}/merchant/brands/{brand.Id}",
                new UpdateBrandCommand("Mutated", "mutated", null, IsActive: false), "not-quoted-etag");
            await AssertMalformed400Async(HttpMethod.Delete, $"/api/stores/{slug}/merchant/brands/{brand.Id}",
                null, "not-quoted-etag");

            // 3. Delivery Zones (2 endpoints)
            await AssertMalformed400Async(HttpMethod.Put, $"/api/stores/{slug}/merchant/delivery-zones/{zone.Id}",
                new UpdateDeliveryZoneCommand(9.000m, false, "Mutated"), "not-quoted-etag");
            await AssertMalformed400Async(HttpMethod.Delete, $"/api/stores/{slug}/merchant/delivery-zones/{zone.Id}",
                null, "*, \"abc\"");

            // 4. Inventory (3 endpoints)
            await AssertMalformed400Async(HttpMethod.Put, $"/api/stores/{slug}/merchant/products/{prod.Id}/inventory",
                new { OnHand = 99 }, "not-quoted-etag");
            await AssertMalformed400Async(HttpMethod.Put, $"/api/stores/{slug}/merchant/products/{prod.Id}/variants",
                new SaveProductVariantsCommand(false, [], []), "not-quoted-etag");
            await AssertMalformed400Async(HttpMethod.Put, $"/api/stores/{slug}/merchant/products/{prod.Id}/variants/{Guid.NewGuid()}/inventory",
                new { OnHand = 99 }, "*, \"abc\"");

            // 5. Products (4 endpoints)
            await AssertMalformed400Async(HttpMethod.Put, $"/api/stores/{slug}/merchant/products/{prod.Id}",
                new UpdateProductCommand(cat.Id, "Mutated", "Mutated", "MUT-SKU", 99.000m), "not-quoted-etag");
            await AssertMalformed400Async(HttpMethod.Post, $"/api/stores/{slug}/merchant/products/{prod.Id}/publish",
                null, "*, \"abc\"");
            await AssertMalformed400Async(HttpMethod.Post, $"/api/stores/{slug}/merchant/products/{prod.Id}/archive",
                null, "not-quoted-etag");
            await AssertMalformed400Async(HttpMethod.Post, $"/api/stores/{slug}/merchant/products/{prod.Id}/move-to-draft",
                null, "not-quoted-etag");

            // Verify zero DB mutations occurred across all resources
            await using (var verifyDb = _fixture.CreateDbContext())
            {
                Assert.Equal("EO07 Cat", (await verifyDb.Categories.AsNoTracking().SingleAsync(c => c.Id == cat.Id)).Name);
                Assert.Equal("EO07 Brand", (await verifyDb.Brands.AsNoTracking().SingleAsync(b => b.Id == brand.Id)).Name);
                Assert.Equal("EO07 Zone", (await verifyDb.DeliveryZones.AsNoTracking().SingleAsync(z => z.Id == zone.Id)).Name);
                Assert.Equal("EO07 Product", (await verifyDb.Products.AsNoTracking().SingleAsync(p => p.Id == prod.Id)).Name);
            }

            // Valid stale ETag still returns 412 Precondition Failed (distinct from malformed 400)
            using (var staleReq = new HttpRequestMessage(HttpMethod.Put, $"/api/stores/{slug}/merchant/categories/{cat.Id}")
            {
                Content = JsonContent.Create(new UpdateCategoryCommand("Stale", "stale", 2, true))
            })
            {
                staleReq.Headers.TryAddWithoutValidation("If-Match", "\"stale-version-token\"");
                Assert.Equal(HttpStatusCode.PreconditionFailed, (await client.SendAsync(staleReq)).StatusCode);
            }

            // Valid wildcard "*" still succeeds
            using (var wildcardReq = new HttpRequestMessage(HttpMethod.Put, $"/api/stores/{slug}/merchant/categories/{cat.Id}")
            {
                Content = JsonContent.Create(new UpdateCategoryCommand("Wildcard Updated", "eo07-cat", 1, true))
            })
            {
                wildcardReq.Headers.TryAddWithoutValidation("If-Match", "*");
                Assert.Equal(HttpStatusCode.OK, (await client.SendAsync(wildcardReq)).StatusCode);
            }
        }
        finally
        {
            client.Dispose();
            await _fixture.DeleteStoresAsync(storeId);
            await using var db = _fixture.CreateDbContext();
            await db.SessionTickets.Where(t => t.UserId == adminId).ExecuteDeleteAsync();
            await db.Users.Where(u => u.Id == adminId).ExecuteDeleteAsync();
        }
    }
}
