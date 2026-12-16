using Microsoft.EntityFrameworkCore;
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
using RetailFlow.Infrastructure.Inventory;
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
                    [new CreateReturnItemInput(oi1Id, 1), new CreateReturnItemInput(oi2Id, 1)]));
            Assert.Equal(25m, created.EligibleRefundAmount);

            // 2. Over-return prevented (attempting qty 2 when 1 already requested out of 2 ordered)
            await Assert.ThrowsAsync<InvalidOperationException>(() =>
                svc.CreateReturnAsync(
                    store.Id,
                    new CreateCustomerReturnCommand(orderId, "Duplicate", [new CreateReturnItemInput(oi1Id, 2)])));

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

            // 2. Concurrent order reserves 2 units while physical count is in progress!
            var invItem = await db.InventoryItems.SingleAsync(i => i.ProductId == pId);
            invItem.Reserve(2);
            await db.SaveChangesAsync();

            // 3. Submit physical count = 8 (variance = -2 vs snapshot 10)
            var submitted = await svc.SubmitCountsAsync(
                store.Id,
                session.Id,
                new SubmitStockCountQuantitiesCommand([new StockCountQuantityInput(line.Id, 8)]),
                IfMatchPrecondition.FromVersion(session.Version));

            // 4. Reconcile & Complete: OnHand becomes 10 + (-2) = 8 >= Reserved (2), adjustment logged!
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

    private sealed class FixedTimeProvider(DateTimeOffset fixedUtc) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => fixedUtc;
    }

    private async Task CleanupAsync(Guid[] storeIds)
    {
        await using var db = _fixture.CreateDbContext();
        await db.StockCountLines.Where(l => storeIds.Contains(l.StoreId)).ExecuteDeleteAsync();
        await db.StockCountSessions.Where(s => storeIds.Contains(s.StoreId)).ExecuteDeleteAsync();
        await db.CustomerReturnItems.Where(i => storeIds.Contains(i.StoreId)).ExecuteDeleteAsync();
        await db.CustomerReturns.Where(r => storeIds.Contains(r.StoreId)).ExecuteDeleteAsync();
        await db.CodCollectionLedgerEntries.Where(e => storeIds.Contains(e.StoreId)).ExecuteDeleteAsync();
        await db.InventoryAdjustments.Where(a => storeIds.Contains(a.StoreId)).ExecuteDeleteAsync();
        await db.InventoryItems.Where(i => storeIds.Contains(i.StoreId)).ExecuteDeleteAsync();
        await db.OrderItems.Where(i => db.Orders.Any(o => o.Id == i.OrderId && storeIds.Contains(o.StoreId))).ExecuteDeleteAsync();
        await db.Orders.Where(o => storeIds.Contains(o.StoreId)).ExecuteDeleteAsync();
        await db.Products.Where(p => storeIds.Contains(p.StoreId)).ExecuteDeleteAsync();
        await db.Categories.Where(c => storeIds.Contains(c.StoreId)).ExecuteDeleteAsync();
        await db.StoreSettings.Where(s => storeIds.Contains(s.StoreId)).ExecuteDeleteAsync();
        await db.Stores.Where(s => storeIds.Contains(s.Id)).ExecuteDeleteAsync();
    }
}
