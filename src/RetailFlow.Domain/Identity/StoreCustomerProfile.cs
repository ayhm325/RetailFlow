namespace RetailFlow.Domain.Identity;

/// <summary>
/// Store-scoped customer profile. <see cref="AppUserId"/> is nullable to support guest customers.
/// Enforced at DB level (H22) so non-null <see cref="AppUserId"/> can only reference a user
/// belonging to the exact same <see cref="StoreId"/> (and never a PlatformAdmin).
/// </summary>
public sealed class StoreCustomerProfile
{
    public const int MaxDisplayNameLength = 150;
    public const int MaxEmailLength = 256;
    public const int MaxPhoneLength = 32;

    private StoreCustomerProfile()
    {
        DisplayName = string.Empty;
    }

    public Guid Id { get; private set; }

    public Guid StoreId { get; private set; }

    public Guid? AppUserId { get; private set; }

    public string DisplayName { get; private set; }

    public string? Email { get; private set; }

    public string? Phone { get; private set; }

    public DateTimeOffset CreatedAtUtc { get; private set; }

    public byte[] RowVersion { get; private set; } = [];

    public static StoreCustomerProfile Create(
        Guid id,
        Guid storeId,
        Guid? appUserId,
        string displayName,
        string? email,
        string? phone,
        DateTimeOffset createdAtUtc)
    {
        if (id == Guid.Empty)
        {
            throw new ArgumentException("StoreCustomerProfile id cannot be empty.", nameof(id));
        }

        if (storeId == Guid.Empty)
        {
            throw new ArgumentException("StoreId cannot be empty.", nameof(storeId));
        }

        if (appUserId.HasValue && appUserId.Value == Guid.Empty)
        {
            throw new ArgumentException("AppUserId cannot be empty when specified.", nameof(appUserId));
        }

        if (string.IsNullOrWhiteSpace(displayName))
        {
            throw new ArgumentException("DisplayName is required.", nameof(displayName));
        }

        var trimmedName = displayName.Trim();
        if (trimmedName.Length > MaxDisplayNameLength)
        {
            throw new ArgumentException(
                $"DisplayName cannot exceed {MaxDisplayNameLength} characters.",
                nameof(displayName));
        }

        var normalizedEmail = NormalizeOptional(email, MaxEmailLength, nameof(email));
        var normalizedPhone = NormalizeOptional(phone, MaxPhoneLength, nameof(phone));

        return new StoreCustomerProfile
        {
            Id = id,
            StoreId = storeId,
            AppUserId = appUserId,
            DisplayName = trimmedName,
            Email = normalizedEmail,
            Phone = normalizedPhone,
            CreatedAtUtc = createdAtUtc.ToUniversalTime()
        };
    }

    private static string? NormalizeOptional(string? value, int maxLength, string paramName)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return null;
        }

        var trimmed = value.Trim();
        if (trimmed.Length > maxLength)
        {
            throw new ArgumentException($"{paramName} cannot exceed {maxLength} characters.", paramName);
        }

        return trimmed;
    }
}
