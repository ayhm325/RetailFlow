namespace RetailFlow.Infrastructure.Persistence;

internal sealed class CartAddOperation
{
    private CartAddOperation() { }

    public Guid StoreId { get; private set; }
    public Guid CustomerId { get; private set; }
    public Guid OperationId { get; private set; }
    public Guid ProductId { get; private set; }
    public Guid? VariantId { get; private set; }
    public int Quantity { get; private set; }
    public DateTimeOffset CreatedAtUtc { get; private set; }

    public static CartAddOperation Create(Guid storeId, Guid customerId, Guid operationId, Guid productId, Guid? variantId, int quantity, DateTimeOffset createdAtUtc) => new()
    {
        StoreId = storeId,
        CustomerId = customerId,
        OperationId = operationId,
        ProductId = productId,
        VariantId = variantId,
        Quantity = quantity,
        CreatedAtUtc = createdAtUtc
    };

    public bool Matches(Guid productId, Guid? variantId, int quantity) =>
        ProductId == productId && VariantId == variantId && Quantity == quantity;
}
