namespace RetailFlow.Infrastructure.Persistence;

public sealed class EmailSuppression
{
    private EmailSuppression()
    {
        RecipientKeyHash = [];
        EventType = string.Empty;
    }

    public byte[] RecipientKeyHash { get; private set; }
    public string EventType { get; private set; }
    public string? MessageId { get; private set; }
    public string? Reason { get; private set; }
    public DateTimeOffset CreatedAtUtc { get; private set; }
    public DateTimeOffset UpdatedAtUtc { get; private set; }

    public static EmailSuppression Create(
        byte[] recipientKeyHash,
        string eventType,
        string? messageId,
        string? reason,
        DateTimeOffset nowUtc)
    {
        ArgumentNullException.ThrowIfNull(recipientKeyHash);
        if (recipientKeyHash.Length != 32)
        {
            throw new ArgumentException("RecipientKeyHash must be exactly 32 bytes.", nameof(recipientKeyHash));
        }

        ArgumentException.ThrowIfNullOrWhiteSpace(eventType);

        return new EmailSuppression
        {
            RecipientKeyHash = [.. recipientKeyHash],
            EventType = eventType.Trim().ToLowerInvariant(),
            MessageId = Truncate(messageId, 256),
            Reason = Truncate(reason, 512),
            CreatedAtUtc = nowUtc,
            UpdatedAtUtc = nowUtc
        };
    }

    public void UpdateEvent(string eventType, string? messageId, string? reason, DateTimeOffset nowUtc)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(eventType);
        EventType = eventType.Trim().ToLowerInvariant();
        if (!string.IsNullOrWhiteSpace(messageId))
        {
            MessageId = Truncate(messageId, 256);
        }
        if (!string.IsNullOrWhiteSpace(reason))
        {
            Reason = Truncate(reason, 512);
        }
        UpdatedAtUtc = nowUtc;
    }

    private static string? Truncate(string? value, int maxLength)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return null;
        }

        var trimmed = value.Trim();
        return trimmed.Length <= maxLength ? trimmed : trimmed[..maxLength];
    }
}
