using RetailFlow.Api.IntegrationTests.Helpers;
using System.Data.Common;
using Microsoft.Data.SqlClient;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using RetailFlow.Application.Catalog;
using RetailFlow.Application.Common;
using RetailFlow.Application.Orders;
using RetailFlow.Application.Stores;
using RetailFlow.Domain.Catalog;
using RetailFlow.Domain.Currencies;
using RetailFlow.Domain.Inventory;
using RetailFlow.Domain.Orders;
using RetailFlow.Domain.Stores;
using RetailFlow.Infrastructure.Catalog;
using RetailFlow.Infrastructure.Orders;
using RetailFlow.Infrastructure.Persistence;
using RetailFlow.Infrastructure.Stores;

namespace RetailFlow.Api.IntegrationTests;

public sealed class MerchantOverviewSqlIntegrationTests : IClassFixture<CatalogSqlTestFixture>
{
    private const string PreviousMigration = "20261213133721_AddStoreBadgePolicy";
    private const string TargetMigration = "20261214224634_AddInventoryLedgerAndLowStockThreshold";

    private readonly CatalogSqlTestFixture _fixture;

    public MerchantOverviewSqlIntegrationTests(CatalogSqlTestFixture fixture)
    {
        _fixture = fixture;
    }

    private static RetailFlowDbContext CreateDbContext(string connectionString)
    {
        var options = new DbContextOptionsBuilder<RetailFlowDbContext>()
            .UseSqlServer(connectionString)
            .Options;
        return new RetailFlowDbContext(options);
    }

    [Fact]
    public async Task Migration_Scenarios_ABCD_Up_NullLedger_Rollback_And_Refusal_On_SqlServer()
    {
        await using var tempDb = await MigratedSqlTestDatabaseTemplate.CreateRestoredOrEmptyAsync();
        await using var db = CreateDbContext(tempDb.TargetConnectionString);
        var migrator = db.GetService<IMigrator>();

        // Scenario A: Migrate up to PreviousMigration, seed legacy WriteOffDamaged row, then upgrade
        await migrator.MigrateAsync(PreviousMigration);

        var storeId = Guid.NewGuid();
        var catId = Guid.NewGuid();
        var prodId = Guid.NewGuid();
        var orderId = Guid.NewGuid();
        var itemId = Guid.NewGuid();
        var actorId = Guid.NewGuid();
        var adjId = Guid.NewGuid();
        var t0 = new DateTimeOffset(2026, 12, 10, 10, 0, 0, TimeSpan.Zero);

        await using (var conn = new SqlConnection(tempDb.TargetConnectionString))
        {
            await conn.OpenAsync();
            await using var cmd = conn.CreateCommand();
            cmd.CommandText = """
                IF NOT EXISTS (SELECT 1 FROM dbo.Currencies WHERE Code = 'JOD')
                    INSERT INTO dbo.Currencies (Code, NumericCode, MinorUnit, IsActive) VALUES ('JOD', '400', 3, 1);

                INSERT INTO dbo.Stores (Id, Name, Slug, StoreType, Status, CreatedAtUtc)
                VALUES (@StoreId, N'Mig Shop', @Slug, 1, 2, @T0);

                INSERT INTO dbo.StoreSettings (Id, StoreId, CurrencyCode, TimeZoneId, DeliveryEnabled, PickupEnabled)
                VALUES (@SettingsId, @StoreId, 'JOD', N'Asia/Amman', 1, 1);

                INSERT INTO dbo.Categories (Id, StoreId, Name, Slug, IsActive, SortOrder)
                VALUES (@CatId, @StoreId, N'Cat', N'cat', 1, 1);

                INSERT INTO dbo.Products (Id, StoreId, CategoryId, Name, Price, Status, CreatedAtUtc)
                VALUES (@ProdId, @StoreId, @CatId, N'Item', 10.0000, 2, @T0);

                INSERT INTO dbo.InventoryItems (Id, StoreId, ProductId, OnHand, Reserved)
                VALUES (@InvId, @StoreId, @ProdId, 10, 0);

                INSERT INTO dbo.Orders (Id, StoreId, CustomerId, OrderNumber, FulfillmentMode, OrderStatus, FulfillmentStatus, PaymentStatus, CurrencyCode, Subtotal, DeliveryFee, Total, CreatedAtUtc, ReservationExpiresAtUtc)
                VALUES (@OrderId, @StoreId, @ActorId, N'ORD-MIG-01', 1, 2, 7, 1, 'JOD', 20.0000, 2.0000, 22.0000, @T0, @T0);

                INSERT INTO dbo.OrderItems (Id, StoreId, OrderId, ProductId, ProductName, UnitPrice, Quantity, LineTotal, InventoryReservationStatus)
                VALUES (@ItemId, @StoreId, @OrderId, @ProdId, N'Item', 10.0000, 2, 20.0000, 5);

                INSERT INTO dbo.InventoryAdjustments (Id, StoreId, ProductId, OrderId, OrderItemId, OperationType, OnHandDelta, ReservedDelta, ActorUserId, OccurredAtUtc, Note)
                VALUES (@AdjId, @StoreId, @ProdId, @OrderId, @ItemId, 1, -2, -2, @ActorId, @T0, N'Legacy write-off');
                """;
            cmd.Parameters.AddWithValue("@StoreId", storeId);
            cmd.Parameters.AddWithValue("@Slug", $"mig-{storeId.ToString("N")[..8]}");
            cmd.Parameters.AddWithValue("@SettingsId", Guid.NewGuid());
            cmd.Parameters.AddWithValue("@CatId", catId);
            cmd.Parameters.AddWithValue("@ProdId", prodId);
            cmd.Parameters.AddWithValue("@InvId", Guid.NewGuid());
            cmd.Parameters.AddWithValue("@OrderId", orderId);
            cmd.Parameters.AddWithValue("@ItemId", itemId);
            cmd.Parameters.AddWithValue("@ActorId", actorId);
            cmd.Parameters.AddWithValue("@AdjId", adjId);
            cmd.Parameters.AddWithValue("@T0", t0);
            await cmd.ExecuteNonQueryAsync();
        }

        // Upgrade to TargetMigration
        await migrator.MigrateAsync(TargetMigration);

        var applied = (await db.Database.GetAppliedMigrationsAsync()).ToList();
        Assert.Contains(TargetMigration, applied);
        Assert.False(db.Database.HasPendingModelChanges());

        var threshold = await db.StoreSettings.AsNoTracking()
            .Where(s => s.StoreId == storeId)
            .Select(s => s.LowStockThreshold)
            .SingleAsync();
        Assert.Equal(5, threshold);

        var legacyCount = await db.InventoryAdjustments.CountAsync(a => a.Id == adjId);
        Assert.Equal(1, legacyCount);

        // Scenario C: Rollback succeeds when only legacy WriteOff rows exist, then re-apply Up()
        await migrator.MigrateAsync(PreviousMigration);
        var afterDown = (await db.Database.GetAppliedMigrationsAsync()).ToList();
        Assert.DoesNotContain(TargetMigration, afterDown);

        await migrator.MigrateAsync(TargetMigration);
        Assert.Contains(TargetMigration, await db.Database.GetAppliedMigrationsAsync());

        // Scenario B: Insert InitialStock (NULL OrderId/OrderItemId) and verify SQL check constraints reject partial refs
        await using (var conn = new SqlConnection(tempDb.TargetConnectionString))
        {
            await conn.OpenAsync();

            // Valid NULL-reference InitialStock
            await using (var okCmd = conn.CreateCommand())
            {
                okCmd.CommandText = """
                    INSERT INTO dbo.InventoryAdjustments (Id, StoreId, ProductId, OrderId, OrderItemId, OperationType, OnHandDelta, ReservedDelta, ActorUserId, OccurredAtUtc)
                    VALUES (@Id, @StoreId, @ProdId, NULL, NULL, 3, 10, 0, @ActorId, @T0);
                    """;
                okCmd.Parameters.AddWithValue("@Id", Guid.NewGuid());
                okCmd.Parameters.AddWithValue("@StoreId", storeId);
                okCmd.Parameters.AddWithValue("@ProdId", prodId);
                okCmd.Parameters.AddWithValue("@ActorId", actorId);
                okCmd.Parameters.AddWithValue("@T0", t0);
                await okCmd.ExecuteNonQueryAsync();
            }

            // Invalid partial reference (OrderId set, OrderItemId NULL) -> rejected by CK_InventoryAdjustments_OrderReference_ByOperationType
            await using (var partialCmd = conn.CreateCommand())
            {
                partialCmd.CommandText = """
                    INSERT INTO dbo.InventoryAdjustments (Id, StoreId, ProductId, OrderId, OrderItemId, OperationType, OnHandDelta, ReservedDelta, ActorUserId, OccurredAtUtc)
                    VALUES (@Id, @StoreId, @ProdId, @OrderId, NULL, 6, -1, -1, @ActorId, @T0);
                    """;
                partialCmd.Parameters.AddWithValue("@Id", Guid.NewGuid());
                partialCmd.Parameters.AddWithValue("@StoreId", storeId);
                partialCmd.Parameters.AddWithValue("@ProdId", prodId);
                partialCmd.Parameters.AddWithValue("@OrderId", orderId);
                partialCmd.Parameters.AddWithValue("@ActorId", actorId);
                partialCmd.Parameters.AddWithValue("@T0", t0);
                await Assert.ThrowsAsync<SqlException>(() => partialCmd.ExecuteNonQueryAsync());
            }
        }

        // Scenario D: Down() must REFUSE rollback with THROW 51000 when NULL/non-order rows exist, without data loss
        var downEx = await Assert.ThrowsAsync<SqlException>(() => migrator.MigrateAsync(PreviousMigration));
        Assert.Equal(51000, downEx.Number);
        Assert.Equal(2, await db.InventoryAdjustments.CountAsync(a => a.StoreId == storeId));
    }

    [Fact]
    public async Task Sql_Constraints_Enforce_Tenant_Isolation_And_OrderItem_Integrity_On_InventoryAdjustments()
    {
        await using var db = _fixture.CreateDbContext();
        var now = new DateTimeOffset(2026, 12, 14, 12, 0, 0, TimeSpan.Zero);

        var (storeA, catA, prodA) = await SeedStoreAndProductAsync(db, "JOD", now, initialOnHand: 20);
        var (storeB, _, prodB) = await SeedStoreAndProductAsync(db, "JOD", now, initialOnHand: 20);

        var orderA1 = await SeedOrderAsync(db, storeA, prodA, "ORD-A1", OrderStatus.Confirmed, FulfillmentStatus.Delivered, PaymentStatus.Pending, 2, 10m, 2m, now);
        var orderB1 = await SeedOrderAsync(db, storeB, prodB, "ORD-B1", OrderStatus.Confirmed, FulfillmentStatus.Delivered, PaymentStatus.Pending, 1, 10m, 2m, now);

        var itemA1 = await db.OrderItems.Where(i => i.OrderId == orderA1).Select(i => i.Id).SingleAsync();
        var itemB1 = await db.OrderItems.Where(i => i.OrderId == orderB1).Select(i => i.Id).SingleAsync();

        // Cross-store OrderId rejected by FK_InventoryAdjustments_Orders_StoreId_OrderId
        await using var conn = new SqlConnection(_fixture.ConnectionString);
        await conn.OpenAsync();
        await using var crossStoreCmd = conn.CreateCommand();
        crossStoreCmd.CommandText = """
            INSERT INTO dbo.InventoryAdjustments (Id, StoreId, ProductId, OrderId, OrderItemId, OperationType, OnHandDelta, ReservedDelta, ActorUserId, OccurredAtUtc)
            VALUES (@Id, @StoreA, @ProdA, @OrderB, @ItemB, 6, -1, -1, @ActorId, @Now);
            """;
        crossStoreCmd.Parameters.AddWithValue("@Id", Guid.NewGuid());
        crossStoreCmd.Parameters.AddWithValue("@StoreA", storeA);
        crossStoreCmd.Parameters.AddWithValue("@ProdA", prodA);
        crossStoreCmd.Parameters.AddWithValue("@OrderB", orderB1);
        crossStoreCmd.Parameters.AddWithValue("@ItemB", itemB1);
        crossStoreCmd.Parameters.AddWithValue("@ActorId", Guid.NewGuid());
        crossStoreCmd.Parameters.AddWithValue("@Now", now);
        await Assert.ThrowsAsync<SqlException>(() => crossStoreCmd.ExecuteNonQueryAsync());

        // Mismatched OrderId + OrderItemId within same store rejected by FK_InventoryAdjustments_OrderItems_StoreId_OrderId_OrderItemId
        var orderA2 = await SeedOrderAsync(db, storeA, prodA, "ORD-A2", OrderStatus.Confirmed, FulfillmentStatus.Delivered, PaymentStatus.Pending, 1, 10m, 2m, now);
        var itemA2 = await db.OrderItems.Where(i => i.OrderId == orderA2).Select(i => i.Id).SingleAsync();

        await using var mismatchCmd = conn.CreateCommand();
        mismatchCmd.CommandText = """
            INSERT INTO dbo.InventoryAdjustments (Id, StoreId, ProductId, OrderId, OrderItemId, OperationType, OnHandDelta, ReservedDelta, ActorUserId, OccurredAtUtc)
            VALUES (@Id, @StoreA, @ProdA, @OrderA1, @ItemA2, 6, -1, -1, @ActorId, @Now);
            """;
        mismatchCmd.Parameters.AddWithValue("@Id", Guid.NewGuid());
        mismatchCmd.Parameters.AddWithValue("@StoreA", storeA);
        mismatchCmd.Parameters.AddWithValue("@ProdA", prodA);
        mismatchCmd.Parameters.AddWithValue("@OrderA1", orderA1);
        mismatchCmd.Parameters.AddWithValue("@ItemA2", itemA2);
        mismatchCmd.Parameters.AddWithValue("@ActorId", Guid.NewGuid());
        mismatchCmd.Parameters.AddWithValue("@Now", now);
        await Assert.ThrowsAsync<SqlException>(() => mismatchCmd.ExecuteNonQueryAsync());
    }

    [Fact]
    public async Task Inventory_Ledger_Atomicity_Concurrency_And_Overview_Integration_On_SqlServer()
    {
        await using var db = _fixture.CreateDbContext();
        var now = new DateTimeOffset(2026, 12, 15, 10, 0, 0, TimeSpan.Zero);
        var timeProvider = new FixedTimeProvider(now);
        var actorId = Guid.NewGuid();

        var (storeA, catA, _) = await SeedStoreAndProductAsync(db, "JOD", now, initialOnHand: 0, seedProduct: false);
        var (storeB, catB, _) = await SeedStoreAndProductAsync(db, "JOD", now, initialOnHand: 0, seedProduct: false);

        var catalogService = new MerchantCatalogService(db, timeProvider);
        var storeService = new MerchantStoreService(db);
        var orderService = new OrderService(db, new NoopScopeFactory(), null, timeProvider);
        var overviewService = new MerchantOverviewService(db, orderService, storeService, timeProvider);

        // 1. CreateProductAsync -> InitialStock ledger entry
        var prodA = await catalogService.CreateProductAsync(
            storeA,
            new CreateProductCommand(catA, "Router X", "Fast", "RTX-1", 50.000m, ProductStatus.Published, InitialOnHand: 20),
            CancellationToken.None,
            actorId);

        var prodB = await catalogService.CreateProductAsync(
            storeB,
            new CreateProductCommand(catB, "Secret B", "B", "SEC-B", 99.000m, ProductStatus.Published, InitialOnHand: 3),
            CancellationToken.None,
            actorId);

        var adjsAfterCreate = await db.InventoryAdjustments.Where(a => a.StoreId == storeA && a.ProductId == prodA.Id).ToListAsync();
        Assert.Single(adjsAfterCreate);
        Assert.Equal(InventoryAdjustmentOperationType.InitialStock, adjsAfterCreate[0].OperationType);
        Assert.Equal(20, adjsAfterCreate[0].OnHandDelta);

        // 2. SetInventoryOnHandAsync -> ManualIncrease / ManualDecrease + RowVersion concurrency
        var v2 = await catalogService.SetInventoryOnHandAsync(
            storeA, prodA.Id, 25, IfMatchPrecondition.FromVersion(prodA.InventoryVersion), CancellationToken.None, actorId);
        Assert.NotNull(v2);

        // Stale version must throw OrderPreconditionException and write 0 rows
        await Assert.ThrowsAsync<OrderPreconditionException>(() =>
            catalogService.SetInventoryOnHandAsync(
                storeA, prodA.Id, 30, IfMatchPrecondition.FromVersion(prodA.InventoryVersion), CancellationToken.None, actorId));

        var adjsAfterManual = await db.InventoryAdjustments
            .Where(a => a.StoreId == storeA && a.ProductId == prodA.Id)
            .ToListAsync();
        Assert.Equal(2, adjsAfterManual.Count);
        Assert.Contains(adjsAfterManual, a => a.OperationType == InventoryAdjustmentOperationType.InitialStock && a.OnHandDelta == 20);
        Assert.Contains(adjsAfterManual, a => a.OperationType == InventoryAdjustmentOperationType.ManualIncrease && a.OnHandDelta == 5);

        // 3. Seed > 5 orders in Store A (7 orders across statuses) + 1 order in Store B
        for (int i = 1; i <= 4; i++)
        {
            await SeedOrderAsync(db, storeA, prodA.Id, $"ORD-A-{i}", OrderStatus.Confirmed, FulfillmentStatus.Preparing, PaymentStatus.Pending, 2, 50m, 3m, now.AddDays(-i));
        }
        var orderDelivered = await SeedOrderAsync(db, storeA, prodA.Id, "ORD-A-5", OrderStatus.Confirmed, FulfillmentStatus.Delivered, PaymentStatus.Pending, 1, 50m, 3m, now.AddHours(-3));
        await SeedOrderAsync(db, storeA, prodA.Id, "ORD-A-6", OrderStatus.Pending, FulfillmentStatus.Unfulfilled, PaymentStatus.Pending, 5, 50m, 3m, now.AddHours(-2));
        await SeedOrderAsync(db, storeA, prodA.Id, "ORD-A-7", OrderStatus.Cancelled, FulfillmentStatus.Cancelled, PaymentStatus.Voided, 1, 50m, 3m, now.AddHours(-1));
        await SeedOrderAsync(db, storeB, prodB.Id, "ORD-B-1", OrderStatus.Completed, FulfillmentStatus.Delivered, PaymentStatus.Collected, 1, 99m, 5m, now);

        // Reserve 1 unit for orderDelivered so CollectCodPaymentAsync commits it atomically
        var invA = await db.InventoryItems.SingleAsync(i => i.StoreId == storeA && i.ProductId == prodA.Id);
        invA.Reserve(1);
        await db.SaveChangesAsync();

        await orderService.CollectCodPaymentAsync(storeA, actorId, orderDelivered, CancellationToken.None);

        var committedAdj = await db.InventoryAdjustments
            .Where(a => a.StoreId == storeA && a.OrderId == orderDelivered && a.OperationType == InventoryAdjustmentOperationType.OrderCommitted)
            .SingleAsync();
        Assert.Equal(-1, committedAdj.OnHandDelta);
        Assert.Equal(-1, committedAdj.ReservedDelta);

        // 4. Overview Summary Verification (Store A only, >5 orders, excludes Pending/Cancelled & delivery fees)
        var summary = await overviewService.GetOverviewSummaryAsync(storeA, new MerchantOverviewQuery("last30"), CancellationToken.None);

        Assert.NotNull(summary.SalesKpis);
        // 4 Confirmed orders * (2 * 50) + 1 Completed order * (1 * 50) = 450.000 (excludes delivery fees, Pending, Cancelled, Store B)
        Assert.Equal(450.000m, summary.SalesKpis!.ConfirmedProductSales);
        Assert.Equal(5, summary.SalesKpis.ConfirmedOrders);
        Assert.Equal(90.000m, summary.SalesKpis.AverageOrderValue);
        Assert.Equal(9, summary.SalesKpis.UnitsInConfirmedOrders);
        Assert.False(summary.SalesKpis.HasProductSalesBaseline);
        Assert.Null(summary.SalesKpis.ConfirmedProductSalesTrendPercent);

        // Tenant isolation: Store B product/order never appears in Store A overview
        Assert.DoesNotContain(summary.TopProducts, p => p.ProductId == prodB.Id);
        Assert.DoesNotContain(summary.RecentStockMovements!, m => m.ProductId == prodB.Id);
        Assert.All(summary.RecentStockMovements!, m => Assert.Equal(prodA.Id, m.ProductId));
        Assert.Equal(3, summary.RecentStockMovements!.Count);
    }

    [Fact]
    public async Task Overview_Aggregates_Inventory_In_SQL_And_Preserves_Status_And_LowStock_Semantics()
    {
        var now = new DateTimeOffset(2026, 12, 18, 10, 0, 0, TimeSpan.Zero);
        var timeProvider = new FixedTimeProvider(now);
        Guid storeId;
        Product[] products;

        await using (var seedDb = _fixture.CreateDbContext())
        {
            var seeded = await SeedStoreAndProductAsync(seedDb, "JOD", now, initialOnHand: 0, seedProduct: false);
            storeId = seeded.StoreId;
            var settings = await seedDb.StoreSettings.SingleAsync(s => s.StoreId == storeId);
            var currency = await seedDb.Currencies.SingleAsync(c => c.Code == "JOD");

            var specifications = new List<(ProductStatus Status, int OnHand, int Reserved, string Name)>();
            for (var i = 1; i <= 15; i++)
                specifications.Add((ProductStatus.Published, 0, 0, $"Published Out {i:D2}"));
            for (var i = 1; i <= 15; i++)
                specifications.Add((ProductStatus.Published, 3, 1, $"Published Low {i:D2}"));
            specifications.Add((ProductStatus.Published, 10, 1, "Published Healthy"));
            specifications.Add((ProductStatus.Draft, 3, 1, "Draft Low"));
            specifications.Add((ProductStatus.Archived, 0, 0, "Archived Out"));

            products = specifications.Select((specification, index) =>
                Product.Create(
                    Guid.NewGuid(),
                    storeId,
                    seeded.CategoryId,
                    specification.Name,
                    10m,
                    settings,
                    currency,
                    specification.Status,
                    now,
                    sku: $"OVP-{storeId:N}-{index:D2}")).ToArray();

            seedDb.Products.AddRange(products);
            seedDb.InventoryItems.AddRange(products.Select((product, index) =>
                InventoryItem.Create(
                    Guid.NewGuid(),
                    storeId,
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
            var orderService = new OrderService(measuredDb, new NoopScopeFactory(), null, timeProvider);
            var storeService = new MerchantStoreService(measuredDb);
            var overviewService = new MerchantOverviewService(measuredDb, orderService, storeService, timeProvider);

            var summary = await overviewService.GetOverviewSummaryAsync(
                storeId,
                new MerchantOverviewQuery("last30", Compare: "none"),
                CancellationToken.None);

            Assert.Equal(33, summary.Inventory.TotalProducts);
            Assert.Equal(31, summary.Inventory.PublishedProducts);
            Assert.Equal(1, summary.Inventory.DraftProducts);
            Assert.Equal(1, summary.Inventory.ArchivedProducts);
            Assert.Equal(15, summary.Inventory.OutOfStockCount);
            Assert.Equal(16, summary.Inventory.LowStockCount);
            Assert.Equal(58, summary.Inventory.TotalOnHandUnits);
            Assert.Equal(17, summary.Inventory.TotalReservedUnits);
            Assert.Equal(41, summary.Inventory.TotalAvailableUnits);
            Assert.Equal(15, summary.Inventory.PublishedOutOfStockCount);
            Assert.Equal(15, summary.Inventory.PublishedLowStockCount);
            Assert.Equal(1, summary.Inventory.PublishedHealthyCount);

            // One bounded SQL aggregation groups all inventory products by status.
            // The separate recent-movements projection also references Products, so it is counted
            // independently and is not part of this inventory aggregation regression assertion.
            Assert.Equal(1, counter.InventoryAggregateCommands);
        }
        finally
        {
            await _fixture.DeleteStoresAsync(storeId);
        }
    }

    [Fact]
    public async Task SalesAnalytics_Aggregates_By_StoreLocalDate_Across_UtcMidnight()
    {
        var now = new DateTimeOffset(2026, 12, 18, 10, 0, 0, TimeSpan.Zero);
        var timeProvider = new FixedTimeProvider(now);
        Guid storeId = Guid.Empty;

        try
        {
            await using (var seedDb = _fixture.CreateDbContext())
            {
                var seeded = await SeedStoreAndProductAsync(seedDb, "JOD", now, initialOnHand: 20);
                storeId = seeded.StoreId;

                // Asia/Amman is UTC+03:00 in this date range:
                // 21:30 UTC belongs to 00:30 on the next local calendar day.
                await SeedOrderAsync(
                    seedDb,
                    storeId,
                    seeded.ProductId,
                    "ORD-LOCAL-DAY-IN",
                    OrderStatus.Confirmed,
                    FulfillmentStatus.Unfulfilled,
                    PaymentStatus.Pending,
                    2,
                    10m,
                    3m,
                    new DateTimeOffset(2026, 12, 17, 21, 30, 0, TimeSpan.Zero));

                // 20:30 UTC is still the previous local calendar day and must not enter the selected date.
                await SeedOrderAsync(
                    seedDb,
                    storeId,
                    seeded.ProductId,
                    "ORD-LOCAL-DAY-OUT",
                    OrderStatus.Confirmed,
                    FulfillmentStatus.Unfulfilled,
                    PaymentStatus.Pending,
                    5,
                    10m,
                    3m,
                    new DateTimeOffset(2026, 12, 17, 20, 30, 0, TimeSpan.Zero));
            }

            await using (var db = _fixture.CreateDbContext())
            {
                var orderService = new OrderService(db, new NoopScopeFactory(), null, timeProvider);
                var storeService = new MerchantStoreService(db);
                var overviewService = new MerchantOverviewService(db, orderService, storeService, timeProvider);
                var overview = await overviewService.GetOverviewSummaryAsync(
                    storeId,
                    new MerchantOverviewQuery(
                        Preset: "custom",
                        FromDate: new DateOnly(2026, 12, 18),
                        ToDate: new DateOnly(2026, 12, 18),
                        Compare: "none"),
                    CancellationToken.None);

                Assert.NotNull(overview.SalesKpis);
                Assert.Equal(1, overview.SalesKpis!.ConfirmedOrders);
                Assert.Equal(20m, overview.SalesKpis.ConfirmedProductSales);
                Assert.Equal(2, overview.SalesKpis.UnitsInConfirmedOrders);
                var overviewDay = Assert.Single(overview.SalesSeries);
                Assert.Equal("2026-12-18", overviewDay.Date);
                Assert.Equal(20m, overviewDay.SalesAmount);
                Assert.Equal(1, overviewDay.OrdersCount);
            }

            await using (var reportDb = _fixture.CreateDbContext())
            {
                var reportsService = new MerchantReportsService(reportDb, timeProvider);
                var report = await reportsService.GetSalesReportAsync(
                    storeId,
                    new MerchantReportQuery("custom", "2026-12-18", "2026-12-18", Compare: "none"),
                    CancellationToken.None);

                Assert.Equal(1, report.ConfirmedOrders);
                Assert.Equal(20m, report.ConfirmedProductSales);
                Assert.Equal(2, report.UnitsSold);
                var reportDay = Assert.Single(report.DailySeries);
                Assert.Equal("2026-12-18", reportDay.Date);
                Assert.Equal(20m, reportDay.SalesAmount);
                Assert.Equal(1, reportDay.OrdersCount);
            }
        }
        finally
        {
            if (storeId != Guid.Empty)
                await _fixture.DeleteStoresAsync(storeId);
        }
    }

    [Fact]
    public async Task ResolveInventoryDispositionAsync_WriteOffDamaged_And_WriteOffLost_Are_Atomic_And_Idempotent()
    {
        await using var db = _fixture.CreateDbContext();
        var now = new DateTimeOffset(2026, 12, 15, 11, 0, 0, TimeSpan.Zero);
        var timeProvider = new FixedTimeProvider(now);
        var actorId = Guid.NewGuid();

        var (storeId, catId, prodDamagedId) = await SeedStoreAndProductAsync(db, "JOD", now, initialOnHand: 10);
        var currency = await db.Currencies.SingleAsync(c => c.Code == "JOD");
        var settings = await db.StoreSettings.SingleAsync(s => s.StoreId == storeId);
        var prodLost = Product.Create(Guid.NewGuid(), storeId, catId, "Lost Prod", 15m, settings, currency, ProductStatus.Published, now);
        var invLost = InventoryItem.Create(Guid.NewGuid(), storeId, prodLost.Id, 10, 3);
        db.Products.Add(prodLost);
        db.InventoryItems.Add(invLost);

        var invDamaged = await db.InventoryItems.SingleAsync(i => i.StoreId == storeId && i.ProductId == prodDamagedId);
        invDamaged.Reserve(3);
        await db.SaveChangesAsync();

        var orderId = Guid.NewGuid();
        var itemDamagedId = Guid.NewGuid();
        var itemLostId = Guid.NewGuid();
        var attemptId = Guid.NewGuid();
        var attItemDamagedId = Guid.NewGuid();
        var attItemLostId = Guid.NewGuid();

        await db.Database.ExecuteSqlInterpolatedAsync($"""
            INSERT INTO dbo.Orders (Id, StoreId, CustomerId, OrderNumber, FulfillmentMode, OrderStatus, FulfillmentStatus, PaymentStatus, CurrencyCode, Subtotal, DeliveryFee, Total, CreatedAtUtc, ReservationExpiresAtUtc)
            VALUES ({orderId}, {storeId}, {Guid.NewGuid()}, {"ORD-WO-01"}, {1}, {(int)OrderStatus.Cancelled}, {(int)FulfillmentStatus.Cancelled}, {(int)PaymentStatus.Voided}, {"JOD"}, {75m}, {2m}, {77m}, {now.AddHours(-2)}, {now.AddHours(-1)});

            INSERT INTO dbo.OrderItems (Id, StoreId, OrderId, ProductId, ProductName, UnitPrice, Quantity, LineTotal, InventoryReservationStatus)
            VALUES
              ({itemDamagedId}, {storeId}, {orderId}, {prodDamagedId}, {"Seed Prod"}, {10m}, {3}, {30m}, {(int)InventoryReservationStatus.ReturnPending}),
              ({itemLostId}, {storeId}, {orderId}, {prodLost.Id}, {"Lost Prod"}, {15m}, {3}, {45m}, {(int)InventoryReservationStatus.ReturnPending});

            INSERT INTO dbo.FulfillmentAttempts (Id, StoreId, OrderId, AttemptNumber, Status, IsActive, PreparedAtUtc, DispatchedAtUtc, FailedAtUtc, FailureReasonCode, FailureCategory)
            VALUES ({attemptId}, {storeId}, {orderId}, {1}, {(int)FulfillmentAttemptStatus.Failed}, {0}, {now.AddHours(-2)}, {now.AddHours(-1)}, {now}, {(int)DeliveryFailureReasonCode.CustomerUnavailable}, {(int)DeliveryFailureCategory.Temporary});

            INSERT INTO dbo.FulfillmentAttemptItems (Id, StoreId, OrderId, FulfillmentAttemptId, OrderItemId, ProductId, Quantity, ReturnDisposition)
            VALUES
              ({attItemDamagedId}, {storeId}, {orderId}, {attemptId}, {itemDamagedId}, {prodDamagedId}, {3}, {(int)ReturnDisposition.Pending}),
              ({attItemLostId}, {storeId}, {orderId}, {attemptId}, {itemLostId}, {prodLost.Id}, {3}, {(int)ReturnDisposition.Pending});
            """);

        var orderRowVersion = await db.Orders.AsNoTracking()
            .Where(o => o.StoreId == storeId && o.Id == orderId)
            .Select(o => o.RowVersion)
            .SingleAsync();
        var orderService = new OrderService(db, new NoopScopeFactory(), null, timeProvider);
        var updated = await orderService.ResolveInventoryDispositionAsync(
            storeId,
            actorId,
            orderId,
            attemptId,
            [
                new OrderItemDispositionCommand(itemDamagedId, ReturnDisposition.Damaged, "Cracked box"),
                new OrderItemDispositionCommand(itemLostId, ReturnDisposition.Lost, "Missing in transit")
            ],
            IfMatchPrecondition.FromVersion(Convert.ToBase64String(orderRowVersion)),
            CancellationToken.None);

        Assert.NotNull(updated);

        await using var verifyDb = CreateDbContext(_fixture.ConnectionString);
        var damagedInv = await verifyDb.InventoryItems.AsNoTracking().SingleAsync(i => i.StoreId == storeId && i.ProductId == prodDamagedId);
        var lostInv = await verifyDb.InventoryItems.AsNoTracking().SingleAsync(i => i.StoreId == storeId && i.ProductId == prodLost.Id);
        Assert.Equal(7, damagedInv.OnHand);
        Assert.Equal(0, damagedInv.Reserved);
        Assert.Equal(7, lostInv.OnHand);
        Assert.Equal(0, lostInv.Reserved);

        var adjs = await verifyDb.InventoryAdjustments.AsNoTracking()
            .Where(a => a.StoreId == storeId && a.OrderId == orderId)
            .ToListAsync();
        Assert.Equal(2, adjs.Count);
        Assert.Contains(adjs, a => a.OrderItemId == itemDamagedId && a.OperationType == InventoryAdjustmentOperationType.WriteOffDamaged && a.OnHandDelta == -3 && a.ReservedDelta == -3);
        Assert.Contains(adjs, a => a.OrderItemId == itemLostId && a.OperationType == InventoryAdjustmentOperationType.WriteOffLost && a.OnHandDelta == -3 && a.ReservedDelta == -3);

        // Same-disposition replay must be idempotent and leave OnHand & ledger unchanged
        var replayed = await orderService.ResolveInventoryDispositionAsync(
            storeId,
            actorId,
            orderId,
            attemptId,
            [new OrderItemDispositionCommand(itemDamagedId, ReturnDisposition.Damaged, "Replay")],
            IfMatchPrecondition.FromVersion(updated.Version),
            CancellationToken.None);
        Assert.NotNull(replayed);

        // Conflicting disposition call must fail with OrderStateConflictException and leave OnHand & ledger unchanged
        await Assert.ThrowsAsync<OrderStateConflictException>(() =>
            orderService.ResolveInventoryDispositionAsync(
                storeId,
                actorId,
                orderId,
                attemptId,
                [new OrderItemDispositionCommand(itemDamagedId, ReturnDisposition.Restockable, "Conflicting")],
                IfMatchPrecondition.FromVersion(updated.Version),
                CancellationToken.None));

        Assert.Equal(2, await verifyDb.InventoryAdjustments.CountAsync(a => a.StoreId == storeId && a.OrderId == orderId));
        Assert.Equal(7, (await verifyDb.InventoryItems.AsNoTracking().SingleAsync(i => i.ProductId == prodDamagedId)).OnHand);
    }

    [Fact]
    public async Task Concurrent_CollectCodPayment_And_SetInventoryOnHand_Prevent_DoubleDeduction_And_DoubleLedger()
    {
        await using var setupDb = _fixture.CreateDbContext();
        var now = new DateTimeOffset(2026, 12, 15, 11, 30, 0, TimeSpan.Zero);
        var timeProvider = new FixedTimeProvider(now);
        var actorId = Guid.NewGuid();

        var (storeId, _, prodId) = await SeedStoreAndProductAsync(setupDb, "JOD", now, initialOnHand: 10);
        var inv = await setupDb.InventoryItems.SingleAsync(i => i.StoreId == storeId && i.ProductId == prodId);
        inv.Reserve(2);
        await setupDb.SaveChangesAsync();

        var orderId = await SeedOrderAsync(
            setupDb,
            storeId,
            prodId,
            "ORD-CONC-1",
            OrderStatus.Confirmed,
            FulfillmentStatus.Delivered,
            PaymentStatus.Pending,
            qty: 2,
            unitPrice: 20m,
            deliveryFee: 2m,
            now);

        // 2A: Real concurrent CollectCodPaymentAsync on two independent DbContexts
        async Task<bool> TryCollectAsync()
        {
            await using var db = CreateDbContext(_fixture.ConnectionString);
            var svc = new OrderService(db, new NoopScopeFactory(), null, timeProvider);
            try
            {
                await svc.CollectCodPaymentAsync(storeId, actorId, orderId, CancellationToken.None);
                return true;
            }
            catch (Exception ex) when (ex is OrderStateConflictException or OrderConcurrencyConflictException or DbUpdateConcurrencyException or DbUpdateException or InvalidOperationException)
            {
                return false;
            }
        }

        var collectResults = await Task.WhenAll(TryCollectAsync(), TryCollectAsync());
        Assert.Equal(1, collectResults.Count(r => r));

        await using var verifyDb = CreateDbContext(_fixture.ConnectionString);
        var invAfterCollect = await verifyDb.InventoryItems.AsNoTracking().SingleAsync(i => i.StoreId == storeId && i.ProductId == prodId);
        Assert.Equal(8, invAfterCollect.OnHand);
        Assert.Equal(0, invAfterCollect.Reserved);
        Assert.Equal(1, await verifyDb.InventoryAdjustments.CountAsync(a => a.StoreId == storeId && a.OrderId == orderId && a.OperationType == InventoryAdjustmentOperationType.OrderCommitted));

        // 2B: Real concurrent SetInventoryOnHandAsync with the same initial RowVersion
        var sharedVersion = Convert.ToBase64String(invAfterCollect.RowVersion);
        async Task<bool> TrySetOnHandAsync(int targetOnHand)
        {
            await using var db = CreateDbContext(_fixture.ConnectionString);
            var svc = new MerchantCatalogService(db, timeProvider);
            try
            {
                await svc.SetInventoryOnHandAsync(
                    storeId,
                    prodId,
                    targetOnHand,
                    IfMatchPrecondition.FromVersion(sharedVersion),
                    CancellationToken.None,
                    actorId);
                return true;
            }
            catch (Exception ex) when (ex is InventoryConcurrencyConflictException or OrderPreconditionException or DbUpdateConcurrencyException)
            {
                return false;
            }
        }

        var invResults = await Task.WhenAll(TrySetOnHandAsync(15), TrySetOnHandAsync(20));
        Assert.Equal(1, invResults.Count(r => r));

        var invFinal = await verifyDb.InventoryItems.AsNoTracking().SingleAsync(i => i.StoreId == storeId && i.ProductId == prodId);
        Assert.True(invFinal.OnHand is 15 or 20);
        var manualAdjs = await verifyDb.InventoryAdjustments.AsNoTracking()
            .Where(a => a.StoreId == storeId && a.ProductId == prodId && a.OperationType == InventoryAdjustmentOperationType.ManualIncrease)
            .ToListAsync();
        Assert.Single(manualAdjs);
        Assert.Equal(invFinal.OnHand - 8, manualAdjs[0].OnHandDelta);
    }

    private static async Task<(Guid StoreId, Guid CategoryId, Guid ProductId)> SeedStoreAndProductAsync(
        RetailFlowDbContext db,
        string currencyCode,
        DateTimeOffset now,
        int initialOnHand,
        bool seedProduct = true)
    {
        if (!await db.Currencies.AnyAsync(c => c.Code == currencyCode))
        {
            db.Currencies.Add(Currency.Create(currencyCode, "400", 3));
            await db.SaveChangesAsync();
        }

        var currency = await db.Currencies.SingleAsync(c => c.Code == currencyCode);
        var storeId = Guid.NewGuid();
        var store = Store.Create(storeId, $"Store {storeId:N}"[..16], $"s-{storeId:N}"[..16], StoreType.Physical, StoreStatus.Active, now);
        var settings = StoreSettings.Create(Guid.NewGuid(), store, currency, "Asia/Amman", true, true);
        var cat = Category.Create(Guid.NewGuid(), storeId, "General", $"cat-{Guid.NewGuid():N}"[..16], isActive: true, sortOrder: 1);

        db.Stores.Add(store);
        db.StoreSettings.Add(settings);
        db.Categories.Add(cat);

        Guid prodId = Guid.Empty;
        if (seedProduct)
        {
            var prod = Product.Create(Guid.NewGuid(), storeId, cat.Id, "Seed Prod", 10m, settings, currency, ProductStatus.Published, now);
            var inv = InventoryItem.Create(Guid.NewGuid(), storeId, prod.Id, initialOnHand, 0);
            prodId = prod.Id;
            db.Products.Add(prod);
            db.InventoryItems.Add(inv);
        }

        await db.SaveChangesAsync();
        return (storeId, cat.Id, prodId);
    }

    private static async Task<Guid> SeedOrderAsync(
        RetailFlowDbContext db,
        Guid storeId,
        Guid productId,
        string orderNumber,
        OrderStatus orderStatus,
        FulfillmentStatus fulfillmentStatus,
        PaymentStatus paymentStatus,
        int qty,
        decimal unitPrice,
        decimal deliveryFee,
        DateTimeOffset createdAtUtc)
    {
        var orderId = Guid.NewGuid();
        var itemId = Guid.NewGuid();
        var subtotal = unitPrice * qty;
        var total = subtotal + deliveryFee;
        var customerId = Guid.NewGuid();

        await db.Database.ExecuteSqlInterpolatedAsync($"""
            INSERT INTO dbo.Orders (Id, StoreId, CustomerId, OrderNumber, FulfillmentMode, OrderStatus, FulfillmentStatus, PaymentStatus, CurrencyCode, Subtotal, DeliveryFee, Total, CreatedAtUtc, ReservationExpiresAtUtc)
            VALUES ({orderId}, {storeId}, {customerId}, {orderNumber}, {1}, {(int)orderStatus}, {(int)fulfillmentStatus}, {(int)paymentStatus}, {"JOD"}, {subtotal}, {deliveryFee}, {total}, {createdAtUtc}, {createdAtUtc.AddMinutes(30)});

            INSERT INTO dbo.OrderItems (Id, StoreId, OrderId, ProductId, ProductName, Sku, UnitPrice, Quantity, LineTotal, InventoryReservationStatus)
            VALUES ({itemId}, {storeId}, {orderId}, {productId}, {"Router X"}, {"RTX-1"}, {unitPrice}, {qty}, {subtotal}, {1});
            """);

        return orderId;
    }

    private sealed class ProductSelectCommandCounter : DbCommandInterceptor
    {
        public int InventoryAggregateCommands { get; private set; }

        public override ValueTask<InterceptionResult<DbDataReader>> ReaderExecutingAsync(
            DbCommand command,
            CommandEventData eventData,
            InterceptionResult<DbDataReader> result,
            CancellationToken cancellationToken = default)
        {
            var commandText = command.CommandText.TrimStart();
            if (commandText.StartsWith("SELECT", StringComparison.OrdinalIgnoreCase)
                && commandText.Contains("[Products]", StringComparison.OrdinalIgnoreCase)
                && commandText.Contains("GROUP BY [p].[Status]", StringComparison.OrdinalIgnoreCase))
            {
                InventoryAggregateCommands++;
            }

            return base.ReaderExecutingAsync(command, eventData, result, cancellationToken);
        }
    }

    private sealed class FixedTimeProvider(DateTimeOffset utcNow) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => utcNow;
    }

    private sealed class NoopScopeFactory : IServiceScopeFactory
    {
        public IServiceScope CreateScope() => throw new NotSupportedException();
    }
}
