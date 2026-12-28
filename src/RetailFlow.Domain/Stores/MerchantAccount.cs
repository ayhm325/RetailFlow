namespace RetailFlow.Domain.Stores;

/// <summary>
/// Top-level commercial ownership and tenant boundary (Model C Stage 1).
/// Every <see cref="Store"/> belongs to exactly one <see cref="MerchantAccount"/>.
/// </summary>
public sealed class MerchantAccount
{
    public const int MaxNameLength = 200;

    private MerchantAccount()
    {
        Name = string.Empty;
    }

    public Guid Id { get; private set; }

    public string Name { get; private set; }

    public MerchantAccountStatus Status { get; private set; } = MerchantAccountStatus.Active;

    public DateTimeOffset CreatedAtUtc { get; private set; }

    public byte[] RowVersion { get; private set; } = [];

    public static MerchantAccount Create(
        Guid id,
        string name,
        DateTimeOffset createdAtUtc,
        MerchantAccountStatus status = MerchantAccountStatus.Active)
    {
        if (id == Guid.Empty)
        {
            throw new ArgumentException("MerchantAccount id cannot be empty.", nameof(id));
        }

        if (string.IsNullOrWhiteSpace(name))
        {
            throw new ArgumentException("MerchantAccount name is required.", nameof(name));
        }

        var trimmedName = name.Trim();
        if (trimmedName.Length > MaxNameLength)
        {
            throw new ArgumentException(
                $"MerchantAccount name cannot exceed {MaxNameLength} characters.",
                nameof(name));
        }

        if (!Enum.IsDefined(status))
        {
            throw new ArgumentException("Invalid merchant account status.", nameof(status));
        }

        return new MerchantAccount
        {
            Id = id,
            Name = trimmedName,
            Status = status,
            CreatedAtUtc = createdAtUtc.ToUniversalTime()
        };
    }
}
