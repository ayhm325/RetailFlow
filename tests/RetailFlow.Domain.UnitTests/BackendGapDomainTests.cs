using RetailFlow.Domain.Currencies;
using RetailFlow.Domain.Fulfillment;
using RetailFlow.Domain.Orders;
using RetailFlow.Domain.Stores;

namespace RetailFlow.Domain.UnitTests;

public sealed class BackendGapDomainTests
{
    private static readonly Currency Jod = Currency.Create("JOD", "400", 3);

    [Fact]
    public void DeliveryZone_Rename_UpdatesNameAndNormalizedName()
    {
        var now = DateTimeOffset.UtcNow;
        var store = Store.Create(Guid.NewGuid(), "Zone Shop", "zone-shop", StoreType.Physical, StoreStatus.Active, now);
        var settings = StoreSettings.Create(Guid.NewGuid(), store, Jod, "Asia/Amman", true, true);
        var zone = DeliveryZone.Create(Guid.NewGuid(), store.Id, "Amman West", 2.500m, settings, Jod, now);

        zone.Rename("  Amman East  ");

        Assert.Equal("Amman East", zone.Name);
        Assert.Equal("AMMAN EAST", zone.NormalizedName);
        Assert.Throws<ArgumentException>(() => zone.Rename("   "));
    }

    [Fact]
    public void Order_UpdateDeliveryDestination_UpdatesZoneAddressFeeAndTotal_WhenFailedDelivery()
    {
        var now = DateTimeOffset.UtcNow;
        var store = Store.Create(Guid.NewGuid(), "Dest Shop", "dest-shop", StoreType.Physical, StoreStatus.Active, now);
        var settings = StoreSettings.Create(Guid.NewGuid(), store, Jod, "Asia/Amman", true, true);
        var orderId = Guid.NewGuid();
        var item = OrderItem.Create(Guid.NewGuid(), store.Id, orderId, Guid.NewGuid(), "Coffee", "SKU-1", 10.000m, 1, Jod);
        var oldZoneId = Guid.NewGuid();
        var newZoneId = Guid.NewGuid();

        var order = Order.Create(
            orderId,
            store,
            settings,
            Jod,
            Guid.NewGuid(),
            "RF-20261204-0001",
            FulfillmentMode.Delivery,
            [item],
            2.000m,
            oldZoneId,
            "Zone A",
            "Old Street",
            now);

        // Cannot update before failure
        Assert.Throws<OrderStateConflictException>(() =>
            order.UpdateDeliveryDestination(Guid.NewGuid(), "MerchantOwner", newZoneId, "Zone B", "New Street", 3.500m, settings, Jod, now));

        order.Confirm(Guid.NewGuid(), "MerchantOwner", now.AddMinutes(1));
        order.AdvanceFulfillment(Guid.NewGuid(), "MerchantOwner", FulfillmentStatus.Preparing, now.AddMinutes(2));
        order.AdvanceFulfillment(Guid.NewGuid(), "MerchantOwner", FulfillmentStatus.OutForDelivery, now.AddMinutes(3));
        order.RecordDeliveryFailure(Guid.NewGuid(), "MerchantOwner", DeliveryFailureReasonCode.IncompleteAddress, "Missing building", now.AddMinutes(4));

        order.UpdateDeliveryDestination(
            Guid.NewGuid(),
            "MerchantOwner",
            newZoneId,
            "Zone B",
            "New Street, Bldg 4",
            3.500m,
            settings,
            Jod,
            now.AddMinutes(5));

        Assert.Equal(newZoneId, order.DeliveryZoneId);
        Assert.Equal("Zone B", order.DeliveryZoneName);
        Assert.Equal("New Street, Bldg 4", order.DeliveryAddress);
        Assert.Equal(3.500m, order.DeliveryFee);
        Assert.Equal(13.500m, order.Total);
    }
}
