using RetailFlow.Api.IntegrationTests.Helpers;
using System.Net;
using System.Net.Http.Json;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using RetailFlow.Application.Catalog;
using RetailFlow.Application.Common;
using RetailFlow.Application.Identity;
using RetailFlow.Domain.Catalog;
using RetailFlow.Domain.Inventory;
using RetailFlow.Domain.Orders;
using RetailFlow.Domain.Stores;
using RetailFlow.Infrastructure.Catalog;
using Xunit;

namespace RetailFlow.Api.IntegrationTests;

public sealed class MerchantInventoryMovementsSqlIntegrationTests : IClassFixture<CatalogSqlTestFixture>
{
    private readonly CatalogSqlTestFixture _fixture;

    public MerchantInventoryMovementsSqlIntegrationTests(CatalogSqlTestFixture fixture)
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
    public async Task InventoryMovements_Query_Filters_Pagination_TieBreaking_And_TenantIsolation_On_SqlServer()
    {
        var suffix = Guid.NewGuid().ToString("N")[..8];
        var baseUtc = new DateTimeOffset(2026, 12, 10, 10, 0, 0, TimeSpan.Zero);
        var storeA = Store.Create(Guid.NewGuid(), "Inv Alpha", $"inv-alpha-{suffix}", StoreType.Physical, StoreStatus.Active, baseUtc);
        var storeB = Store.Create(Guid.NewGuid(), "Inv Beta", $"inv-beta-{suffix}", StoreType.Physical, StoreStatus.Active, baseUtc);

        var catA = Category.Create(Guid.NewGuid(), storeA.Id, "Cat A", $"inv-cat-a-{suffix}", true, 1);
        var catB = Category.Create(Guid.NewGuid(), storeB.Id, "Cat B", $"inv-cat-b-{suffix}", true, 1);

        var pA1Id = Guid.NewGuid();
        var pA2Id = Guid.NewGuid();
        var pB1Id = Guid.NewGuid();
        var orderAId = Guid.NewGuid();
        var orderBId = Guid.NewGuid();
        var orderItemAId = Guid.NewGuid();
        var orderItemBId = Guid.NewGuid();

        await using (var db = _fixture.CreateDbContext())
        {
            var currency = await db.Currencies.SingleAsync(c => c.Code == "JOD");
            var settingsA = StoreSettings.Create(Guid.NewGuid(), storeA, currency, "Asia/Amman", true, true);
            var settingsB = StoreSettings.Create(Guid.NewGuid(), storeB, currency, "UTC", true, true);

            var pA1 = Product.Create(pA1Id, storeA.Id, catA.Id, "Roast Alpha", 10m, settingsA, currency, ProductStatus.Published, baseUtc, sku: "RST-A1");
            var pA2 = Product.Create(pA2Id, storeA.Id, catA.Id, "Archived Kettle", 25m, settingsA, currency, ProductStatus.Archived, baseUtc, sku: "KTL-A2");
            var pB1 = Product.Create(pB1Id, storeB.Id, catB.Id, "Secret Beta Prod", 30m, settingsB, currency, ProductStatus.Published, baseUtc, sku: "SEC-B1");

            db.Stores.AddRange(storeA, storeB);
            db.StoreSettings.AddRange(settingsA, settingsB);
            db.Categories.AddRange(catA, catB);
            db.Products.AddRange(pA1, pA2, pB1);
            db.InventoryItems.AddRange(
                InventoryItem.Create(Guid.NewGuid(), storeA.Id, pA1Id, 15, 0),
                InventoryItem.Create(Guid.NewGuid(), storeA.Id, pA2Id, 5, 0),
                InventoryItem.Create(Guid.NewGuid(), storeB.Id, pB1Id, 20, 0));
            await db.SaveChangesAsync();

            await db.Database.ExecuteSqlInterpolatedAsync($"""
                INSERT INTO dbo.Orders (Id, StoreId, CustomerId, OrderNumber, FulfillmentMode, OrderStatus, FulfillmentStatus, PaymentStatus, CurrencyCode, Subtotal, DeliveryFee, Total, CreatedAtUtc, ReservationExpiresAtUtc)
                VALUES
                  ({orderAId}, {storeA.Id}, {Guid.NewGuid()}, {"ORD-INV-A1"}, {1}, {(int)OrderStatus.Completed}, {(int)FulfillmentStatus.Delivered}, {(int)PaymentStatus.Collected}, {"JOD"}, {20m}, {2m}, {22m}, {baseUtc.AddDays(1)}, {baseUtc.AddDays(1).AddHours(1)}),
                  ({orderBId}, {storeB.Id}, {Guid.NewGuid()}, {"ORD-INV-B1"}, {1}, {(int)OrderStatus.Completed}, {(int)FulfillmentStatus.Delivered}, {(int)PaymentStatus.Collected}, {"JOD"}, {30m}, {2m}, {32m}, {baseUtc.AddDays(1)}, {baseUtc.AddDays(1).AddHours(1)});

                INSERT INTO dbo.OrderItems (Id, StoreId, OrderId, ProductId, ProductName, UnitPrice, Quantity, LineTotal, InventoryReservationStatus)
                VALUES
                  ({orderItemAId}, {storeA.Id}, {orderAId}, {pA1Id}, {"Roast Alpha"}, {10m}, {2}, {20m}, {(int)InventoryReservationStatus.Committed}),
                  ({orderItemBId}, {storeB.Id}, {orderBId}, {pB1Id}, {"Secret Beta Prod"}, {30m}, {1}, {30m}, {(int)InventoryReservationStatus.Committed});
                """);

            // Seed movements including tied OccurredAtUtc timestamps for deterministic tie-breaking
            var tieTime = baseUtc.AddHours(2);
            db.InventoryAdjustments.AddRange(
                InventoryAdjustment.CreateInitialStock(Guid.Parse("00000000-0000-0000-0000-000000000001"), storeA.Id, pA1Id, 10, null, baseUtc),
                InventoryAdjustment.CreateManualAdjustment(Guid.Parse("00000000-0000-0000-0000-000000000002"), storeA.Id, pA1Id, 7, null, tieTime, "Restocked"),
                InventoryAdjustment.CreateManualAdjustment(Guid.Parse("00000000-0000-0000-0000-000000000003"), storeA.Id, pA2Id, -2, null, tieTime, "Manual trim"),
                InventoryAdjustment.CreateOrderCommitted(Guid.NewGuid(), storeA.Id, pA1Id, orderAId, orderItemAId, 2, null, baseUtc.AddDays(1)),
                InventoryAdjustment.CreateInitialStock(Guid.NewGuid(), storeB.Id, pB1Id, 20, null, baseUtc.AddDays(2)));
            await db.SaveChangesAsync();
        }

        try
        {
            using var factory = CreateFactory();
            using var client = factory.CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = new Uri("https://localhost") });
            client.DefaultRequestHeaders.Add("X-CSRF", "1");

            var merchantEmail = $"inv-owner-{suffix}@retailflow.test";
            const string merchantPass = "MerchantPass-Inv-2026!";
            await using (var seedScope = factory.Services.CreateAsyncScope())
            {
                var authService = seedScope.ServiceProvider.GetRequiredService<IAuthService>();
                await TestIdentityProvisioner.CreateMerchantOwnerAsync(seedScope.ServiceProvider,
                    storeA.Id,
                    new CreateMerchantUserCommand(merchantEmail, "Alpha Inv Owner", merchantPass),
                    CancellationToken.None);
            }
            await TestAuthRegistrationHelper.ConfirmEmailByAddressAsync(factory.Services, storeA.Id, merchantEmail);

            using var loginResp = await client.PostAsJsonAsync(
                $"/api/stores/{storeA.Slug}/merchant/auth/login",
                new LoginCommand(merchantEmail, merchantPass));
            Assert.Equal(HttpStatusCode.OK, loginResp.StatusCode);

            // 1. Store-wide bounded pagination (pageSize=2 across 4 Store A records -> 2 pages, no duplicates)
            var page1 = await client.GetFromJsonAsync<MerchantPagedInventoryMovementsDto>(
                $"/api/stores/{storeA.Slug}/merchant/inventory/movements?page=1&pageSize=2");
            var page2 = await client.GetFromJsonAsync<MerchantPagedInventoryMovementsDto>(
                $"/api/stores/{storeA.Slug}/merchant/inventory/movements?page=2&pageSize=2");

            Assert.NotNull(page1);
            Assert.NotNull(page2);
            Assert.Equal(4, page1!.TotalCount);
            Assert.Equal(2, page1.Items.Count);
            Assert.Equal(2, page2!.Items.Count);
            Assert.Empty(page1.Items.Select(i => i.Id).Intersect(page2.Items.Select(i => i.Id)));

            // Verify tie-breaking order on tieTime: 000...003 before 000...002
            Assert.Equal(InventoryAdjustmentOperationType.OrderCommitted, page1.Items[0].OperationType);
            Assert.Equal("ORD-INV-A1", page1.Items[0].OrderNumber);
            Assert.Equal(-2, page1.Items[0].OnHandDelta);
            Assert.Equal(-2, page1.Items[0].ReservedDelta);

            Assert.Equal(Guid.Parse("00000000-0000-0000-0000-000000000003"), page1.Items[1].Id);
            Assert.True(page1.Items[1].ProductArchived);
            Assert.Equal(Guid.Parse("00000000-0000-0000-0000-000000000002"), page2.Items[0].Id);

            // 2. Filter by ProductId + OperationType
            var filteredOp = await client.GetFromJsonAsync<MerchantPagedInventoryMovementsDto>(
                $"/api/stores/{storeA.Slug}/merchant/inventory/movements?productId={pA1Id}&operationType={(int)InventoryAdjustmentOperationType.ManualIncrease}");
            Assert.NotNull(filteredOp);
            Assert.Equal(1, filteredOp!.TotalCount);
            Assert.Equal(7, filteredOp.Items[0].OnHandDelta);

            // 3. Search by OrderNumber
            var searchOrder = await client.GetFromJsonAsync<MerchantPagedInventoryMovementsDto>(
                $"/api/stores/{storeA.Slug}/merchant/inventory/movements?q=ORD-INV-A1");
            Assert.NotNull(searchOrder);
            Assert.Equal(1, searchOrder!.TotalCount);
            Assert.Equal(orderAId, searchOrder.Items[0].OrderId);

            // 4. Date boundary: [baseUtc, baseUtc.AddHours(3)) -> excludes Day+1 OrderCommitted
            var dateFiltered = await client.GetFromJsonAsync<MerchantPagedInventoryMovementsDto>(
                $"/api/stores/{storeA.Slug}/merchant/inventory/movements?fromUtc={Uri.EscapeDataString(baseUtc.ToString("O"))}&toUtc={Uri.EscapeDataString(baseUtc.AddHours(3).ToString("O"))}");
            Assert.NotNull(dateFiltered);
            Assert.Equal(3, dateFiltered!.TotalCount);

            // 5. Cross-tenant isolation: guessing Store B ProductId or OrderId returns 0; Store B route returns 403
            var crossProd = await client.GetFromJsonAsync<MerchantPagedInventoryMovementsDto>(
                $"/api/stores/{storeA.Slug}/merchant/inventory/movements?productId={pB1Id}");
            Assert.NotNull(crossProd);
            Assert.Equal(0, crossProd!.TotalCount);

            var crossOrder = await client.GetFromJsonAsync<MerchantPagedInventoryMovementsDto>(
                $"/api/stores/{storeA.Slug}/merchant/inventory/movements?orderId={orderBId}");
            Assert.NotNull(crossOrder);
            Assert.Equal(0, crossOrder!.TotalCount);

            using var crossStoreResp = await client.GetAsync($"/api/stores/{storeB.Slug}/merchant/inventory/movements");
            Assert.Equal(HttpStatusCode.Forbidden, crossStoreResp.StatusCode);
        }
        finally
        {
            await _fixture.DeleteStoresAsync(storeA.Id, storeB.Id);
        }
    }
}
