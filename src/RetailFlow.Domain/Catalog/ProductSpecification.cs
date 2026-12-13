using System.ComponentModel.DataAnnotations.Schema;

namespace RetailFlow.Domain.Catalog;

/// <summary>Normalized, store-scoped product specification used for details and catalog facets.</summary>
public sealed class ProductSpecification
{
    private ProductSpecification()
    {
        GroupName = string.Empty;
        Name = string.Empty;
        Value = string.Empty;
    }

    public Guid Id { get; private set; }
    public Guid StoreId { get; private set; }
    public Guid ProductId { get; private set; }
    public string GroupName { get; private set; }
    public string Name { get; private set; }
    public string Value { get; private set; }

    /// <summary>
    /// Collapses repeated whitespace for stable facet matching while preserving display casing.
    /// This computed domain value is not persisted as a separate database column.
    /// </summary>
    [NotMapped]
    public string NormalizedName => NormalizeWhitespace(Name);

    /// <summary>
    /// Collapses repeated whitespace and applies invariant uppercase for stable facet matching.
    /// This computed domain value is not persisted as a separate database column.
    /// </summary>
    [NotMapped]
    public string NormalizedValue => NormalizeWhitespace(Value).ToUpperInvariant();

    public int SortOrder { get; private set; }

    public static ProductSpecification Create(Guid id, Guid storeId, Guid productId,
        string groupName, string name, string value, int sortOrder = 0)
    {
        if (id == Guid.Empty) throw new ArgumentException("Specification id cannot be empty.", nameof(id));
        if (storeId == Guid.Empty) throw new ArgumentException("StoreId cannot be empty.", nameof(storeId));
        if (productId == Guid.Empty) throw new ArgumentException("ProductId cannot be empty.", nameof(productId));
        if (sortOrder < 0) throw new ArgumentOutOfRangeException(nameof(sortOrder), "Sort order cannot be negative.");
        return new ProductSpecification
        {
            Id = id, StoreId = storeId, ProductId = productId,
            GroupName = Required(groupName, 100, nameof(groupName)),
            Name = Required(name, 100, nameof(name)),
            Value = Required(value, 500, nameof(value)),
            SortOrder = sortOrder
        };
    }

    private static string NormalizeWhitespace(string value) =>
        string.Join(" ", value.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));

    private static string Required(string? value, int maxLength, string parameter)
    {
        var normalized = value?.Trim();
        if (string.IsNullOrWhiteSpace(normalized)) throw new ArgumentException("Value is required.", parameter);
        if (normalized.Length > maxLength) throw new ArgumentException($"Value cannot exceed {maxLength} characters.", parameter);
        return normalized;
    }
}
