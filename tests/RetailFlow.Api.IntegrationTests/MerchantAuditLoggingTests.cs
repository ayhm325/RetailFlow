using System.Collections.Concurrent;
using System.Net;
using System.Net.Http.Json;

using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

using RetailFlow.Application.Catalog;
using RetailFlow.Application.Identity;
using RetailFlow.Application.Orders;
using RetailFlow.Application.Stores;
using RetailFlow.Domain.Catalog;
using RetailFlow.Domain.Currencies;
using RetailFlow.Domain.Identity;
using RetailFlow.Domain.Orders;
using RetailFlow.Domain.Stores;
using RetailFlow.Infrastructure.Identity;

namespace RetailFlow.Api.IntegrationTests;

public sealed class MerchantAuditLoggingTests : IClassFixture<CatalogSqlTestFixture>
{
    private static readonly Currency Jod = Currency.Create("JOD", "400", 3);
    private readonly CatalogSqlTestFixture _fixture;

    public MerchantAuditLoggingTests(CatalogSqlTestFixture fixture)
    {
        _fixture = fixture;
    }

    private sealed class AuditLogCaptureProvider(ConcurrentQueue<(string Category, string Message)> logs) : ILoggerProvider
    {
        public ILogger CreateLogger(string categoryName) => new AuditLogger(categoryName, logs);

        public void Dispose()
        {
        }

        private sealed class AuditLogger(string categoryName, ConcurrentQueue<(string Category, string Message)> logs) : ILogger
        {
            public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;
            public bool IsEnabled(LogLevel logLevel) => logLevel >= LogLevel.Information;

            public void Log<TState>(
                LogLevel logLevel,
                EventId eventId,
                TState state,
                Exception? exception,
                Func<TState, Exception?, string> formatter)
            {
                if (string.Equals(categoryName, "RetailFlow.Audit.Merchant", StringComparison.Ordinal))
                {
                    logs.Enqueue((categoryName, formatter(state, exception)));
                }
            }
        }
    }

    private WebApplicationFactory<Program> CreateFactory(ConcurrentQueue<(string Category, string Message)> logs)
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
                    config.AddInMemoryCollection(values);
                });
                builder.ConfigureLogging(logging =>
                {
                    logging.AddProvider(new AuditLogCaptureProvider(logs));
                });
            });
    }

    [Fact]
    public async Task MerchantMutations_EmitStructuredAuditLogs_AndOmitNotFoundOrSensitiveNotes()
    {
        var suffix = Guid.NewGuid().ToString("N")[..8];
        var now = DateTimeOffset.UtcNow;
        var store = Store.Create(Guid.NewGuid(), "Audit Shop", $"audit-shop-{suffix}", StoreType.Physical, StoreStatus.Active, now);
        var settings = StoreSettings.Create(Guid.NewGuid(), store, Jod, "Asia/Amman", true, true);
        var merchantId = Guid.NewGuid();
        var merchantEmail = $"merchant-{suffix}@retailflow.test";
        var merchantPass = "Merchant-Audit-Passphrase-2026!";

        await using (var db = _fixture.CreateDbContext())
        {
            if (!await db.Currencies.AnyAsync(c => c.Code == "JOD"))
            {
                db.Currencies.Add(Jod);
            }
            db.Stores.Add(store);
            db.StoreSettings.Add(settings);
            await db.SaveChangesAsync();
        }

        try
        {
            var logs = new ConcurrentQueue<(string Category, string Message)>();
            using var factory = CreateFactory(logs);

            await using (var seedScope = factory.Services.CreateAsyncScope())
            {
                var authService = seedScope.ServiceProvider.GetRequiredService<IAuthService>();
                var createdMerchant = await authService.CreateMerchantOwnerAsync(
                    store.Id,
                    new CreateMerchantUserCommand(merchantEmail, "Audit Merchant", merchantPass),
                    CancellationToken.None);
                merchantId = createdMerchant.UserId;
            }
            await TestAuthRegistrationHelper.ConfirmEmailByAddressAsync(factory.Services, store.Id, merchantEmail);

            using var merchantClient = factory.CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = new Uri("https://localhost") });
            merchantClient.DefaultRequestHeaders.Add("X-CSRF", "1");

            using var loginResp = await merchantClient.PostAsJsonAsync(
                $"/api/stores/{store.Slug}/auth/login",
                new LoginCommand(merchantEmail, merchantPass));
            Assert.Equal(HttpStatusCode.OK, loginResp.StatusCode);

            using var brandingResp = await merchantClient.PutAsJsonAsync(
                $"/api/stores/{store.Slug}/merchant/branding",
                new UpdateStoreBrandingCommand("Audit Shop Updated", null, "#112233", "audit@retailflow.test", null));
            Assert.Equal(HttpStatusCode.NoContent, brandingResp.StatusCode);

            using var addressesResp = await merchantClient.PutAsJsonAsync(
                $"/api/stores/{store.Slug}/merchant/addresses",
                new UpdateStoreAddressesCommand("Amman Street 1", "Amman Warehouse 1"));
            Assert.Equal(HttpStatusCode.NoContent, addressesResp.StatusCode);

            using var createZoneResp = await merchantClient.PostAsJsonAsync(
                $"/api/stores/{store.Slug}/merchant/delivery-zones",
                new CreateDeliveryZoneCommand("Central", 2.500m, true));
            Assert.Equal(HttpStatusCode.Created, createZoneResp.StatusCode);
            var zone = await createZoneResp.Content.ReadFromJsonAsync<MerchantDeliveryZoneDto>();
            Assert.NotNull(zone);

            using var updateZoneResp = await merchantClient.PutAsJsonAsync(
                $"/api/stores/{store.Slug}/merchant/delivery-zones/{zone!.Id}",
                new UpdateDeliveryZoneCommand(3.000m, true));
            Assert.Equal(HttpStatusCode.OK, updateZoneResp.StatusCode);

            using var createCatResp = await merchantClient.PostAsJsonAsync(
                $"/api/stores/{store.Slug}/merchant/categories",
                new CreateCategoryCommand("Drinks", $"drinks-{suffix}", 1, true));
            Assert.Equal(HttpStatusCode.Created, createCatResp.StatusCode);
            var category = await createCatResp.Content.ReadFromJsonAsync<MerchantCategoryDto>();
            Assert.NotNull(category);

            using var updateCatResp = await merchantClient.PutAsJsonAsync(
                $"/api/stores/{store.Slug}/merchant/categories/{category!.Id}",
                new UpdateCategoryCommand("Drinks Updated", $"drinks-upd-{suffix}", 2, true));
            Assert.Equal(HttpStatusCode.OK, updateCatResp.StatusCode);

            using var createProdResp = await merchantClient.PostAsJsonAsync(
                $"/api/stores/{store.Slug}/merchant/products",
                new CreateProductCommand(category.Id, "Coffee", null, $"COF-{suffix}", 5.000m, ProductStatus.Draft, 10));
            Assert.Equal(HttpStatusCode.Created, createProdResp.StatusCode);
            var product = await createProdResp.Content.ReadFromJsonAsync<MerchantProductDto>();
            Assert.NotNull(product);

            using var updateProdResp = await merchantClient.PutAsJsonAsync(
                $"/api/stores/{store.Slug}/merchant/products/{product!.Id}",
                new UpdateProductCommand(category.Id, "Coffee Gold", null, $"COF-{suffix}", 6.000m));
            Assert.Equal(HttpStatusCode.OK, updateProdResp.StatusCode);

            using var publishResp = await merchantClient.PostAsync(
                $"/api/stores/{store.Slug}/merchant/products/{product.Id}/publish",
                null);
            Assert.Equal(HttpStatusCode.NoContent, publishResp.StatusCode);

            using var invResp = await merchantClient.PutAsJsonAsync(
                $"/api/stores/{store.Slug}/merchant/products/{product.Id}/inventory",
                new { OnHand = 25 });
            Assert.Equal(HttpStatusCode.NoContent, invResp.StatusCode);

            using var missingInvResp = await merchantClient.PutAsJsonAsync(
                $"/api/stores/{store.Slug}/merchant/products/{Guid.NewGuid()}/inventory",
                new { OnHand = 10 });
            Assert.Equal(HttpStatusCode.NotFound, missingInvResp.StatusCode);

            // Customer places an order, merchant confirms & rejects another order to test order audit logs
            using var customerClient = factory.CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = new Uri("https://localhost") });
            customerClient.DefaultRequestHeaders.Add("X-CSRF", "1");
            await TestAuthRegistrationHelper.RegisterConfirmAndLoginCustomerAsync(
                factory.Services,
                customerClient,
                store.Slug,
                store.Id,
                $"cust-{suffix}@retailflow.test",
                "Audit Customer",
                "Customer-Audit-Passphrase-2026!");

            using var cartResp = await customerClient.PutAsJsonAsync(
                $"/api/stores/{store.Slug}/cart/items",
                new UpsertCartItemCommand(product.Id, 1));
            Assert.Equal(HttpStatusCode.OK, cartResp.StatusCode);

            using var checkoutReq = new HttpRequestMessage(HttpMethod.Post, $"/api/stores/{store.Slug}/checkout")
            {
                Content = JsonContent.Create(new CheckoutCommand(FulfillmentMode.Pickup, null, null))
            };
            checkoutReq.Headers.Add("Idempotency-Key", $"audit-ck-1-{suffix}");
            using var checkoutResp = await customerClient.SendAsync(checkoutReq);
            Assert.Equal(HttpStatusCode.Created, checkoutResp.StatusCode);
            var order1 = await checkoutResp.Content.ReadFromJsonAsync<OrderDto>();
            Assert.NotNull(order1);

            using var confirmResp = await merchantClient.PostAsync(
                $"/api/stores/{store.Slug}/merchant/orders/{order1!.Id}/confirm",
                null);
            Assert.Equal(HttpStatusCode.OK, confirmResp.StatusCode);

            using var cartResp2 = await customerClient.PutAsJsonAsync(
                $"/api/stores/{store.Slug}/cart/items",
                new UpsertCartItemCommand(product.Id, 1));
            Assert.Equal(HttpStatusCode.OK, cartResp2.StatusCode);

            using var checkoutReq2 = new HttpRequestMessage(HttpMethod.Post, $"/api/stores/{store.Slug}/checkout")
            {
                Content = JsonContent.Create(new CheckoutCommand(FulfillmentMode.Pickup, null, null))
            };
            checkoutReq2.Headers.Add("Idempotency-Key", $"audit-ck-2-{suffix}");
            using var checkoutResp2 = await customerClient.SendAsync(checkoutReq2);
            Assert.Equal(HttpStatusCode.Created, checkoutResp2.StatusCode);
            var order2 = await checkoutResp2.Content.ReadFromJsonAsync<OrderDto>();
            Assert.NotNull(order2);

            const string sensitiveReason = "Customer requested private phone callback 0790000000";
            using var rejectResp = await merchantClient.PostAsJsonAsync(
                $"/api/stores/{store.Slug}/merchant/orders/{order2!.Id}/reject",
                new { Reason = sensitiveReason });
            Assert.Equal(HttpStatusCode.OK, rejectResp.StatusCode);

            using var archiveResp = await merchantClient.PostAsync(
                $"/api/stores/{store.Slug}/merchant/products/{product.Id}/archive",
                null);
            Assert.Equal(HttpStatusCode.NoContent, archiveResp.StatusCode);

            var messages = logs.Select(l => l.Message).ToList();
            Assert.Contains(messages, m => m.Contains("Audit: MerchantStoreBrandingUpdated", StringComparison.Ordinal) && m.Contains(store.Id.ToString("D"), StringComparison.Ordinal));
            Assert.Contains(messages, m => m.Contains("Audit: MerchantStoreAddressesUpdated", StringComparison.Ordinal) && m.Contains(store.Id.ToString("D"), StringComparison.Ordinal));
            Assert.Contains(messages, m => m.Contains("Audit: MerchantDeliveryZoneCreated", StringComparison.Ordinal) && m.Contains(zone.Id.ToString("D"), StringComparison.Ordinal));
            Assert.Contains(messages, m => m.Contains("Audit: MerchantDeliveryZoneUpdated", StringComparison.Ordinal) && m.Contains(zone.Id.ToString("D"), StringComparison.Ordinal));
            Assert.Contains(messages, m => m.Contains("Audit: MerchantCategoryCreated", StringComparison.Ordinal) && m.Contains(category.Id.ToString("D"), StringComparison.Ordinal));
            Assert.Contains(messages, m => m.Contains("Audit: MerchantCategoryUpdated", StringComparison.Ordinal) && m.Contains(category.Id.ToString("D"), StringComparison.Ordinal));
            Assert.Contains(messages, m => m.Contains("Audit: MerchantProductCreated", StringComparison.Ordinal) && m.Contains(product.Id.ToString("D"), StringComparison.Ordinal));
            Assert.Contains(messages, m => m.Contains("Audit: MerchantProductUpdated", StringComparison.Ordinal) && m.Contains(product.Id.ToString("D"), StringComparison.Ordinal));
            Assert.Contains(messages, m => m.Contains("Audit: MerchantProductPublished", StringComparison.Ordinal) && m.Contains(product.Id.ToString("D"), StringComparison.Ordinal));
            Assert.Contains(messages, m => m.Contains("Audit: MerchantInventoryUpdated", StringComparison.Ordinal) && m.Contains(product.Id.ToString("D"), StringComparison.Ordinal) && m.Contains("OnHand=25", StringComparison.Ordinal));
            Assert.DoesNotContain(messages, m => m.Contains("Audit: MerchantInventoryUpdated", StringComparison.Ordinal) && m.Contains("OnHand=10", StringComparison.Ordinal));
            Assert.Contains(messages, m => m.Contains("Audit: MerchantOrderConfirmed", StringComparison.Ordinal) && m.Contains(order1.Id.ToString("D"), StringComparison.Ordinal));
            Assert.Contains(messages, m => m.Contains("Audit: MerchantOrderRejected", StringComparison.Ordinal) && m.Contains(order2.Id.ToString("D"), StringComparison.Ordinal));
            Assert.Contains(messages, m => m.Contains("Audit: MerchantProductArchived", StringComparison.Ordinal) && m.Contains(product.Id.ToString("D"), StringComparison.Ordinal));
            Assert.DoesNotContain(messages, m => m.Contains(sensitiveReason, StringComparison.Ordinal));
        }
        finally
        {
            await _fixture.DeleteStoresAsync(store.Id);
        }
    }
}
