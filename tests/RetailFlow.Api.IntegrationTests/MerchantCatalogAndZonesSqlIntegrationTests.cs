using RetailFlow.Api.IntegrationTests.Helpers;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using RetailFlow.Application.Catalog;
using RetailFlow.Application.Identity;
using RetailFlow.Application.Orders;
using RetailFlow.Application.Stores;
using RetailFlow.Domain.Catalog;
using RetailFlow.Domain.Orders;
using RetailFlow.Domain.Stores;
using Xunit;

namespace RetailFlow.Api.IntegrationTests;

public sealed class MerchantCatalogAndZonesSqlIntegrationTests : IClassFixture<CatalogSqlTestFixture>
{
    private readonly CatalogSqlTestFixture _fixture;

    public MerchantCatalogAndZonesSqlIntegrationTests(CatalogSqlTestFixture fixture)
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
    public async Task Categories_Brands_And_DeliveryZones_Crud_DeleteGuards_TenantIsolation_And_Checkout_On_SqlServer()
    {
        var suffix = Guid.NewGuid().ToString("N")[..8];
        var baseUtc = new DateTimeOffset(2026, 12, 12, 10, 0, 0, TimeSpan.Zero);
        var storeA = Store.Create(Guid.NewGuid(), "Catalog Alpha", $"cat-alpha-{suffix}", StoreType.Physical, StoreStatus.Active, baseUtc);
        var storeB = Store.Create(Guid.NewGuid(), "Catalog Beta", $"cat-beta-{suffix}", StoreType.Physical, StoreStatus.Active, baseUtc);

        await using (var db = _fixture.CreateDbContext())
        {
            var currency = await db.Currencies.SingleAsync(c => c.Code == "JOD");
            var settingsA = StoreSettings.Create(Guid.NewGuid(), storeA, currency, "Asia/Amman", true, true);
            var settingsB = StoreSettings.Create(Guid.NewGuid(), storeB, currency, "UTC", true, true);
            db.Stores.AddRange(storeA, storeB);
            db.StoreSettings.AddRange(settingsA, settingsB);
            await db.SaveChangesAsync();
        }

        try
        {
            using var factory = CreateFactory();
            using var merchantClient = factory.CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = new Uri("https://localhost") });
            merchantClient.DefaultRequestHeaders.Add("X-CSRF", "1");

            using var customerClient = factory.CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = new Uri("https://localhost") });
            customerClient.DefaultRequestHeaders.Add("X-CSRF", "1");

            var merchantAEmail = $"cat-owner-a-{suffix}@retailflow.test";
            var merchantBEmail = $"cat-owner-b-{suffix}@retailflow.test";
            var customerEmail = $"cat-cust-{suffix}@retailflow.test";
            const string password = "CatalogPass-2026!";

            await using (var seedScope = factory.Services.CreateAsyncScope())
            {
                var authService = seedScope.ServiceProvider.GetRequiredService<IAuthService>();
                await TestIdentityProvisioner.CreateMerchantOwnerAsync(seedScope.ServiceProvider,
                    storeA.Id,
                    new CreateMerchantUserCommand(merchantAEmail, "Alpha Owner", password),
                    CancellationToken.None);
                await TestIdentityProvisioner.CreateMerchantOwnerAsync(seedScope.ServiceProvider,
                    storeB.Id,
                    new CreateMerchantUserCommand(merchantBEmail, "Beta Owner", password),
                    CancellationToken.None);
                await authService.RegisterCustomerAsync(
                    storeA.Id,
                    new RegisterCustomerCommand(customerEmail, "Storefront Buyer", password),
                    CancellationToken.None);
            }

            await TestAuthRegistrationHelper.ConfirmEmailByAddressAsync(factory.Services, storeA.Id, merchantAEmail);
            await TestAuthRegistrationHelper.ConfirmEmailByAddressAsync(factory.Services, storeB.Id, merchantBEmail);
            await TestAuthRegistrationHelper.ConfirmEmailByAddressAsync(factory.Services, storeA.Id, customerEmail);

            using (var loginResp = await merchantClient.PostAsJsonAsync(
                $"/api/stores/{storeA.Slug}/merchant/auth/login",
                new LoginCommand(merchantAEmail, password)))
            {
                Assert.Equal(HttpStatusCode.OK, loginResp.StatusCode);
            }

            // =========================================================================
            // 1. CATEGORIES (Create, Hierarchy, Duplicate Slug, ProductCount, Delete Guards)
            // =========================================================================
            using var createRootCatResp = await merchantClient.PostAsJsonAsync(
                $"/api/stores/{storeA.Slug}/merchant/categories",
                new CreateCategoryCommand("Electronics", "electronics", SortOrder: 10, IsActive: true, NameAr: "إلكترونيات"));
            Assert.Equal(HttpStatusCode.Created, createRootCatResp.StatusCode);
            var rootCat = await createRootCatResp.Content.ReadFromJsonAsync<MerchantCategoryDto>();
            Assert.NotNull(rootCat);

            using var createChildCatResp = await merchantClient.PostAsJsonAsync(
                $"/api/stores/{storeA.Slug}/merchant/categories",
                new CreateCategoryCommand("Laptops", "laptops", SortOrder: 20, IsActive: true, ParentCategoryId: rootCat!.Id));
            Assert.Equal(HttpStatusCode.Created, createChildCatResp.StatusCode);
            var childCat = await createChildCatResp.Content.ReadFromJsonAsync<MerchantCategoryDto>();
            Assert.NotNull(childCat);

            // Duplicate slug returns 409 Conflict
            using var dupCatResp = await merchantClient.PostAsJsonAsync(
                $"/api/stores/{storeA.Slug}/merchant/categories",
                new CreateCategoryCommand("Dup", "laptops"));
            Assert.Equal(HttpStatusCode.Conflict, dupCatResp.StatusCode);

            // Cycle prevention: moving rootCat under childCat returns 400
            using (var cycleReq = new HttpRequestMessage(HttpMethod.Put, $"/api/stores/{storeA.Slug}/merchant/categories/{rootCat.Id}"))
            {
                cycleReq.Headers.TryAddWithoutValidation("If-Match", $"\"{rootCat.Version}\"");
                cycleReq.Content = JsonContent.Create(new UpdateCategoryCommand("Electronics", "electronics", 10, true, ParentCategoryId: childCat!.Id));
                using var cycleResp = await merchantClient.SendAsync(cycleReq);
                Assert.Equal(HttpStatusCode.BadRequest, cycleResp.StatusCode);
            }

            // Unused leaf category (tempCat) can be deleted with If-Match
            using var createTempCatResp = await merchantClient.PostAsJsonAsync(
                $"/api/stores/{storeA.Slug}/merchant/categories",
                new CreateCategoryCommand("Temporary", "temporary-cat"));
            var tempCat = await createTempCatResp.Content.ReadFromJsonAsync<MerchantCategoryDto>();
            Assert.NotNull(tempCat);

            using (var delTempReq = new HttpRequestMessage(HttpMethod.Delete, $"/api/stores/{storeA.Slug}/merchant/categories/{tempCat!.Id}"))
            {
                delTempReq.Headers.TryAddWithoutValidation("If-Match", $"\"{tempCat.Version}\"");
                using var delTempResp = await merchantClient.SendAsync(delTempReq);
                Assert.Equal(HttpStatusCode.NoContent, delTempResp.StatusCode);
            }

            // Root category with child cannot be deleted -> 409 Conflict
            using (var delParentReq = new HttpRequestMessage(HttpMethod.Delete, $"/api/stores/{storeA.Slug}/merchant/categories/{rootCat.Id}"))
            {
                delParentReq.Headers.TryAddWithoutValidation("If-Match", $"\"{rootCat.Version}\"");
                using var delParentResp = await merchantClient.SendAsync(delParentReq);
                Assert.Equal(HttpStatusCode.Conflict, delParentResp.StatusCode);
            }

            // =========================================================================
            // 2. BRANDS (Create, GET by id, Duplicate Slug, Logo Preservation, Delete Guards)
            // =========================================================================
            using var createBrandResp = await merchantClient.PostAsJsonAsync(
                $"/api/stores/{storeA.Slug}/merchant/brands",
                new CreateBrandCommand("ThinkGear", "thinkgear", LogoUrl: "https://cdn.example.test/thinkgear.png", IsActive: true, SortOrder: 1));
            Assert.Equal(HttpStatusCode.Created, createBrandResp.StatusCode);
            var brand = await createBrandResp.Content.ReadFromJsonAsync<MerchantBrandDto>();
            Assert.NotNull(brand);

            var fetchedBrand = await merchantClient.GetFromJsonAsync<MerchantBrandDto>($"/api/stores/{storeA.Slug}/merchant/brands/{brand!.Id}");
            Assert.NotNull(fetchedBrand);
            Assert.Equal("https://cdn.example.test/thinkgear.png", fetchedBrand!.LogoUrl);

            // Duplicate slug returns 409 Conflict
            using var dupBrandResp = await merchantClient.PostAsJsonAsync(
                $"/api/stores/{storeA.Slug}/merchant/brands",
                new CreateBrandCommand("Other", "thinkgear"));
            Assert.Equal(HttpStatusCode.Conflict, dupBrandResp.StatusCode);

            // Create and delete unused brand
            using var createUnusedBrandResp = await merchantClient.PostAsJsonAsync(
                $"/api/stores/{storeA.Slug}/merchant/brands",
                new CreateBrandCommand("Unused Brand", "unused-brand"));
            var unusedBrand = await createUnusedBrandResp.Content.ReadFromJsonAsync<MerchantBrandDto>();
            Assert.NotNull(unusedBrand);

            using (var delUnusedBrandReq = new HttpRequestMessage(HttpMethod.Delete, $"/api/stores/{storeA.Slug}/merchant/brands/{unusedBrand!.Id}"))
            {
                delUnusedBrandReq.Headers.TryAddWithoutValidation("If-Match", $"\"{unusedBrand.Version}\"");
                using var delUnusedBrandResp = await merchantClient.SendAsync(delUnusedBrandReq);
                Assert.Equal(HttpStatusCode.NoContent, delUnusedBrandResp.StatusCode);
            }

            // Create a Published product linked to childCat and brand
            using var createProdResp = await merchantClient.PostAsJsonAsync(
                $"/api/stores/{storeA.Slug}/merchant/products",
                new CreateProductCommand(childCat!.Id, "Pro Laptop 15", "Fast laptop", $"SKU-{suffix}", 500.000m, ProductStatus.Published, 5, BrandId: brand.Id));
            Assert.Equal(HttpStatusCode.Created, createProdResp.StatusCode);

            // Verify ProductCount & ChildCategoryCount on Categories and Brands
            var allCats = await merchantClient.GetFromJsonAsync<List<MerchantCategoryDto>>($"/api/stores/{storeA.Slug}/merchant/categories");
            Assert.NotNull(allCats);
            var refreshedRoot = allCats!.Single(c => c.Id == rootCat.Id);
            var refreshedChild = allCats.Single(c => c.Id == childCat.Id);
            Assert.Equal(1, refreshedRoot.ChildCategoryCount);
            Assert.Equal(0, refreshedRoot.ProductCount);
            Assert.Equal(1, refreshedChild.ProductCount);

            var allBrands = await merchantClient.GetFromJsonAsync<List<MerchantBrandDto>>($"/api/stores/{storeA.Slug}/merchant/brands");
            Assert.NotNull(allBrands);
            var refreshedBrand = allBrands!.Single(b => b.Id == brand.Id);
            Assert.Equal(1, refreshedBrand.ProductCount);

            // Deleting childCat or brand assigned to a product is refused -> 409 Conflict
            using (var delUsedCatReq = new HttpRequestMessage(HttpMethod.Delete, $"/api/stores/{storeA.Slug}/merchant/categories/{refreshedChild.Id}"))
            {
                delUsedCatReq.Headers.TryAddWithoutValidation("If-Match", $"\"{refreshedChild.Version}\"");
                using var delUsedCatResp = await merchantClient.SendAsync(delUsedCatReq);
                Assert.Equal(HttpStatusCode.Conflict, delUsedCatResp.StatusCode);
            }

            using (var delUsedBrandReq = new HttpRequestMessage(HttpMethod.Delete, $"/api/stores/{storeA.Slug}/merchant/brands/{refreshedBrand.Id}"))
            {
                delUsedBrandReq.Headers.TryAddWithoutValidation("If-Match", $"\"{refreshedBrand.Version}\"");
                using var delUsedBrandResp = await merchantClient.SendAsync(delUsedBrandReq);
                Assert.Equal(HttpStatusCode.Conflict, delUsedBrandResp.StatusCode);
            }

            // Storefront categories & brands reflect created items
            var publicCats = await customerClient.GetFromJsonAsync<CatalogCategoriesResponse>($"/api/stores/{storeA.Slug}/catalog/categories");
            Assert.NotNull(publicCats);
            Assert.Contains(publicCats!.Categories, c => c.Id == rootCat.Id);
            Assert.Contains(publicCats.Categories, c => c.Id == childCat.Id);

            var publicBrands = await customerClient.GetFromJsonAsync<List<StoreBrandDto>>($"/api/stores/{storeA.Slug}/catalog/brands");
            Assert.NotNull(publicBrands);
            Assert.Contains(publicBrands!, b => b.Id == brand.Id);

            // =========================================================================
            // 3. DELIVERY ZONES + CHECKOUT INTEGRATION + HISTORICAL SNAPSHOTS
            // =========================================================================
            using var createZoneResp = await merchantClient.PostAsJsonAsync(
                $"/api/stores/{storeA.Slug}/merchant/delivery-zones",
                new CreateDeliveryZoneCommand("Amman West", 3.500m, IsEnabled: true));
            Assert.Equal(HttpStatusCode.Created, createZoneResp.StatusCode);
            var zone = await createZoneResp.Content.ReadFromJsonAsync<MerchantDeliveryZoneDto>();
            Assert.NotNull(zone);

            // Duplicate zone name (case-insensitive) returns 409 Conflict
            using var dupZoneResp = await merchantClient.PostAsJsonAsync(
                $"/api/stores/{storeA.Slug}/merchant/delivery-zones",
                new CreateDeliveryZoneCommand("amman west", 4.000m, IsEnabled: true));
            Assert.Equal(HttpStatusCode.Conflict, dupZoneResp.StatusCode);

            // Unused zone can be deleted
            using var createTempZoneResp = await merchantClient.PostAsJsonAsync(
                $"/api/stores/{storeA.Slug}/merchant/delivery-zones",
                new CreateDeliveryZoneCommand("Temp Zone", 1.000m, IsEnabled: true));
            var tempZone = await createTempZoneResp.Content.ReadFromJsonAsync<MerchantDeliveryZoneDto>();
            Assert.NotNull(tempZone);

            using (var delTempZoneReq = new HttpRequestMessage(HttpMethod.Delete, $"/api/stores/{storeA.Slug}/merchant/delivery-zones/{tempZone!.Id}"))
            {
                delTempZoneReq.Headers.TryAddWithoutValidation("If-Match", $"\"{tempZone.Version}\"");
                using var delTempZoneResp = await merchantClient.SendAsync(delTempZoneReq);
                Assert.Equal(HttpStatusCode.NoContent, delTempZoneResp.StatusCode);
            }

            // Storefront lists enabled zone
            var publicZonesBefore = await customerClient.GetFromJsonAsync<PublicDeliveryZonesResponse>($"/api/stores/{storeA.Slug}/delivery-zones");
            Assert.NotNull(publicZonesBefore);
            Assert.Contains(publicZonesBefore!.Zones, z => z.Id == zone!.Id && z.FlatFee == 3.500m);

            // Customer logs in, adds product to cart, and checks out with zone
            using (var custLoginResp = await customerClient.PostAsJsonAsync(
                $"/api/stores/{storeA.Slug}/auth/login",
                new LoginCommand(customerEmail, password)))
            {
                Assert.Equal(HttpStatusCode.OK, custLoginResp.StatusCode);
            }

            var createdProd = await createProdResp.Content.ReadFromJsonAsync<MerchantProductDto>();
            using var getCartResp = await customerClient.GetAsync($"/api/stores/{storeA.Slug}/cart");
            Assert.Equal(HttpStatusCode.OK, getCartResp.StatusCode);
            var cartEtag = getCartResp.Headers.ETag?.ToString();

            using (var putCartReq = new HttpRequestMessage(HttpMethod.Put, $"/api/stores/{storeA.Slug}/cart/items"))
            {
                if (!string.IsNullOrWhiteSpace(cartEtag))
                {
                    putCartReq.Headers.TryAddWithoutValidation("If-Match", cartEtag);
                }
                putCartReq.Content = JsonContent.Create(new UpsertCartItemCommand(createdProd!.Id, 1));
                using var addCartResp = await customerClient.SendAsync(putCartReq);
                Assert.Equal(HttpStatusCode.OK, addCartResp.StatusCode);
            }

            using var checkoutReq = new HttpRequestMessage(HttpMethod.Post, $"/api/stores/{storeA.Slug}/checkout");
            checkoutReq.Headers.TryAddWithoutValidation("Idempotency-Key", $"idem-{suffix}-1");
            checkoutReq.Content = JsonContent.Create(new CheckoutCommand(
                FulfillmentMode.Delivery,
                DeliveryZoneId: zone!.Id,
                DeliveryAddress: "12 Rainbow St",
                CustomerPhone: "+962791234567"));
            using var checkoutResp = await customerClient.SendAsync(checkoutReq);
            Assert.Equal(HttpStatusCode.Created, checkoutResp.StatusCode);
            var order = await checkoutResp.Content.ReadFromJsonAsync<OrderDto>();
            Assert.NotNull(order);
            Assert.Equal(3.500m, order!.DeliveryFee);
            Assert.Equal("Amman West", order.DeliveryZoneName);
            Assert.Equal(503.500m, order.Total);

            // Zone now has OrderCount == 1 and cannot be deleted -> 409 Conflict
            var refreshedZones = await merchantClient.GetFromJsonAsync<List<MerchantDeliveryZoneDto>>($"/api/stores/{storeA.Slug}/merchant/delivery-zones");
            var refreshedZone = refreshedZones!.Single(z => z.Id == zone.Id);
            Assert.Equal(1, refreshedZone.OrderCount);

            using (var delUsedZoneReq = new HttpRequestMessage(HttpMethod.Delete, $"/api/stores/{storeA.Slug}/merchant/delivery-zones/{zone.Id}"))
            {
                delUsedZoneReq.Headers.TryAddWithoutValidation("If-Match", $"\"{refreshedZone.Version}\"");
                using var delUsedZoneResp = await merchantClient.SendAsync(delUsedZoneReq);
                Assert.Equal(HttpStatusCode.Conflict, delUsedZoneResp.StatusCode);
            }

            // Merchant updates fee to 6.000 and disables zone
            using (var updateZoneReq = new HttpRequestMessage(HttpMethod.Put, $"/api/stores/{storeA.Slug}/merchant/delivery-zones/{zone.Id}"))
            {
                updateZoneReq.Headers.TryAddWithoutValidation("If-Match", $"\"{refreshedZone.Version}\"");
                updateZoneReq.Content = JsonContent.Create(new UpdateDeliveryZoneCommand(6.000m, false, "Amman West Updated"));
                using var updateZoneResp = await merchantClient.SendAsync(updateZoneReq);
                Assert.Equal(HttpStatusCode.OK, updateZoneResp.StatusCode);
            }

            // Storefront no longer offers disabled zone
            var publicZonesAfter = await customerClient.GetFromJsonAsync<PublicDeliveryZonesResponse>($"/api/stores/{storeA.Slug}/delivery-zones");
            Assert.NotNull(publicZonesAfter);
            Assert.DoesNotContain(publicZonesAfter!.Zones, z => z.Id == zone.Id);

            // Historical order preserves original DeliveryFee (3.500) and DeliveryZoneName ("Amman West")
            var historicalOrder = await merchantClient.GetFromJsonAsync<OrderDto>($"/api/stores/{storeA.Slug}/merchant/orders/{order.Id}");
            Assert.NotNull(historicalOrder);
            Assert.Equal(3.500m, historicalOrder!.DeliveryFee);
            Assert.Equal("Amman West", historicalOrder.DeliveryZoneName);

            // =========================================================================
            // 4. TENANT ISOLATION (Store A cannot access or delete Store B resources)
            // =========================================================================
            using var crossStoreZonesResp = await merchantClient.GetAsync($"/api/stores/{storeB.Slug}/merchant/delivery-zones");
            Assert.Equal(HttpStatusCode.Forbidden, crossStoreZonesResp.StatusCode);

            using var crossCatDeleteReq = new HttpRequestMessage(HttpMethod.Delete, $"/api/stores/{storeB.Slug}/merchant/categories/{rootCat.Id}");
            crossCatDeleteReq.Headers.TryAddWithoutValidation("If-Match", $"\"{rootCat.Version}\"");
            using var crossCatDeleteResp = await merchantClient.SendAsync(crossCatDeleteReq);
            Assert.Equal(HttpStatusCode.Forbidden, crossCatDeleteResp.StatusCode);
        }
        finally
        {
            await _fixture.DeleteStoresAsync(storeA.Id, storeB.Id);
        }
    }
}
