using RetailFlow.Api.IntegrationTests.Helpers;
using System.Net;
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
using RetailFlow.Domain.Inventory;
using RetailFlow.Domain.Orders;
using RetailFlow.Domain.Stores;
using Xunit;

namespace RetailFlow.Api.IntegrationTests;

public sealed class MerchantOrderDetailsAndHistorySqlIntegrationTests : IClassFixture<CatalogSqlTestFixture>
{
    private readonly CatalogSqlTestFixture _fixture;

    public MerchantOrderDetailsAndHistorySqlIntegrationTests(CatalogSqlTestFixture fixture)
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
    public async Task OrderDetails_HistoryTimeline_HistoricalSnapshots_ConcurrentCod_And_TenantIsolation_On_SqlServer()
    {
        var suffix = Guid.NewGuid().ToString("N")[..8];
        var baseUtc = new DateTimeOffset(2026, 12, 13, 10, 0, 0, TimeSpan.Zero);
        var storeA = Store.Create(Guid.NewGuid(), "Ord Alpha", $"ord-alpha-{suffix}", StoreType.Physical, StoreStatus.Active, baseUtc);
        var storeB = Store.Create(Guid.NewGuid(), "Ord Beta", $"ord-beta-{suffix}", StoreType.Physical, StoreStatus.Active, baseUtc);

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
            using var merchantClientA = factory.CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = new Uri("https://localhost") });
            merchantClientA.DefaultRequestHeaders.Add("X-CSRF", "1");

            using var merchantClientA2 = factory.CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = new Uri("https://localhost") });
            merchantClientA2.DefaultRequestHeaders.Add("X-CSRF", "1");

            using var merchantClientB = factory.CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = new Uri("https://localhost") });
            merchantClientB.DefaultRequestHeaders.Add("X-CSRF", "1");

            using var customerClient = factory.CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = new Uri("https://localhost") });
            customerClient.DefaultRequestHeaders.Add("X-CSRF", "1");

            var ownerAEmail = $"ord-owner-a-{suffix}@retailflow.test";
            var ownerBEmail = $"ord-owner-b-{suffix}@retailflow.test";
            var customerEmail = $"ord-cust-{suffix}@retailflow.test";
            const string password = "OrderPass-2026!";

            await using (var seedScope = factory.Services.CreateAsyncScope())
            {
                var authService = seedScope.ServiceProvider.GetRequiredService<IAuthService>();
                await TestIdentityProvisioner.CreateMerchantOwnerAsync(seedScope.ServiceProvider,
                    storeA.Id,
                    new CreateMerchantUserCommand(ownerAEmail, "Alpha Merchant", password),
                    CancellationToken.None);
                await TestIdentityProvisioner.CreateMerchantOwnerAsync(seedScope.ServiceProvider,
                    storeB.Id,
                    new CreateMerchantUserCommand(ownerBEmail, "Beta Merchant", password),
                    CancellationToken.None);
                await authService.RegisterCustomerAsync(
                    storeA.Id,
                    new RegisterCustomerCommand(customerEmail, "Rami Khoury", password),
                    CancellationToken.None);
            }

            await TestAuthRegistrationHelper.ConfirmEmailByAddressAsync(factory.Services, storeA.Id, ownerAEmail);
            await TestAuthRegistrationHelper.ConfirmEmailByAddressAsync(factory.Services, storeB.Id, ownerBEmail);
            await TestAuthRegistrationHelper.ConfirmEmailByAddressAsync(factory.Services, storeA.Id, customerEmail);

            Assert.Equal(HttpStatusCode.OK, (await merchantClientA.PostAsJsonAsync($"/api/stores/{storeA.Slug}/merchant/auth/login", new LoginCommand(ownerAEmail, password))).StatusCode);
            Assert.Equal(HttpStatusCode.OK, (await merchantClientA2.PostAsJsonAsync($"/api/stores/{storeA.Slug}/merchant/auth/login", new LoginCommand(ownerAEmail, password))).StatusCode);
            Assert.Equal(HttpStatusCode.OK, (await merchantClientB.PostAsJsonAsync($"/api/stores/{storeB.Slug}/merchant/auth/login", new LoginCommand(ownerBEmail, password))).StatusCode);
            Assert.Equal(HttpStatusCode.OK, (await customerClient.PostAsJsonAsync($"/api/stores/{storeA.Slug}/auth/login", new LoginCommand(customerEmail, password))).StatusCode);

            // Seed category, product (25.000 JOD), and delivery zone (4.000 JOD)
            var catResp = await merchantClientA.PostAsJsonAsync($"/api/stores/{storeA.Slug}/merchant/categories", new CreateCategoryCommand("Accessories", "accessories"));
            var cat = await catResp.Content.ReadFromJsonAsync<MerchantCategoryDto>();
            var prodResp = await merchantClientA.PostAsJsonAsync($"/api/stores/{storeA.Slug}/merchant/products", new CreateProductCommand(cat!.Id, "Mechanical Keyboard", "Tactile", $"KB-{suffix}", 25.000m, ProductStatus.Published, 5));
            var prod = await prodResp.Content.ReadFromJsonAsync<MerchantProductDto>();
            var zoneResp = await merchantClientA.PostAsJsonAsync($"/api/stores/{storeA.Slug}/merchant/delivery-zones", new CreateDeliveryZoneCommand("Abdoun", 4.000m, true));
            var zone = await zoneResp.Content.ReadFromJsonAsync<MerchantDeliveryZoneDto>();

            // Customer places order
            var cartResp = await customerClient.GetAsync($"/api/stores/{storeA.Slug}/cart");
            var cartEtag = cartResp.Headers.ETag?.ToString();
            using (var putCartReq = new HttpRequestMessage(HttpMethod.Put, $"/api/stores/{storeA.Slug}/cart/items"))
            {
                if (!string.IsNullOrWhiteSpace(cartEtag)) putCartReq.Headers.TryAddWithoutValidation("If-Match", cartEtag);
                putCartReq.Content = JsonContent.Create(new UpsertCartItemCommand(prod!.Id, 2));
                Assert.Equal(HttpStatusCode.OK, (await customerClient.SendAsync(putCartReq)).StatusCode);
            }

            using var checkoutReq = new HttpRequestMessage(HttpMethod.Post, $"/api/stores/{storeA.Slug}/checkout");
            checkoutReq.Headers.TryAddWithoutValidation("Idempotency-Key", $"ord-idem-{suffix}");
            checkoutReq.Content = JsonContent.Create(new CheckoutCommand(FulfillmentMode.Delivery, zone!.Id, "88 Abdoun Circle", "+962790001122"));
            using var checkoutResp = await customerClient.SendAsync(checkoutReq);
            Assert.Equal(HttpStatusCode.Created, checkoutResp.StatusCode);
            var createdOrder = await checkoutResp.Content.ReadFromJsonAsync<OrderDto>();
            Assert.NotNull(createdOrder);

            // Merchant updates product price to 99.000 after order placement -> historical order snapshot must stay 25.000
            using (var updateProdReq = new HttpRequestMessage(HttpMethod.Put, $"/api/stores/{storeA.Slug}/merchant/products/{prod.Id}"))
            {
                updateProdReq.Headers.TryAddWithoutValidation("If-Match", $"\"{prod.ProductVersion}\"");
                updateProdReq.Content = JsonContent.Create(new UpdateProductCommand(cat.Id, "Mechanical Keyboard", "Tactile", $"KB-{suffix}", 99.000m));
                Assert.Equal(HttpStatusCode.OK, (await merchantClientA.SendAsync(updateProdReq)).StatusCode);
            }

            // Invalid transition (Collect COD while Pending) fails and does not append history
            using (var badCodReq = new HttpRequestMessage(HttpMethod.Post, $"/api/stores/{storeA.Slug}/merchant/orders/{createdOrder!.Id}/collect-payment"))
            {
                badCodReq.Headers.TryAddWithoutValidation("If-Match", $"\"{createdOrder.Version}\"");
                using var badCodResp = await merchantClientA.SendAsync(badCodReq);
                Assert.True((int)badCodResp.StatusCode is 400 or 409);
            }

            // Confirm -> Preparing -> OutForDelivery -> Delivered
            var current = createdOrder;
            using (var confirmReq = new HttpRequestMessage(HttpMethod.Post, $"/api/stores/{storeA.Slug}/merchant/orders/{current.Id}/confirm"))
            {
                confirmReq.Headers.TryAddWithoutValidation("If-Match", $"\"{current.Version}\"");
                var confirmResp = await merchantClientA.SendAsync(confirmReq);
                Assert.Equal(HttpStatusCode.OK, confirmResp.StatusCode);
                current = (await confirmResp.Content.ReadFromJsonAsync<OrderDto>())!;
            }

            foreach (var nextStatus in new[] { FulfillmentStatus.Preparing, FulfillmentStatus.OutForDelivery, FulfillmentStatus.Delivered })
            {
                using var advReq = new HttpRequestMessage(HttpMethod.Post, $"/api/stores/{storeA.Slug}/merchant/orders/{current.Id}/fulfillment");
                advReq.Headers.TryAddWithoutValidation("If-Match", $"\"{current.Version}\"");
                advReq.Content = JsonContent.Create(new { nextStatus });
                var advResp = await merchantClientA.SendAsync(advReq);
                Assert.Equal(HttpStatusCode.OK, advResp.StatusCode);
                current = (await advResp.Content.ReadFromJsonAsync<OrderDto>())!;
            }

            // Real concurrent COD collection race: two independent clients send identical If-Match simultaneously
            var codVersion = current.Version;
            var codTask1 = Task.Run(async () =>
            {
                using var req = new HttpRequestMessage(HttpMethod.Post, $"/api/stores/{storeA.Slug}/merchant/orders/{current.Id}/collect-payment");
                req.Headers.TryAddWithoutValidation("If-Match", $"\"{codVersion}\"");
                return await merchantClientA.SendAsync(req);
            });
            var codTask2 = Task.Run(async () =>
            {
                using var req = new HttpRequestMessage(HttpMethod.Post, $"/api/stores/{storeA.Slug}/merchant/orders/{current.Id}/collect-payment");
                req.Headers.TryAddWithoutValidation("If-Match", $"\"{codVersion}\"");
                return await merchantClientA2.SendAsync(req);
            });

            var codResults = await Task.WhenAll(codTask1, codTask2);
            var okCount = codResults.Count(r => r.StatusCode == HttpStatusCode.OK);
            var conflictCount = codResults.Count(r => r.StatusCode is HttpStatusCode.Conflict or HttpStatusCode.PreconditionFailed);
            Assert.Equal(1, okCount);
            Assert.Equal(1, conflictCount);

            // Verify exactly one OrderCommitted InventoryAdjustment ledger entry
            await using (var db = _fixture.CreateDbContext())
            {
                var commitCount = await db.InventoryAdjustments
                    .CountAsync(a => a.StoreId == storeA.Id && a.OrderId == current.Id && a.OperationType == InventoryAdjustmentOperationType.OrderCommitted);
                Assert.Equal(1, commitCount);
            }

            // Order Details & History Timeline verification
            var details = await merchantClientA.GetFromJsonAsync<OrderDto>($"/api/stores/{storeA.Slug}/merchant/orders/{current.Id}");
            Assert.NotNull(details);
            Assert.Equal("Rami Khoury", details!.CustomerDisplayName);
            Assert.Equal(25.000m, details.Items[0].UnitPrice); // historical snapshot preserved
            Assert.Equal(50.000m, details.Subtotal);
            Assert.Equal(4.000m, details.DeliveryFee);
            Assert.Equal(54.000m, details.Total);
            Assert.Equal(OrderStatus.Completed, details.OrderStatus);
            Assert.Equal(PaymentStatus.Collected, details.PaymentStatus);
            Assert.NotNull(details.History);
            Assert.Equal(6, details.History!.Count); // Created + Confirmed + Preparing + OutForDelivery + Delivered + COD Collected
            Assert.Contains(details.History, h => h.ActorDisplayName == "Rami Khoury");
            Assert.Contains(details.History, h => h.ActorDisplayName == "Alpha Merchant");

            var historyEndpoint = await merchantClientA.GetFromJsonAsync<List<OrderStatusHistoryDto>>($"/api/stores/{storeA.Slug}/merchant/orders/{current.Id}/history");
            Assert.NotNull(historyEndpoint);
            Assert.Equal(6, historyEndpoint!.Count);
            for (var i = 1; i < historyEndpoint.Count; i++)
            {
                Assert.True(historyEndpoint[i].OccurredAtUtc >= historyEndpoint[i - 1].OccurredAtUtc);
            }

            // Tenant Isolation: Store B cannot access Store A order details or history
            using var crossDetails = await merchantClientB.GetAsync($"/api/stores/{storeB.Slug}/merchant/orders/{current.Id}");
            Assert.Equal(HttpStatusCode.NotFound, crossDetails.StatusCode);

            using var crossHistory = await merchantClientB.GetAsync($"/api/stores/{storeB.Slug}/merchant/orders/{current.Id}/history");
            Assert.Equal(HttpStatusCode.NotFound, crossHistory.StatusCode);

            using var crossRoute = await merchantClientB.GetAsync($"/api/stores/{storeA.Slug}/merchant/orders/{current.Id}/history");
            Assert.Equal(HttpStatusCode.Forbidden, crossRoute.StatusCode);
        }
        finally
        {
            await _fixture.DeleteStoresAsync(storeA.Id, storeB.Id);
        }
    }
}
