namespace RetailFlow.Domain.Inventory;

public sealed class InventoryCountLockActiveException : InvalidOperationException
{
    public Guid StoreId { get; }
    public Guid ProductId { get; }
    public Guid? VariantId { get; }
    public DateTimeOffset LeaseExpiresAtUtc { get; }

    public InventoryCountLockActiveException(
        Guid storeId,
        Guid productId,
        Guid? variantId,
        DateTimeOffset leaseExpiresAtUtc)
        : base($"Inventory item (ProductId={productId}, VariantId={variantId}) is locked by an active physical stock count until {leaseExpiresAtUtc:O}.")
    {
        StoreId = storeId;
        ProductId = productId;
        VariantId = variantId;
        LeaseExpiresAtUtc = leaseExpiresAtUtc;
    }
}
