using RetailFlow.Api.IntegrationTests.Helpers;
using System.Data.Common;
using System.Net;
using System.Net.Http.Json;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using RetailFlow.Application.Catalog;
using RetailFlow.Application.Identity;
using RetailFlow.Application.Orders;
using RetailFlow.Application.Stores;
using RetailFlow.Infrastructure.Orders;
using RetailFlow.Infrastructure.Persistence;
using RetailFlow.Domain.Catalog;
using RetailFlow.Domain.Inventory;
using RetailFlow.Domain.Orders;
using RetailFlow.Domain.Stores;
using Xunit;

namespace RetailFlow.Api.IntegrationTests;

public sealed class MerchantProductVariantsSqlIntegrationTests : IClassFixture<CatalogSqlTestFixture>
{
    private readonly CatalogSqlTestFixture _fixture;

    public MerchantProductVariantsSqlIntegrationTests(CatalogSqlTestFixture fixture)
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
    public async Task Variants_EndToEnd_Catalog_Storefront_Cart_ConcurrentCheckout_Orders_Ledger_And_TenantIsolation_On_SqlServer()
    {
        var suffix = Guid.NewGuid().ToString("N")[..8];
        var baseUtc = new DateTimeOffset(2026, 12, 14, 10, 0, 0, TimeSpan.Zero);
        var storeA = Store.Create(Guid.NewGuid(), "Var Alpha", $"var-alpha-{suffix}", StoreType.Physical, StoreStatus.Active, baseUtc);
        var storeB = Store.Create(Guid.NewGuid(), "Var Beta", $"var-beta-{suffix}", StoreType.Physical, StoreStatus.Active, baseUtc);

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
            using var merchantA = factory.CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = new Uri("https://localhost") });
            merchantA.DefaultRequestHeaders.Add("X-CSRF", "1");
            using var merchantB = factory.CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = new Uri("https://localhost") });
            merchantB.DefaultRequestHeaders.Add("X-CSRF", "1");
            using var cust1 = factory.CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = new Uri("https://localhost") });
            cust1.DefaultRequestHeaders.Add("X-CSRF", "1");
            using var cust2 = factory.CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = new Uri("https://localhost") });
            cust2.DefaultRequestHeaders.Add("X-CSRF", "1");

            var ownerAEmail = $"var-owner-a-{suffix}@retailflow.test";
            var ownerBEmail = $"var-owner-b-{suffix}@retailflow.test";
            var cust1Email = $"var-c1-{suffix}@retailflow.test";
            var cust2Email = $"var-c2-{suffix}@retailflow.test";
            const string password = "VariantPass-2026!";

            await using (var seedScope = factory.Services.CreateAsyncScope())
            {
                var auth = seedScope.ServiceProvider.GetRequiredService<IAuthService>();
                await TestIdentityProvisioner.CreateMerchantOwnerAsync(seedScope.ServiceProvider, storeA.Id, new CreateMerchantUserCommand(ownerAEmail, "Alpha Owner", password), CancellationToken.None);
                await TestIdentityProvisioner.CreateMerchantOwnerAsync(seedScope.ServiceProvider, storeB.Id, new CreateMerchantUserCommand(ownerBEmail, "Beta Owner", password), CancellationToken.None);
                await auth.RegisterCustomerAsync(storeA.Id, new RegisterCustomerCommand(cust1Email, "Buyer One", password), CancellationToken.None);
                await auth.RegisterCustomerAsync(storeA.Id, new RegisterCustomerCommand(cust2Email, "Buyer Two", password), CancellationToken.None);
            }

            await TestAuthRegistrationHelper.ConfirmEmailByAddressAsync(factory.Services, storeA.Id, ownerAEmail);
            await TestAuthRegistrationHelper.ConfirmEmailByAddressAsync(factory.Services, storeB.Id, ownerBEmail);
            await TestAuthRegistrationHelper.ConfirmEmailByAddressAsync(factory.Services, storeA.Id, cust1Email);
            await TestAuthRegistrationHelper.ConfirmEmailByAddressAsync(factory.Services, storeA.Id, cust2Email);

            Assert.Equal(HttpStatusCode.OK, (await merchantA.PostAsJsonAsync($"/api/stores/{storeA.Slug}/merchant/auth/login", new LoginCommand(ownerAEmail, password))).StatusCode);
            Assert.Equal(HttpStatusCode.OK, (await merchantB.PostAsJsonAsync($"/api/stores/{storeB.Slug}/merchant/auth/login", new LoginCommand(ownerBEmail, password))).StatusCode);
            Assert.Equal(HttpStatusCode.OK, (await cust1.PostAsJsonAsync($"/api/stores/{storeA.Slug}/auth/login", new LoginCommand(cust1Email, password))).StatusCode);
            Assert.Equal(HttpStatusCode.OK, (await cust2.PostAsJsonAsync($"/api/stores/{storeA.Slug}/auth/login", new LoginCommand(cust2Email, password))).StatusCode);

            // Seed category, delivery zone, simple product, and variant-enabled product
            var cat = await (await merchantA.PostAsJsonAsync($"/api/stores/{storeA.Slug}/merchant/categories", new CreateCategoryCommand("Apparel", "apparel"))).Content.ReadFromJsonAsync<MerchantCategoryDto>();
            var zone = await (await merchantA.PostAsJsonAsync($"/api/stores/{storeA.Slug}/merchant/delivery-zones", new CreateDeliveryZoneCommand("Amman", 2.000m, true))).Content.ReadFromJsonAsync<MerchantDeliveryZoneDto>();

            var simpleProd = await (await merchantA.PostAsJsonAsync(
                $"/api/stores/{storeA.Slug}/merchant/products",
                new CreateProductCommand(cat!.Id, "Simple Cap", "Plain", $"CAP-{suffix}", 10.000m, ProductStatus.Published, 5))).Content.ReadFromJsonAsync<MerchantProductDto>();

            var varProd = await (await merchantA.PostAsJsonAsync(
                $"/api/stores/{storeA.Slug}/merchant/products",
                new CreateProductCommand(cat.Id, "Classic Tee", "Cotton", null, 20.000m, ProductStatus.Published, 5))).Content.ReadFromJsonAsync<MerchantProductDto>();

            // A stock conversion must reject allocations that do not conserve the source quantity.
            using (var convertToVariants = new HttpRequestMessage(
                       HttpMethod.Put, $"/api/stores/{storeA.Slug}/merchant/products/{simpleProd!.Id}/variants"))
            {
                convertToVariants.Headers.TryAddWithoutValidation("If-Match", $"\"{simpleProd.ProductVersion}\"");
                convertToVariants.Content = JsonContent.Create(new SaveProductVariantsCommand(
                    HasVariants: true,
                    Options: [new ProductOptionInput("Color", 0)],
                    Variants: [new SaveProductVariantInput(null, $"CAP-VARIANT-{suffix}", null, true, 0, 0, [new("Color", "Blue")])]));
                Assert.Equal(HttpStatusCode.BadRequest, (await merchantA.SendAsync(convertToVariants)).StatusCode);
            }

            var stockConversionProduct = await (await merchantA.PostAsJsonAsync(
                $"/api/stores/{storeA.Slug}/merchant/products",
                new CreateProductCommand(cat.Id, "Stock Conversion", "", null, 5.000m, ProductStatus.Published, 5))).Content.ReadFromJsonAsync<MerchantProductDto>();
            MerchantProductDto stockAsVariants;
            using (var allocateStock = new HttpRequestMessage(
                       HttpMethod.Put, $"/api/stores/{storeA.Slug}/merchant/products/{stockConversionProduct!.Id}/variants"))
            {
                allocateStock.Headers.TryAddWithoutValidation("If-Match", $"\"{stockConversionProduct.ProductVersion}\"");
                allocateStock.Content = JsonContent.Create(new SaveProductVariantsCommand(
                    true,
                    [new ProductOptionInput("Size")],
                    [
                        new SaveProductVariantInput(null, null, null, true, 0, 2, [new("Size", "Small")]),
                        new SaveProductVariantInput(null, null, null, true, 1, 3, [new("Size", "Large")])
                    ]));
                var response = await merchantA.SendAsync(allocateStock);
                Assert.Equal(HttpStatusCode.OK, response.StatusCode);
                stockAsVariants = (await response.Content.ReadFromJsonAsync<MerchantProductDto>())!;
                Assert.Equal(5, stockAsVariants.OnHand);
            }

            await using (var ledgerDb = _fixture.CreateDbContext())
            {
                var reclassification = await ledgerDb.InventoryAdjustments
                    .Where(adjustment => adjustment.StoreId == storeA.Id && adjustment.ProductId == stockConversionProduct.Id &&
                        adjustment.Note != null && adjustment.Note.Contains("reclassified"))
                    .ToListAsync();
                Assert.Equal(3, reclassification.Count);
                Assert.Equal(0, reclassification.Sum(adjustment => adjustment.OnHandDelta));
                Assert.Equal(-5, reclassification.Single(adjustment => adjustment.VariantId == null).OnHandDelta);
                Assert.Equal(5, await ledgerDb.InventoryAdjustments
                    .Where(adjustment => adjustment.StoreId == storeA.Id && adjustment.ProductId == stockConversionProduct.Id)
                    .SumAsync(adjustment => adjustment.OnHandDelta));
            }

            using (var restoreStock = new HttpRequestMessage(
                       HttpMethod.Put, $"/api/stores/{storeA.Slug}/merchant/products/{stockConversionProduct.Id}/variants"))
            {
                restoreStock.Headers.TryAddWithoutValidation("If-Match", $"\"{stockAsVariants.ProductVersion}\"");
                restoreStock.Content = JsonContent.Create(new SaveProductVariantsCommand(false, [], []));
                var response = await merchantA.SendAsync(restoreStock);
                Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
            }

            var emptyProduct = await (await merchantA.PostAsJsonAsync(
                $"/api/stores/{storeA.Slug}/merchant/products",
                new CreateProductCommand(cat.Id, "Empty Conversion", "", null, 5.000m, ProductStatus.Published, 0))).Content.ReadFromJsonAsync<MerchantProductDto>();
            MerchantProductDto emptyAsVariants;
            using (var enableEmptyVariants = new HttpRequestMessage(
                       HttpMethod.Put, $"/api/stores/{storeA.Slug}/merchant/products/{emptyProduct!.Id}/variants"))
            {
                enableEmptyVariants.Headers.TryAddWithoutValidation("If-Match", $"\"{emptyProduct.ProductVersion}\"");
                enableEmptyVariants.Content = JsonContent.Create(new SaveProductVariantsCommand(
                    HasVariants: true,
                    Options: [new ProductOptionInput("Color", 0)],
                    Variants: [new SaveProductVariantInput(null, null, null, true, 0, 0, [new("Color", "Blue")])]));
                var response = await merchantA.SendAsync(enableEmptyVariants);
                Assert.Equal(HttpStatusCode.OK, response.StatusCode);
                emptyAsVariants = (await response.Content.ReadFromJsonAsync<MerchantProductDto>())!;
            }

            using (var disableEmptyVariants = new HttpRequestMessage(
                       HttpMethod.Put, $"/api/stores/{storeA.Slug}/merchant/products/{emptyProduct.Id}/variants"))
            {
                disableEmptyVariants.Headers.TryAddWithoutValidation("If-Match", $"\"{emptyAsVariants.ProductVersion}\"");
                disableEmptyVariants.Content = JsonContent.Create(new SaveProductVariantsCommand(false, [], []));
                var response = await merchantA.SendAsync(disableEmptyVariants);
                Assert.Equal(HttpStatusCode.OK, response.StatusCode);
                var restoredSimple = (await response.Content.ReadFromJsonAsync<MerchantProductDto>())!;
                Assert.False(restoredSimple.HasVariants);
                Assert.Equal(0, restoredSimple.OnHand);
            }

            // The separate Products and ProductVariants unique indexes must not permit a
            // cross-table collision when writes bypass application pre-checks.
            await using (var skuDb = _fixture.CreateDbContext())
            {
                var settings = await skuDb.StoreSettings
                    .Include(x => x.Currency)
                    .SingleAsync(x => x.StoreId == storeA.Id);
                var collidingVariant = ProductVariant.Create(
                    Guid.NewGuid(), storeA.Id, varProd!.Id, simpleProd!.Sku,
                    "SOURCE=COLLISION", "Source: Collision", null,
                    settings, settings.Currency!);
                skuDb.ProductVariants.Add(collidingVariant);
                await Assert.ThrowsAsync<DbUpdateException>(() => skuDb.SaveChangesAsync());
            }

            // Duplicate SKU against existing simpleProd must fail with 409
            using (var dupSkuReq = new HttpRequestMessage(HttpMethod.Put, $"/api/stores/{storeA.Slug}/merchant/products/{varProd!.Id}/variants"))
            {
                dupSkuReq.Headers.TryAddWithoutValidation("If-Match", $"\"{varProd.ProductVersion}\"");
                dupSkuReq.Content = JsonContent.Create(new SaveProductVariantsCommand(
                    HasVariants: true,
                    Options: [new ProductOptionInput("Color", 0), new ProductOptionInput("Size", 1)],
                    Variants: [new SaveProductVariantInput(null, $"CAP-{suffix}", null, true, 0, 5, [new("Color", "Black"), new("Size", "M")])]));
                Assert.Equal(HttpStatusCode.Conflict, (await merchantA.SendAsync(dupSkuReq)).StatusCode);
            }

            // Duplicate variant SKUs differing only by case in the same request must fail with 409
            using (var caseDupSkuReq = new HttpRequestMessage(HttpMethod.Put, $"/api/stores/{storeA.Slug}/merchant/products/{varProd!.Id}/variants"))
            {
                caseDupSkuReq.Headers.TryAddWithoutValidation("If-Match", $"\"{varProd.ProductVersion}\"");
                caseDupSkuReq.Content = JsonContent.Create(new SaveProductVariantsCommand(
                    HasVariants: true,
                    Options: [new ProductOptionInput("Color", 0), new ProductOptionInput("Size", 1)],
                    Variants: [
                        new SaveProductVariantInput(null, $"case-{suffix}", null, true, 0, 2, [new("Color", "Black"), new("Size", "M")]),
                        new SaveProductVariantInput(null, $"CASE-{suffix}", null, true, 1, 3, [new("Color", "Black"), new("Size", "L")])
                    ]));
                Assert.Equal(HttpStatusCode.Conflict, (await merchantA.SendAsync(caseDupSkuReq)).StatusCode);
            }

            // Save 3 variants: Black/M (1 unit, 22.000 JOD), Black/L (4 units, inherits 20.000 JOD), White/L (0 units, inactive)
            MerchantProductDto updatedVarProd;
            using (var saveVarReq = new HttpRequestMessage(HttpMethod.Put, $"/api/stores/{storeA.Slug}/merchant/products/{varProd.Id}/variants"))
            {
                saveVarReq.Headers.TryAddWithoutValidation("If-Match", $"\"{varProd.ProductVersion}\"");
                saveVarReq.Content = JsonContent.Create(new SaveProductVariantsCommand(
                    HasVariants: true,
                    Options: [new ProductOptionInput("Color", 0), new ProductOptionInput("Size", 1)],
                    Variants:
                    [
                        new SaveProductVariantInput(null, $"TEE-BLK-M-{suffix}", 22.000m, true, 0, 1, [new("Color", "Black"), new("Size", "M")]),
                        new SaveProductVariantInput(null, $"TEE-BLK-L-{suffix}", null, true, 1, 4, [new("Color", "Black"), new("Size", "L")]),
                        new SaveProductVariantInput(null, $"TEE-WHT-L-{suffix}", 25.000m, false, 2, 0, [new("Color", "White"), new("Size", "L")])
                    ]));
                var resp = await merchantA.SendAsync(saveVarReq);
                Assert.Equal(HttpStatusCode.OK, resp.StatusCode);
                updatedVarProd = (await resp.Content.ReadFromJsonAsync<MerchantProductDto>())!;
            }

            Assert.True(updatedVarProd.HasVariants);
            Assert.Equal(5, updatedVarProd.OnHand); // 1 + 4 + 0 aggregated
            Assert.Equal(3, updatedVarProd.Variants!.Count);
            var vBlkM = updatedVarProd.Variants.Single(v => v.Sku == $"TEE-BLK-M-{suffix}");
            var vBlkL = updatedVarProd.Variants.Single(v => v.Sku == $"TEE-BLK-L-{suffix}");
            var vWhtL = updatedVarProd.Variants.Single(v => v.Sku == $"TEE-WHT-L-{suffix}");
            Assert.Equal(20.000m, vBlkL.EffectivePrice); // inherited base price

            using (var disableStockedVariants = new HttpRequestMessage(
                       HttpMethod.Put, $"/api/stores/{storeA.Slug}/merchant/products/{varProd.Id}/variants"))
            {
                disableStockedVariants.Headers.TryAddWithoutValidation("If-Match", $"\"{updatedVarProd.ProductVersion}\"");
                disableStockedVariants.Content = JsonContent.Create(new SaveProductVariantsCommand(false, [], []));
                Assert.Equal(HttpStatusCode.Conflict, (await merchantA.SendAsync(disableStockedVariants)).StatusCode);
            }

            // Product-level inventory endpoint must reject variant-enabled product (409)
            using (var prodInvReq = new HttpRequestMessage(HttpMethod.Put, $"/api/stores/{storeA.Slug}/merchant/products/{varProd.Id}/inventory"))
            {
                prodInvReq.Headers.TryAddWithoutValidation("If-Match", $"\"{updatedVarProd.ProductVersion}\"");
                prodInvReq.Content = JsonContent.Create(new { onHand = 10 });
                Assert.Equal(HttpStatusCode.Conflict, (await merchantA.SendAsync(prodInvReq)).StatusCode);
            }

            // Storefront product details exposes Options + active Variants only
            var details = await cust1.GetFromJsonAsync<CatalogProductDetailsDto>($"/api/stores/{storeA.Slug}/catalog/products/{varProd.Id}");
            Assert.NotNull(details);
            Assert.True(details!.HasVariants);
            Assert.Equal(2, details.Options!.Count);
            Assert.Equal(2, details.Variants!.Count); // White/L is inactive

            // Regression: public product listing must not fail on SQL Server (error 8124) for variant products.
            var listing = await cust1.GetFromJsonAsync<CatalogProductsResponse>($"/api/stores/{storeA.Slug}/catalog/products?page=1&pageSize=12&sort=newest");
            Assert.Equal(20.000m, listing!.Items.Single(i => i.Id == varProd.Id).Price);
            foreach (var query in new[] { "sort=price_asc", "sort=price_desc", "onSale=true&sort=discount" })
                Assert.Equal(HttpStatusCode.OK, (await cust1.GetAsync($"/api/stores/{storeA.Slug}/catalog/products?page=1&pageSize=12&{query}")).StatusCode);
            Assert.Equal(HttpStatusCode.OK, (await cust1.GetAsync($"/api/stores/{storeA.Slug}/catalog/filters")).StatusCode);

            // Cart rejects missing VariantId for variant product and rejects inactive VariantId
            using (var badCart1 = new HttpRequestMessage(HttpMethod.Put, $"/api/stores/{storeA.Slug}/cart/items"))
            {
                badCart1.Content = JsonContent.Create(new UpsertCartItemCommand(varProd.Id, 1, null));
                Assert.Equal(HttpStatusCode.NotFound, (await cust1.SendAsync(badCart1)).StatusCode);
            }
            using (var badCart2 = new HttpRequestMessage(HttpMethod.Put, $"/api/stores/{storeA.Slug}/cart/items"))
            {
                badCart2.Content = JsonContent.Create(new UpsertCartItemCommand(varProd.Id, 1, vWhtL.Id));
                Assert.Equal(HttpStatusCode.NotFound, (await cust1.SendAsync(badCart2)).StatusCode);
            }

            // cust1 adds Black/M (qty 1) AND Black/L (qty 1) -> must remain 2 separate Cart lines!
            var c1Cart0 = await cust1.GetAsync($"/api/stores/{storeA.Slug}/cart");
            var etag1 = c1Cart0.Headers.ETag?.ToString();
            using (var add1 = new HttpRequestMessage(HttpMethod.Put, $"/api/stores/{storeA.Slug}/cart/items"))
            {
                if (!string.IsNullOrWhiteSpace(etag1)) add1.Headers.TryAddWithoutValidation("If-Match", etag1);
                add1.Content = JsonContent.Create(new UpsertCartItemCommand(varProd.Id, 1, vBlkM.Id));
                var r = await cust1.SendAsync(add1);
                Assert.Equal(HttpStatusCode.OK, r.StatusCode);
                etag1 = r.Headers.ETag?.ToString();
            }
            using (var add2 = new HttpRequestMessage(HttpMethod.Put, $"/api/stores/{storeA.Slug}/cart/items"))
            {
                if (!string.IsNullOrWhiteSpace(etag1)) add2.Headers.TryAddWithoutValidation("If-Match", etag1);
                add2.Content = JsonContent.Create(new UpsertCartItemCommand(varProd.Id, 1, vBlkL.Id));
                var r = await cust1.SendAsync(add2);
                Assert.Equal(HttpStatusCode.OK, r.StatusCode);
                var cartDto = await r.Content.ReadFromJsonAsync<CartDto>();
                Assert.Equal(2, cartDto!.Items.Count);
                Assert.Equal(42.000m, cartDto.Subtotal); // 22 + 20
            }
            // Measure CartService's product/inventory projection directly against SQL Server.
            // Variant inventory is loaded separately by the selected ProductVariant query.
            Guid customer1Id;
            await using (var identityDb = _fixture.CreateDbContext())
            {
                customer1Id = await identityDb.Users
                    .Where(user => user.StoreId == storeA.Id && user.Email == cust1Email)
                    .Select(user => user.Id)
                    .SingleAsync();
            }

            var cartInventoryInterceptor = new CartProductInventoryQueryInterceptor();
            var measuredOptions = new DbContextOptionsBuilder<RetailFlowDbContext>()
                .UseSqlServer(_fixture.ConnectionString)
                .AddInterceptors(cartInventoryInterceptor)
                .Options;
            await using (var measuredDb = new RetailFlowDbContext(measuredOptions))
            {
                var measuredCart = await new CartService(measuredDb, NullLogger<CartService>.Instance)
                    .GetCartAsync(storeA.Id, customer1Id, CancellationToken.None);
                Assert.Equal(2, measuredCart.Items.Count);
                Assert.Equal(42.000m, measuredCart.Subtotal);
            }

            Assert.NotNull(cartInventoryInterceptor.ProductInventoryCommand);
            Assert.Contains("IS NULL", cartInventoryInterceptor.ProductInventoryCommand!, StringComparison.OrdinalIgnoreCase);
            Assert.Contains("VariantId", cartInventoryInterceptor.ProductInventoryCommand!, StringComparison.OrdinalIgnoreCase);

            var addOperationId = Guid.NewGuid();
            CartDto? addedCart = null;
            for (var attempt = 0; attempt < 2; attempt++)
            {
                using var addQuantity = new HttpRequestMessage(HttpMethod.Post, $"/api/stores/{storeA.Slug}/cart/items/add");
                addQuantity.Headers.TryAddWithoutValidation("Idempotency-Key", addOperationId.ToString());
                addQuantity.Content = JsonContent.Create(new UpsertCartItemCommand(varProd.Id, 2, vBlkL.Id));
                var response = await cust1.SendAsync(addQuantity);
                Assert.Equal(HttpStatusCode.OK, response.StatusCode);
                addedCart = await response.Content.ReadFromJsonAsync<CartDto>();
            }
            Assert.Equal(3, addedCart!.Items.Single(item => item.VariantId == vBlkL.Id).Quantity);

            using (var setQuantity = new HttpRequestMessage(HttpMethod.Put, $"/api/stores/{storeA.Slug}/cart/items"))
            {
                setQuantity.Content = JsonContent.Create(new UpsertCartItemCommand(varProd.Id, 2, vBlkL.Id));
                var response = await cust1.SendAsync(setQuantity);
                Assert.Equal(HttpStatusCode.OK, response.StatusCode);
                var setCart = await response.Content.ReadFromJsonAsync<CartDto>();
                Assert.Equal(2, setCart!.Items.Single(item => item.VariantId == vBlkL.Id).Quantity);
            }
            Assert.Equal(HttpStatusCode.BadRequest,
                (await cust1.DeleteAsync($"/api/stores/{storeA.Slug}/cart/items/{varProd.Id}")).StatusCode);
            var removeOneVariant = await cust1.DeleteAsync(
                $"/api/stores/{storeA.Slug}/cart/items/{varProd.Id}?variantId={vBlkL.Id}");
            Assert.Equal(HttpStatusCode.OK, removeOneVariant.StatusCode);
            var remainingVariantCart = await removeOneVariant.Content.ReadFromJsonAsync<CartDto>();
            Assert.Single(remainingVariantCart!.Items);
            Assert.Equal(vBlkM.Id, remainingVariantCart.Items[0].VariantId);

            // cust2 also adds Black/M (qty 1) to compete for the 1 available unit
            var c2Cart0 = await cust2.GetAsync($"/api/stores/{storeA.Slug}/cart");
            var etag2 = c2Cart0.Headers.ETag?.ToString();
            using (var addC2 = new HttpRequestMessage(HttpMethod.Put, $"/api/stores/{storeA.Slug}/cart/items"))
            {
                if (!string.IsNullOrWhiteSpace(etag2)) addC2.Headers.TryAddWithoutValidation("If-Match", etag2);
                addC2.Content = JsonContent.Create(new UpsertCartItemCommand(varProd.Id, 1, vBlkM.Id));
                Assert.Equal(HttpStatusCode.OK, (await cust2.SendAsync(addC2)).StatusCode);
            }

            // Concurrent checkout race for Black/M (only 1 unit OnHand!)
            var chk1 = Task.Run(async () =>
            {
                using var req = new HttpRequestMessage(HttpMethod.Post, $"/api/stores/{storeA.Slug}/checkout");
                req.Headers.TryAddWithoutValidation("Idempotency-Key", $"var-chk1-{suffix}");
                req.Content = JsonContent.Create(new CheckoutCommand(FulfillmentMode.Delivery, zone!.Id, "St 1", "+962791110001"));
                return await cust1.SendAsync(req);
            });
            var chk2 = Task.Run(async () =>
            {
                using var req = new HttpRequestMessage(HttpMethod.Post, $"/api/stores/{storeA.Slug}/checkout");
                req.Headers.TryAddWithoutValidation("Idempotency-Key", $"var-chk2-{suffix}");
                req.Content = JsonContent.Create(new CheckoutCommand(FulfillmentMode.Delivery, zone!.Id, "St 2", "+962791110002"));
                return await cust2.SendAsync(req);
            });

            var chkResults = await Task.WhenAll(chk1, chk2);
            var createdResult = chkResults.Single(r => r.StatusCode == HttpStatusCode.Created);
            var failedResult = chkResults.Single(r => r.StatusCode is HttpStatusCode.UnprocessableEntity or HttpStatusCode.Conflict);
            var winnerOrder = (await createdResult.Content.ReadFromJsonAsync<OrderDto>())!;
            Assert.Contains(winnerOrder.Items, i => i.VariantId == vBlkM.Id && i.Sku == vBlkM.Sku && !string.IsNullOrWhiteSpace(i.VariantSummary));

            // Verify Black/M InventoryItem has Reserved == 1, OnHand == 1 (never oversold)
            await using (var db = _fixture.CreateDbContext())
            {
                var blkMInv = await db.InventoryItems.SingleAsync(i => i.StoreId == storeA.Id && i.VariantId == vBlkM.Id);
                Assert.Equal(1, blkMInv.OnHand);
                Assert.Equal(1, blkMInv.Reserved);
            }

            // Referenced variant cannot be deleted (409)
            var latestProd = await merchantA.GetFromJsonAsync<MerchantProductDto>($"/api/stores/{storeA.Slug}/merchant/products/{varProd.Id}");
            using (var delRefReq = new HttpRequestMessage(HttpMethod.Put, $"/api/stores/{storeA.Slug}/merchant/products/{varProd.Id}/variants"))
            {
                delRefReq.Headers.TryAddWithoutValidation("If-Match", $"\"{latestProd!.ProductVersion}\"");
                delRefReq.Content = JsonContent.Create(new SaveProductVariantsCommand(
                    HasVariants: true,
                    Options: [new ProductOptionInput("Color", 0), new ProductOptionInput("Size", 1)],
                    Variants: [new SaveProductVariantInput(vWhtL.Id, vWhtL.Sku, vWhtL.Price, false, 0, 0, [new("Color", "White"), new("Size", "L")])]));
                Assert.Equal(HttpStatusCode.Conflict, (await merchantA.SendAsync(delRefReq)).StatusCode);
            }

            // Inventory Movement History exposes VariantId, VariantSku, VariantSummary
            var movements = await merchantA.GetFromJsonAsync<MerchantPagedInventoryMovementsDto>($"/api/stores/{storeA.Slug}/merchant/inventory/movements?productId={varProd.Id}");
            Assert.NotNull(movements);
            Assert.Contains(movements!.Items, m => m.VariantId == vBlkM.Id && m.VariantSku == vBlkM.Sku);
            var variantSkuSearch = await merchantA.GetFromJsonAsync<MerchantPagedInventoryMovementsDto>(
                $"/api/stores/{storeA.Slug}/merchant/inventory/movements?q={Uri.EscapeDataString(vBlkM.Sku!)}");
            Assert.NotNull(variantSkuSearch);
            Assert.NotEmpty(variantSkuSearch!.Items);
            Assert.All(variantSkuSearch.Items, movement => Assert.Equal(vBlkM.Id, movement.VariantId));

            // Tenant Isolation: Store B cannot modify Store A variants
            using (var crossReq = new HttpRequestMessage(HttpMethod.Put, $"/api/stores/{storeA.Slug}/merchant/products/{varProd.Id}/variants"))
            {
                crossReq.Headers.TryAddWithoutValidation("If-Match", $"\"{latestProd.ProductVersion}\"");
                crossReq.Content = JsonContent.Create(new SaveProductVariantsCommand(false, [], []));
                Assert.Equal(HttpStatusCode.Forbidden, (await merchantB.SendAsync(crossReq)).StatusCode);
            }
        }
        finally
        {
            await _fixture.DeleteStoresAsync(storeA.Id, storeB.Id);
        }
    }

    private sealed class CartProductInventoryQueryInterceptor : DbCommandInterceptor
    {
        public string? ProductInventoryCommand { get; private set; }

        public override ValueTask<InterceptionResult<DbDataReader>> ReaderExecutingAsync(
            DbCommand command,
            CommandEventData eventData,
            InterceptionResult<DbDataReader> result,
            CancellationToken cancellationToken = default)
        {
            var commandText = command.CommandText.TrimStart();
            if (commandText.StartsWith("SELECT", StringComparison.OrdinalIgnoreCase)
                && commandText.Contains("[Products]", StringComparison.OrdinalIgnoreCase)
                && commandText.Contains("[InventoryItems]", StringComparison.OrdinalIgnoreCase))
            {
                ProductInventoryCommand = commandText;
            }

            return base.ReaderExecutingAsync(command, eventData, result, cancellationToken);
        }
    }

}
