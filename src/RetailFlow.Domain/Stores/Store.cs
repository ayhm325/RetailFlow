namespace RetailFlow.Domain.Stores;

public sealed class Store
{
    public const int MaxLogoUrlLength = 500;
    public const int MinStatusReasonLength = 5;
    public const int MaxStatusReasonLength = 500;

    private Store()
    {
        Name = string.Empty;
        Slug = string.Empty;
    }

    public Guid Id { get; private set; }

    public Guid MerchantAccountId { get; private set; }

    public MerchantAccount? MerchantAccount { get; private set; }

    public string Name { get; private set; }

    public string Slug { get; private set; }

    public StoreType StoreType { get; private set; }

    public StoreStatus Status { get; private set; }

    public StoreSuspensionKind SuspensionKind { get; private set; } = StoreSuspensionKind.None;

    public string? StatusReason { get; private set; }

    public DateTimeOffset? StatusChangedAtUtc { get; private set; }

    public string? LogoUrl { get; private set; }

    public string? PrimaryColor { get; private set; }

    public string? ContactEmail { get; private set; }

    public string? ContactPhone { get; private set; }

    public DateTimeOffset CreatedAtUtc { get; private set; }

    public byte[] RowVersion { get; private set; } = [];

    public StoreSettings? Settings { get; private set; }

    public bool IsPubliclyAccessible => Status == StoreStatus.Active;

    public static Store Create(
        Guid id,
        string name,
        string slug,
        StoreType storeType,
        StoreStatus status,
        DateTimeOffset createdAtUtc)
    {
        var merchantAccount = MerchantAccount.Create(Guid.NewGuid(), name, createdAtUtc);
        var store = Create(id, merchantAccount.Id, name, slug, storeType, status, createdAtUtc);
        store.MerchantAccount = merchantAccount;
        return store;
    }

    public static Store Create(
        Guid id,
        Guid merchantAccountId,
        string name,
        string slug,
        StoreType storeType,
        StoreStatus status,
        DateTimeOffset createdAtUtc)
    {
        if (id == Guid.Empty)
        {
            throw new ArgumentException("Store id cannot be empty.", nameof(id));
        }

        if (merchantAccountId == Guid.Empty)
        {
            throw new ArgumentException("MerchantAccountId cannot be empty.", nameof(merchantAccountId));
        }

        if (string.IsNullOrWhiteSpace(name))
        {
            throw new ArgumentException("Store name is required.", nameof(name));
        }

        var normalizedSlug = NormalizeSlug(slug);

        return new Store
        {
            Id = id,
            MerchantAccountId = merchantAccountId,
            Name = name.Trim(),
            Slug = normalizedSlug,
            StoreType = storeType,
            Status = status,
            CreatedAtUtc = createdAtUtc.ToUniversalTime()
        };
    }

    public void UpdateBranding(
        string name,
        string? logoUrl = null,
        string? primaryColor = null,
        string? contactEmail = null,
        string? contactPhone = null)
    {
        if (string.IsNullOrWhiteSpace(name))
        {
            throw new ArgumentException("Store name is required.", nameof(name));
        }

        Name = name.Trim();
        LogoUrl = NormalizeLogoUrl(logoUrl);
        PrimaryColor = NormalizeOptional(primaryColor);
        ContactEmail = NormalizeOptional(contactEmail);
        ContactPhone = NormalizeOptional(contactPhone);
    }

    public void ChangeStoreType(StoreType storeType)
    {
        if (!Enum.IsDefined(storeType))
        {
            throw new ArgumentException("Invalid store type.", nameof(storeType));
        }

        StoreType = storeType;
    }

    public void Approve(DateTimeOffset? changedAtUtc = null)
    {
        if (Status != StoreStatus.PendingApproval)
        {
            throw new InvalidOperationException(
                $"Cannot approve store from status '{Status}'.");
        }

        Status = StoreStatus.Active;
        SuspensionKind = StoreSuspensionKind.None;
        StatusReason = null;
        StatusChangedAtUtc = (changedAtUtc ?? DateTimeOffset.UtcNow).ToUniversalTime();
    }

    public void Reactivate(DateTimeOffset? changedAtUtc = null)
    {
        if (Status != StoreStatus.Suspended)
        {
            throw new InvalidOperationException(
                $"Cannot reactivate store from status '{Status}'.");
        }

        Status = StoreStatus.Active;
        SuspensionKind = StoreSuspensionKind.None;
        StatusReason = null;
        StatusChangedAtUtc = (changedAtUtc ?? DateTimeOffset.UtcNow).ToUniversalTime();
    }

    public void Reject(string reason, DateTimeOffset? changedAtUtc = null)
    {
        if (Status != StoreStatus.PendingApproval)
        {
            throw new InvalidOperationException(
                $"Cannot reject store from status '{Status}'.");
        }

        StatusReason = ValidateStatusReason(reason);
        Status = StoreStatus.Rejected;
        StatusChangedAtUtc = (changedAtUtc ?? DateTimeOffset.UtcNow).ToUniversalTime();
    }

    public void Suspend(string reason, DateTimeOffset? changedAtUtc = null) =>
        Suspend(reason, StoreSuspensionKind.Temporary, changedAtUtc);

    public void Suspend(string reason, StoreSuspensionKind suspensionKind, DateTimeOffset? changedAtUtc = null)
    {
        if (Status != StoreStatus.Active)
        {
            throw new InvalidOperationException(
                $"Cannot suspend store from status '{Status}'.");
        }

        if (suspensionKind is not (StoreSuspensionKind.Temporary or StoreSuspensionKind.Security))
        {
            throw new ArgumentException(
                "New store suspensions must explicitly specify Temporary or Security.",
                nameof(suspensionKind));
        }

        StatusReason = ValidateStatusReason(reason);
        Status = StoreStatus.Suspended;
        SuspensionKind = suspensionKind;
        StatusChangedAtUtc = (changedAtUtc ?? DateTimeOffset.UtcNow).ToUniversalTime();
    }

    public static string ValidateStatusReason(string? reason)
    {
        var trimmed = reason?.Trim() ?? string.Empty;
        if (trimmed.Length < MinStatusReasonLength || trimmed.Length > MaxStatusReasonLength)
        {
            throw new ArgumentException(
                $"Status reason must be between {MinStatusReasonLength} and {MaxStatusReasonLength} characters.",
                nameof(reason));
        }

        return trimmed;
    }

    public static string NormalizeSlug(string slug)
    {
        if (string.IsNullOrWhiteSpace(slug))
        {
            throw new ArgumentException("Store slug is required.", nameof(slug));
        }

        return slug.Trim().ToLowerInvariant();
    }

    private static string? NormalizeLogoUrl(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return null;
        }

        var normalized = value.Trim();
        if (normalized.Length > MaxLogoUrlLength ||
            normalized.Any(char.IsControl) ||
            normalized.Contains('\\'))
        {
            throw new ArgumentException(
                "LogoUrl must be a safe HTTPS URL or a same-origin absolute path.",
                nameof(value));
        }

        if (normalized.StartsWith("/", StringComparison.Ordinal) &&
            !normalized.StartsWith("//", StringComparison.Ordinal))
        {
            return normalized;
        }

        if (!Uri.TryCreate(normalized, UriKind.Absolute, out var uri) ||
            !string.Equals(uri.Scheme, Uri.UriSchemeHttps, StringComparison.OrdinalIgnoreCase) ||
            string.IsNullOrWhiteSpace(uri.Host) ||
            !string.IsNullOrEmpty(uri.UserInfo))
        {
            throw new ArgumentException(
                "LogoUrl must be an absolute HTTPS URL or a same-origin absolute path.",
                nameof(value));
        }

        return uri.AbsoluteUri;
    }

    private static string? NormalizeOptional(string? value) =>
        string.IsNullOrWhiteSpace(value) ? null : value.Trim();
}
