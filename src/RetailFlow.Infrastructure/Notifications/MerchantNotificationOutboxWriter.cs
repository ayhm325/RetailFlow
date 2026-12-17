using System.Globalization;
using System.Text.Json;
using RetailFlow.Application.Notifications;
using RetailFlow.Domain.Notifications;
using RetailFlow.Infrastructure.Persistence;

namespace RetailFlow.Infrastructure.Notifications;

public sealed class MerchantNotificationOutboxWriter : IMerchantNotificationOutboxWriter
{
    private readonly RetailFlowDbContext _dbContext;

    public MerchantNotificationOutboxWriter(RetailFlowDbContext dbContext)
    {
        _dbContext = dbContext;
    }

    public void EnqueueOrderPlaced(
        Guid storeId,
        Guid orderId,
        string orderNumber,
        decimal total,
        string currencyCode,
        DateTimeOffset occurredAtUtc)
    {
        var payload = new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["orderNumber"] = orderNumber,
            ["total"] = total.ToString("0.###", CultureInfo.InvariantCulture),
            ["currencyCode"] = currencyCode
        };

        Stage(
            storeId,
            MerchantNotificationEventType.NewOrderPlaced,
            "Order",
            orderId,
            payload,
            $"order:{orderId:N}:placed",
            occurredAtUtc);
    }

    public void EnqueueOrderCancelledByCustomer(
        Guid storeId,
        Guid orderId,
        string orderNumber,
        DateTimeOffset occurredAtUtc)
    {
        var payload = new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["orderNumber"] = orderNumber
        };

        Stage(
            storeId,
            MerchantNotificationEventType.OrderCancelledByCustomer,
            "Order",
            orderId,
            payload,
            $"order:{orderId:N}:customer-cancelled",
            occurredAtUtc);
    }

    public void EnqueueDeliveryFailed(
        Guid storeId,
        Guid orderId,
        string orderNumber,
        string? failureReasonCode,
        bool hasPendingDisposition,
        DateTimeOffset occurredAtUtc)
    {
        var payload = new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["orderNumber"] = orderNumber,
            ["failureReasonCode"] = string.IsNullOrWhiteSpace(failureReasonCode) ? "Unspecified" : failureReasonCode.Trim(),
            ["hasPendingDisposition"] = hasPendingDisposition ? "true" : "false"
        };

        // Include timestamp ticks so multiple failed delivery attempts for an order each notify once cleanly.
        Stage(
            storeId,
            MerchantNotificationEventType.DeliveryFailed,
            "Order",
            orderId,
            payload,
            $"order:{orderId:N}:delivery-failed:{occurredAtUtc.UtcTicks}",
            occurredAtUtc);
    }

    public void EnqueueCodPaymentCollected(
        Guid storeId,
        Guid orderId,
        string orderNumber,
        decimal total,
        string currencyCode,
        DateTimeOffset occurredAtUtc)
    {
        var payload = new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["orderNumber"] = orderNumber,
            ["total"] = total.ToString("0.###", CultureInfo.InvariantCulture),
            ["currencyCode"] = currencyCode
        };

        Stage(
            storeId,
            MerchantNotificationEventType.CodPaymentCollected,
            "Order",
            orderId,
            payload,
            $"order:{orderId:N}:cod-collected",
            occurredAtUtc);
    }

    public void EnqueueOrderReservationExpired(
        Guid storeId,
        Guid orderId,
        string orderNumber,
        DateTimeOffset occurredAtUtc)
    {
        var payload = new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["orderNumber"] = orderNumber
        };

        Stage(
            storeId,
            MerchantNotificationEventType.OrderReservationExpired,
            "Order",
            orderId,
            payload,
            $"order:{orderId:N}:reservation-expired",
            occurredAtUtc);
    }

    private void Stage(
        Guid storeId,
        MerchantNotificationEventType eventType,
        string aggregateType,
        Guid aggregateId,
        IReadOnlyDictionary<string, string> payload,
        string deduplicationKey,
        DateTimeOffset occurredAtUtc)
    {
        var alreadyTracked = _dbContext.ChangeTracker
            .Entries<MerchantNotificationOutboxMessage>()
            .Any(e => e.Entity.StoreId == storeId && e.Entity.DeduplicationKey == deduplicationKey);

        if (alreadyTracked)
        {
            return;
        }

        var message = MerchantNotificationOutboxMessage.CreatePending(
            Guid.NewGuid(),
            storeId,
            eventType,
            aggregateType,
            aggregateId,
            JsonSerializer.Serialize(payload),
            deduplicationKey,
            occurredAtUtc);

        _dbContext.MerchantNotificationOutboxMessages.Add(message);
    }
}
