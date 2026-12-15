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
}
