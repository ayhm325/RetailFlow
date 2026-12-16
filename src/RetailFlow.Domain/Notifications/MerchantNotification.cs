namespace RetailFlow.Domain.Notifications;

public enum MerchantNotificationEventType : byte
{
    NewOrderPlaced = 1,
    OrderCancelledByCustomer = 2,
    DeliveryFailed = 3,
    CodPaymentCollected = 4,
    OrderReservationExpired = 5
}

public enum MerchantNotificationSeverity : byte
{
    Info = 1,
    Warning = 2,
    Critical = 3
}

public enum MerchantNotificationOutboxStatus : byte
{
    Pending = 1,
    Processing = 2,
    Completed = 3,
    Cancelled = 4,
    DeadLettered = 5
}

public sealed class MerchantNotificationOutboxMessage
{
    public const int CurrentPayloadVersion = 1;
    public const int MaxAggregateTypeLength = 40;
    public const int MaxDeduplicationKeyLength = 160;
    public const int MaxPayloadJsonLength = 2000;
    public const int MaxFailureCodeLength = 120;

    private MerchantNotificationOutboxMessage()
    {
        AggregateType = string.Empty;
        PayloadJson = string.Empty;
        DeduplicationKey = string.Empty;
    }

    public Guid Id { get; private set; }
    public Guid StoreId { get; private set; }
    public MerchantNotificationEventType EventType { get; private set; }
    public int PayloadVersion { get; private set; }
    public string AggregateType { get; private set; }
    public Guid AggregateId { get; private set; }
    public string PayloadJson { get; private set; }
    public string DeduplicationKey { get; private set; }
    public MerchantNotificationOutboxStatus Status { get; private set; }
    public DateTimeOffset CreatedAtUtc { get; private set; }
    public DateTimeOffset NextAttemptAtUtc { get; private set; }
    public int AttemptCount { get; private set; }
    public Guid? ClaimToken { get; private set; }
    public DateTimeOffset? LeaseExpiresAtUtc { get; private set; }
    public DateTimeOffset? CompletedAtUtc { get; private set; }
    public DateTimeOffset? DeadLetteredAtUtc { get; private set; }
    public DateTimeOffset? TerminalAtUtc { get; private set; }
    public string? LastFailureCode { get; private set; }

    public static MerchantNotificationOutboxMessage CreatePending(
        Guid id,
        Guid storeId,
        MerchantNotificationEventType eventType,
        string aggregateType,
        Guid aggregateId,
        string payloadJson,
        string deduplicationKey,
        DateTimeOffset nowUtc,
        int payloadVersion = CurrentPayloadVersion)
    {
        if (id == Guid.Empty)
        {
            throw new ArgumentException("Outbox event Id must be non-empty.", nameof(id));
        }

        if (storeId == Guid.Empty)
        {
            throw new ArgumentException("StoreId must be non-empty.", nameof(storeId));
        }

        if (!Enum.IsDefined(eventType))
        {
            throw new ArgumentOutOfRangeException(nameof(eventType), "Unsupported notification event type.");
        }

        ArgumentException.ThrowIfNullOrWhiteSpace(aggregateType);
        var trimmedAggregateType = aggregateType.Trim();
        if (trimmedAggregateType.Length > MaxAggregateTypeLength)
        {
            throw new ArgumentException($"AggregateType must not exceed {MaxAggregateTypeLength} characters.", nameof(aggregateType));
        }

        if (aggregateId == Guid.Empty)
        {
            throw new ArgumentException("AggregateId must be non-empty.", nameof(aggregateId));
        }

        ArgumentException.ThrowIfNullOrWhiteSpace(payloadJson);
        if (payloadJson.Length > MaxPayloadJsonLength)
        {
            throw new ArgumentException($"PayloadJson must not exceed {MaxPayloadJsonLength} characters.", nameof(payloadJson));
        }

        ArgumentException.ThrowIfNullOrWhiteSpace(deduplicationKey);
        var trimmedKey = deduplicationKey.Trim();
        if (trimmedKey.Length > MaxDeduplicationKeyLength)
        {
            throw new ArgumentException($"DeduplicationKey must not exceed {MaxDeduplicationKeyLength} characters.", nameof(deduplicationKey));
        }

        if (payloadVersion <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(payloadVersion), "PayloadVersion must be positive.");
        }

        var utc = nowUtc.ToUniversalTime();
        return new MerchantNotificationOutboxMessage
        {
            Id = id,
            StoreId = storeId,
            EventType = eventType,
            PayloadVersion = payloadVersion,
            AggregateType = trimmedAggregateType,
            AggregateId = aggregateId,
            PayloadJson = payloadJson,
            DeduplicationKey = trimmedKey,
            Status = MerchantNotificationOutboxStatus.Pending,
            CreatedAtUtc = utc,
            NextAttemptAtUtc = utc,
            AttemptCount = 0
        };
    }
}

public sealed class MerchantNotification
{
    public const int MaxResourceTypeLength = 40;
    public const int MaxTitleKeyLength = 80;
    public const int MaxBodyKeyLength = 80;
    public const int MaxDataJsonLength = 2000;
    public const int MaxDeduplicationKeyLength = 160;

    private MerchantNotification()
    {
        ResourceType = string.Empty;
        TitleKey = string.Empty;
        BodyKey = string.Empty;
        DataJson = string.Empty;
        DeduplicationKey = string.Empty;
    }

    public Guid Id { get; private set; }
    public Guid StoreId { get; private set; }
    public Guid RecipientUserId { get; private set; }
    public Guid OutboxEventId { get; private set; }
    public MerchantNotificationEventType EventType { get; private set; }
    public MerchantNotificationSeverity Severity { get; private set; }
    public string ResourceType { get; private set; }
    public Guid ResourceId { get; private set; }
    public string TitleKey { get; private set; }
    public string BodyKey { get; private set; }
    public string DataJson { get; private set; }
    public string DeduplicationKey { get; private set; }
    public DateTimeOffset CreatedAtUtc { get; private set; }
    public DateTimeOffset? ReadAtUtc { get; private set; }
    public bool IsRead { get; private set; }

    public static MerchantNotification Create(
        Guid id,
        Guid storeId,
        Guid recipientUserId,
        Guid outboxEventId,
        MerchantNotificationEventType eventType,
        MerchantNotificationSeverity severity,
        string resourceType,
        Guid resourceId,
        string titleKey,
        string bodyKey,
        string dataJson,
        string deduplicationKey,
        DateTimeOffset createdAtUtc)
    {
        if (id == Guid.Empty) throw new ArgumentException("Notification Id must be non-empty.", nameof(id));
        if (storeId == Guid.Empty) throw new ArgumentException("StoreId must be non-empty.", nameof(storeId));
        if (recipientUserId == Guid.Empty) throw new ArgumentException("RecipientUserId must be non-empty.", nameof(recipientUserId));
        if (outboxEventId == Guid.Empty) throw new ArgumentException("OutboxEventId must be non-empty.", nameof(outboxEventId));
        if (resourceId == Guid.Empty) throw new ArgumentException("ResourceId must be non-empty.", nameof(resourceId));
        if (!Enum.IsDefined(eventType)) throw new ArgumentOutOfRangeException(nameof(eventType));
        if (!Enum.IsDefined(severity)) throw new ArgumentOutOfRangeException(nameof(severity));

        ArgumentException.ThrowIfNullOrWhiteSpace(resourceType);
        ArgumentException.ThrowIfNullOrWhiteSpace(titleKey);
        ArgumentException.ThrowIfNullOrWhiteSpace(bodyKey);
        ArgumentException.ThrowIfNullOrWhiteSpace(dataJson);
        ArgumentException.ThrowIfNullOrWhiteSpace(deduplicationKey);

        return new MerchantNotification
        {
            Id = id,
            StoreId = storeId,
            RecipientUserId = recipientUserId,
            OutboxEventId = outboxEventId,
            EventType = eventType,
            Severity = severity,
            ResourceType = resourceType.Trim(),
            ResourceId = resourceId,
            TitleKey = titleKey.Trim(),
            BodyKey = bodyKey.Trim(),
            DataJson = dataJson,
            DeduplicationKey = deduplicationKey.Trim(),
            CreatedAtUtc = createdAtUtc.ToUniversalTime(),
            IsRead = false,
            ReadAtUtc = null
        };
    }

    public bool MarkAsRead(DateTimeOffset readAtUtc)
    {
        if (IsRead)
        {
            return false;
        }

        IsRead = true;
        ReadAtUtc = readAtUtc.ToUniversalTime();
        return true;
    }
}
