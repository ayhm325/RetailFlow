using System.Data;
using System.Globalization;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text;

using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

using RetailFlow.Application.Common;
using RetailFlow.Application.Catalog;
using RetailFlow.Application.Orders;
using RetailFlow.Domain.Inventory;
using RetailFlow.Domain.Orders;
using RetailFlow.Infrastructure.Inventory;
using RetailFlow.Infrastructure.Persistence;

namespace RetailFlow.Infrastructure.Orders;

public sealed partial class OrderService
{
    internal static OrderDto Map(
        Order order,
        string? customerDisplayName = null,
        IReadOnlyDictionary<Guid, string>? actorDisplayNames = null) =>
        new(
            order.Id,
            order.StoreId,
            order.CustomerId,
            order.OrderNumber,
            order.FulfillmentMode,
            order.OrderStatus,
            order.FulfillmentStatus,
            order.PaymentStatus,
            order.CurrencyCode,
            order.Subtotal,
            order.DeliveryFee,
            order.Total,
            order.DeliveryZoneId,
            order.DeliveryZoneName,
            order.DeliveryAddress,
            order.CancellationReason,
            order.CreatedAtUtc,
            order.ReservationExpiresAtUtc,
            order.Items.Select(i => new OrderItemDto(
                i.ProductId,
                i.ProductName,
                i.Sku,
                i.UnitPrice,
                i.Quantity,
                i.LineTotal,
                i.ReservationStatus,
                i.Id,
                i.VariantId,
                i.VariantSummary)).ToList(),
            order.ReservationSummary,
            EncodeVersion(order.RowVersion),
            order.FulfillmentAttempts
                .OrderBy(a => a.PreparedAtUtc)
                .Select(a => new FulfillmentAttemptDto(
                    a.Id,
                    a.AttemptNumber,
                    a.Status,
                    a.IsActive,
                    a.PreparedAtUtc,
                    a.DispatchedAtUtc,
                    a.DeliveredAtUtc,
                    a.FailedAtUtc,
                    a.CancelledAtUtc,
                    a.FailureReasonCode,
                    a.FailureCategory,
                    a.FailureNote,
                    a.ResolvedAtUtc,
                    a.ResolvedByUserId,
                    a.ResolutionNote,
                    a.Items.Select(ai => new FulfillmentAttemptItemDto(
                        ai.Id,
                        ai.OrderItemId,
                        ai.ProductId,
                        ai.Quantity,
                        ai.ReturnDisposition,
                        ai.ReturnedAtUtc,
                        ai.ResolvedAtUtc,
                        ai.ResolvedByUserId,
                        ai.ResolutionNote)).ToList()))
                .ToList(),
            order.CustomerPhone,
            customerDisplayName,
            order.History.Count == 0
                ? null
                : MapHistory(
                    order.History.OrderBy(h => h.OccurredAtUtc).ThenBy(h => h.Id).Take(200),
                    actorDisplayNames));

    private static IReadOnlyList<OrderStatusHistoryDto> MapHistory(
        IEnumerable<OrderStatusHistory> entries,
        IReadOnlyDictionary<Guid, string>? actorDisplayNames) =>
        entries.Select(h =>
        {
            string? actorName = null;
            if (h.ActorUserId.HasValue && actorDisplayNames is not null)
            {
                actorDisplayNames.TryGetValue(h.ActorUserId.Value, out actorName);
            }

            return new OrderStatusHistoryDto(
                h.Id,
                h.ActorRole,
                actorName,
                h.FromOrderStatus,
                h.ToOrderStatus,
                h.FromFulfillmentStatus,
                h.ToFulfillmentStatus,
                h.Note,
                h.OccurredAtUtc);
        }).ToList();
}
