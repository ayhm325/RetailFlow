namespace RetailFlow.Infrastructure.Persistence;

/// <summary>
/// Transactional cross-table uniqueness index for explicitly assigned Store SKUs.
/// The source SKU remains on Product or ProductVariant; this row records ownership.
/// </summary>
internal sealed class ProductSkuRegistryEntry
{
    private ProductSkuRegistryEntry()
    {
        NormalizedSku = string.Empty;
    }

    public Guid StoreId { get; private set; }
    public string NormalizedSku { get; private set; }
    public Guid ProductId { get; private set; }
    public Guid? VariantId { get; private set; }

}
