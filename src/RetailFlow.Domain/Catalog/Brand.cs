namespace RetailFlow.Domain.Catalog;

/// <summary>A store-scoped product manufacturer or commercial brand.</summary>
public sealed class Brand
{
    public const int MaxNameLength = 120;
    public const int MaxSlugLength = 120;
    public const int MaxLogoUrlLength = 1000;
    public const int MaxDescriptionLength = 500;

    private Brand()
    {
        Name = string.Empty;
        Slug = string.Empty;
    }

    public Guid Id { get; private set; }
    public Guid StoreId { get; private set; }
    public string Name { get; private set; }
    public string Slug { get; private set; }
    public string? LogoUrl { get; private set; }
    public string? Description { get; private set; }
    public bool IsActive { get; private set; }
    public int SortOrder { get; private set; }
    public byte[] RowVersion { get; private set; } = [];

    public static Brand Create(Guid id, Guid storeId, string name, string slug,
        string? logoUrl = null, string? description = null, bool isActive = true, int sortOrder = 0)
    {
        if (id == Guid.Empty) throw new ArgumentException("Brand id cannot be empty.", nameof(id));
        if (storeId == Guid.Empty) throw new ArgumentException("StoreId cannot be empty.", nameof(storeId));
        if (sortOrder < 0) throw new ArgumentOutOfRangeException(nameof(sortOrder), "Sort order cannot be negative.");
        var normalizedName = Required(name, MaxNameLength, nameof(name));
        var normalizedSlug = NormalizeSlug(slug);
        return new Brand
        {
            Id = id, StoreId = storeId, Name = normalizedName, Slug = normalizedSlug,
            LogoUrl = NormalizeUrl(logoUrl), Description = Normalize(description, MaxDescriptionLength),
            IsActive = isActive, SortOrder = sortOrder
        };
    }

    public void Update(string name, string slug, string? logoUrl, string? description, bool isActive, int sortOrder)
    {
        if (sortOrder < 0) throw new ArgumentOutOfRangeException(nameof(sortOrder), "Sort order cannot be negative.");
        Name = Required(name, MaxNameLength, nameof(name));
        Slug = NormalizeSlug(slug);
        LogoUrl = NormalizeUrl(logoUrl);
        Description = Normalize(description, MaxDescriptionLength);
        IsActive = isActive;
        SortOrder = sortOrder;
    }

    private static string NormalizeSlug(string? value)
    {
        var normalized = Required(value, MaxSlugLength, nameof(value)).ToLowerInvariant();
        if (normalized[0] == '-' || normalized[^1] == '-' || normalized.Contains("--", StringComparison.Ordinal) ||
            normalized.Any(character => !(character is >= 'a' and <= 'z' or >= '0' and <= '9' or '-')))
            throw new ArgumentException("Slug must contain lowercase ASCII letters, numbers, and single hyphen separators only.", nameof(value));
        return normalized;
    }

    private static string Required(string? value, int maxLength, string parameter)
    {
        var normalized = value?.Trim();
        if (string.IsNullOrWhiteSpace(normalized)) throw new ArgumentException("Value is required.", parameter);
        if (normalized.Length > maxLength) throw new ArgumentException($"Value cannot exceed {maxLength} characters.", parameter);
        return normalized;
    }

    private static string? Normalize(string? value, int maxLength)
    {
        var normalized = string.IsNullOrWhiteSpace(value) ? null : value.Trim();
        if (normalized is { Length: > 0 } && normalized.Length > maxLength)
            throw new ArgumentException($"Value cannot exceed {maxLength} characters.", nameof(value));
        return normalized;
    }

    private static string? NormalizeUrl(string? value)
    {
        var normalized = Normalize(value, MaxLogoUrlLength);
        if (normalized is null) return null;
        if (!Uri.TryCreate(normalized, UriKind.Absolute, out var uri) ||
            (uri.Scheme != Uri.UriSchemeHttps && uri.Scheme != Uri.UriSchemeHttp))
            throw new ArgumentException("LogoUrl must be an absolute HTTP or HTTPS URL.", nameof(value));
        return normalized;
    }
}
