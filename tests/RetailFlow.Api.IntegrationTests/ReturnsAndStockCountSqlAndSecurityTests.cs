using System.Data.Common;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using RetailFlow.Application.Catalog;
using RetailFlow.Application.Common;
using RetailFlow.Application.Inventory;
using RetailFlow.Application.Returns;
using RetailFlow.Domain.Catalog;
using RetailFlow.Domain.Currencies;
using RetailFlow.Domain.Finance;
using RetailFlow.Domain.Fulfillment;
using RetailFlow.Domain.Inventory;
using RetailFlow.Domain.Orders;
using RetailFlow.Domain.Returns;
using RetailFlow.Domain.Stores;
using RetailFlow.Infrastructure.Catalog;
using RetailFlow.Infrastructure.Inventory;
using RetailFlow.Infrastructure.Persistence;
using RetailFlow.Infrastructure.Returns;
using Xunit;

namespace RetailFlow.Api.IntegrationTests;

public sealed class ReturnsAndStockCountSqlAndSecurityTests : IClassFixture<CatalogSqlTestFixture>
{
    private static readonly Currency Jod = Currency.Create("JOD", "400", 3);
    private readonly CatalogSqlTestFixture _fixture;

    public ReturnsAndStockCountSqlAndSecurityTests(CatalogSqlTestFixture fixture)
    {
        _fixture = fixture;
    }

    [Fact]
    public async Task Returns_Lifecycle_Prevents_OverReturn_Restocks_Only_Restockable_And_Records_CodRefund_In_Ledger()
    {
        var suffix = Guid.NewGuid().ToString("N")[..8];
        var now = new DateTimeOffset(2026, 12, 16, 14, 0, 0, TimeSpan.Zero);
        var store = Store.Create(Guid.NewGuid(), "Ret Alpha", $"ret-a-{suffix}", StoreType.OnlineOnly, StoreStatus.Active, now);
        var cat = Category.Create(Guid.NewGuid(), store.Id, "Cat", $"rcat-{suffix}", true, 1);
        var actorId = Guid.NewGuid();
        var orderId = Guid.NewGuid();
        var oi1Id = Guid.NewGuid();
        var oi2Id = Guid.NewGuid();
        Guid p1Id;
        Guid p2Id;

        await using (var db = _fixture.CreateDbContext())
        {
            var settings = StoreSettings.Create(Guid.NewGuid(), store, Jod, "Asia/Amman", true, false);
            var p1 = Product.Create(Guid.NewGuid(), store.Id, cat.Id, "Good Mug", 10m, settings, Jod, ProductStatus.Published, now, sku: "RMG-1");
            var p2 = Product.Create(Guid.NewGuid(), store.Id, cat.Id, "Fragile Plate", 15m, settings, Jod, ProductStatus.Published, now, sku: "RPL-1");
            p1Id = p1.Id;
            p2Id = p2.Id;

            db.Stores.Add(store);
            db.StoreSettings.Add(settings);
            db.Categories.Add(cat);
            db.Products.AddRange(p1, p2);
            db.InventoryItems.AddRange(
                InventoryItem.Create(Guid.NewGuid(), store.Id, p1.Id, 5, 0),
                InventoryItem.Create(Guid.NewGuid(), store.Id, p2.Id, 5, 0));
            await db.SaveChangesAsync();

            await db.Database.ExecuteSqlInterpolatedAsync($"""
                INSERT INTO dbo.Orders (Id, StoreId, CustomerId, OrderNumber, FulfillmentMode, OrderStatus, FulfillmentStatus, PaymentStatus, CurrencyCode, Subtotal, DeliveryFee, Total, CreatedAtUtc, ReservationExpiresAtUtc, CustomerPhone)
                VALUES ({orderId}, {store.Id}, {Guid.NewGuid()}, {"RF-RET-1"}, {1}, {(int)OrderStatus.Confirmed}, {(int)FulfillmentStatus.Delivered}, {(int)PaymentStatus.Collected}, {"JOD"}, {50m}, {0m}, {50m}, {now}, {now.AddHours(1)}, {"+962790000200"});

                INSERT INTO dbo.OrderItems (Id, StoreId, OrderId, ProductId, ProductName, UnitPrice, Quantity, LineTotal, InventoryReservationStatus)
                VALUES
                  ({oi1Id}, {store.Id}, {orderId}, {p1.Id}, {"Good Mug"}, {10m}, {2}, {20m}, {(int)InventoryReservationStatus.Committed}),
                  ({oi2Id}, {store.Id}, {orderId}, {p2.Id}, {"Fragile Plate"}, {15m}, {2}, {30m}, {(int)InventoryReservationStatus.Committed});
                """);
        }

        try
        {
            await using var db = _fixture.CreateDbContext();
            var svc = new CustomerReturnService(db, new FixedTimeProvider(now));

            // 1. Partial return of 1 Good Mug + 1 Fragile Plate
            var created = await svc.CreateReturnAsync(
                store.Id,
                new CreateCustomerReturnCommand(
                    orderId,
                    "Changed mind & chipped",
                    [new CreateReturnItemInput(oi1Id, 1), new CreateReturnItemInput(oi2Id, 1)]),
                $"ret-create-{suffix}-1");
            Assert.Equal(25m, created.EligibleRefundAmount);

            // 2. Over-return prevented (attempting qty 2 when 1 already requested out of 2 ordered)
            await Assert.ThrowsAsync<InvalidOperationException>(() =>
                svc.CreateReturnAsync(
                    store.Id,
                    new CreateCustomerReturnCommand(orderId, "Duplicate", [new CreateReturnItemInput(oi1Id, 2)]),
                    $"ret-create-{suffix}-2"));

            // 3. Lifecycle: Approve -> Receive -> Inspect (p1 Restockable, p2 Damaged)
            var approved = await svc.ApproveAsync(store.Id, created.Id, IfMatchPrecondition.FromVersion(created.Version));
            var received = await svc.MarkReceivedAsync(store.Id, created.Id, IfMatchPrecondition.FromVersion(approved!.Version));
            var inspected = await svc.InspectAsync(
                store.Id,
                actorId,
                created.Id,
                new InspectReturnCommand(
                [
                    new InspectReturnItemInput(created.Items[0].Id, ReturnItemDisposition.Restockable),
                    new InspectReturnItemInput(created.Items[1].Id, ReturnItemDisposition.Damaged)
                ]),
                IfMatchPrecondition.FromVersion(received!.Version));

            Assert.Equal(ReturnRequestStatus.Inspected, inspected!.Status);

            // Verify inventory: ONLY Restockable p1 increased from 5 -> 6; Damaged p2 stayed at 5!
            var inv1 = await db.InventoryItems.SingleAsync(i => i.ProductId == p1Id);
            var inv2 = await db.InventoryItems.SingleAsync(i => i.ProductId == p2Id);
            Assert.Equal(6, inv1.OnHand);
            Assert.Equal(5, inv2.OnHand);

            // 4. Manual COD refund records idempotent Reversal in CodCollectionLedgerEntries
            var refunded = await svc.RecordManualCodRefundAsync(
                store.Id,
                actorId,
                created.Id,
                new RecordManualCodRefundCommand("CASH-RCPT-1", "ref-key-1"),
                IfMatchPrecondition.FromVersion(inspected.Version));
            Assert.Equal(ReturnRefundStatus.Completed, refunded!.RefundStatus);
            Assert.Equal(ReturnRequestStatus.Completed, refunded.Status);

            // Idempotent replay with same key
            var replay = await svc.RecordManualCodRefundAsync(
                store.Id,
                actorId,
                created.Id,
                new RecordManualCodRefundCommand("CASH-RCPT-1", "ref-key-1"),
                IfMatchPrecondition.FromVersion(refunded.Version));
            Assert.Equal(ReturnRefundStatus.Completed, replay!.RefundStatus);

            await Assert.ThrowsAsync<IdempotencyPayloadMismatchException>(() =>
                svc.RecordManualCodRefundAsync(
                    store.Id,
                    actorId,
                    created.Id,
                    new RecordManualCodRefundCommand("CASH-RCPT-2", "ref-key-1"),
                    IfMatchPrecondition.FromVersion(replay.Version)));

            var reversals = await db.CodCollectionLedgerEntries
                .Where(e => e.StoreId == store.Id && e.OrderId == orderId && e.EntryType == CodLedgerEntryType.Reversal)
                .ToListAsync();
            var rev = Assert.Single(reversals);
            Assert.Equal(-25m, rev.CollectedAmount);
        }
        finally
        {
            await CleanupAsync([store.Id]);
        }
    }

    [Fact]
    public async Task Returns_Inspection_Batches_Inventory_And_Lock_Reads_For_Multiple_Restockable_Lines()
    {
        var suffix = Guid.NewGuid().ToString("N")[..8];
        var now = new DateTimeOffset(2026, 12, 17, 10, 0, 0, TimeSpan.Zero);
        var store = Store.Create(Guid.NewGuid(), "Return Batch Store", $"ret-batch-{suffix}", StoreType.OnlineOnly, StoreStatus.Active, now);
        var category = Category.Create(Guid.NewGuid(), store.Id, "Batch Category", $"ret-batch-cat-{suffix}", true, 1);
        var actorId = Guid.NewGuid();
        var orderId = Guid.NewGuid();
        Product[] products;
        var orderItemIds = Enumerable.Range(0, 3).Select(_ => Guid.NewGuid()).ToArray();
        var orderNumber = $"RF-RET-BATCH-{suffix}";

        try
        {
            await using (var seedDb = _fixture.CreateDbContext())
            {
                var settings = StoreSettings.Create(Guid.NewGuid(), store, Jod, "Asia/Amman", true, false);
                products = Enumerable.Range(1, 3)
                    .Select(index => Product.Create(
                        Guid.NewGuid(),
                        store.Id,
                        category.Id,
                        $"Batch Item {index}",
                        10m,
                        settings,
                        Jod,
                        ProductStatus.Published,
                        now,
                        sku: $"RBT-{suffix}-{index}"))
                    .ToArray();

                seedDb.Stores.Add(store);
                seedDb.StoreSettings.Add(settings);
                seedDb.Categories.Add(category);
                seedDb.Products.AddRange(products);
                seedDb.InventoryItems.AddRange(products.Select(product =>
                    InventoryItem.Create(Guid.NewGuid(), store.Id, product.Id, 5, 0)));
                await seedDb.SaveChangesAsync();

                await seedDb.Database.ExecuteSqlInterpolatedAsync($"""
                    INSERT INTO dbo.Orders (Id, StoreId, CustomerId, OrderNumber, FulfillmentMode, OrderStatus, FulfillmentStatus, PaymentStatus, CurrencyCode, Subtotal, DeliveryFee, Total, CreatedAtUtc, ReservationExpiresAtUtc, CustomerPhone)
                    VALUES ({orderId}, {store.Id}, {Guid.NewGuid()}, {orderNumber}, {1}, {(int)OrderStatus.Confirmed}, {(int)FulfillmentStatus.Delivered}, {(int)PaymentStatus.Collected}, {"JOD"}, {60m}, {0m}, {60m}, {now}, {now.AddHours(1)}, {"+962790000201"});

                    INSERT INTO dbo.OrderItems (Id, StoreId, OrderId, ProductId, ProductName, UnitPrice, Quantity, LineTotal, InventoryReservationStatus)
                    VALUES
                      ({orderItemIds[0]}, {store.Id}, {orderId}, {products[0].Id}, {"Batch Item 1"}, {10m}, {2}, {20m}, {(int)InventoryReservationStatus.Committed}),
                      ({orderItemIds[1]}, {store.Id}, {orderId}, {products[1].Id}, {"Batch Item 2"}, {10m}, {2}, {20m}, {(int)InventoryReservationStatus.Committed}),
                      ({orderItemIds[2]}, {store.Id}, {orderId}, {products[2].Id}, {"Batch Item 3"}, {10m}, {2}, {20m}, {(int)InventoryReservationStatus.Committed});
                    """);
            }

            CustomerReturnDto received;
            await using (var setupDb = _fixture.CreateDbContext())
            {
                var setupService = new CustomerReturnService(setupDb, new FixedTimeProvider(now));
                var created = await setupService.CreateReturnAsync(
                    store.Id,
                    new CreateCustomerReturnCommand(
                        orderId,
                        "Batch inventory restock verification",
                        orderItemIds.Select(id => new CreateReturnItemInput(id, 1)).ToArray()),
                    $"ret-batch-{suffix}");

                var approved = await setupService.ApproveAsync(
                    store.Id,
                    created.Id,
                    IfMatchPrecondition.FromVersion(created.Version));
                received = (await setupService.MarkReceivedAsync(
                    store.Id,
                    created.Id,
                    IfMatchPrecondition.FromVersion(approved!.Version)))!;
            }

            var queryCounter = new InventoryQueryCounter();
            var options = new DbContextOptionsBuilder<RetailFlowDbContext>()
                .UseSqlServer(_fixture.ConnectionString)
                .AddInterceptors(queryCounter)
                .Options;

            await using (var measuredDb = new RetailFlowDbContext(options))
            {
                var measuredService = new CustomerReturnService(measuredDb, new FixedTimeProvider(now));
                var inspected = await measuredService.InspectAsync(
                    store.Id,
                    actorId,
                    received.Id,
                    new InspectReturnCommand(received.Items
                        .Select(item => new InspectReturnItemInput(item.Id, ReturnItemDisposition.Restockable))
                        .ToArray()),
                    IfMatchPrecondition.FromVersion(received.Version));

                Assert.Equal(ReturnRequestStatus.Inspected, inspected!.Status);
            }

            Assert.Equal(1, queryCounter.InventoryItemReads);
            Assert.Equal(1, queryCounter.StockCountLineReads);

            await using var verifyDb = _fixture.CreateDbContext();
            var persistedQuantities = await verifyDb.InventoryItems
                .Where(item => item.StoreId == store.Id)
                .OrderBy(item => item.ProductId)
                .Select(item => item.OnHand)
                .ToListAsync();
            Assert.Equal(new[] { 6, 6, 6 }, persistedQuantities);
            Assert.Equal(3, await verifyDb.InventoryAdjustments.CountAsync(adjustment => adjustment.StoreId == store.Id));
        }
        finally
        {
            await CleanupAsync([store.Id]);
        }
    }

    [Fact]
    public async Task StockCount_Reconciliation_Batches_InventoryReads_ForMultipleApprovedLines()
    {
        var suffix = Guid.NewGuid().ToString("N")[..8];
        var now = new DateTimeOffset(2026, 12, 18, 12, 0, 0, TimeSpan.Zero);
        var store = Store.Create(Guid.NewGuid(), "Stock Batch Store", $"stock-batch-{suffix}", StoreType.OnlineOnly, StoreStatus.Active, now);
        var category = Category.Create(Guid.NewGuid(), store.Id, "Batch Category", $"stock-batch-cat-{suffix}", true, 1);
        var actorId = Guid.NewGuid();
        var productNames = new[] { "Batch Item A", "Batch Item B", "Batch Item C" };
        var productIds = new Guid[productNames.Length];
        StockCountSessionDto submittedSession;

        try
        {
            await using (var setupDb = _fixture.CreateDbContext())
            {
                var settings = StoreSettings.Create(Guid.NewGuid(), store, Jod, "Asia/Amman", true, false);
                var products = productNames.Select((name, index) =>
                    Product.Create(
                        Guid.NewGuid(),
                        store.Id,
                        category.Id,
                        name,
                        10m,
                        settings,
                        Jod,
                        ProductStatus.Published,
                        now,
                        sku: $"STOCK-BATCH-{suffix}-{index}"))
                    .ToArray();
                for (var index = 0; index < products.Length; index++)
                    productIds[index] = products[index].Id;

                setupDb.Stores.Add(store);
                setupDb.StoreSettings.Add(settings);
                setupDb.Categories.Add(category);
                setupDb.Products.AddRange(products);
                setupDb.InventoryItems.AddRange(products.Select(product =>
                    InventoryItem.Create(Guid.NewGuid(), store.Id, product.Id, 10, 0)));
                await setupDb.SaveChangesAsync();
            }

            await using (var setupDb = _fixture.CreateDbContext())
            {
                var service = new StockCountService(setupDb, new FixedTimeProvider(now));
                var session = await service.CreateSessionAsync(
                    store.Id,
                    actorId,
                    new CreateStockCountCommand($"CNT-STOCK-BATCH-{suffix}", "Batch reconciliation", productIds));

                // Acquire and submit every line so reconciliation receives valid observed baselines and rowversions.
                foreach (var line in session.Lines.OrderBy(line => line.ProductName))
                {
                    var begun = await service.BeginLineCountAsync(
                        store.Id,
                        actorId,
                        session.Id,
                        line.Id,
                        IfMatchPrecondition.FromVersion(session.Version));
                    Assert.NotNull(begun);

                    var submitted = await service.SubmitLineCountAsync(
                        store.Id,
                        actorId,
                        session.Id,
                        line.Id,
                        new SubmitLineCountCommand(9, VarianceReasonCode.Shrinkage, "Batch shrinkage"),
                        IfMatchPrecondition.FromVersion(begun!.Version));
                    Assert.NotNull(submitted);
                    session = submitted!;
                }

                submittedSession = session;
            }

            var queryCounter = new InventoryQueryCounter();
            var options = new DbContextOptionsBuilder<RetailFlowDbContext>()
                .UseSqlServer(_fixture.ConnectionString)
                .AddInterceptors(queryCounter)
                .Options;

            await using (var measuredDb = new RetailFlowDbContext(options))
            {
                var service = new StockCountService(measuredDb, new FixedTimeProvider(now));
                var completed = await service.ReconcileAndCompleteAsync(
                    store.Id,
                    actorId,
                    submittedSession.Id,
                    new ReconcileStockCountCommand(submittedSession.Lines
                        .Select(line => new ReconcileStockCountLineInput(line.Id, Approve: true, "Batch approved"))
                        .ToArray()),
                    IfMatchPrecondition.FromVersion(submittedSession.Version));

                Assert.NotNull(completed);
                Assert.Equal(StockCountStatus.Completed, completed!.Status);
                Assert.All(completed.Lines, line => Assert.Equal(-1, line.AppliedAdjustmentDelta));
            }

            // Two fixed reader commands are expected: one batched InventoryItems target read
            // for all approved lines, plus one store-wide CountAsync used by the response DTO.
            // The target read stays constant as approved line count grows; there is no per-line read.
            Assert.Equal(2, queryCounter.InventoryItemReads);

            await using var verifyDb = _fixture.CreateDbContext();
            var balances = await verifyDb.InventoryItems
                .AsNoTracking()
                .Where(item => item.StoreId == store.Id)
                .OrderBy(item => item.ProductId)
                .Select(item => item.OnHand)
                .ToArrayAsync();
            Assert.Equal(new[] { 9, 9, 9 }, balances);
            Assert.Equal(3, await verifyDb.InventoryAdjustments.CountAsync(adjustment => adjustment.StoreId == store.Id));
        }
        finally
        {
            await CleanupAsync([store.Id]);
        }
    }

    [Fact]
    public async Task StockCount_Reconciliation_Preserves_Concurrent_Orders_And_Creates_Traceable_Adjustments()
    {
        var suffix = Guid.NewGuid().ToString("N")[..8];
        var now = new DateTimeOffset(2026, 12, 16, 15, 0, 0, TimeSpan.Zero);
        var store = Store.Create(Guid.NewGuid(), "Inv Alpha", $"inv-a-{suffix}", StoreType.OnlineOnly, StoreStatus.Active, now);
        var cat = Category.Create(Guid.NewGuid(), store.Id, "Cat", $"icat-{suffix}", true, 1);
        var actorId = Guid.NewGuid();
        Guid pId;

        await using (var db = _fixture.CreateDbContext())
        {
            var settings = StoreSettings.Create(Guid.NewGuid(), store, Jod, "Asia/Amman", true, false);
            var p = Product.Create(Guid.NewGuid(), store.Id, cat.Id, "Counted Item", 10m, settings, Jod, ProductStatus.Published, now, sku: "CNT-1");
            pId = p.Id;

            db.Stores.Add(store);
            db.StoreSettings.Add(settings);
            db.Categories.Add(cat);
            db.Products.Add(p);
            db.InventoryItems.Add(InventoryItem.Create(Guid.NewGuid(), store.Id, p.Id, 10, 0));
            await db.SaveChangesAsync();
        }

        try
        {
            await using var db = _fixture.CreateDbContext();
            var svc = new StockCountService(db, new FixedTimeProvider(now));

            // 1. Create count session (SnapshotOnHand = 10)
            var session = await svc.CreateSessionAsync(store.Id, actorId, new CreateStockCountCommand($"CNT-{suffix}", "Cycle count", [pId]));
            var line = Assert.Single(session.Lines);
            Assert.Equal(10, line.SnapshotOnHand);

            // 2. Acquire per-item count lock (ObservedOnHand = 10)
            var begun = await svc.BeginLineCountAsync(
                store.Id,
                actorId,
                session.Id,
                line.Id,
                IfMatchPrecondition.FromVersion(session.Version));

            // 3. Submit physical count = 8 (variance = -2 vs observed 10)
            var submitted = await svc.SubmitLineCountAsync(
                store.Id,
                actorId,
                session.Id,
                line.Id,
                new SubmitLineCountCommand(8, VarianceReasonCode.Shrinkage, "Shrinkage confirmed"),
                IfMatchPrecondition.FromVersion(begun!.Version));

            // 4. Concurrent order reserves 2 units after count submission and before reconciliation
            var invItem = await db.InventoryItems.SingleAsync(i => i.ProductId == pId);
            invItem.Reserve(2);
            await db.SaveChangesAsync();

            // 5. Reconcile & Complete: OnHand becomes 10 + (-2) = 8 >= Reserved (2), adjustment logged!
            var completed = await svc.ReconcileAndCompleteAsync(
                store.Id,
                actorId,
                session.Id,
                new ReconcileStockCountCommand([new ReconcileStockCountLineInput(line.Id, Approve: true, "Shrinkage confirmed")]),
                IfMatchPrecondition.FromVersion(submitted!.Version));

            Assert.Equal(StockCountStatus.Completed, completed!.Status);
            Assert.Equal(-2, completed.Lines[0].AppliedAdjustmentDelta);
            Assert.NotNull(completed.Lines[0].InventoryAdjustmentId);

            var invAfter = await db.InventoryItems.SingleAsync(i => i.ProductId == pId);
            Assert.Equal(8, invAfter.OnHand);
            Assert.Equal(2, invAfter.Reserved);
            Assert.Equal(6, invAfter.Available);
        }
        finally
        {
            await CleanupAsync([store.Id]);
        }
    }

    [Fact]
    public async Task StockCount_PerItemLock_ObservationBaseline_PostSubmitMovement_And_PartialExceptions_On_SqlServer()
    {
        var suffix = Guid.NewGuid().ToString("N")[..8];
        var t0 = new DateTimeOffset(2026, 12, 17, 2, 0, 0, TimeSpan.Zero);
        var store = Store.Create(Guid.NewGuid(), "Stock Lock Store", $"lock-a-{suffix}", StoreType.OnlineOnly, StoreStatus.Active, t0);
        var otherStore = Store.Create(Guid.NewGuid(), "Other Lock Store", $"lock-b-{suffix}", StoreType.OnlineOnly, StoreStatus.Active, t0);
        var cat = Category.Create(Guid.NewGuid(), store.Id, "Cat", $"lcat-{suffix}", true, 1);
        var actorId = Guid.NewGuid();
        var otherActorId = Guid.NewGuid();
        Guid p1;
        Guid p2;

        await using (var seedDb = _fixture.CreateDbContext())
        {
            var settings = StoreSettings.Create(Guid.NewGuid(), store, Jod, "Asia/Amman", true, false);
            var otherSettings = StoreSettings.Create(Guid.NewGuid(), otherStore, Jod, "Asia/Amman", true, false);
            var prod1 = Product.Create(Guid.NewGuid(), store.Id, cat.Id, "Item A", 20m, settings, Jod, ProductStatus.Published, t0, sku: $"LCK-A-{suffix}");
            var prod2 = Product.Create(Guid.NewGuid(), store.Id, cat.Id, "Item B", 15m, settings, Jod, ProductStatus.Published, t0, sku: $"LCK-B-{suffix}");
            p1 = prod1.Id;
            p2 = prod2.Id;

            seedDb.Stores.AddRange(store, otherStore);
            seedDb.StoreSettings.AddRange(settings, otherSettings);
            seedDb.Categories.Add(cat);
            seedDb.Products.AddRange(prod1, prod2);
            seedDb.InventoryItems.AddRange(
                InventoryItem.Create(Guid.NewGuid(), store.Id, prod1.Id, 10, 0),
                InventoryItem.Create(Guid.NewGuid(), store.Id, prod2.Id, 5, 0));
            await seedDb.SaveChangesAsync();
        }

        try
        {
            await using var db = _fixture.CreateDbContext();
            var tp = new MutableTimeProvider(t0);
            var svc = new StockCountService(db, tp);

            // 1. Create session (SnapshotOnHand = 10 for p1, 5 for p2)
            var session = await svc.CreateSessionAsync(store.Id, actorId, new CreateStockCountCommand($"CNT-LOCK-{store.Id:N}"[..16], null, [p1, p2]));
            Assert.Equal(2, session.IncludedItems);
            var line1 = session.Lines.Single(l => l.ProductId == p1);
            var line2 = session.Lines.Single(l => l.ProductId == p2);

            // 2. Movement BEFORE physical observation: fulfillment reduces p1 OnHand from 10 -> 7
            var inv1 = await db.InventoryItems.SingleAsync(i => i.ProductId == p1);
            inv1.AdjustOnHand(-3);
            await db.SaveChangesAsync();

            // 3. BeginLineCount on p1 captures ObservedOnHand = 7 and acquires exclusive lease
            var begun = await svc.BeginLineCountAsync(store.Id, actorId, session.Id, line1.Id, IfMatchPrecondition.FromVersion(session.Version));
            var lockedLine1 = begun!.Lines.Single(l => l.Id == line1.Id);
            Assert.True(lockedLine1.HasActiveLease);
            Assert.Equal(7, lockedLine1.ObservedOnHand);

            // Cross-store isolation: other store cannot access this session
            Assert.Null(await svc.GetSessionByIdAsync(otherStore.Id, session.Id));

            // Competing BeginLineCount by another user is blocked while lease active
            await Assert.ThrowsAsync<InventoryCountLockActiveException>(() =>
                svc.BeginLineCountAsync(store.Id, otherActorId, session.Id, line1.Id, IfMatchPrecondition.FromVersion(begun.Version)));

            // Active lock blocks InventoryCountLockGuard on p1, but NOT on unlocked p2
            await Assert.ThrowsAsync<InventoryCountLockActiveException>(() =>
                InventoryCountLockGuard.EnsureNoActiveCountLockAsync(db, store.Id, p1, null, tp.GetUtcNow(), CancellationToken.None));
            await InventoryCountLockGuard.EnsureNoActiveCountLockAsync(db, store.Id, p2, null, tp.GetUtcNow(), CancellationToken.None);

            // 4. Renew lease at +10m, then SubmitLineCount for 6 (variance = 6 - 7 = -1)
            tp.SetUtcNow(t0.AddMinutes(10));
            var renewed = await svc.RenewLineCountAsync(store.Id, actorId, session.Id, line1.Id, IfMatchPrecondition.FromVersion(begun.Version));
            var submitted1 = await svc.SubmitLineCountAsync(
                store.Id,
                actorId,
                session.Id,
                line1.Id,
                new SubmitLineCountCommand(6, VarianceReasonCode.Shrinkage, "1 unit missing"),
                IfMatchPrecondition.FromVersion(renewed!.Version));
            Assert.False(submitted1!.Lines.Single(l => l.Id == line1.Id).HasActiveLease);
            Assert.Equal(-1, submitted1.Lines.Single(l => l.Id == line1.Id).VarianceAtCount);

            // 5. Post-submission movement (-2) on p1 is preserved (7 -> 5)
            await db.Entry(inv1).ReloadAsync();
            inv1.AdjustOnHand(-2);
            await db.SaveChangesAsync();

            // 6. Begin & expire lease on p2, verify expired lease cannot be submitted, then re-begin & submit 5
            var begun2 = await svc.BeginLineCountAsync(store.Id, actorId, session.Id, line2.Id, IfMatchPrecondition.FromVersion(submitted1.Version));
            var activeLease2 = begun2 ?? throw new InvalidOperationException("Expected the second stock-count lease to be acquired.");
            tp.SetUtcNow(t0.AddMinutes(30));
            await Assert.ThrowsAsync<InvalidOperationException>(() =>
                svc.SubmitLineCountAsync(store.Id, actorId, session.Id, line2.Id, new SubmitLineCountCommand(5), IfMatchPrecondition.FromVersion(activeLease2.Version)));

            var reBegun2 = await svc.BeginLineCountAsync(store.Id, actorId, session.Id, line2.Id, IfMatchPrecondition.FromVersion(activeLease2.Version));
            var submitted2 = await svc.SubmitLineCountAsync(
                store.Id,
                actorId,
                session.Id,
                line2.Id,
                new SubmitLineCountCommand(5, VarianceReasonCode.None),
                IfMatchPrecondition.FromVersion(reBegun2!.Version));

            // 7. Partial approval: approve line1 (-1), reject line2 with reason -> CompletedWithExceptions
            var reconciled = await svc.ReconcileAndCompleteAsync(
                store.Id,
                actorId,
                session.Id,
                new ReconcileStockCountCommand([
                    new ReconcileStockCountLineInput(line1.Id, Approve: true, "Shrinkage applied"),
                    new ReconcileStockCountLineInput(line2.Id, Approve: false, "Hold for secondary check")
                ]),
                IfMatchPrecondition.FromVersion(submitted2!.Version));

            Assert.Equal(StockCountStatus.CompletedWithExceptions, reconciled!.Status);
            // Final OnHand on p1: 5 (after post-submit movement) + (-1) = 4 (NOT 1 or 6!)
            await db.Entry(inv1).ReloadAsync();
            Assert.Equal(4, inv1.OnHand);

            // Duplicate reconciliation is rejected
            await Assert.ThrowsAsync<InvalidOperationException>(() =>
                svc.ReconcileAndCompleteAsync(
                    store.Id,
                    actorId,
                    session.Id,
                    new ReconcileStockCountCommand([new ReconcileStockCountLineInput(line1.Id, Approve: true, "Dup")]),
                    IfMatchPrecondition.FromVersion(reconciled.Version)));
        }
        finally
        {
            await CleanupAsync([store.Id, otherStore.Id]);
        }
    }

    [Fact]
    public async Task Sql_InventoryMutation_WaitsForSharedItemLock_AndRespectsActiveStockCountLease()
    {
        var suffix = Guid.NewGuid().ToString("N")[..8];
        var now = new DateTimeOffset(2026, 12, 19, 10, 0, 0, TimeSpan.Zero);
        var store = Store.Create(Guid.NewGuid(), "Inventory Lock Store", $"inv-lock-{suffix}", StoreType.OnlineOnly, StoreStatus.Active, now);
        var category = Category.Create(Guid.NewGuid(), store.Id, "Inventory Lock Category", $"inv-lock-cat-{suffix}", true, 1);
        var settings = StoreSettings.Create(Guid.NewGuid(), store, Jod, "Asia/Amman", true, false);
        var product = Product.Create(Guid.NewGuid(), store.Id, category.Id, "Lockable Item", 8m, settings, Jod, ProductStatus.Published, now, sku: $"ILK-{suffix}");

        try
        {
            await using (var seedDb = _fixture.CreateDbContext())
            {
                seedDb.Stores.Add(store);
                seedDb.StoreSettings.Add(settings);
                seedDb.Categories.Add(category);
                seedDb.Products.Add(product);
                seedDb.InventoryItems.Add(InventoryItem.Create(Guid.NewGuid(), store.Id, product.Id, 10, 0));
                await seedDb.SaveChangesAsync();
            }

            string initialVersion;
            await using (var readDb = _fixture.CreateDbContext())
            {
                var inventory = await readDb.InventoryItems.SingleAsync(item => item.StoreId == store.Id && item.ProductId == product.Id);
                initialVersion = Convert.ToBase64String(inventory.RowVersion);
            }

            await using (var lockDb = _fixture.CreateDbContext())
            await using (var lockTransaction = await lockDb.Database.BeginTransactionAsync())
            {
                await InventoryCountLockGuard.AcquireInventoryItemLocksAsync(
                    lockDb,
                    store.Id,
                    [(product.Id, (Guid?)null)],
                    CancellationToken.None);

                var lockCommandStarted = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
                var options = new DbContextOptionsBuilder<RetailFlowDbContext>()
                    .UseSqlServer(_fixture.ConnectionString)
                    .AddInterceptors(new ApplicationLockCommandSignalInterceptor(lockCommandStarted))
                    .Options;
                var mutationTask = Task.Run(async () =>
                {
                    await using var mutationDb = new RetailFlowDbContext(options);
                    var service = new MerchantCatalogService(mutationDb, new FixedTimeProvider(now));
                    return await service.SetInventoryOnHandAsync(
                        store.Id,
                        product.Id,
                        12,
                        IfMatchPrecondition.FromVersion(initialVersion),
                        CancellationToken.None);
                });

                // Signal after the writer submits the exact app-lock SQL command, before SQL Server executes it.
                await lockCommandStarted.Task.WaitAsync(TimeSpan.FromSeconds(10));
                Assert.False(mutationTask.IsCompleted);

                await lockTransaction.CommitAsync();
                var newVersion = await mutationTask.WaitAsync(TimeSpan.FromSeconds(15));
                Assert.False(string.IsNullOrWhiteSpace(newVersion));
            }

            StockCountSessionDto countedSession;
            await using (var countDb = _fixture.CreateDbContext())
            {
                var countService = new StockCountService(countDb, new FixedTimeProvider(now));
                countedSession = await countService.CreateSessionAsync(
                    store.Id,
                    Guid.NewGuid(),
                    new CreateStockCountCommand($"CNT-INV-{suffix}", null, [product.Id]));
                var line = countedSession.Lines.Single();

                var begun = await countService.BeginLineCountAsync(
                    store.Id,
                    Guid.NewGuid(),
                    countedSession.Id,
                    line.Id,
                    IfMatchPrecondition.FromVersion(countedSession.Version));
                Assert.True(begun!.Lines.Single().HasActiveLease);
            }

            string currentVersion;
            await using (var readDb = _fixture.CreateDbContext())
            {
                var inventory = await readDb.InventoryItems.SingleAsync(item => item.StoreId == store.Id && item.ProductId == product.Id);
                Assert.Equal(12, inventory.OnHand);
                currentVersion = Convert.ToBase64String(inventory.RowVersion);
            }

            await using (var mutationDb = _fixture.CreateDbContext())
            {
                var service = new MerchantCatalogService(mutationDb, new FixedTimeProvider(now));
                await Assert.ThrowsAsync<InventoryCountLockActiveException>(() =>
                    service.SetInventoryOnHandAsync(
                        store.Id,
                        product.Id,
                        15,
                        IfMatchPrecondition.FromVersion(currentVersion),
                        CancellationToken.None));
            }

            await using var verifyDb = _fixture.CreateDbContext();
            var persistedInventory = await verifyDb.InventoryItems.SingleAsync(item => item.StoreId == store.Id && item.ProductId == product.Id);
            Assert.Equal(12, persistedInventory.OnHand);
            Assert.Equal(1, await verifyDb.InventoryAdjustments.CountAsync(adjustment =>
                adjustment.StoreId == store.Id && adjustment.ProductId == product.Id));
        }
        finally
        {
            await CleanupAsync([store.Id]);
        }
    }

    [Fact]
    public async Task Sql_Concurrent_BeginCount_ForSameInventoryItem_AllowsOnlyOneActiveLease()
    {
        var suffix = Guid.NewGuid().ToString("N")[..8];
        var now = new DateTimeOffset(2026, 12, 19, 11, 0, 0, TimeSpan.Zero);
        var store = Store.Create(Guid.NewGuid(), "Concurrent Count Store", $"cc-lock-{suffix}", StoreType.OnlineOnly, StoreStatus.Active, now);
        var category = Category.Create(Guid.NewGuid(), store.Id, "Concurrent Count Category", $"cc-cat-{suffix}", true, 1);
        var settings = StoreSettings.Create(Guid.NewGuid(), store, Jod, "Asia/Amman", true, false);
        var product = Product.Create(Guid.NewGuid(), store.Id, category.Id, "Counted Once Item", 9m, settings, Jod, ProductStatus.Published, now, sku: $"CCL-{suffix}");

        try
        {
            await using (var seedDb = _fixture.CreateDbContext())
            {
                seedDb.Stores.Add(store);
                seedDb.StoreSettings.Add(settings);
                seedDb.Categories.Add(category);
                seedDb.Products.Add(product);
                seedDb.InventoryItems.Add(InventoryItem.Create(Guid.NewGuid(), store.Id, product.Id, 7, 0));
                await seedDb.SaveChangesAsync();
            }

            StockCountSessionDto sessionA;
            StockCountSessionDto sessionB;
            await using (var dbA = _fixture.CreateDbContext())
            {
                sessionA = await new StockCountService(dbA, new FixedTimeProvider(now))
                    .CreateSessionAsync(store.Id, Guid.NewGuid(),
                        new CreateStockCountCommand($"CNT-A-{suffix}", null, [product.Id]));
            }
            await using (var dbB = _fixture.CreateDbContext())
            {
                sessionB = await new StockCountService(dbB, new FixedTimeProvider(now))
                    .CreateSessionAsync(store.Id, Guid.NewGuid(),
                        new CreateStockCountCommand($"CNT-B-{suffix}", null, [product.Id]));
            }

            var actorA = Guid.NewGuid();
            var actorB = Guid.NewGuid();

            async Task<bool> TryBeginAsync(StockCountSessionDto session, Guid actorId)
            {
                await using var db = _fixture.CreateDbContext();
                var service = new StockCountService(db, new FixedTimeProvider(now));
                try
                {
                    await service.BeginLineCountAsync(
                        store.Id,
                        actorId,
                        session.Id,
                        session.Lines.Single().Id,
                        IfMatchPrecondition.FromVersion(session.Version));
                    return true;
                }
                catch (InventoryCountLockActiveException)
                {
                    return false;
                }
            }

            var outcomes = await Task.WhenAll(
                TryBeginAsync(sessionA, actorA),
                TryBeginAsync(sessionB, actorB));

            Assert.Single(outcomes, outcome => outcome);
            Assert.Single(outcomes, outcome => !outcome);

            await using var verifyDb = _fixture.CreateDbContext();
            var activeLeases = await verifyDb.StockCountLines
                .AsNoTracking()
                .Where(line => line.StoreId == store.Id &&
                               line.ProductId == product.Id &&
                               line.HasActiveLease &&
                               line.LeaseExpiresAtUtc > now)
                .ToListAsync();
            Assert.Single(activeLeases);
        }
        finally
        {
            await CleanupAsync([store.Id]);
        }
    }

    [Fact]
    public async Task Sql_TenantScopedForeignKey_Rejects_CustomerReturn_Pointing_To_AnotherStoresOrder()
    {
        var suffix = Guid.NewGuid().ToString("N")[..8];
        var now = new DateTimeOffset(2026, 12, 18, 9, 30, 0, TimeSpan.Zero);
        var storeA = Store.Create(Guid.NewGuid(), "Return Tenant A", $"return-a-{suffix}", StoreType.OnlineOnly, StoreStatus.Active, now);
        var storeB = Store.Create(Guid.NewGuid(), "Return Tenant B", $"return-b-{suffix}", StoreType.OnlineOnly, StoreStatus.Active, now);
        var categoryA = Category.Create(Guid.NewGuid(), storeA.Id, "Category A", $"rta-{suffix}", true, 1);
        var categoryB = Category.Create(Guid.NewGuid(), storeB.Id, "Category B", $"rtb-{suffix}", true, 1);
        var orderAId = Guid.NewGuid();
        var orderItemBId = Guid.NewGuid();
        var returnId = Guid.NewGuid();
        var productA = Product.Create(Guid.NewGuid(), storeA.Id, categoryA.Id, "Tenant A Product", 10m,
            StoreSettings.Create(Guid.NewGuid(), storeA, Jod, "Asia/Amman", true, false), Jod, ProductStatus.Published, now);
        var productBSettings = StoreSettings.Create(Guid.NewGuid(), storeB, Jod, "Asia/Amman", true, false);
        var productB = Product.Create(Guid.NewGuid(), storeB.Id, categoryB.Id, "Tenant B Product", 10m,
            productBSettings, Jod, ProductStatus.Published, now);

        try
        {
            await using var db = _fixture.CreateDbContext();
            db.Stores.AddRange(storeA, storeB);
            db.StoreSettings.AddRange(
                StoreSettings.Create(Guid.NewGuid(), storeA, Jod, "Asia/Amman", true, false),
                productBSettings);
            db.Categories.AddRange(categoryA, categoryB);
            db.Products.AddRange(productA, productB);
            await db.SaveChangesAsync();

            await db.Database.ExecuteSqlInterpolatedAsync($"""
                INSERT INTO dbo.Orders (Id, StoreId, CustomerId, OrderNumber, FulfillmentMode, OrderStatus, FulfillmentStatus, PaymentStatus, CurrencyCode, Subtotal, DeliveryFee, Total, CreatedAtUtc, ReservationExpiresAtUtc, CustomerPhone)
                VALUES ({orderAId}, {storeA.Id}, {Guid.NewGuid()}, {"RF-RET-TENANT-" + suffix}, {1}, {(int)OrderStatus.Confirmed}, {(int)FulfillmentStatus.Delivered}, {(int)PaymentStatus.Collected}, {"JOD"}, {10m}, {0m}, {10m}, {now}, {now.AddHours(1)}, {"+962790000202"});

                INSERT INTO dbo.Orders (Id, StoreId, CustomerId, OrderNumber, FulfillmentMode, OrderStatus, FulfillmentStatus, PaymentStatus, CurrencyCode, Subtotal, DeliveryFee, Total, CreatedAtUtc, ReservationExpiresAtUtc, CustomerPhone)
                VALUES ({Guid.NewGuid()}, {storeB.Id}, {Guid.NewGuid()}, {"RF-RET-TENANT-B-" + suffix}, {1}, {(int)OrderStatus.Confirmed}, {(int)FulfillmentStatus.Delivered}, {(int)PaymentStatus.Collected}, {"JOD"}, {10m}, {0m}, {10m}, {now}, {now.AddHours(1)}, {"+962790000203"});

                INSERT INTO dbo.OrderItems (Id, StoreId, OrderId, ProductId, ProductName, UnitPrice, Quantity, LineTotal, InventoryReservationStatus)
                VALUES ({orderItemBId}, {storeB.Id}, (SELECT TOP(1) Id FROM dbo.Orders WHERE StoreId = {storeB.Id}), {productB.Id}, {"Tenant B Product"}, {10m}, {1}, {10m}, {(int)InventoryReservationStatus.Committed});
                """);

            var item = CustomerReturnItem.Create(
                Guid.NewGuid(), storeB.Id, returnId, orderItemBId, productB.Id, null, "Tenant B Product", 10m, 1);
            var invalidReturn = CustomerReturn.CreateRequest(
                returnId, storeB.Id, orderAId, Guid.NewGuid(), $"RET-TENANT-{suffix}",
                "Tenant relationship negative test", "JOD", [item], now);
            db.CustomerReturns.Add(invalidReturn);

            await Assert.ThrowsAsync<DbUpdateException>(() => db.SaveChangesAsync());
        }
        finally
        {
            await CleanupAsync([storeA.Id, storeB.Id]);
        }
    }

    [Fact]
    public async Task Sql_TenantScopedForeignKey_Rejects_StockCountLine_Attached_To_AnotherStoresSession()
    {
        var suffix = Guid.NewGuid().ToString("N")[..8];
        var now = new DateTimeOffset(2026, 12, 18, 10, 0, 0, TimeSpan.Zero);
        var storeA = Store.Create(Guid.NewGuid(), "Stock Tenant A", $"stock-tenant-a-{suffix}", StoreType.OnlineOnly, StoreStatus.Active, now);
        var storeB = Store.Create(Guid.NewGuid(), "Stock Tenant B", $"stock-tenant-b-{suffix}", StoreType.OnlineOnly, StoreStatus.Active, now);
        var categoryA = Category.Create(Guid.NewGuid(), storeA.Id, "Category A", $"sta-{suffix}", true, 1);
        var categoryB = Category.Create(Guid.NewGuid(), storeB.Id, "Category B", $"stb-{suffix}", true, 1);
        var settingsA = StoreSettings.Create(Guid.NewGuid(), storeA, Jod, "Asia/Amman", true, false);
        var settingsB = StoreSettings.Create(Guid.NewGuid(), storeB, Jod, "Asia/Amman", true, false);
        var productA = Product.Create(Guid.NewGuid(), storeA.Id, categoryA.Id, "Stock A", 10m, settingsA, Jod, ProductStatus.Published, now);
        var productB = Product.Create(Guid.NewGuid(), storeB.Id, categoryB.Id, "Stock B", 10m, settingsB, Jod, ProductStatus.Published, now);
        var actorId = Guid.NewGuid();
        var sessionId = Guid.NewGuid();

        try
        {
            await using var db = _fixture.CreateDbContext();
            db.Stores.AddRange(storeA, storeB);
            db.StoreSettings.AddRange(settingsA, settingsB);
            db.Categories.AddRange(categoryA, categoryB);
            db.Products.AddRange(productA, productB);

            var validLine = StockCountLine.Create(
                Guid.NewGuid(), storeA.Id, sessionId, productA.Id, null, "Stock A", null, 1, 0);
            var session = StockCountSession.Create(
                sessionId, storeA.Id, $"SC-TENANT-{suffix}", null, actorId, [validLine], now);
            var crossTenantLine = StockCountLine.Create(
                Guid.NewGuid(), storeB.Id, sessionId, productB.Id, null, "Stock B", null, 1, 0);

            db.StockCountSessions.Add(session);
            db.StockCountLines.Add(crossTenantLine);

            await Assert.ThrowsAsync<DbUpdateException>(() => db.SaveChangesAsync());
        }
        finally
        {
            await CleanupAsync([storeA.Id, storeB.Id]);
        }
    }

    [Fact]
    public async Task StockCount_SubmittingWithoutActiveLock_IsRejected_And_CannotReconcileInventory_On_SqlServer()
    {
        var suffix = Guid.NewGuid().ToString("N")[..8];
        var now = new DateTimeOffset(2026, 12, 17, 3, 0, 0, TimeSpan.Zero);
        var store = Store.Create(Guid.NewGuid(), "No Lock Guard Store", $"nolock-{suffix}", StoreType.OnlineOnly, StoreStatus.Active, now);
        var cat = Category.Create(Guid.NewGuid(), store.Id, "Cat", $"nlcat-{suffix}", true, 1);
        var actorId = Guid.NewGuid();
        Guid pId;

        await using (var seedDb = _fixture.CreateDbContext())
        {
            var settings = StoreSettings.Create(Guid.NewGuid(), store, Jod, "Asia/Amman", true, false);
            var prod = Product.Create(Guid.NewGuid(), store.Id, cat.Id, "Locked Item", 12m, settings, Jod, ProductStatus.Published, now, sku: $"NLK-{suffix}");
            pId = prod.Id;

            seedDb.Stores.Add(store);
            seedDb.StoreSettings.Add(settings);
            seedDb.Categories.Add(cat);
            seedDb.Products.Add(prod);
            seedDb.InventoryItems.Add(InventoryItem.Create(Guid.NewGuid(), store.Id, prod.Id, 10, 0));
            await seedDb.SaveChangesAsync();
        }

        try
        {
            await using var db = _fixture.CreateDbContext();
            var svc = new StockCountService(db, new FixedTimeProvider(now));

            var session = await svc.CreateSessionAsync(store.Id, actorId, new CreateStockCountCommand($"CNT-NLK-{suffix}", null, [pId]));
            var line = Assert.Single(session.Lines);

            // 1. Direct SubmitLineCountAsync without BeginLineCountAsync must fail
            await Assert.ThrowsAsync<InvalidOperationException>(() =>
                svc.SubmitLineCountAsync(
                    store.Id,
                    actorId,
                    session.Id,
                    line.Id,
                    new SubmitLineCountCommand(7, VarianceReasonCode.Shrinkage, "Un-leased attempt"),
                    IfMatchPrecondition.FromVersion(session.Version)));

            // 2. Legacy SubmitCountsAsync without lock must fail
            await Assert.ThrowsAsync<InvalidOperationException>(() =>
                svc.SubmitCountsAsync(
                    store.Id,
                    session.Id,
                    new SubmitStockCountQuantitiesCommand([new StockCountQuantityInput(line.Id, 7)]),
                    IfMatchPrecondition.FromVersion(session.Version)));

            // 3. Line remains PendingCount and un-counted; reconciliation approval must fail and OnHand stays 10
            var reloaded = await svc.GetSessionByIdAsync(store.Id, session.Id);
            Assert.NotNull(reloaded);
            Assert.Equal(StockCountLineStatus.PendingCount, reloaded!.Lines[0].LineStatus);
            Assert.Null(reloaded.Lines[0].CountedOnHand);

            await Assert.ThrowsAsync<InvalidOperationException>(() =>
                svc.ReconcileAndCompleteAsync(
                    store.Id,
                    actorId,
                    session.Id,
                    new ReconcileStockCountCommand([new ReconcileStockCountLineInput(line.Id, Approve: true, "Cannot approve uncounted")]),
                    IfMatchPrecondition.FromVersion(reloaded.Version)));

            var invAfter = await db.InventoryItems.SingleAsync(i => i.ProductId == pId);
            Assert.Equal(10, invAfter.OnHand);
            Assert.Empty(await db.InventoryAdjustments.Where(a => a.StoreId == store.Id).ToListAsync());
        }
        finally
        {
            await CleanupAsync([store.Id]);
        }
    }

    [Fact]
    public async Task Returns_ConcurrentRequests_CannotOverAllocateSameOrderItem()
    {
        var suffix = Guid.NewGuid().ToString("N")[..8];
        var now = new DateTimeOffset(2026, 12, 18, 11, 0, 0, TimeSpan.Zero);
        var store = Store.Create(Guid.NewGuid(), "Concurrent Return Store", $"ret-concurrent-{suffix}", StoreType.OnlineOnly, StoreStatus.Active, now);
        var category = Category.Create(Guid.NewGuid(), store.Id, "Concurrent Return Category", $"ret-concurrent-cat-{suffix}", true, 1);
        var settings = StoreSettings.Create(Guid.NewGuid(), store, Jod, "Asia/Amman", true, false);
        var product = Product.Create(Guid.NewGuid(), store.Id, category.Id, "Single Returnable Item", 12m, settings, Jod, ProductStatus.Published, now, sku: $"RCN-{suffix}");
        var orderId = Guid.NewGuid();
        var orderItemId = Guid.NewGuid();
        var orderNumber = $"RF-RET-CONCURRENT-{suffix}";

        try
        {
            await using (var seedDb = _fixture.CreateDbContext())
            {
                seedDb.Stores.Add(store);
                seedDb.StoreSettings.Add(settings);
                seedDb.Categories.Add(category);
                seedDb.Products.Add(product);
                await seedDb.SaveChangesAsync();

                await seedDb.Database.ExecuteSqlInterpolatedAsync($"""
                    INSERT INTO dbo.Orders (Id, StoreId, CustomerId, OrderNumber, FulfillmentMode, OrderStatus, FulfillmentStatus, PaymentStatus, CurrencyCode, Subtotal, DeliveryFee, Total, CreatedAtUtc, ReservationExpiresAtUtc, CustomerPhone)
                    VALUES ({orderId}, {store.Id}, {Guid.NewGuid()}, {orderNumber}, {1}, {(int)OrderStatus.Confirmed}, {(int)FulfillmentStatus.Delivered}, {(int)PaymentStatus.Collected}, {"JOD"}, {12m}, {0m}, {12m}, {now}, {now.AddHours(1)}, {"+962790000204"});

                    INSERT INTO dbo.OrderItems (Id, StoreId, OrderId, ProductId, ProductName, UnitPrice, Quantity, LineTotal, InventoryReservationStatus)
                    VALUES ({orderItemId}, {store.Id}, {orderId}, {product.Id}, {"Single Returnable Item"}, {12m}, {1}, {12m}, {(int)InventoryReservationStatus.Committed});
                    """);
            }

            async Task<bool> TryCreateReturnAsync()
            {
                await using var db = _fixture.CreateDbContext();
                var service = new CustomerReturnService(db, new FixedTimeProvider(now));
                try
                {
                    await service.CreateReturnAsync(
                        store.Id,
                        new CreateCustomerReturnCommand(
                            orderId,
                            "Concurrent return allocation test",
                            [new CreateReturnItemInput(orderItemId, 1)]),
                        $"ret-conc-{Guid.NewGuid():N}");
                    return true;
                }
                catch (InvalidOperationException)
                {
                    return false;
                }
            }

            var outcomes = await Task.WhenAll(TryCreateReturnAsync(), TryCreateReturnAsync());

            Assert.Single(outcomes, created => created);
            Assert.Single(outcomes, created => !created);

            await using var verifyDb = _fixture.CreateDbContext();
            var persistedReturns = await (
                from item in verifyDb.CustomerReturnItems.AsNoTracking()
                join customerReturn in verifyDb.CustomerReturns.AsNoTracking()
                    on item.CustomerReturnId equals customerReturn.Id
                where customerReturn.StoreId == store.Id && customerReturn.OrderId == orderId
                select item.Quantity).ToListAsync();

            Assert.Single(persistedReturns);
            Assert.Equal(1, persistedReturns.Sum());
        }
        finally
        {
            await CleanupAsync([store.Id]);
        }
    }

    [Fact]
    public async Task Returns_SimpleProductConvertedToVariants_RejectsUnallocatedRestock_WithoutSilentLoss()
    {
        var suffix = Guid.NewGuid().ToString("N")[..8];
        var now = new DateTimeOffset(2026, 12, 19, 12, 0, 0, TimeSpan.Zero);
        var store = Store.Create(Guid.NewGuid(), "Variant Return Store", $"ret-varconv-{suffix}", StoreType.OnlineOnly, StoreStatus.Active, now);
        var category = Category.Create(Guid.NewGuid(), store.Id, "Variant Return Cat", $"ret-varconv-cat-{suffix}", true, 1);
        var settings = StoreSettings.Create(Guid.NewGuid(), store, Jod, "Asia/Amman", true, false);
        var product = Product.Create(Guid.NewGuid(), store.Id, category.Id, "Convertible Tee", 15m, settings, Jod, ProductStatus.Published, now, sku: $"RVC-{suffix}");
        var simpleInv = InventoryItem.Create(Guid.NewGuid(), store.Id, product.Id, 10, 0);
        var actorId = Guid.NewGuid();
        var orderId = Guid.NewGuid();
        var orderItemId = Guid.NewGuid();

        try
        {
            await using (var seedDb = _fixture.CreateDbContext())
            {
                seedDb.Stores.Add(store);
                seedDb.StoreSettings.Add(settings);
                seedDb.Categories.Add(category);
                seedDb.Products.Add(product);
                seedDb.InventoryItems.Add(simpleInv);
                seedDb.InventoryAdjustments.Add(InventoryAdjustment.CreateInitialStock(Guid.NewGuid(), store.Id, product.Id, 10, actorId, now, "Initial stock"));
                await seedDb.SaveChangesAsync();

                await seedDb.Database.ExecuteSqlInterpolatedAsync($"""
                    INSERT INTO dbo.Orders (Id, StoreId, CustomerId, OrderNumber, FulfillmentMode, OrderStatus, FulfillmentStatus, PaymentStatus, CurrencyCode, Subtotal, DeliveryFee, Total, CreatedAtUtc, ReservationExpiresAtUtc, CustomerPhone)
                    VALUES ({orderId}, {store.Id}, {Guid.NewGuid()}, {$"RF-CONV-{suffix}"}, {1}, {(int)OrderStatus.Confirmed}, {(int)FulfillmentStatus.Delivered}, {(int)PaymentStatus.Collected}, {"JOD"}, {30m}, {0m}, {30m}, {now}, {now.AddHours(1)}, {"+962790000299"});

                    INSERT INTO dbo.OrderItems (Id, StoreId, OrderId, ProductId, ProductName, UnitPrice, Quantity, LineTotal, InventoryReservationStatus)
                    VALUES ({orderItemId}, {store.Id}, {orderId}, {product.Id}, {"Convertible Tee"}, {15m}, {2}, {30m}, {(int)InventoryReservationStatus.Committed});
                    """);

                simpleInv.SetOnHand(8);
                await seedDb.SaveChangesAsync();
            }

            await using (var convertDb = _fixture.CreateDbContext())
            {
                var trackedProduct = await convertDb.Products.SingleAsync(p => p.Id == product.Id);
                var catalogService = new MerchantCatalogService(convertDb, new FixedTimeProvider(now));
                var ifMatch = IfMatchPrecondition.FromStrongTags([Convert.ToBase64String(trackedProduct.RowVersion)]);
                await catalogService.SaveProductVariantsAsync(
                    store.Id,
                    product.Id,
                    new SaveProductVariantsCommand(
                        HasVariants: true,
                        Options: [new ProductOptionInput("Size", 0)],
                        Variants:
                        [
                            new SaveProductVariantInput(null, $"RVC-S-{suffix}", 15m, true, 0, 5, [new ProductVariantOptionValueInput("Size", "S")]),
                            new SaveProductVariantInput(null, $"RVC-M-{suffix}", 15m, true, 1, 3, [new ProductVariantOptionValueInput("Size", "M")])
                        ]),
                    ifMatch,
                    CancellationToken.None,
                    actorId);
            }

            Guid returnId;
            Guid returnItemId;
            string receivedVersion;
            await using (var retDb = _fixture.CreateDbContext())
            {
                var returnService = new CustomerReturnService(retDb, new FixedTimeProvider(now));
                var created = await returnService.CreateReturnAsync(
                    store.Id,
                    new CreateCustomerReturnCommand(orderId, "Wrong size", [new CreateReturnItemInput(orderItemId, 2)]),
                    $"ret-size-{suffix}");
                returnId = created.Id;
                returnItemId = created.Items.Single().Id;

                var approved = await returnService.ApproveAsync(store.Id, returnId, IfMatchPrecondition.FromStrongTags([created.Version]));
                var received = await returnService.MarkReceivedAsync(store.Id, returnId, IfMatchPrecondition.FromStrongTags([approved!.Version]));
                receivedVersion = received!.Version;
            }

            // TDD RED: Without explicit TargetVariantId, Restockable must fail instead of silently skipping restock!
            await using (var inspectDb = _fixture.CreateDbContext())
            {
                var returnService = new CustomerReturnService(inspectDb, new FixedTimeProvider(now));
                await Assert.ThrowsAsync<InvalidOperationException>(() =>
                    returnService.InspectAsync(
                        store.Id,
                        actorId,
                        returnId,
                        new InspectReturnCommand([new InspectReturnItemInput(returnItemId, ReturnItemDisposition.Restockable)]),
                        IfMatchPrecondition.FromStrongTags([receivedVersion])));
            }

            await using (var verifyDb = _fixture.CreateDbContext())
            {
                var persistedReturn = await verifyDb.CustomerReturns.AsNoTracking().SingleAsync(r => r.Id == returnId);
                Assert.Equal(ReturnRequestStatus.Received, persistedReturn.Status);
            }

            // Now inspect with explicit TargetVariantId (Variant S): must restock Variant S, preserve original VariantId = null, and create InventoryAdjustment
            Guid variantSId;
            await using (var lookupDb = _fixture.CreateDbContext())
            {
                variantSId = await lookupDb.ProductVariants
                    .AsNoTracking()
                    .Where(v => v.StoreId == store.Id && v.ProductId == product.Id && v.Sku == $"RVC-S-{suffix}")
                    .Select(v => v.Id)
                    .SingleAsync();
            }

            await using (var validInspectDb = _fixture.CreateDbContext())
            {
                var returnService = new CustomerReturnService(validInspectDb, new FixedTimeProvider(now));
                var inspected = await returnService.InspectAsync(
                    store.Id,
                    actorId,
                    returnId,
                    new InspectReturnCommand([new InspectReturnItemInput(returnItemId, ReturnItemDisposition.Restockable, variantSId)]),
                    IfMatchPrecondition.FromStrongTags([receivedVersion]));

                Assert.NotNull(inspected);
                Assert.Equal(ReturnRequestStatus.Inspected, inspected!.Status);
                var dtoItem = Assert.Single(inspected.Items);
                Assert.Null(dtoItem.VariantId);
                Assert.Equal(variantSId, dtoItem.RestockedVariantId);
            }

            await using (var finalDb = _fixture.CreateDbContext())
            {
                var orderItemRow = await finalDb.OrderItems.AsNoTracking().SingleAsync(oi => oi.Id == orderItemId);
                Assert.Null(orderItemRow.VariantId);

                var variantSInv = await finalDb.InventoryItems.AsNoTracking().SingleAsync(i => i.StoreId == store.Id && i.VariantId == variantSId);
                Assert.Equal(7, variantSInv.OnHand); // 5 + 2 restocked

                var restockAdj = await finalDb.InventoryAdjustments
                    .AsNoTracking()
                    .SingleAsync(a => a.StoreId == store.Id && a.ProductId == product.Id && a.VariantId == variantSId && a.Note!.Contains("Restocked from customer return"));
                Assert.Equal(2, restockAdj.OnHandDelta);
                Assert.Equal(0, restockAdj.ReservedDelta);
            }
        }
        finally
        {
            await CleanupAsync([store.Id]);
        }
    }

    [Fact]
    public async Task Returns_SimpleProductConvertedToVariants_RejectsCrossProductAndCrossStoreTargetVariant_AndPreventsConcurrentDoubleRestock()
    {
        var suffix = Guid.NewGuid().ToString("N")[..8];
        var now = new DateTimeOffset(2026, 12, 19, 12, 30, 0, TimeSpan.Zero);
        var storeA = Store.Create(Guid.NewGuid(), "Store A", $"ret-va-{suffix}", StoreType.OnlineOnly, StoreStatus.Active, now);
        var storeB = Store.Create(Guid.NewGuid(), "Store B", $"ret-vb-{suffix}", StoreType.OnlineOnly, StoreStatus.Active, now);
        var catA = Category.Create(Guid.NewGuid(), storeA.Id, "Cat A", $"ret-va-cat-{suffix}", true, 1);
        var catB = Category.Create(Guid.NewGuid(), storeB.Id, "Cat B", $"ret-vb-cat-{suffix}", true, 1);
        var settingsA = StoreSettings.Create(Guid.NewGuid(), storeA, Jod, "Asia/Amman", true, false);
        var settingsB = StoreSettings.Create(Guid.NewGuid(), storeB, Jod, "Asia/Amman", true, false);
        var prodA1 = Product.Create(Guid.NewGuid(), storeA.Id, catA.Id, "Prod A1", 10m, settingsA, Jod, ProductStatus.Published, now, sku: $"PA1-{suffix}");
        var prodA2 = Product.Create(Guid.NewGuid(), storeA.Id, catA.Id, "Prod A2", 10m, settingsA, Jod, ProductStatus.Published, now, sku: $"PA2-{suffix}");
        var prodB1 = Product.Create(Guid.NewGuid(), storeB.Id, catB.Id, "Prod B1", 10m, settingsB, Jod, ProductStatus.Published, now, sku: $"PB1-{suffix}");
        var invA1 = InventoryItem.Create(Guid.NewGuid(), storeA.Id, prodA1.Id, 5, 0);
        var actorId = Guid.NewGuid();
        var orderId = Guid.NewGuid();
        var orderItemId = Guid.NewGuid();

        try
        {
            await using (var seedDb = _fixture.CreateDbContext())
            {
                seedDb.Stores.AddRange(storeA, storeB);
                seedDb.StoreSettings.AddRange(settingsA, settingsB);
                seedDb.Categories.AddRange(catA, catB);
                seedDb.Products.AddRange(prodA1, prodA2, prodB1);
                seedDb.InventoryItems.Add(invA1);
                await seedDb.SaveChangesAsync();

                await seedDb.Database.ExecuteSqlInterpolatedAsync($"""
                    INSERT INTO dbo.Orders (Id, StoreId, CustomerId, OrderNumber, FulfillmentMode, OrderStatus, FulfillmentStatus, PaymentStatus, CurrencyCode, Subtotal, DeliveryFee, Total, CreatedAtUtc, ReservationExpiresAtUtc, CustomerPhone)
                    VALUES ({orderId}, {storeA.Id}, {Guid.NewGuid()}, {$"RF-X-{suffix}"}, {1}, {(int)OrderStatus.Confirmed}, {(int)FulfillmentStatus.Delivered}, {(int)PaymentStatus.Collected}, {"JOD"}, {20m}, {0m}, {20m}, {now}, {now.AddHours(1)}, {"+962790000301"});

                    INSERT INTO dbo.OrderItems (Id, StoreId, OrderId, ProductId, ProductName, UnitPrice, Quantity, LineTotal, InventoryReservationStatus)
                    VALUES ({orderItemId}, {storeA.Id}, {orderId}, {prodA1.Id}, {"Prod A1"}, {10m}, {2}, {20m}, {(int)InventoryReservationStatus.Committed});
                    """);
            }

            Guid prodA1VarId;
            Guid prodA2VarId;
            Guid prodB1VarId;
            await using (var convDb = _fixture.CreateDbContext())
            {
                var svc = new MerchantCatalogService(convDb, new FixedTimeProvider(now));

                var pA1 = await convDb.Products.SingleAsync(p => p.Id == prodA1.Id);
                var dtoA1 = await svc.SaveProductVariantsAsync(storeA.Id, prodA1.Id, new SaveProductVariantsCommand(true, [new ProductOptionInput("Size", 0)], [new SaveProductVariantInput(null, $"PA1S-{suffix}", 10m, true, 0, 5, [new ProductVariantOptionValueInput("Size", "S")])]), IfMatchPrecondition.FromStrongTags([Convert.ToBase64String(pA1.RowVersion)]), CancellationToken.None, actorId);
                prodA1VarId = dtoA1!.Variants!.Single().Id;

                var pA2 = await convDb.Products.SingleAsync(p => p.Id == prodA2.Id);
                var dtoA2 = await svc.SaveProductVariantsAsync(storeA.Id, prodA2.Id, new SaveProductVariantsCommand(true, [new ProductOptionInput("Size", 0)], [new SaveProductVariantInput(null, $"PA2S-{suffix}", 10m, true, 0, 0, [new ProductVariantOptionValueInput("Size", "S")])]), IfMatchPrecondition.FromStrongTags([Convert.ToBase64String(pA2.RowVersion)]), CancellationToken.None, actorId);
                prodA2VarId = dtoA2!.Variants!.Single().Id;

                var pB1 = await convDb.Products.SingleAsync(p => p.Id == prodB1.Id);
                var dtoB1 = await svc.SaveProductVariantsAsync(storeB.Id, prodB1.Id, new SaveProductVariantsCommand(true, [new ProductOptionInput("Size", 0)], [new SaveProductVariantInput(null, $"PB1S-{suffix}", 10m, true, 0, 0, [new ProductVariantOptionValueInput("Size", "S")])]), IfMatchPrecondition.FromStrongTags([Convert.ToBase64String(pB1.RowVersion)]), CancellationToken.None, actorId);
                prodB1VarId = dtoB1!.Variants!.Single().Id;
            }

            Guid returnId;
            Guid returnItemId;
            string receivedVersion;
            await using (var retDb = _fixture.CreateDbContext())
            {
                var svc = new CustomerReturnService(retDb, new FixedTimeProvider(now));
                var created = await svc.CreateReturnAsync(storeA.Id, new CreateCustomerReturnCommand(orderId, "Partial return", [new CreateReturnItemInput(orderItemId, 1)]), $"ret-partial-{suffix}");
                returnId = created.Id;
                returnItemId = created.Items.Single().Id;
                var approved = await svc.ApproveAsync(storeA.Id, returnId, IfMatchPrecondition.FromStrongTags([created.Version]));
                var received = await svc.MarkReceivedAsync(storeA.Id, returnId, IfMatchPrecondition.FromStrongTags([approved!.Version]));
                receivedVersion = received!.Version;
            }

            // Cross-product target variant must fail & rollback
            await using (var crossProdDb = _fixture.CreateDbContext())
            {
                var svc = new CustomerReturnService(crossProdDb, new FixedTimeProvider(now));
                await Assert.ThrowsAsync<InvalidOperationException>(() =>
                    svc.InspectAsync(storeA.Id, actorId, returnId, new InspectReturnCommand([new InspectReturnItemInput(returnItemId, ReturnItemDisposition.Restockable, prodA2VarId)]), IfMatchPrecondition.FromStrongTags([receivedVersion])));
            }

            // Cross-store target variant must fail & rollback
            await using (var crossStoreDb = _fixture.CreateDbContext())
            {
                var svc = new CustomerReturnService(crossStoreDb, new FixedTimeProvider(now));
                await Assert.ThrowsAsync<InvalidOperationException>(() =>
                    svc.InspectAsync(storeA.Id, actorId, returnId, new InspectReturnCommand([new InspectReturnItemInput(returnItemId, ReturnItemDisposition.Restockable, prodB1VarId)]), IfMatchPrecondition.FromStrongTags([receivedVersion])));
            }

            // Concurrent inspection race: only one may succeed and restock once
            async Task<bool> TryInspectAsync()
            {
                await using var db = _fixture.CreateDbContext();
                var svc = new CustomerReturnService(db, new FixedTimeProvider(now));
                try
                {
                    await svc.InspectAsync(storeA.Id, actorId, returnId, new InspectReturnCommand([new InspectReturnItemInput(returnItemId, ReturnItemDisposition.Restockable, prodA1VarId)]), IfMatchPrecondition.FromStrongTags([receivedVersion]));
                    return true;
                }
                catch (Exception ex) when (ex is InvalidOperationException or DbUpdateConcurrencyException or RetailFlow.Application.Orders.OrderPreconditionException)
                {
                    return false;
                }
            }

            var outcomes = await Task.WhenAll(TryInspectAsync(), TryInspectAsync());
            Assert.Equal(1, outcomes.Count(x => x));
            Assert.Equal(1, outcomes.Count(x => !x));

            await using (var verifyDb = _fixture.CreateDbContext())
            {
                var inv = await verifyDb.InventoryItems.AsNoTracking().SingleAsync(i => i.StoreId == storeA.Id && i.VariantId == prodA1VarId);
                Assert.Equal(6, inv.OnHand); // 5 + 1 restocked exactly once
            }
        }
        finally
        {
            await CleanupAsync([storeA.Id, storeB.Id]);
        }
    }

    [Fact]
    public async Task Returns_GetReturnsAndGetById_EnrichesRequiresRestockTarget_OnlyForConvertedSimpleProducts()
    {
        var suffix = Guid.NewGuid().ToString("N")[..8];
        var now = new DateTimeOffset(2026, 12, 19, 13, 0, 0, TimeSpan.Zero);
        var store = Store.Create(Guid.NewGuid(), "Enrich Store", $"ret-enr-{suffix}", StoreType.OnlineOnly, StoreStatus.Active, now);
        var cat = Category.Create(Guid.NewGuid(), store.Id, "Enrich Cat", $"ret-enr-cat-{suffix}", true, 1);
        var settings = StoreSettings.Create(Guid.NewGuid(), store, Jod, "Asia/Amman", true, false);
        var simpleProd = Product.Create(Guid.NewGuid(), store.Id, cat.Id, "Still Simple", 10m, settings, Jod, ProductStatus.Published, now, sku: $"ES-{suffix}");
        var convProd = Product.Create(Guid.NewGuid(), store.Id, cat.Id, "Converted Prod", 10m, settings, Jod, ProductStatus.Published, now, sku: $"EC-{suffix}");
        var simpleInv = InventoryItem.Create(Guid.NewGuid(), store.Id, simpleProd.Id, 5, 0);
        var convInv = InventoryItem.Create(Guid.NewGuid(), store.Id, convProd.Id, 4, 0);
        var actorId = Guid.NewGuid();
        var orderId = Guid.NewGuid();
        var oiSimpleId = Guid.NewGuid();
        var oiConvId = Guid.NewGuid();

        try
        {
            await using (var seedDb = _fixture.CreateDbContext())
            {
                seedDb.Stores.Add(store);
                seedDb.StoreSettings.Add(settings);
                seedDb.Categories.Add(cat);
                seedDb.Products.AddRange(simpleProd, convProd);
                seedDb.InventoryItems.AddRange(simpleInv, convInv);
                await seedDb.SaveChangesAsync();

                await seedDb.Database.ExecuteSqlInterpolatedAsync($"""
                    INSERT INTO dbo.Orders (Id, StoreId, CustomerId, OrderNumber, FulfillmentMode, OrderStatus, FulfillmentStatus, PaymentStatus, CurrencyCode, Subtotal, DeliveryFee, Total, CreatedAtUtc, ReservationExpiresAtUtc, CustomerPhone)
                    VALUES ({orderId}, {store.Id}, {Guid.NewGuid()}, {$"RF-ENR-{suffix}"}, {1}, {(int)OrderStatus.Confirmed}, {(int)FulfillmentStatus.Delivered}, {(int)PaymentStatus.Collected}, {"JOD"}, {20m}, {0m}, {20m}, {now}, {now.AddHours(1)}, {"+962790000355"});

                    INSERT INTO dbo.OrderItems (Id, StoreId, OrderId, ProductId, ProductName, UnitPrice, Quantity, LineTotal, InventoryReservationStatus)
                    VALUES ({oiSimpleId}, {store.Id}, {orderId}, {simpleProd.Id}, {"Still Simple"}, {10m}, {1}, {10m}, {(int)InventoryReservationStatus.Committed}),
                           ({oiConvId}, {store.Id}, {orderId}, {convProd.Id}, {"Converted Prod"}, {10m}, {1}, {10m}, {(int)InventoryReservationStatus.Committed});
                    """);
            }

            await using (var convDb = _fixture.CreateDbContext())
            {
                var tracked = await convDb.Products.SingleAsync(p => p.Id == convProd.Id);
                var catalog = new MerchantCatalogService(convDb, new FixedTimeProvider(now));
                await catalog.SaveProductVariantsAsync(
                    store.Id,
                    convProd.Id,
                    new SaveProductVariantsCommand(
                        true,
                        [new ProductOptionInput("Size", 0)],
                        [
                            new SaveProductVariantInput(null, $"ECS-{suffix}", 10m, true, 0, 2, [new ProductVariantOptionValueInput("Size", "S")]),
                            new SaveProductVariantInput(null, $"ECM-{suffix}", 10m, true, 1, 2, [new ProductVariantOptionValueInput("Size", "M")])
                        ]),
                    IfMatchPrecondition.FromStrongTags([Convert.ToBase64String(tracked.RowVersion)]),
                    CancellationToken.None,
                    actorId);
            }

            Guid returnId;
            await using (var retDb = _fixture.CreateDbContext())
            {
                var svc = new CustomerReturnService(retDb, new FixedTimeProvider(now));
                var created = await svc.CreateReturnAsync(
                    store.Id,
                    new CreateCustomerReturnCommand(orderId, "Check enrichment", [new CreateReturnItemInput(oiSimpleId, 1), new CreateReturnItemInput(oiConvId, 1)]),
                    $"ret-enrich-{suffix}");
                returnId = created.Id;
                var approved = await svc.ApproveAsync(store.Id, returnId, IfMatchPrecondition.FromStrongTags([created.Version]));
                await svc.MarkReceivedAsync(store.Id, returnId, IfMatchPrecondition.FromStrongTags([approved!.Version]));
            }

            await using (var readDb = _fixture.CreateDbContext())
            {
                var svc = new CustomerReturnService(readDb, new FixedTimeProvider(now));
                var paged = await svc.GetReturnsAsync(store.Id, null, 1, 20);
                var single = await svc.GetReturnByIdAsync(store.Id, returnId);

                foreach (var dto in new[] { Assert.Single(paged.Items), single! })
                {
                    var simpleDto = dto.Items.Single(i => i.ProductId == simpleProd.Id);
                    Assert.False(simpleDto.RequiresRestockTarget);
                    Assert.Empty(simpleDto.AvailableRestockTargets!);

                    var convDto = dto.Items.Single(i => i.ProductId == convProd.Id);
                    Assert.True(convDto.RequiresRestockTarget);
                    Assert.Equal(2, convDto.AvailableRestockTargets!.Count);
                }
            }
        }
        finally
        {
            await CleanupAsync([store.Id]);
        }
    }

    private sealed class ApplicationLockCommandSignalInterceptor(
        TaskCompletionSource<bool> signal) : DbCommandInterceptor
    {
        public override ValueTask<InterceptionResult<int>> NonQueryExecutingAsync(
            DbCommand command,
            CommandEventData eventData,
            InterceptionResult<int> result,
            CancellationToken cancellationToken = default)
        {
            if (command.CommandText.Contains("sp_getapplock", StringComparison.OrdinalIgnoreCase))
            {
                signal.TrySetResult(true);
            }

            return base.NonQueryExecutingAsync(command, eventData, result, cancellationToken);
        }
    }

    private sealed class InventoryQueryCounter : DbCommandInterceptor
    {
        public int InventoryItemReads { get; private set; }
        public int StockCountLineReads { get; private set; }

        public override ValueTask<InterceptionResult<DbDataReader>> ReaderExecutingAsync(
            DbCommand command,
            CommandEventData eventData,
            InterceptionResult<DbDataReader> result,
            CancellationToken cancellationToken = default)
        {
            var commandText = command.CommandText.TrimStart();
            if (commandText.StartsWith("SELECT", StringComparison.OrdinalIgnoreCase))
            {
                if (commandText.Contains("[InventoryItems]", StringComparison.OrdinalIgnoreCase))
                {
                    InventoryItemReads++;
                }

                if (commandText.Contains("[StockCountLines]", StringComparison.OrdinalIgnoreCase))
                {
                    StockCountLineReads++;
                }
            }

            return base.ReaderExecutingAsync(command, eventData, result, cancellationToken);
        }
    }

    private sealed class FixedTimeProvider(DateTimeOffset fixedUtc) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => fixedUtc;
    }

    private sealed class MutableTimeProvider(DateTimeOffset initialUtc) : TimeProvider
    {
        private DateTimeOffset _utcNow = initialUtc;
        public void SetUtcNow(DateTimeOffset next) => _utcNow = next;
        public override DateTimeOffset GetUtcNow() => _utcNow;
    }

    private Task CleanupAsync(Guid[] storeIds) => _fixture.DeleteStoresAsync(storeIds);
}
