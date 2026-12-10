namespace RetailFlow.Domain.Catalog;

public sealed class Category
{
    private Category()
    {
        Name = string.Empty;
        Slug = string.Empty;
    }

    public Guid Id { get; private set; }
    public Guid StoreId { get; private set; }
    public Guid? ParentCategoryId { get; private set; }
    public string Name { get; private set; }
    public string Slug { get; private set; }
    public string? NameAr { get; private set; }
    public string? Description { get; private set; }
    public string? ImageUrl { get; private set; }
    public string? IconKey { get; private set; }
    public bool IsActive { get; private set; }
    public int SortOrder { get; private set; }
    public byte[] RowVersion { get; private set; } = [];
    public Category? ParentCategory { get; private set; }
    public ICollection<Category> Children { get; private set; } = new List<Category>();

    public static Category Create(Guid id, Guid storeId, string name, string slug,
        bool isActive = true, int sortOrder = 0, Guid? parentCategoryId = null,
        string? description = null, string? imageUrl = null, string? nameAr = null, string? iconKey = null)
    {
        if (id == Guid.Empty) throw new ArgumentException("Category id cannot be empty.", nameof(id));
        if (storeId == Guid.Empty) throw new ArgumentException("StoreId cannot be empty.", nameof(storeId));
        if (parentCategoryId == id) throw new ArgumentException("A category cannot be its own parent.", nameof(parentCategoryId));
        if (sortOrder < 0) throw new ArgumentOutOfRangeException(nameof(sortOrder), "Sort order cannot be negative.");
        return new Category
        {
            Id = id, StoreId = storeId, Name = Required(name, 150, nameof(name)),
            Slug = NormalizeSlug(slug),
            IsActive = isActive, SortOrder = sortOrder, ParentCategoryId = parentCategoryId,
            NameAr = Normalize(nameAr, 150, nameof(nameAr)),
            Description = Normalize(description, 500, nameof(description)),
            ImageUrl = NormalizeHttpUrl(imageUrl, nameof(imageUrl)),
            IconKey = Normalize(iconKey, 80, nameof(iconKey))
        };
    }

    public void Update(string name, string slug, bool isActive, int sortOrder,
        Guid? parentCategoryId = null, string? description = null, string? imageUrl = null,
        string? nameAr = null, string? iconKey = null)
    {
        if (parentCategoryId == Id) throw new ArgumentException("A category cannot be its own parent.", nameof(parentCategoryId));
        if (sortOrder < 0) throw new ArgumentOutOfRangeException(nameof(sortOrder), "Sort order cannot be negative.");
        Name = Required(name, 150, nameof(name));
        Slug = NormalizeSlug(slug);
        IsActive = isActive;
        SortOrder = sortOrder;
        ParentCategoryId = parentCategoryId;
        NameAr = Normalize(nameAr, 150, nameof(nameAr));
        Description = Normalize(description, 500, nameof(description));
        ImageUrl = NormalizeHttpUrl(imageUrl, nameof(imageUrl));
        IconKey = Normalize(iconKey, 80, nameof(iconKey));
    }

    private static string NormalizeSlug(string? value)
    {
        var normalized = Required(value, 100, nameof(value)).ToLowerInvariant();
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

    private static string? Normalize(string? value, int maxLength, string parameter)
    {
        var normalized = string.IsNullOrWhiteSpace(value) ? null : value.Trim();
        if (normalized is { Length: > 0 } && normalized.Length > maxLength)
            throw new ArgumentException($"Value cannot exceed {maxLength} characters.", parameter);
        return normalized;
    }

    private static string? NormalizeHttpUrl(string? value, string parameter)
    {
        var normalized = Normalize(value, 1000, parameter);
        if (normalized is null) return null;
        if (!Uri.TryCreate(normalized, UriKind.Absolute, out var uri) ||
            (uri.Scheme != Uri.UriSchemeHttp && uri.Scheme != Uri.UriSchemeHttps))
            throw new ArgumentException("ImageUrl must be an absolute HTTP or HTTPS URL.", parameter);
        return normalized;
    }
}
