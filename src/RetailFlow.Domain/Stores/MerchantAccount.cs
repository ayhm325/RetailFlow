namespace RetailFlow.Domain.Stores;

/// <summary>
/// Top-level commercial ownership and tenant boundary (Model C Stage 1).
/// Every <see cref="Store"/> belongs to exactly one <see cref="MerchantAccount"/>.
/// </summary>
public sealed class MerchantAccount
{
    public const int MaxNameLength = 200;
    public const int MinStatusReasonLength = 5;
    public const int MaxStatusReasonLength = 500;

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

    public void Suspend(string reason)
    {
        if (Status != MerchantAccountStatus.Active)
        {
            throw new InvalidOperationException(
                $"Cannot suspend merchant account from status '{Status}'.");
        }

        _ = ValidateStatusReason(reason);
        Status = MerchantAccountStatus.Suspended;
    }

    public void Close(string reason)
    {
        if (Status == MerchantAccountStatus.Closed)
        {
            throw new InvalidOperationException(
                "Merchant account is already closed.");
        }

        _ = ValidateStatusReason(reason);
        Status = MerchantAccountStatus.Closed;
    }

    public void Reactivate()
    {
        if (Status != MerchantAccountStatus.Suspended)
        {
            throw new InvalidOperationException(
                $"Cannot reactivate merchant account from status '{Status}'.");
        }

        Status = MerchantAccountStatus.Active;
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
}
