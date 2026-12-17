namespace RetailFlow.Domain.Orders;

public sealed class MerchantSavedOrderView
{
    public const int MaxNameLength = 80;
    public const int MaxDefinitionJsonLength = 2000;
    public const int CurrentDefinitionVersion = 1;
    public const int MaxPerOwnerPerStore = 25;

    private MerchantSavedOrderView()
    {
    }

    public Guid Id { get; private set; }
    public Guid StoreId { get; private set; }
    public Guid OwnerUserId { get; private set; }
    public string Name { get; private set; } = string.Empty;
    public string NormalizedName { get; private set; } = string.Empty;
    public string DefinitionJson { get; private set; } = string.Empty;
    public int DefinitionVersion { get; private set; }
    public bool IsDefault { get; private set; }
    public DateTimeOffset CreatedUtc { get; private set; }
    public DateTimeOffset UpdatedUtc { get; private set; }
    public byte[] RowVersion { get; private set; } = [];

    public static string NormalizeName(string name)
        => (name ?? string.Empty).Trim().ToUpperInvariant();

    public static MerchantSavedOrderView Create(
        Guid id,
        Guid storeId,
        Guid ownerUserId,
        string name,
        string definitionJson,
        int definitionVersion,
        bool isDefault,
        DateTimeOffset utcNow)
    {
        if (id == Guid.Empty) throw new ArgumentException("Saved view ID is required.", nameof(id));
        if (storeId == Guid.Empty) throw new ArgumentException("StoreId is required.", nameof(storeId));
        if (ownerUserId == Guid.Empty) throw new ArgumentException("OwnerUserId is required.", nameof(ownerUserId));

        var trimmedName = ValidateName(name);
        var trimmedJson = ValidateDefinitionJson(definitionJson);
        if (definitionVersion < 1) throw new ArgumentOutOfRangeException(nameof(definitionVersion));

        return new MerchantSavedOrderView
        {
            Id = id,
            StoreId = storeId,
            OwnerUserId = ownerUserId,
            Name = trimmedName,
            NormalizedName = NormalizeName(trimmedName),
            DefinitionJson = trimmedJson,
            DefinitionVersion = definitionVersion,
            IsDefault = isDefault,
            CreatedUtc = utcNow,
            UpdatedUtc = utcNow
        };
    }

    public void Rename(string name, DateTimeOffset utcNow)
    {
        var trimmedName = ValidateName(name);
        Name = trimmedName;
        NormalizedName = NormalizeName(trimmedName);
        UpdatedUtc = utcNow;
    }

    public void UpdateDefinition(string definitionJson, int definitionVersion, DateTimeOffset utcNow)
    {
        var trimmedJson = ValidateDefinitionJson(definitionJson);
        if (definitionVersion < 1) throw new ArgumentOutOfRangeException(nameof(definitionVersion));
        DefinitionJson = trimmedJson;
        DefinitionVersion = definitionVersion;
        UpdatedUtc = utcNow;
    }

    public void SetDefault(bool isDefault, DateTimeOffset utcNow)
    {
        IsDefault = isDefault;
        UpdatedUtc = utcNow;
    }

    private static string ValidateName(string name)
    {
        var trimmed = (name ?? string.Empty).Trim();
        if (trimmed.Length == 0 || trimmed.Length > MaxNameLength)
        {
            throw new ArgumentException($"Saved view name must be between 1 and {MaxNameLength} characters.", nameof(name));
        }
        return trimmed;
    }

    private static string ValidateDefinitionJson(string definitionJson)
    {
        var trimmed = (definitionJson ?? string.Empty).Trim();
        if (trimmed.Length == 0 || trimmed.Length > MaxDefinitionJsonLength)
        {
            throw new ArgumentException("Saved view definition JSON is invalid or exceeds maximum size.", nameof(definitionJson));
        }
        return trimmed;
    }
}
