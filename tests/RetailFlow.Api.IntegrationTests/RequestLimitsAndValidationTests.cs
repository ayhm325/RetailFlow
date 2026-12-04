using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;

using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

using RetailFlow.Api.Hosting;
using RetailFlow.Api.Merchant;
using RetailFlow.Api.Orders;
using RetailFlow.Application.Identity;
using RetailFlow.Application.Orders;
using RetailFlow.Domain.Catalog;
using RetailFlow.Domain.Currencies;
using RetailFlow.Domain.Fulfillment;
using RetailFlow.Domain.Identity;
using RetailFlow.Domain.Inventory;
using RetailFlow.Domain.Orders;
using RetailFlow.Domain.Stores;
using RetailFlow.Infrastructure.Identity;

namespace RetailFlow.Api.IntegrationTests;

public sealed class RequestLimitsAndValidationTests : IClassFixture<CatalogSqlTestFixture>
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);
    private static readonly Currency Jod = Currency.Create("JOD", "400", 3);
    private readonly CatalogSqlTestFixture _fixture;

    public RequestLimitsAndValidationTests(CatalogSqlTestFixture fixture)
    {
        _fixture = fixture;
    }

    private sealed class ChunkedJsonContent(byte[] payload) : HttpContent
    {
        protected override Task SerializeToStreamAsync(Stream stream, TransportContext? context)
            => stream.WriteAsync(payload, 0, payload.Length);

        protected override bool TryComputeLength(out long length)
        {
            length = 0;
            return false;
        }
    }

    private static HttpRequestMessage WithCsrf(HttpMethod method, string uri, object body)
    {
        var req = new HttpRequestMessage(method, uri);
        req.Headers.Add("X-CSRF", "1");
        req.Content = JsonContent.Create(body);
        return req;
    }

    private WebApplicationFactory<Program> CreateCustomFactory()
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
            });
    }

    [Fact]
    public async Task ChunkedMissingContentLength_OversizedBody_Returns413PayloadTooLarge()
    {
        var suffix = Guid.NewGuid().ToString("N")[..8];
        var store = Store.Create(Guid.NewGuid(), "Chunked Store", $"chunked-{suffix}", StoreType.OnlineOnly, StoreStatus.Active, DateTimeOffset.UtcNow);
        var settings = StoreSettings.Create(Guid.NewGuid(), store, Jod, "Asia/Amman", true, false);

        await using (var db = _fixture.CreateDbContext())
        {
            db.Stores.Add(store);
            db.StoreSettings.Add(settings);
            await db.SaveChangesAsync();
        }

        try
        {
            using var client = _fixture.CreateHttpsClient();
            var huge = new string('a', (int)ProductHostExtensions.DefaultMaxRequestBodyBytes + 1024);
            var bytes = Encoding.UTF8.GetBytes($"{{\"email\":\"{huge}\"}}");
            using var content = new ChunkedJsonContent(bytes);
            content.Headers.ContentType = new MediaTypeHeaderValue("application/json");
            Assert.Null(content.Headers.ContentLength);

            using var resp = await client.PostAsync($"/api/stores/{store.Slug}/auth/forgot-password", content);
            Assert.Equal(HttpStatusCode.RequestEntityTooLarge, resp.StatusCode);
        }
        finally
        {
            await _fixture.DeleteStoresAsync(store.Id);
        }
    }

    [Fact]
    public async Task OrderCancelAndReject_ReasonOver500Chars_Returns400ValidationProblem()
    {
        var suffix = Guid.NewGuid().ToString("N")[..8];
        var store = Store.Create(Guid.NewGuid(), "Len Store", $"len-{suffix}", StoreType.Physical, StoreStatus.Active, DateTimeOffset.UtcNow);
        var settings = StoreSettings.Create(Guid.NewGuid(), store, Jod, "Asia/Amman", true, true, "Amman Pickup", null);
        var category = Category.Create(Guid.NewGuid(), store.Id, "Cat", "cat", true, 1);
        var product = Product.Create(Guid.NewGuid(), store.Id, category.Id, "Prod", 10.000m, settings, Jod, ProductStatus.Published, DateTimeOffset.UtcNow);
        var inventory = InventoryItem.Create(Guid.NewGuid(), store.Id, product.Id, 10, 0);

        await using (var db = _fixture.CreateDbContext())
        {
            db.Stores.Add(store);
            db.StoreSettings.Add(settings);
            db.Categories.Add(category);
            db.Products.Add(product);
            db.InventoryItems.Add(inventory);
            await db.SaveChangesAsync();
        }

        try
        {
            await using var factory = CreateCustomFactory();
            var adminId = Guid.NewGuid();
            var adminEmail = $"len-admin-{suffix}@retailflow.test";
            const string adminPass = "Len-Platform-Pass-2026!";

            await using (var scope = factory.Services.CreateAsyncScope())
            {
                var scopeAccessor = scope.ServiceProvider.GetRequiredService<IIdentityLookupScopeAccessor>();
                scopeAccessor.SetCurrent(IdentityLookupScope.ForSystemProvisioning());

                var userManager = scope.ServiceProvider.GetRequiredService<UserManager<RetailFlowIdentityUser>>();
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

                var admin = new RetailFlowIdentityUser
                {
                    Id = adminId,
                    UserName = adminId.ToString("N"),
                    Email = adminEmail,
                    DisplayName = "Len Admin",
                    StoreId = null,
                    IsActive = true,
                    EmailConfirmed = true,
                    CreatedAtUtc = DateTimeOffset.UtcNow
                };

                Assert.True((await userManager.CreateAsync(admin, adminPass)).Succeeded);
                Assert.True((await userManager.AddToRoleAsync(admin, IdentityRoleNames.PlatformAdmin)).Succeeded);
            }

            using var adminClient = factory.CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = new Uri("https://localhost") });
            Assert.Equal(HttpStatusCode.OK, (await adminClient.PostAsJsonAsync("/api/platform/auth/login", new LoginCommand(adminEmail, adminPass))).StatusCode);

            var merchantEmail = $"len-merch-{suffix}@retailflow.test";
            const string merchantPass = "Len-Merchant-Pass-2026!";
            using var ownerReq = WithCsrf(HttpMethod.Post, $"/api/platform/stores/{store.Id}/merchant-owner", new CreateMerchantUserCommand(merchantEmail, "Merchant", merchantPass));
            Assert.Equal(HttpStatusCode.Created, (await adminClient.SendAsync(ownerReq)).StatusCode);
            await TestAuthRegistrationHelper.ConfirmEmailByAddressAsync(factory.Services, store.Id, merchantEmail);

            using var custClient = factory.CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = new Uri("https://localhost") });
            await TestAuthRegistrationHelper.RegisterConfirmAndLoginCustomerAsync(
                factory.Services,
                custClient,
                store.Slug,
                store.Id,
                $"len-cust-{suffix}@retailflow.test",
                "Cust",
                "Len-Customer-Pass-2026!");

            using var cartResp = await custClient.GetAsync($"/api/stores/{store.Slug}/cart");
            using var putReq = WithCsrf(HttpMethod.Put, $"/api/stores/{store.Slug}/cart/items", new UpsertCartItemCommand(product.Id, 1));
            putReq.Headers.IfMatch.Add(cartResp.Headers.ETag!);
            using var putResp = await custClient.SendAsync(putReq);
            Assert.Equal(HttpStatusCode.OK, putResp.StatusCode);

            using var checkoutReq = WithCsrf(HttpMethod.Post, $"/api/stores/{store.Slug}/checkout", new CheckoutCommand(FulfillmentMode.Pickup, null, null));
            checkoutReq.Headers.Add("Idempotency-Key", Guid.NewGuid().ToString("N"));
            checkoutReq.Headers.IfMatch.Add(putResp.Headers.ETag!);
            using var checkoutResp = await custClient.SendAsync(checkoutReq);
            Assert.Equal(HttpStatusCode.Created, checkoutResp.StatusCode);
            using var checkoutDoc = await JsonDocument.ParseAsync(await checkoutResp.Content.ReadAsStreamAsync());
            var orderId = checkoutDoc.RootElement.GetProperty("id").GetGuid();

            var over500 = new string('x', 501);

            // Customer cancel > 500 chars -> 400
            using var custCancelReq = WithCsrf(HttpMethod.Post, $"/api/stores/{store.Slug}/orders/{orderId}/cancel", new CustomerOrderEndpoints.CancelOrderRequest(over500));
            using var custCancelResp = await custClient.SendAsync(custCancelReq);
            Assert.Equal(HttpStatusCode.BadRequest, custCancelResp.StatusCode);
            using var custCancelDoc = await JsonDocument.ParseAsync(await custCancelResp.Content.ReadAsStreamAsync());
            Assert.Equal("validation_error", custCancelDoc.RootElement.GetProperty("code").GetString());

            // Merchant reject & cancel > 500 chars -> 400
            using var merchClient = factory.CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = new Uri("https://localhost") });
            Assert.Equal(HttpStatusCode.OK, (await merchClient.PostAsJsonAsync($"/api/stores/{store.Slug}/auth/login", new LoginCommand(merchantEmail, merchantPass))).StatusCode);

            using var merchRejectReq = WithCsrf(HttpMethod.Post, $"/api/stores/{store.Slug}/merchant/orders/{orderId}/reject", new MerchantEndpoints.RejectOrderRequest(over500));
            using var merchRejectResp = await merchClient.SendAsync(merchRejectReq);
            Assert.Equal(HttpStatusCode.BadRequest, merchRejectResp.StatusCode);
            using var merchRejectDoc = await JsonDocument.ParseAsync(await merchRejectResp.Content.ReadAsStreamAsync());
            Assert.Equal("validation_error", merchRejectDoc.RootElement.GetProperty("code").GetString());

            using var merchCancelReq = WithCsrf(HttpMethod.Post, $"/api/stores/{store.Slug}/merchant/orders/{orderId}/cancel", new MerchantEndpoints.CancelMerchantOrderRequest(over500));
            using var merchCancelResp = await merchClient.SendAsync(merchCancelReq);
            Assert.Equal(HttpStatusCode.BadRequest, merchCancelResp.StatusCode);
            using var merchCancelDoc = await JsonDocument.ParseAsync(await merchCancelResp.Content.ReadAsStreamAsync());
            Assert.Equal("validation_error", merchCancelDoc.RootElement.GetProperty("code").GetString());
        }
        finally
        {
            await _fixture.DeleteStoresAsync(store.Id);
        }
    }
}
