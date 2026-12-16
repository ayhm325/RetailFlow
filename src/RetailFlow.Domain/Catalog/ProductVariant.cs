using System.Globalization;
using System.Text;

using RetailFlow.Domain.Currencies;
using RetailFlow.Domain.Inventory;
using RetailFlow.Domain.Stores;

namespace RetailFlow.Domain.Catalog;

public sealed class ProductOption
{
    public const int MaxNameLength = 80;

    private ProductOption()
    {
        Name = string.Empty;
        NormalizedName = string.Empty;
    }

    public Guid Id { get; private set; }
    public Guid StoreId { get; private set; }
    public Guid ProductId { get; private set; }
    public string Name { get; private set; }
    public string NormalizedName { get; private set; }
    public int SortOrder { get; private set; }

    public static ProductOption Create(
        Guid id,
        Guid storeId,
        Guid productId,
        string name,
        int sortOrder = 0)
    {
        if (id == Guid.Empty) throw new ArgumentException("Option id cannot be empty.", nameof(id));
        if (storeId == Guid.Empty) throw new ArgumentException("StoreId cannot be empty.", nameof(storeId));
        if (productId == Guid.Empty) throw new ArgumentException("ProductId cannot be empty.", nameof(productId));
        if (sortOrder < 0) throw new ArgumentOutOfRangeException(nameof(sortOrder), "Sort order cannot be negative.");

        var normalized = NormalizeName(name);
        return new ProductOption
        {
            Id = id,
            StoreId = storeId,
            ProductId = productId,
            Name = normalized,
            NormalizedName = normalized.ToUpperInvariant(),
            SortOrder = sortOrder
        };
    }

    public void Update(string name, int sortOrder)
    {
        if (sortOrder < 0) throw new ArgumentOutOfRangeException(nameof(sortOrder), "Sort order cannot be negative.");
        var normalized = NormalizeName(name);
        Name = normalized;
        NormalizedName = normalized.ToUpperInvariant();
        SortOrder = sortOrder;
    }

    private static string NormalizeName(string? name)
    {
        var trimmed = name?.Trim();
        if (string.IsNullOrWhiteSpace(trimmed)) throw new ArgumentException("Option name is required.", nameof(name));
        if (trimmed.Length > MaxNameLength) throw new ArgumentException($"Option name cannot exceed {MaxNameLength} characters.", nameof(name));
        return trimmed;
    }
}

public sealed class ProductVariant
{
    public const int MaxSkuLength = 64;
    public const int MaxCombinationKeyLength = 400;
    public const int MaxOptionSummaryLength = 400;

    private readonly List<ProductVariantOptionValue> _optionValues = [];

    private ProductVariant()
    {
        CombinationKey = string.Empty;
        OptionSummary = string.Empty;
        RowVersion = [];
    }

    public Guid Id { get; private set; }
    public Guid StoreId { get; private set; }
    public Guid ProductId { get; private set; }
    public string? Sku { get; private set; }
    public string CombinationKey { get; private set; }
    public string OptionSummary { get; private set; }
    public decimal? Price { get; private set; }
    public bool IsActive { get; private set; }
    public int SortOrder { get; private set; }
    public byte[] RowVersion { get; private set; }

    public InventoryItem? InventoryItem { get; private set; }
    public IReadOnlyCollection<ProductVariantOptionValue> OptionValues => _optionValues;

    public decimal ResolveEffectivePrice(decimal productBasePrice) => Price ?? productBasePrice;

    public static string BuildCombinationKey(IEnumerable<(string OptionName, string Value)> pairs)
    {
        ArgumentNullException.ThrowIfNull(pairs);
        var normalizedPairs = pairs
            .Select(p =>
            {
                var opt = p.OptionName?.Trim() ?? string.Empty;
                var val = p.Value?.Trim() ?? string.Empty;
                if (string.IsNullOrWhiteSpace(opt) || string.IsNullOrWhiteSpace(val))
                {
                    throw new ArgumentException("Option name and value are required.");
                }

                return (Opt: opt.ToUpperInvariant(), Val: val.ToUpperInvariant());
            })
            .OrderBy(p => p.Opt, StringComparer.Ordinal)
            .ThenBy(p => p.Val, StringComparer.Ordinal)
            .ToList();

        if (normalizedPairs.Count == 0)
        {
            throw new ArgumentException("At least one option value is required for a variant.", nameof(pairs));
        }

        var keyBuilder = new StringBuilder("v2:");
        foreach (var pair in normalizedPairs)
        {
            keyBuilder.Append(pair.Opt.Length.ToString(CultureInfo.InvariantCulture))
                .Append(':').Append(pair.Opt)
                .Append(pair.Val.Length.ToString(CultureInfo.InvariantCulture))
                .Append(':').Append(pair.Val);
        }

        var key = keyBuilder.ToString();
        if (key.Length > MaxCombinationKeyLength)
        {
            throw new ArgumentException($"Combination key cannot exceed {MaxCombinationKeyLength} characters.", nameof(pairs));
        }

        return key;
    }

    public static string BuildOptionSummary(IEnumerable<(string OptionName, string Value)> pairs)
    {
        ArgumentNullException.ThrowIfNull(pairs);
        var summary = string.Join(" / ", pairs.Select(p => $"{p.OptionName.Trim()}: {p.Value.Trim()}"));
        return summary.Length <= MaxOptionSummaryLength ? summary : summary[..MaxOptionSummaryLength];
    }

    public static ProductVariant Create(
        Guid id,
        Guid storeId,
        Guid productId,
        string? sku,
        string combinationKey,
        string optionSummary,
        decimal? price,
        StoreSettings storeSettings,
        Currency currency,
        bool isActive = true,
        int sortOrder = 0)
    {
        if (id == Guid.Empty) throw new ArgumentException("Variant id cannot be empty.", nameof(id));
        if (storeId == Guid.Empty) throw new ArgumentException("StoreId cannot be empty.", nameof(storeId));
        if (productId == Guid.Empty) throw new ArgumentException("ProductId cannot be empty.", nameof(productId));
        if (sortOrder < 0) throw new ArgumentOutOfRangeException(nameof(sortOrder), "Sort order cannot be negative.");
        ValidatePrice(storeId, price, storeSettings, currency);

        var normalizedKey = string.IsNullOrWhiteSpace(combinationKey)
            ? throw new ArgumentException("CombinationKey is required.", nameof(combinationKey))
            : combinationKey.Trim();
        var normalizedSummary = string.IsNullOrWhiteSpace(optionSummary)
            ? throw new ArgumentException("OptionSummary is required.", nameof(optionSummary))
            : optionSummary.Trim();

        return new ProductVariant
        {
            Id = id,
            StoreId = storeId,
            ProductId = productId,
            Sku = NormalizeSku(sku),
            CombinationKey = normalizedKey.Length <= MaxCombinationKeyLength ? normalizedKey : throw new ArgumentException("CombinationKey too long.", nameof(combinationKey)),
            OptionSummary = normalizedSummary.Length <= MaxOptionSummaryLength ? normalizedSummary : normalizedSummary[..MaxOptionSummaryLength],
            Price = price,
            IsActive = isActive,
            SortOrder = sortOrder
        };
    }

    public void Update(
        string? sku,
        string combinationKey,
        string optionSummary,
        decimal? price,
        StoreSettings storeSettings,
        Currency currency,
        bool isActive,
        int sortOrder)
    {
        if (sortOrder < 0) throw new ArgumentOutOfRangeException(nameof(sortOrder), "Sort order cannot be negative.");
        ValidatePrice(StoreId, price, storeSettings, currency);

        var normalizedKey = string.IsNullOrWhiteSpace(combinationKey)
            ? throw new ArgumentException("CombinationKey is required.", nameof(combinationKey))
            : combinationKey.Trim();
        var normalizedSummary = string.IsNullOrWhiteSpace(optionSummary)
            ? throw new ArgumentException("OptionSummary is required.", nameof(optionSummary))
            : optionSummary.Trim();

        Sku = NormalizeSku(sku);
        CombinationKey = normalizedKey.Length <= MaxCombinationKeyLength ? normalizedKey : throw new ArgumentException("CombinationKey too long.", nameof(combinationKey));
        OptionSummary = normalizedSummary.Length <= MaxOptionSummaryLength ? normalizedSummary : normalizedSummary[..MaxOptionSummaryLength];
        Price = price;
        IsActive = isActive;
        SortOrder = sortOrder;
    }

    public void SetActive(bool isActive) => IsActive = isActive;

    public void ReplaceOptionValues(IEnumerable<ProductVariantOptionValue> values)
    {
        ArgumentNullException.ThrowIfNull(values);
        _optionValues.Clear();
        foreach (var v in values)
        {
            if (v.StoreId != StoreId || v.ProductId != ProductId || v.VariantId != Id)
            {
                throw new ArgumentException("Option value tenant/product/variant mismatch.");
            }
            _optionValues.Add(v);
        }
    }

    private static string? NormalizeSku(string? sku)
    {
        if (string.IsNullOrWhiteSpace(sku)) return null;
        var trimmed = sku.Trim();
        if (trimmed.Length > MaxSkuLength) throw new ArgumentException($"SKU cannot exceed {MaxSkuLength} characters.", nameof(sku));
        return trimmed;
    }

    private static void ValidatePrice(Guid storeId, decimal? price, StoreSettings storeSettings, Currency currency)
    {
        if (!price.HasValue) return;
        ArgumentNullException.ThrowIfNull(storeSettings);
        ArgumentNullException.ThrowIfNull(currency);
        if (storeSettings.StoreId != storeId) throw new ArgumentException("StoreSettings mismatch.", nameof(storeSettings));
        if (!string.Equals(storeSettings.CurrencyCode, currency.Code, StringComparison.Ordinal))
        {
            throw new ArgumentException("Currency mismatch.", nameof(currency));
        }
        if (price.Value < 0m) throw new ArgumentOutOfRangeException(nameof(price), "Variant price cannot be negative.");
        MoneyPrecision.EnsureValidAmount(price.Value, currency.MinorUnit, nameof(price));
    }
}

public sealed class ProductVariantOptionValue
{
    public const int MaxValueLength = 100;

    private ProductVariantOptionValue()
    {
        Value = string.Empty;
        NormalizedValue = string.Empty;
    }

    public Guid Id { get; private set; }
    public Guid StoreId { get; private set; }
    public Guid ProductId { get; private set; }
    public Guid VariantId { get; private set; }
    public Guid OptionId { get; private set; }
    public string Value { get; private set; }
    public string NormalizedValue { get; private set; }

    public static ProductVariantOptionValue Create(
        Guid id,
        Guid storeId,
        Guid productId,
        Guid variantId,
        Guid optionId,
        string value)
    {
        if (id == Guid.Empty) throw new ArgumentException("Id cannot be empty.", nameof(id));
        if (storeId == Guid.Empty) throw new ArgumentException("StoreId cannot be empty.", nameof(storeId));
        if (productId == Guid.Empty) throw new ArgumentException("ProductId cannot be empty.", nameof(productId));
        if (variantId == Guid.Empty) throw new ArgumentException("VariantId cannot be empty.", nameof(variantId));
        if (optionId == Guid.Empty) throw new ArgumentException("OptionId cannot be empty.", nameof(optionId));

        var trimmed = value?.Trim();
        if (string.IsNullOrWhiteSpace(trimmed)) throw new ArgumentException("Option value is required.", nameof(value));
        if (trimmed.Length > MaxValueLength) throw new ArgumentException($"Option value cannot exceed {MaxValueLength} characters.", nameof(value));

        return new ProductVariantOptionValue
        {
            Id = id,
            StoreId = storeId,
            ProductId = productId,
            VariantId = variantId,
            OptionId = optionId,
            Value = trimmed,
            NormalizedValue = trimmed.ToUpperInvariant()
        };
    }
}
