using RetailFlow.Api.IntegrationTests.Helpers;
using System.Net;
using System.Net.Http.Json;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using RetailFlow.Application.Identity;
using RetailFlow.Application.Orders;
using RetailFlow.Application.Stores;
using RetailFlow.Domain.Orders;
using RetailFlow.Domain.Stores;
using Xunit;

namespace RetailFlow.Api.IntegrationTests;

public sealed class MerchantCustomersSqlIntegrationTests : IClassFixture<CatalogSqlTestFixture>
{
    private readonly CatalogSqlTestFixture _fixture;

    public MerchantCustomersSqlIntegrationTests(CatalogSqlTestFixture fixture)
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
    public async Task Customers_Directory_Search_Profile_OrderHistory_And_TenantIsolation_On_SqlServer()
    {
        var suffix = Guid.NewGuid().ToString("N")[..8];
        var baseUtc = new DateTimeOffset(2026, 12, 10, 10, 0, 0, TimeSpan.Zero);
        var storeA = Store.Create(Guid.NewGuid(), "Cust Alpha", $"cust-alpha-{suffix}", StoreType.Physical, StoreStatus.Active, baseUtc);
        var storeB = Store.Create(Guid.NewGuid(), "Cust Beta", $"cust-beta-{suffix}", StoreType.Physical, StoreStatus.Active, baseUtc);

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
            using var client = factory.CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = new Uri("https://localhost") });
            client.DefaultRequestHeaders.Add("X-CSRF", "1");

            var merchantEmail = $"cust-owner-{suffix}@retailflow.test";
            const string merchantPass = "MerchantPass-Cust-2026!";
            var cust1Email = $"layla-{suffix}@retailflow.test";
            var cust2Email = $"tariq-{suffix}@retailflow.test";
            var custBEmail = $"other-{suffix}@retailflow.test";
            Guid cust1Id;
            Guid cust2Id;
            Guid custBId;

            await using (var seedScope = factory.Services.CreateAsyncScope())
            {
                var authService = seedScope.ServiceProvider.GetRequiredService<IAuthService>();
                await TestIdentityProvisioner.CreateMerchantOwnerAsync(seedScope.ServiceProvider,
                    storeA.Id,
                    new CreateMerchantUserCommand(merchantEmail, "Alpha Owner", merchantPass),
                    CancellationToken.None);

                var c1 = await authService.RegisterCustomerAsync(
                    storeA.Id,
                    new RegisterCustomerCommand(cust1Email, "Layla Hassan", "CustomerPass!12345"),
                    CancellationToken.None);
                cust1Id = c1!.UserId;

                var c2 = await authService.RegisterCustomerAsync(
                    storeA.Id,
                    new RegisterCustomerCommand(cust2Email, "Tariq Mansour", "CustomerPass!12345"),
                    CancellationToken.None);
                cust2Id = c2!.UserId;

                var cB = await authService.RegisterCustomerAsync(
                    storeB.Id,
                    new RegisterCustomerCommand(custBEmail, "Beta Secret Customer", "CustomerPass!12345"),
                    CancellationToken.None);
                custBId = cB!.UserId;
            }

            await TestAuthRegistrationHelper.ConfirmEmailByAddressAsync(factory.Services, storeA.Id, merchantEmail);
            await TestAuthRegistrationHelper.ConfirmEmailByAddressAsync(factory.Services, storeA.Id, cust1Email);
            await TestAuthRegistrationHelper.ConfirmEmailByAddressAsync(factory.Services, storeA.Id, cust2Email);

            // Seed orders for cust1 (1 Confirmed + 1 Cancelled) and custB (in Store B); cust2 has 0 orders
            await using (var db = _fixture.CreateDbContext())
            {
                await db.Database.ExecuteSqlInterpolatedAsync($"""
                    INSERT INTO dbo.Orders (Id, StoreId, CustomerId, OrderNumber, FulfillmentMode, OrderStatus, FulfillmentStatus, PaymentStatus, CurrencyCode, Subtotal, DeliveryFee, Total, CreatedAtUtc, ReservationExpiresAtUtc, CustomerPhone)
                    VALUES
                      ({Guid.NewGuid()}, {storeA.Id}, {cust1Id}, {"ORD-C1-01"}, {1}, {(int)OrderStatus.Confirmed}, {(int)FulfillmentStatus.Preparing}, {(int)PaymentStatus.Pending}, {"JOD"}, {25m}, {3m}, {28m}, {baseUtc.AddHours(1)}, {baseUtc.AddHours(2)}, {"+962791112222"}),
                      ({Guid.NewGuid()}, {storeA.Id}, {cust1Id}, {"ORD-C1-02"}, {1}, {(int)OrderStatus.Cancelled}, {(int)FulfillmentStatus.Cancelled}, {(int)PaymentStatus.Voided}, {"JOD"}, {10m}, {2m}, {12m}, {baseUtc.AddHours(2)}, {baseUtc.AddHours(3)}, {"+962791112222"}),
                      ({Guid.NewGuid()}, {storeB.Id}, {custBId}, {"ORD-CB-01"}, {1}, {(int)OrderStatus.Completed}, {(int)FulfillmentStatus.Delivered}, {(int)PaymentStatus.Collected}, {"JOD"}, {99m}, {5m}, {104m}, {baseUtc.AddHours(1)}, {baseUtc.AddHours(2)}, {"+962799998888"});
                    """);
            }

            using var loginResp = await client.PostAsJsonAsync(
                $"/api/stores/{storeA.Slug}/merchant/auth/login",
                new LoginCommand(merchantEmail, merchantPass));
            Assert.Equal(HttpStatusCode.OK, loginResp.StatusCode);

            // 1. Directory matches /customers/count (2 registered customers, excludes MerchantOwner & Store B)
            var countResp = await client.GetFromJsonAsync<Dictionary<string, int>>($"/api/stores/{storeA.Slug}/merchant/customers/count");
            var dirResp = await client.GetFromJsonAsync<MerchantPagedCustomersDto>($"/api/stores/{storeA.Slug}/merchant/customers?page=1&pageSize=10");
            Assert.NotNull(countResp);
            Assert.NotNull(dirResp);
            Assert.Equal(2, countResp!["registeredCustomers"]);
            Assert.Equal(2, dirResp!.TotalCount);
            Assert.DoesNotContain(dirResp.Items, c => c.Id == custBId);

            // 2. POST /customers/search by phone (from Order.CustomerPhone) + HasOrders filter
            using var searchResp = await client.PostAsJsonAsync(
                $"/api/stores/{storeA.Slug}/merchant/customers/search",
                new { query = "791112222", hasOrders = true, page = 1, pageSize = 10 });
            Assert.Equal(HttpStatusCode.OK, searchResp.StatusCode);
            var rawJson = await searchResp.Content.ReadAsStringAsync();
            Assert.DoesNotContain("passwordHash", rawJson, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain("securityStamp", rawJson, StringComparison.OrdinalIgnoreCase);
            var searchDto = System.Text.Json.JsonSerializer.Deserialize<MerchantPagedCustomersDto>(
                rawJson,
                new System.Text.Json.JsonSerializerOptions(System.Text.Json.JsonSerializerDefaults.Web));
            Assert.NotNull(searchDto);
            Assert.Single(searchDto!.Items);
            Assert.Equal(cust1Id, searchDto.Items[0].Id);
            Assert.Equal(2, searchDto.Items[0].TotalOrders);
            Assert.Equal(1, searchDto.Items[0].ConfirmedOrCompletedOrders);
            Assert.Equal(28m, searchDto.Items[0].ConfirmedOrderTotal);

            // 3. Filter HasOrders = false -> returns only cust2
            var noOrdersDir = await client.GetFromJsonAsync<MerchantPagedCustomersDto>($"/api/stores/{storeA.Slug}/merchant/customers?hasOrders=false");
            Assert.NotNull(noOrdersDir);
            Assert.Single(noOrdersDir!.Items);
            Assert.Equal(cust2Id, noOrdersDir.Items[0].Id);

            // 4. Profile & Order History for cust1
            var profile = await client.GetFromJsonAsync<MerchantCustomerDto>($"/api/stores/{storeA.Slug}/merchant/customers/{cust1Id}");
            Assert.NotNull(profile);
            Assert.Equal("Layla Hassan", profile!.DisplayName);
            Assert.Equal(28m, profile.ConfirmedOrderTotal);

            var orders = await client.GetFromJsonAsync<PagedOrdersResponse>($"/api/stores/{storeA.Slug}/merchant/customers/{cust1Id}/orders?page=1&pageSize=10");
            Assert.NotNull(orders);
            Assert.Equal(2, orders!.TotalCount);
            Assert.All(orders.Items, o => Assert.Equal(cust1Id, o.CustomerId));

            // 5. Tenant Isolation: Store A cannot read Store B customer profile/orders or Store B directory
            using var crossProfileResp = await client.GetAsync($"/api/stores/{storeA.Slug}/merchant/customers/{custBId}");
            Assert.Equal(HttpStatusCode.NotFound, crossProfileResp.StatusCode);

            using var crossOrdersResp = await client.GetAsync($"/api/stores/{storeA.Slug}/merchant/customers/{custBId}/orders");
            Assert.Equal(HttpStatusCode.NotFound, crossOrdersResp.StatusCode);

            using var crossStoreResp = await client.GetAsync($"/api/stores/{storeB.Slug}/merchant/customers");
            Assert.Equal(HttpStatusCode.Forbidden, crossStoreResp.StatusCode);
        }
        finally
        {
            await _fixture.DeleteStoresAsync(storeA.Id, storeB.Id);
        }
    }
}
