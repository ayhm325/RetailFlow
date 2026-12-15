using RetailFlow.Domain.Currencies;
using RetailFlow.Domain.Inventory;
using RetailFlow.Domain.Stores;

namespace RetailFlow.Domain.Catalog;

public sealed class Product
{
    private readonly List<ProductImage> _images = [];
    private readonly List<ProductSpecification> _specifications = [];
    private readonly List<ProductOption> _options = [];
    private readonly List<ProductVariant> _variants = [];
    private readonly List<InventoryItem> _inventoryItems = [];

    private Product()
    {
        Name = string.Empty;
    }

    public Guid Id { get; private set; }

    public Guid StoreId { get; private set; }

    public Guid CategoryId { get; private set; }

    public string Name { get; private set; }

    public string? Description { get; private set; }

    public string? Sku { get; private set; }

    public decimal Price { get; private set; }

    public decimal? CompareAtPrice { get; private set; }

    public Guid? BrandId { get; private set; }

    public bool IsFeatured { get; private set; }

    public string? Warranty { get; private set; }

    public ProductStatus Status { get; private set; }

    public bool HasVariants { get; private set; }

    public DateTimeOffset CreatedAtUtc { get; private set; }

    public byte[] RowVersion { get; private set; } = [];

    public Category? Category { get; private set; }

    public Brand? Brand { get; private set; }

    public IReadOnlyCollection<InventoryItem> InventoryItems => _inventoryItems;

    public IReadOnlyCollection<ProductImage> Images => _images;

    public IReadOnlyCollection<ProductSpecification> Specifications => _specifications;

    public IReadOnlyCollection<ProductOption> Options => _options;

    public IReadOnlyCollection<ProductVariant> Variants => _variants;

    public void SetHasVariants(bool hasVariants) => HasVariants = hasVariants;

    public decimal GetEffectivePrice(ProductVariant? variant) => variant?.Price ?? Price;

    public void AddSpecification(ProductSpecification specification)
    {
        ArgumentNullException.ThrowIfNull(specification);
        if (specification.StoreId != StoreId || specification.ProductId != Id)
            throw new ArgumentException("Specification must belong to this product and store.", nameof(specification));
        if (_specifications.Any(existing =>
            string.Equals(existing.GroupName, specification.GroupName, StringComparison.OrdinalIgnoreCase) &&
            string.Equals(existing.Name, specification.Name, StringComparison.OrdinalIgnoreCase)))
            throw new ArgumentException("Specification names must be unique within each group.", nameof(specification));
        _specifications.Add(specification);
    }

    public void ClearSpecifications() => _specifications.Clear();

    public static Product Create(
        Guid id,
        Guid storeId,
        Guid categoryId,
        string name,
        decimal price,
        StoreSettings storeSettings,
        Currency currency,
        ProductStatus status,
        DateTimeOffset createdAtUtc,
        string? description = null,
        string? sku = null,
        Guid? brandId = null,
        decimal? compareAtPrice = null,
        bool isFeatured = false,
        string? warranty = null,
        decimal? regularPrice = null)
    {
        ArgumentNullException.ThrowIfNull(storeSettings);
        ArgumentNullException.ThrowIfNull(currency);

        if (storeSettings.StoreId != storeId)
        {
            throw new ArgumentException(
                "StoreSettings does not belong to the product's store.",
                nameof(storeSettings));
        }

        if (!string.Equals(storeSettings.CurrencyCode, currency.Code, StringComparison.Ordinal))
        {
            throw new ArgumentException(
                $"Currency '{currency.Code}' does not match store settings currency '{storeSettings.CurrencyCode}'.",
                nameof(currency));
        }

        MoneyPrecision.EnsureValidAmount(price, currency.MinorUnit, nameof(price));
        if (id == Guid.Empty)
        {
            throw new ArgumentException("Product id cannot be empty.", nameof(id));
        }

        if (storeId == Guid.Empty)
        {
            throw new ArgumentException("StoreId cannot be empty.", nameof(storeId));
        }

        if (categoryId == Guid.Empty)
        {
            throw new ArgumentException("CategoryId cannot be empty.", nameof(categoryId));
        }

        if (string.IsNullOrWhiteSpace(name))
        {
            throw new ArgumentException("Product name is required.", nameof(name));
        }

        if (price < 0m)
        {
            throw new ArgumentOutOfRangeException(nameof(price), "Product price cannot be negative.");
        }

        if (compareAtPrice.HasValue && regularPrice.HasValue)
        {
            throw new ArgumentException(
                "Specify either compareAtPrice or regularPrice, not both.",
                nameof(regularPrice));
        }

        // `regularPrice` is retained as a compatibility alias for older callers.
        // The persisted/domain concept is CompareAtPrice: the reference price before the current sale.
        var effectiveCompareAtPrice = regularPrice ?? compareAtPrice;
        ValidateCompareAtPrice(price, effectiveCompareAtPrice, currency.MinorUnit);
        if (brandId == Guid.Empty) throw new ArgumentException("BrandId cannot be empty when provided.", nameof(brandId));

        var normalizedSku = string.IsNullOrWhiteSpace(sku) ? null : sku.Trim();
        var normalizedDescription = string.IsNullOrWhiteSpace(description)
            ? null
            : description.Trim();

        return new Product
        {
            Id = id,
            StoreId = storeId,
            CategoryId = categoryId,
            Name = name.Trim(),
            Description = normalizedDescription,
            Sku = normalizedSku,
            Price = price,
            CompareAtPrice = effectiveCompareAtPrice,
            BrandId = brandId,
            IsFeatured = isFeatured,
            Warranty = NormalizeWarranty(warranty),
            Status = status,
            CreatedAtUtc = createdAtUtc.ToUniversalTime()
        };
    }

    public void UpdateDetails(
        Guid categoryId,
        string name,
        decimal price,
        StoreSettings storeSettings,
        Currency currency,
        string? description = null,
        string? sku = null,
        Guid? brandId = null,
        decimal? compareAtPrice = null,
        bool isFeatured = false,
        string? warranty = null)
    {
        ArgumentNullException.ThrowIfNull(storeSettings);
        ArgumentNullException.ThrowIfNull(currency);

        if (storeSettings.StoreId != StoreId)
        {
            throw new ArgumentException(
                "StoreSettings does not belong to the product's store.",
                nameof(storeSettings));
        }

        if (!string.Equals(storeSettings.CurrencyCode, currency.Code, StringComparison.Ordinal))
        {
            throw new ArgumentException(
                $"Currency '{currency.Code}' does not match store settings currency '{storeSettings.CurrencyCode}'.",
                nameof(currency));
        }

        MoneyPrecision.EnsureValidAmount(price, currency.MinorUnit, nameof(price));

        if (categoryId == Guid.Empty)
        {
            throw new ArgumentException("CategoryId cannot be empty.", nameof(categoryId));
        }

        if (string.IsNullOrWhiteSpace(name))
        {
            throw new ArgumentException("Product name is required.", nameof(name));
        }

        if (price < 0m)
        {
            throw new ArgumentOutOfRangeException(nameof(price), "Product price cannot be negative.");
        }

        ValidateCompareAtPrice(price, compareAtPrice, currency.MinorUnit);
        if (brandId == Guid.Empty) throw new ArgumentException("BrandId cannot be empty when provided.", nameof(brandId));

        CategoryId = categoryId;
        Name = name.Trim();
        Price = price;
        CompareAtPrice = compareAtPrice;
        BrandId = brandId;
        IsFeatured = isFeatured;
        Warranty = NormalizeWarranty(warranty);
        Description = string.IsNullOrWhiteSpace(description) ? null : description.Trim();
        Sku = string.IsNullOrWhiteSpace(sku) ? null : sku.Trim();
    }

    public void Publish() => Status = ProductStatus.Published;

    public void Archive() => Status = ProductStatus.Archived;

    public void MoveToDraft() => Status = ProductStatus.Draft;

    private static void ValidateCompareAtPrice(decimal price, decimal? compareAtPrice, byte minorUnit)
    {
        if (!compareAtPrice.HasValue) return;
        MoneyPrecision.EnsureValidAmount(compareAtPrice.Value, minorUnit, nameof(compareAtPrice));
        if (compareAtPrice.Value <= price)
        {
            throw new ArgumentOutOfRangeException(
                nameof(compareAtPrice),
                "Compare-at price must be greater than the current selling price.");
        }
    }

    private static string? NormalizeWarranty(string? warranty)
    {
        var normalized = string.IsNullOrWhiteSpace(warranty) ? null : warranty.Trim();
        if (normalized is { Length: > 200 })
            throw new ArgumentException("Warranty cannot exceed 200 characters.", nameof(warranty));
        return normalized;
    }
}
