using System.Data.Common;
using System.Net;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;

using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;

using RetailFlow.Application.Catalog;
using RetailFlow.Application.Common;
using RetailFlow.Application.Identity;
using RetailFlow.Application.Stores;
using RetailFlow.Domain.Catalog;
using RetailFlow.Domain.Currencies;
using RetailFlow.Domain.Fulfillment;
using RetailFlow.Domain.Identity;
using RetailFlow.Domain.Inventory;
using RetailFlow.Domain.Orders;
using RetailFlow.Domain.Stores;
using RetailFlow.Infrastructure.Catalog;
using RetailFlow.Infrastructure.Identity;
using RetailFlow.Infrastructure.Stores;
using RetailFlow.Infrastructure.Persistence;
using Xunit;

namespace RetailFlow.Api.IntegrationTests;

public sealed class ReportsAndCatalogProductivityTests : IClassFixture<CatalogSqlTestFixture>
{
    private static readonly Currency Jod = Currency.Create("JOD", "400", 3);
    private readonly CatalogSqlTestFixture _fixture;

    public ReportsAndCatalogProductivityTests(CatalogSqlTestFixture fixture)
    {
        _fixture = fixture;
    }

    [Fact]
    public async Task ReportsService_Validates_Ranges_And_Aggregates_ConfirmedSales_Orders_Inventory_With_StoreIsolation()
    {
        var suffix = Guid.NewGuid().ToString("N")[..8];
        var now = new DateTimeOffset(2026, 12, 16, 10, 0, 0, TimeSpan.Zero);
        var storeA = Store.Create(Guid.NewGuid(), "Rpt Alpha", $"rpt-a-{suffix}", StoreType.Physical, StoreStatus.Active, now);
        var storeB = Store.Create(Guid.NewGuid(), "Rpt Beta", $"rpt-b-{suffix}", StoreType.Physical, StoreStatus.Active, now);
        var catA = Category.Create(Guid.NewGuid(), storeA.Id, "Electronics", $"elec-{suffix}", true, 1);
        var catB = Category.Create(Guid.NewGuid(), storeB.Id, "BetaCat", $"bcat-{suffix}", true, 1);

        Guid p1Id;
        await using (var db = _fixture.CreateDbContext())
        {
            var settingsA = StoreSettings.Create(Guid.NewGuid(), storeA, Jod, "Asia/Amman", true, false);
            var settingsB = StoreSettings.Create(Guid.NewGuid(), storeB, Jod, "Asia/Amman", true, false);
            var p1 = Product.Create(Guid.NewGuid(), storeA.Id, catA.Id, "Mouse", 20m, settingsA, Jod, ProductStatus.Published, now, sku: "MSE-1");
            p1Id = p1.Id;
            var pB = Product.Create(Guid.NewGuid(), storeB.Id, catB.Id, "Secret", 500m, settingsB, Jod, ProductStatus.Published, now, sku: "SEC-9");

            var inv1 = InventoryItem.Create(Guid.NewGuid(), storeA.Id, p1.Id, 3, 1); // Avail 2 <= 5 (LowStock)
            var invB = InventoryItem.Create(Guid.NewGuid(), storeB.Id, pB.Id, 10, 0);

            db.Stores.AddRange(storeA, storeB);
            db.StoreSettings.AddRange(settingsA, settingsB);
            db.Categories.AddRange(catA, catB);
            db.Products.AddRange(p1, pB);
            db.InventoryItems.AddRange(inv1, invB);
            await db.SaveChangesAsync();

            var confirmedOrderId = Guid.NewGuid();
            var pendingOrderId = Guid.NewGuid();
            var storeBOrderId = Guid.NewGuid();
            await db.Database.ExecuteSqlInterpolatedAsync($"""
                INSERT INTO dbo.Orders (Id, StoreId, CustomerId, OrderNumber, FulfillmentMode, OrderStatus, FulfillmentStatus, PaymentStatus, CurrencyCode, Subtotal, DeliveryFee, Total, CreatedAtUtc, ReservationExpiresAtUtc, CustomerPhone)
                VALUES
                  ({confirmedOrderId}, {storeA.Id}, {Guid.NewGuid()}, {"RF-RPT-1"}, {1}, {(int)OrderStatus.Confirmed}, {(int)FulfillmentStatus.Unfulfilled}, {(int)PaymentStatus.Pending}, {"JOD"}, {40m}, {5m}, {45m}, {now.AddDays(-1)}, {now.AddHours(1)}, {"+962790000001"}),
                  ({pendingOrderId}, {storeA.Id}, {Guid.NewGuid()}, {"RF-RPT-2"}, {2}, {(int)OrderStatus.Pending}, {(int)FulfillmentStatus.Unfulfilled}, {(int)PaymentStatus.Pending}, {"JOD"}, {20m}, {0m}, {20m}, {now.AddDays(-1)}, {now.AddHours(1)}, {"+962790000002"}),
                  ({storeBOrderId}, {storeB.Id}, {Guid.NewGuid()}, {"RF-RPT-B1"}, {2}, {(int)OrderStatus.Confirmed}, {(int)FulfillmentStatus.Unfulfilled}, {(int)PaymentStatus.Pending}, {"JOD"}, {500m}, {0m}, {500m}, {now.AddDays(-1)}, {now.AddHours(1)}, {"+962799999999"});

                INSERT INTO dbo.OrderItems (Id, StoreId, OrderId, ProductId, ProductName, UnitPrice, Quantity, LineTotal, InventoryReservationStatus)
                VALUES
                  ({Guid.NewGuid()}, {storeA.Id}, {confirmedOrderId}, {p1.Id}, {"Mouse"}, {20m}, {2}, {40m}, {(int)InventoryReservationStatus.Active}),
                  ({Guid.NewGuid()}, {storeA.Id}, {pendingOrderId}, {p1.Id}, {"Mouse"}, {20m}, {1}, {20m}, {(int)InventoryReservationStatus.Active}),
                  ({Guid.NewGuid()}, {storeB.Id}, {storeBOrderId}, {pB.Id}, {"Secret"}, {500m}, {1}, {500m}, {(int)InventoryReservationStatus.Active});
                """);
        }

        try
        {
            await using var db = _fixture.CreateDbContext();
            var timeProvider = new FixedTimeProvider(now);
            var svc = new MerchantReportsService(db, timeProvider);

            // 1. Validation checks
            await Assert.ThrowsAsync<ArgumentException>(() =>
                svc.GetSalesReportAsync(storeA.Id, new MerchantReportQuery("yearly")));
            await Assert.ThrowsAsync<ArgumentException>(() =>
                svc.GetSalesReportAsync(storeA.Id, new MerchantReportQuery("custom", "2025-01-01", "2026-12-16")));

            // 2. Sales report: excludes pending order & excludes delivery fee (20 * 2 = 40), isolates storeB
            var sales = await svc.GetSalesReportAsync(storeA.Id, new MerchantReportQuery("last7", Compare: "previous"));
            Assert.Equal(40m, sales.ConfirmedProductSales);
            Assert.Equal(1, sales.ConfirmedOrders);
            Assert.Equal(2, sales.UnitsSold);
            Assert.Equal(40m, sales.AverageOrderValue);
            Assert.Single(sales.ByCategory);
            Assert.Equal("Electronics", sales.ByCategory[0].CategoryName);
            Assert.Single(sales.TopProducts);
            Assert.Equal(p1Id, sales.TopProducts[0].ProductId);

            // 3. Orders report: separates confirmed unpaid COD (40+5=45) from pending (20) and collected (0)
            var orders = await svc.GetOrdersReportAsync(storeA.Id, new MerchantReportQuery("last7"));
            Assert.Equal(2, orders.TotalOrders);
            Assert.Equal(0m, orders.CodCollectedAmount);
            Assert.Equal(45m, orders.ConfirmedUnpaidCodExposure);
            Assert.Equal(20m, orders.PendingAwaitingCodAmount);

            // 4. Inventory report: sees LowStock product Mouse (OnHand=3, Reserved=1, Avail=2)
            var inv = await svc.GetInventoryReportAsync(storeA.Id, new MerchantReportQuery("last7"));
            Assert.Equal(1, inv.Snapshot.LowStockCount);
            Assert.Single(inv.AttentionProducts);
            Assert.Equal(p1Id, inv.AttentionProducts[0].ProductId);
        }
        finally
        {
            await CleanupAsync([storeA.Id, storeB.Id], []);
        }
    }

    [Fact]
    public async Task InventoryReport_Aggregates_AllProducts_In_SQL_And_Limits_AttentionRows_To25()
    {
        var suffix = Guid.NewGuid().ToString("N")[..8];
        var now = new DateTimeOffset(2026, 12, 18, 10, 0, 0, TimeSpan.Zero);
        var store = Store.Create(Guid.NewGuid(), "Inventory Aggregate", $"inv-agg-{suffix}", StoreType.Physical, StoreStatus.Active, now);
        var category = Category.Create(Guid.NewGuid(), store.Id, "Aggregate Category", $"inv-agg-cat-{suffix}", true, 1);
        Product[] products;
        var specifications = new List<(ProductStatus Status, int OnHand, int Reserved, string Name)>();
        for (var i = 1; i <= 15; i++)
            specifications.Add((ProductStatus.Published, 0, 0, $"Published Out {i:D2}"));
        for (var i = 1; i <= 15; i++)
            specifications.Add((ProductStatus.Published, 3, 1, $"Published Low {i:D2}"));
        specifications.Add((ProductStatus.Published, 10, 1, "Published Healthy"));
        specifications.Add((ProductStatus.Draft, 3, 1, "Draft Low"));
        specifications.Add((ProductStatus.Archived, 0, 0, "Archived Out"));

        await using (var seedDb = _fixture.CreateDbContext())
        {
            var settings = StoreSettings.Create(Guid.NewGuid(), store, Jod, "Asia/Amman", true, false);
            products = specifications.Select((specification, index) =>
                Product.Create(
                    Guid.NewGuid(),
                    store.Id,
                    category.Id,
                    specification.Name,
                    10m,
                    settings,
                    Jod,
                    specification.Status,
                    now,
                    sku: $"RPT-INV-{suffix}-{index:D2}")).ToArray();

            seedDb.Stores.Add(store);
            seedDb.StoreSettings.Add(settings);
            seedDb.Categories.Add(category);
            seedDb.Products.AddRange(products);
            seedDb.InventoryItems.AddRange(products.Select((product, index) =>
                InventoryItem.Create(
                    Guid.NewGuid(),
                    store.Id,
                    product.Id,
                    specifications[index].OnHand,
                    specifications[index].Reserved)));
            await seedDb.SaveChangesAsync();
        }

        try
        {
            var counter = new ProductSelectCommandCounter();
            var options = new DbContextOptionsBuilder<RetailFlowDbContext>()
                .UseSqlServer(_fixture.ConnectionString)
                .AddInterceptors(counter)
                .Options;

            await using var measuredDb = new RetailFlowDbContext(options);
            var service = new MerchantReportsService(measuredDb, new FixedTimeProvider(now));
            var report = await service.GetInventoryReportAsync(store.Id, new MerchantReportQuery("last7"), CancellationToken.None);

            Assert.Equal(33, report.Snapshot.TotalProducts);
            Assert.Equal(31, report.Snapshot.PublishedProducts);
            Assert.Equal(1, report.Snapshot.DraftProducts);
            Assert.Equal(1, report.Snapshot.ArchivedProducts);
            Assert.Equal(15, report.Snapshot.OutOfStockCount);
            Assert.Equal(16, report.Snapshot.LowStockCount);
            Assert.Equal(58, report.Snapshot.TotalOnHandUnits);
            // Snapshot totals include reserved units across Published, Draft, and Archived
            // products: 15 + 1 + 1 = 17. Draft inventory remains part of the physical stock total.
            Assert.Equal(17, report.Snapshot.TotalReservedUnits);
            Assert.Equal(41, report.Snapshot.TotalAvailableUnits);
            Assert.Equal(15, report.Snapshot.PublishedOutOfStockCount);
            Assert.Equal(15, report.Snapshot.PublishedLowStockCount);
            Assert.Equal(1, report.Snapshot.PublishedHealthyCount);

            Assert.Equal(25, report.AttentionProducts.Count);
            Assert.All(report.AttentionProducts.Take(15), product => Assert.Equal(0, product.Available));
            Assert.All(report.AttentionProducts.Skip(15), product => Assert.Equal(2, product.Available));
            Assert.Equal(2, counter.ProductSelectCommands);
        }
        finally
        {
            await CleanupAsync([store.Id], []);
        }
    }

    [Fact]
    public async Task CatalogProductivity_BulkState_Handles_PartialSuccess_And_CsvExport_Sanitizes_Formulas()
    {
        var suffix = Guid.NewGuid().ToString("N")[..8];
        var now = DateTimeOffset.UtcNow;
        var storeA = Store.Create(Guid.NewGuid(), "CatProd A", $"catp-a-{suffix}", StoreType.OnlineOnly, StoreStatus.Active, now);
        var storeB = Store.Create(Guid.NewGuid(), "CatProd B", $"catp-b-{suffix}", StoreType.OnlineOnly, StoreStatus.Active, now);
        var catA = Category.Create(Guid.NewGuid(), storeA.Id, "CatA", $"ca-{suffix}", true, 1);
        var catB = Category.Create(Guid.NewGuid(), storeB.Id, "CatB", $"cb-{suffix}", true, 1);

        Product pDraft;
        Product pStale;
        Product pOtherStore;
        await using (var db = _fixture.CreateDbContext())
        {
            var sA = StoreSettings.Create(Guid.NewGuid(), storeA, Jod, "Asia/Amman", true, false);
            var sB = StoreSettings.Create(Guid.NewGuid(), storeB, Jod, "Asia/Amman", true, false);
            pDraft = Product.Create(Guid.NewGuid(), storeA.Id, catA.Id, "=CMD() Formula", 12m, sA, Jod, ProductStatus.Draft, now, sku: "SKU-1");
            pStale = Product.Create(Guid.NewGuid(), storeA.Id, catA.Id, "Normal Item", 18m, sA, Jod, ProductStatus.Draft, now, sku: "SKU-2");
            pOtherStore = Product.Create(Guid.NewGuid(), storeB.Id, catB.Id, "StoreB Secret", 99m, sB, Jod, ProductStatus.Draft, now, sku: "SKU-B");

            db.Stores.AddRange(storeA, storeB);
            db.StoreSettings.AddRange(sA, sB);
            db.Categories.AddRange(catA, catB);
            db.Products.AddRange(pDraft, pStale, pOtherStore);
            db.InventoryItems.AddRange(
                InventoryItem.Create(Guid.NewGuid(), storeA.Id, pDraft.Id, 5, 0),
                InventoryItem.Create(Guid.NewGuid(), storeA.Id, pStale.Id, 5, 0),
                InventoryItem.Create(Guid.NewGuid(), storeB.Id, pOtherStore.Id, 5, 0));
            await db.SaveChangesAsync();
        }

        try
        {
            var counter = new ProductSelectCommandCounter();
            var options = new DbContextOptionsBuilder<RetailFlowDbContext>()
                .UseSqlServer(_fixture.ConnectionString)
                .AddInterceptors(counter)
                .Options;
            await using var db = new RetailFlowDbContext(options);
            var svc = new MerchantCatalogService(db);

            // 1. Bulk Publish: pDraft succeeds, pStale has bad ExpectedVersion -> Conflict412, pOtherStore -> NotFound.
            // The entire 3-item batch must be read with one tenant-scoped SQL SELECT.
            var bulkRes = await svc.BulkUpdateProductStateAsync(
                storeA.Id,
                new BulkCatalogStateCommand(
                    BulkCatalogStateTarget.Publish,
                    [
                        new BulkCatalogProductItemCommand(pDraft.Id, Convert.ToBase64String(pDraft.RowVersion)),
                        new BulkCatalogProductItemCommand(pDraft.Id, Convert.ToBase64String(pDraft.RowVersion)),
                        new BulkCatalogProductItemCommand(pStale.Id, "stale-etag"),
                        new BulkCatalogProductItemCommand(pOtherStore.Id, Convert.ToBase64String(pOtherStore.RowVersion))
                    ]),
                CancellationToken.None);

            Assert.Equal(1, bulkRes.SucceededCount);
            Assert.Equal(3, bulkRes.FailedCount);
            Assert.Equal(BulkCatalogItemOutcomeStatus.Succeeded, bulkRes.Results[0].Status);
            Assert.Equal(BulkCatalogItemOutcomeStatus.Conflict412, bulkRes.Results[1].Status);
            Assert.Equal(BulkCatalogItemOutcomeStatus.Conflict412, bulkRes.Results[2].Status);
            Assert.Equal(BulkCatalogItemOutcomeStatus.NotFound, bulkRes.Results[3].Status);
            Assert.Equal(1, counter.ProductSelectCommands);

            // 2. CSV Export: UTF-8 BOM + OWASP formula neutralization + tenant isolation
            var csvBytes = await svc.ExportProductsCsvAsync(storeA.Id, new MerchantProductFilter(), CancellationToken.None);
            Assert.True(csvBytes.Length > 3);
            Assert.Equal(0xEF, csvBytes[0]);
            Assert.Equal(0xBB, csvBytes[1]);
            Assert.Equal(0xBF, csvBytes[2]);

            var csvText = Encoding.UTF8.GetString(csvBytes, 3, csvBytes.Length - 3);
            Assert.Contains("\"'=CMD() Formula\"", csvText);
            Assert.Contains("Normal Item", csvText);
            Assert.DoesNotContain("StoreB Secret", csvText);
        }
        finally
        {
            await CleanupAsync([storeA.Id, storeB.Id], []);
        }
    }

    [Fact]
    public async Task Api_Endpoints_Enforce_Auth_TenantIsolation_And_Validation()
    {
        await using var factory = CreateFactory();
        var storeA = await SeedStoreAsync("RptApi A", $"rapi-a-{Guid.NewGuid():N}"[..16]);
        var storeB = await SeedStoreAsync("RptApi B", $"rapi-b-{Guid.NewGuid():N}"[..16]);
        const string password = "StrongPassword123!@#";
        var (ownerId, ownerEmail) = await SeedUserAsync(factory, storeA.Id, IdentityRoleNames.MerchantOwner, password);

        try
        {
            using var anon = CreateHostClient(factory);
            Assert.Equal(HttpStatusCode.Unauthorized, (await anon.GetAsync($"/api/stores/{storeA.Slug}/merchant/reports/sales")).StatusCode);

            using var owner = CreateHostClient(factory);
            await SignInAsync(owner, storeA.Slug, ownerEmail, password);

            // Cross-store 403
            Assert.Equal(HttpStatusCode.Forbidden, (await owner.GetAsync($"/api/stores/{storeB.Slug}/merchant/reports/sales")).StatusCode);

            // Invalid preset 400
            Assert.Equal(HttpStatusCode.BadRequest, (await owner.GetAsync($"/api/stores/{storeA.Slug}/merchant/reports/sales?preset=invalid")).StatusCode);

            // Valid endpoints 200
            Assert.Equal(HttpStatusCode.OK, (await owner.GetAsync($"/api/stores/{storeA.Slug}/merchant/reports/sales?preset=last30")).StatusCode);
            Assert.Equal(HttpStatusCode.OK, (await owner.GetAsync($"/api/stores/{storeA.Slug}/merchant/reports/orders?preset=last30")).StatusCode);
            Assert.Equal(HttpStatusCode.OK, (await owner.GetAsync($"/api/stores/{storeA.Slug}/merchant/reports/inventory?preset=last30")).StatusCode);
        }
        finally
        {
            await CleanupAsync([storeA.Id, storeB.Id], [ownerId]);
        }
    }

    private sealed class ProductSelectCommandCounter : DbCommandInterceptor
    {
        public int ProductSelectCommands { get; private set; }

        public override ValueTask<InterceptionResult<DbDataReader>> ReaderExecutingAsync(
            DbCommand command,
            CommandEventData eventData,
            InterceptionResult<DbDataReader> result,
            CancellationToken cancellationToken = default)
        {
            var commandText = command.CommandText.TrimStart();
            if (commandText.StartsWith("SELECT", StringComparison.OrdinalIgnoreCase)
                && commandText.Contains("[Products]", StringComparison.OrdinalIgnoreCase))
            {
                ProductSelectCommands++;
            }

            return base.ReaderExecutingAsync(command, eventData, result, cancellationToken);
        }
    }

    private sealed class FixedTimeProvider(DateTimeOffset fixedUtc) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => fixedUtc;
    }

    private WebApplicationFactory<Program> CreateFactory()
    {
        return new WebApplicationFactory<Program>()
            .WithWebHostBuilder(builder =>
            {
                builder.UseEnvironment(Environments.Development);
                builder.ConfigureAppConfiguration((_, config) =>
                {
                    var values = new Dictionary<string, string?>
                    {
                        ["AllowedHosts"] = "retail.example.com",
                        ["RETAILFLOW_CONNECTION"] = _fixture.ConnectionString,
                        ["ConnectionStrings:RetailFlow"] = _fixture.ConnectionString,
                        ["Email:RequireConfiguredInProduction"] = "false",
                        ["PlatformSecurity:RequireAdminMfa"] = "false",
                        ["PlatformSecurity:RequireMerchantMfa"] = "false",
                        ["RateLimiting:PermitLimit"] = "5000",
                        ["RateLimiting:AuthPermitLimit"] = "5000"
                    };
                    TestDataProtectionCertHelper.ApplyTestCertificate(values);
                    TestRedisConfigurationHelper.ApplyTestRedisConfig(values);
                    config.AddInMemoryCollection(values);
                });
                TestRedisConfigurationHelper.UseInMemoryRateLimiterForTestOnly(builder);
            });
    }

    private static HttpClient CreateHostClient(WebApplicationFactory<Program> factory) =>
        factory.CreateClient(new WebApplicationFactoryClientOptions
        {
            BaseAddress = new Uri("https://retail.example.com"),
            AllowAutoRedirect = false,
            HandleCookies = true
        });

    private async Task<Store> SeedStoreAsync(string name, string slug)
    {
        var store = Store.Create(Guid.NewGuid(), name, slug, StoreType.OnlineOnly, StoreStatus.Active, DateTimeOffset.UtcNow);
        var settings = StoreSettings.Create(Guid.NewGuid(), store, Jod, "Asia/Amman", true, false);
        await using var db = _fixture.CreateDbContext();
        db.Stores.Add(store);
        db.StoreSettings.Add(settings);
        await db.SaveChangesAsync();
        return store;
    }

    private async Task<(Guid UserId, string Email)> SeedUserAsync(
        WebApplicationFactory<Program> factory,
        Guid storeId,
        string roleName,
        string password)
    {
        var userId = Guid.NewGuid();
        var email = $"{roleName.ToLowerInvariant()}-{userId:N}@retailflow.test";

        await using var scope = factory.Services.CreateAsyncScope();
        var scopeAccessor = scope.ServiceProvider.GetRequiredService<IIdentityLookupScopeAccessor>();
        scopeAccessor.SetCurrent(IdentityLookupScope.ForStore(storeId));

        var userManager = scope.ServiceProvider.GetRequiredService<UserManager<RetailFlowIdentityUser>>();
        var roleManager = scope.ServiceProvider.GetRequiredService<RoleManager<RetailFlowIdentityRole>>();

        if (!await roleManager.RoleExistsAsync(roleName))
        {
            await roleManager.CreateAsync(new RetailFlowIdentityRole
            {
                Id = RetailFlowIdentityRole.MerchantOwnerRoleId,
                Name = roleName,
                NormalizedName = roleName.ToUpperInvariant()
            });
        }

        var user = new RetailFlowIdentityUser
        {
            Id = userId,
            UserName = userId.ToString("N"),
            Email = email,
            DisplayName = $"{roleName} User",
            StoreId = storeId,
            IdentityCategory = roleName == IdentityRoleNames.MerchantOwner
                ? IdentityCategory.StoreManager
                : IdentityCategory.Customer,
            IsActive = true,
            EmailConfirmed = true,
            CreatedAtUtc = DateTimeOffset.UtcNow
        };

        Assert.True((await userManager.CreateAsync(user, password)).Succeeded);
        Assert.True((await userManager.AddToRoleAsync(user, roleName)).Succeeded);
        if (roleName == IdentityRoleNames.MerchantOwner)
        {
            await using var seedDb = _fixture.CreateDbContext();
            await TestMembershipSeedHelper.EnsureOwnerMembershipAsync(seedDb, storeId, userId);
        }
        return (userId, email);
    }

    private static async Task SignInAsync(HttpClient client, string storeSlug, string email, string password)
    {
        using var loginReq = new HttpRequestMessage(HttpMethod.Post, $"/api/stores/{storeSlug}/merchant/auth/login");
        loginReq.Headers.Add("X-CSRF", "1");
        loginReq.Content = JsonContent.Create(new { email, password });
        var loginRes = await client.SendAsync(loginReq);
        Assert.Equal(HttpStatusCode.OK, loginRes.StatusCode);
    }

    private async Task CleanupAsync(Guid[] storeIds, Guid[] userIds)
    {
        await _fixture.DeleteUsersAsync(userIds);
        await _fixture.DeleteStoresAsync(storeIds);
    }
}
