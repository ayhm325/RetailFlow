using RetailFlow.Domain.Notifications;

namespace RetailFlow.Application.Notifications;

public sealed record MerchantNotificationDto(
    Guid Id,
    MerchantNotificationEventType EventType,
    MerchantNotificationSeverity Severity,
    string ResourceType,
    Guid ResourceId,
    string TitleKey,
    string BodyKey,
    IReadOnlyDictionary<string, string> Data,
    DateTimeOffset CreatedAtUtc,
    DateTimeOffset? ReadAtUtc,
    bool IsRead);

public sealed record PagedMerchantNotificationsResponse(
    IReadOnlyList<MerchantNotificationDto> Items,
    int TotalCount,
    int UnreadCount,
    int Page,
    int PageSize,
    int TotalPages);

public sealed record MerchantNotificationUnreadCountDto(int UnreadCount);

public sealed class MerchantNotificationOutboxOptions
{
    public const string SectionName = "NotificationOutbox";

    public int PollingIntervalSeconds { get; set; } = 5;
    public int BatchSize { get; set; } = 20;
    public int LeaseSeconds { get; set; } = 60;
    public int MaxAttempts { get; set; } = 5;
    public int RetentionDays { get; set; } = 30;
}

public interface IMerchantNotificationOutboxWriter
{
    void EnqueueOrderPlaced(
        Guid storeId,
        Guid orderId,
        string orderNumber,
        decimal total,
        string currencyCode,
        DateTimeOffset occurredAtUtc);

    void EnqueueOrderCancelledByCustomer(
        Guid storeId,
        Guid orderId,
        string orderNumber,
        DateTimeOffset occurredAtUtc);

    void EnqueueDeliveryFailed(
        Guid storeId,
        Guid orderId,
        string orderNumber,
        string? failureReasonCode,
        bool hasPendingDisposition,
        DateTimeOffset occurredAtUtc);

    void EnqueueCodPaymentCollected(
        Guid storeId,
        Guid orderId,
        string orderNumber,
        decimal total,
        string currencyCode,
        DateTimeOffset occurredAtUtc);

    void EnqueueOrderReservationExpired(
        Guid storeId,
        Guid orderId,
        string orderNumber,
        DateTimeOffset occurredAtUtc);
}

public interface IMerchantNotificationInboxService
{
    Task<PagedMerchantNotificationsResponse> GetInboxAsync(
        Guid storeId,
        Guid recipientUserId,
        bool? unreadOnly,
        int page,
        int pageSize,
        CancellationToken cancellationToken = default);

    Task<int> GetUnreadCountAsync(
        Guid storeId,
        Guid recipientUserId,
        CancellationToken cancellationToken = default);

    Task<MerchantNotificationDto?> MarkAsReadAsync(
        Guid storeId,
        Guid recipientUserId,
        Guid notificationId,
        CancellationToken cancellationToken = default);

    Task<int> MarkAllAsReadAsync(
        Guid storeId,
        Guid recipientUserId,
        CancellationToken cancellationToken = default);
}
