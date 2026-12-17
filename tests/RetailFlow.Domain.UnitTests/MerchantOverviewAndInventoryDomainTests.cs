using RetailFlow.Domain.Currencies;
using RetailFlow.Domain.Inventory;
using RetailFlow.Domain.Stores;
using Xunit;

namespace RetailFlow.Domain.UnitTests;

public sealed class MerchantOverviewAndInventoryDomainTests
{
    private static Currency CreateJodCurrency() => Currency.Create("JOD", "400", 3);

    private static Store CreatePhysicalStore()
        => Store.Create(Guid.NewGuid(), "Test Store", "test-store", StoreType.Physical, StoreStatus.Active, DateTimeOffset.UtcNow);

    [Fact]
    public void StoreSettings_Defaults_LowStockThreshold_To_Five()
    {
        var store = CreatePhysicalStore();
        var settings = StoreSettings.Create(
            Guid.NewGuid(),
            store,
            CreateJodCurrency(),
            "Asia/Amman",
            deliveryEnabled: true,
            pickupEnabled: true);

        Assert.Equal(5, settings.LowStockThreshold);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(5)]
    [InlineData(1000)]
    public void StoreSettings_UpdateInventoryPolicy_Accepts_Valid_Threshold(int threshold)
    {
        var store = CreatePhysicalStore();
        var settings = StoreSettings.Create(
            Guid.NewGuid(),
            store,
            CreateJodCurrency(),
            "Asia/Amman",
            deliveryEnabled: true,
            pickupEnabled: true);

        settings.UpdateInventoryPolicy(threshold);

        Assert.Equal(threshold, settings.LowStockThreshold);
    }

    [Theory]
    [InlineData(-1)]
    [InlineData(1001)]
    public void StoreSettings_UpdateInventoryPolicy_Rejects_OutOfRange_Threshold(int threshold)
    {
        var store = CreatePhysicalStore();
        var settings = StoreSettings.Create(
            Guid.NewGuid(),
            store,
            CreateJodCurrency(),
            "Asia/Amman",
            deliveryEnabled: true,
            pickupEnabled: true);

        Assert.Throws<ArgumentOutOfRangeException>(() => settings.UpdateInventoryPolicy(threshold));
    }

    [Fact]
    public void InventoryAdjustment_CreateInitialStock_Sets_Positive_OnHandDelta_And_Zero_ReservedDelta()
    {
        var now = DateTimeOffset.UtcNow;
        var adj = InventoryAdjustment.CreateInitialStock(
            Guid.NewGuid(),
            Guid.NewGuid(),
            Guid.NewGuid(),
            quantity: 25,
            actorUserId: Guid.NewGuid(),
            occurredAtUtc: now,
            note: "Opening stock");

        Assert.Equal(InventoryAdjustmentOperationType.InitialStock, adj.OperationType);
        Assert.Equal(25, adj.OnHandDelta);
        Assert.Equal(0, adj.ReservedDelta);
        Assert.Null(adj.OrderId);
        Assert.Null(adj.OrderItemId);
        Assert.Equal("Opening stock", adj.Note);
    }

    [Theory]
    [InlineData(10, InventoryAdjustmentOperationType.ManualIncrease)]
    [InlineData(-4, InventoryAdjustmentOperationType.ManualDecrease)]
    public void InventoryAdjustment_CreateManualAdjustment_Maps_Delta_Sign_Correctly(
        int delta,
        InventoryAdjustmentOperationType expectedType)
    {
        var adj = InventoryAdjustment.CreateManualAdjustment(
            Guid.NewGuid(),
            Guid.NewGuid(),
            Guid.NewGuid(),
            onHandDelta: delta,
            actorUserId: Guid.NewGuid(),
            occurredAtUtc: DateTimeOffset.UtcNow);

        Assert.Equal(expectedType, adj.OperationType);
        Assert.Equal(delta, adj.OnHandDelta);
        Assert.Equal(0, adj.ReservedDelta);
        Assert.Null(adj.OrderId);
    }

    [Fact]
    public void InventoryAdjustment_CreateManualAdjustment_Rejects_Zero_Delta()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() =>
            InventoryAdjustment.CreateManualAdjustment(
                Guid.NewGuid(),
                Guid.NewGuid(),
                Guid.NewGuid(),
                onHandDelta: 0,
                actorUserId: Guid.NewGuid(),
                occurredAtUtc: DateTimeOffset.UtcNow));
    }

    [Fact]
    public void InventoryAdjustment_CreateOrderCommitted_Sets_Negative_OnHand_And_Reserved_Deltas()
    {
        var orderId = Guid.NewGuid();
        var orderItemId = Guid.NewGuid();
        var adj = InventoryAdjustment.CreateOrderCommitted(
            Guid.NewGuid(),
            Guid.NewGuid(),
            Guid.NewGuid(),
            orderId,
            orderItemId,
            quantity: 3,
            actorUserId: Guid.NewGuid(),
            occurredAtUtc: DateTimeOffset.UtcNow);

        Assert.Equal(InventoryAdjustmentOperationType.OrderCommitted, adj.OperationType);
        Assert.Equal(-3, adj.OnHandDelta);
        Assert.Equal(-3, adj.ReservedDelta);
        Assert.Equal(orderId, adj.OrderId);
        Assert.Equal(orderItemId, adj.OrderItemId);
    }

    [Fact]
    public void StockCountLine_BeginCount_Renew_SubmitObservedCount_And_Complete_Enforces_Lease_And_Reasons()
    {
        var storeId = Guid.NewGuid();
        var sessionId = Guid.NewGuid();
        var actorId = Guid.NewGuid();
        var otherUserId = Guid.NewGuid();
        var now = new DateTimeOffset(2026, 12, 17, 1, 0, 0, TimeSpan.Zero);
        var rv = new byte[] { 1, 2, 3, 4 };

        var line1 = StockCountLine.Create(Guid.NewGuid(), storeId, sessionId, Guid.NewGuid(), null, "Item A", "SKU-A", 10, 2);
        var line2 = StockCountLine.Create(Guid.NewGuid(), storeId, sessionId, Guid.NewGuid(), null, "Item B", "SKU-B", 5, 0);
        var session = StockCountSession.Create(sessionId, storeId, "CNT-20261217-TEST01", null, actorId, [line1, line2], now);

        // Begin observation at live OnHand = 7 (after pre-count fulfillment of 3)
        line1.BeginCount(actorId, liveOnHand: 7, liveReserved: 2, liveRowVersion: rv, now, TimeSpan.FromMinutes(15));
        Assert.True(line1.HasActiveLease);
        Assert.Equal(7, line1.ObservedOnHand);
        Assert.Equal(now.AddMinutes(15), line1.LeaseExpiresAtUtc);

        // Another user cannot steal active non-expired lease
        Assert.Throws<InventoryCountLockActiveException>(() =>
            line1.BeginCount(otherUserId, 7, 2, rv, now.AddMinutes(5), TimeSpan.FromMinutes(15)));

        // Owner can renew before expiry
        line1.RenewLease(actorId, now.AddMinutes(10), TimeSpan.FromMinutes(15));
        Assert.Equal(now.AddMinutes(25), line1.LeaseExpiresAtUtc);

        // RowVersion mismatch during observation forces recount
        Assert.Throws<InvalidOperationException>(() =>
            line1.SubmitObservedCount(actorId, 7, new byte[] { 9, 9, 9, 9 }, VarianceReasonCode.None, null, now.AddMinutes(11)));
        Assert.False(line1.HasActiveLease);

        // Re-acquire and submit non-zero variance: requires VarianceReasonCode
        line1.BeginCount(actorId, 7, 2, rv, now.AddMinutes(12), TimeSpan.FromMinutes(15));
        Assert.Throws<InvalidOperationException>(() =>
            line1.SubmitObservedCount(actorId, 6, rv, VarianceReasonCode.None, null, now.AddMinutes(13)));

        line1.SubmitObservedCount(actorId, 6, rv, VarianceReasonCode.Shrinkage, "Missing 1", now.AddMinutes(13));
        Assert.False(line1.HasActiveLease);
        Assert.Equal(-1, line1.VarianceAtCount);
        Assert.Equal(VarianceReasonCode.Shrinkage, line1.VarianceReasonCode);

        // Rejecting line2 requires a non-empty reason
        Assert.Throws<InvalidOperationException>(() => line2.MarkRejected("   ", actorId, now.AddMinutes(14)));
        line2.MarkRejected("Recount needed later", actorId, now.AddMinutes(14));

        session.MarkPendingReviewIfCounting();
        line1.MarkApprovedApplied(6, -1, Guid.NewGuid(), "Applied", actorId, now.AddMinutes(15));
        session.Complete(actorId, now.AddMinutes(15));

        Assert.Equal(StockCountStatus.CompletedWithExceptions, session.Status);
    }

    [Fact]
    public void StockCountLine_Expired_Lease_Cannot_Be_Submitted_Or_Renewed()
    {
        var storeId = Guid.NewGuid();
        var sessionId = Guid.NewGuid();
        var actorId = Guid.NewGuid();
        var now = new DateTimeOffset(2026, 12, 17, 1, 0, 0, TimeSpan.Zero);
        var rv = new byte[] { 1, 2, 3, 4 };

        var line = StockCountLine.Create(Guid.NewGuid(), storeId, sessionId, Guid.NewGuid(), null, "Item A", "SKU-A", 10, 0);
        line.BeginCount(actorId, 10, 0, rv, now, TimeSpan.FromMinutes(15));

        var afterExpiry = now.AddMinutes(16);
        Assert.Throws<InvalidOperationException>(() =>
            line.RenewLease(actorId, afterExpiry, TimeSpan.FromMinutes(15)));
        Assert.Throws<InvalidOperationException>(() =>
            line.SubmitObservedCount(actorId, 10, rv, VarianceReasonCode.None, null, afterExpiry));
        Assert.False(line.HasActiveLease);
    }

    [Fact]
    public void StockCount_Unleased_SubmitCounts_And_RecordCount_Are_Rejected()
    {
        var storeId = Guid.NewGuid();
        var sessionId = Guid.NewGuid();
        var actorId = Guid.NewGuid();
        var now = new DateTimeOffset(2026, 12, 17, 1, 0, 0, TimeSpan.Zero);
        var rv = new byte[] { 1, 2, 3, 4 };

        var line = StockCountLine.Create(Guid.NewGuid(), storeId, sessionId, Guid.NewGuid(), null, "Item A", "SKU-A", 10, 0);
        var session = StockCountSession.Create(sessionId, storeId, "CNT-20261217-TEST02", null, actorId, [line], now);

#pragma warning disable CS0618
        Assert.Throws<InvalidOperationException>(() =>
            session.SubmitCounts(new Dictionary<Guid, int> { [line.Id] = 8 }));
        Assert.Throws<InvalidOperationException>(() => line.RecordCount(8));
#pragma warning restore CS0618
        Assert.Throws<InvalidOperationException>(() =>
            line.SubmitObservedCount(actorId, 8, rv, VarianceReasonCode.Shrinkage, "No lock", now));

        Assert.Equal(StockCountLineStatus.PendingCount, line.LineStatus);
        Assert.Null(line.CountedOnHand);
        Assert.Equal(StockCountStatus.Counting, session.Status);
    }
}
