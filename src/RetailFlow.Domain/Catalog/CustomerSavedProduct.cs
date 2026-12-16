namespace RetailFlow.Domain.Catalog;

/// <summary>
/// A customer-saved (wishlist) product scoped to a single store and customer account.
/// </summary>
public sealed class CustomerSavedProduct
{
    public Guid Id { get; private set; }
    public Guid StoreId { get; private set; }
    public Guid CustomerId { get; private set; }
    public Guid ProductId { get; private set; }
    public DateTimeOffset CreatedAtUtc { get; private set; }

    private CustomerSavedProduct() { }

    public static CustomerSavedProduct Create(Guid storeId, Guid customerId, Guid productId, DateTimeOffset createdAtUtc)
    {
        if (storeId == Guid.Empty) throw new ArgumentException("Store id is required.", nameof(storeId));
        if (customerId == Guid.Empty) throw new ArgumentException("Customer id is required.", nameof(customerId));
        if (productId == Guid.Empty) throw new ArgumentException("Product id is required.", nameof(productId));

        return new CustomerSavedProduct
        {
            Id = Guid.NewGuid(),
            StoreId = storeId,
            CustomerId = customerId,
            ProductId = productId,
            CreatedAtUtc = createdAtUtc,
        };
    }
}
