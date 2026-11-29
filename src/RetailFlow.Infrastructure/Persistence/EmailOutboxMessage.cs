namespace RetailFlow.Infrastructure.Persistence;

public enum EmailOutboxStatus : byte
{
    Pending = 1,
    Processing = 2,
    Completed = 3,
    Cancelled = 4,
    DeadLettered = 5
}

public sealed class EmailOutboxMessage
{
    private EmailOutboxMessage()
    {
        SecurityStampHash = [];
    }

    public Guid Id { get; private set; }
    public Guid UserId { get; private set; }
    public Guid? StoreId { get; private set; }
    public EmailCooldownPurpose Purpose { get; private set; }
    public byte[] SecurityStampHash { get; private set; }
    public EmailOutboxStatus Status { get; private set; }
    public DateTimeOffset CreatedAtUtc { get; private set; }
    public DateTimeOffset NextAttemptAtUtc { get; private set; }
    public int AttemptCount { get; private set; }
    public Guid? ClaimToken { get; private set; }
    public DateTimeOffset? LeaseExpiresAtUtc { get; private set; }
    public DateTimeOffset? CompletedAtUtc { get; private set; }
    public DateTimeOffset? DeadLetteredAtUtc { get; private set; }
    public DateTimeOffset? TerminalAtUtc { get; private set; }
    public string? LastFailureCode { get; private set; }

    public static EmailOutboxMessage CreatePending(
        Guid id,
        Guid userId,
        Guid? storeId,
        EmailCooldownPurpose purpose,
        byte[] securityStampHash,
        DateTimeOffset nowUtc)
    {
        if (id == Guid.Empty)
        {
            throw new ArgumentException("Outbox message Id must be non-empty.", nameof(id));
        }

        if (userId == Guid.Empty)
        {
            throw new ArgumentException("UserId must be non-empty.", nameof(userId));
        }

        if (storeId == Guid.Empty)
        {
            throw new ArgumentException("StoreId must be null for Platform or a non-empty Guid for Store.", nameof(storeId));
        }

        ArgumentNullException.ThrowIfNull(securityStampHash);
        if (securityStampHash.Length != 32)
        {
            throw new ArgumentException("SecurityStampHash must be exactly 32 bytes.", nameof(securityStampHash));
        }

        var utc = nowUtc.ToUniversalTime();
        return new EmailOutboxMessage
        {
            Id = id,
            UserId = userId,
            StoreId = storeId,
            Purpose = purpose,
            SecurityStampHash = [.. securityStampHash],
            Status = EmailOutboxStatus.Pending,
            CreatedAtUtc = utc,
            NextAttemptAtUtc = utc,
            AttemptCount = 0
        };
    }
}
