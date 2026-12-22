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
    public async Task<PublicOrderTrackingDto?> TrackPublicOrderAsync(
        Guid storeId,
        string orderNumber,
        string phoneNumber,
        CancellationToken cancellationToken)
    {
        if (storeId == Guid.Empty || string.IsNullOrWhiteSpace(orderNumber) || string.IsNullOrWhiteSpace(phoneNumber))
        {
            return null;
        }

        var normalizedOrderNumber = orderNumber.Trim();
        var suppliedPhone = NormalizePhoneForVerification(phoneNumber);
        if (suppliedPhone.Length < 7 || suppliedPhone.Length > 15)
        {
            return null;
        }

        var order = await _dbContext.Orders
            .AsNoTracking()
            .Where(item => item.StoreId == storeId && item.OrderNumber == normalizedOrderNumber)
            .Include(item => item.History)
            .Include(item => item.FulfillmentAttempts)
            .AsSplitQuery()
            .SingleOrDefaultAsync(cancellationToken);

        if (order is null)
        {
            return null;
        }

        var expectedPhone = NormalizePhoneForVerification(order.CustomerPhone);
        var suppliedBytes = Encoding.UTF8.GetBytes(suppliedPhone);
        var expectedBytes = Encoding.UTF8.GetBytes(expectedPhone);
        if (expectedBytes.Length == 0 || !CryptographicOperations.FixedTimeEquals(suppliedBytes, expectedBytes))
        {
            return null;
        }

        return new PublicOrderTrackingDto(
            order.OrderNumber,
            order.FulfillmentMode,
            order.OrderStatus,
            order.FulfillmentStatus,
            order.PaymentStatus,
            order.CurrencyCode,
            order.Total,
            order.CreatedAtUtc,
            order.History
                .OrderBy(history => history.OccurredAtUtc)
                .Select(history => new PublicOrderTrackingHistoryDto(
                    history.FromOrderStatus,
                    history.ToOrderStatus,
                    history.FromFulfillmentStatus,
                    history.ToFulfillmentStatus,
                    history.OccurredAtUtc))
                .ToArray(),
            order.FulfillmentAttempts
                .OrderBy(attempt => attempt.PreparedAtUtc)
                .Select(attempt => new PublicFulfillmentAttemptTrackingDto(
                    attempt.AttemptNumber,
                    attempt.Status,
                    attempt.PreparedAtUtc,
                    attempt.DispatchedAtUtc,
                    attempt.DeliveredAtUtc,
                    attempt.FailedAtUtc))
                .ToArray());
    }

    private static string NormalizePhoneForVerification(string? value)
    {
        if (string.IsNullOrWhiteSpace(value)) return string.Empty;
        var normalizedDigits = new StringBuilder(value.Length);
        foreach (var character in value)
        {
            var digit = CharUnicodeInfo.GetDecimalDigitValue(character);
            if (digit >= 0) normalizedDigits.Append((char)('0' + digit));
        }
        var digits = normalizedDigits.ToString();
        if (digits.StartsWith("00", StringComparison.Ordinal)) digits = digits[2..];
        if (digits.StartsWith("0", StringComparison.Ordinal) && digits.Length == 10) return $"962{digits[1..]}";
        if (digits.StartsWith("7", StringComparison.Ordinal) && digits.Length == 9) return $"962{digits}";
        return digits;
    }

    public async Task<PagedOrdersResponse> GetCustomerOrdersAsync(
        Guid storeId,
        Guid customerId,
        int page = 1,
        int pageSize = 20,
        CancellationToken cancellationToken = default)
    {
        var baseQuery = _dbContext.Orders
            .AsNoTracking()
            .Where(o => o.StoreId == storeId && o.CustomerId == customerId);

        return await ExecutePagedOrderQueryAsync(baseQuery, page, pageSize, cancellationToken);
    }

    public async Task<OrderDto?> GetCustomerOrderByIdAsync(
        Guid storeId,
        Guid customerId,
        Guid orderId,
        CancellationToken cancellationToken)
    {
        var order = await _dbContext.Orders
            .AsNoTracking()
            .Include(o => o.Items)
            .SingleOrDefaultAsync(o => o.StoreId == storeId && o.CustomerId == customerId && o.Id == orderId, cancellationToken);

        return order is null ? null : Map(order);
    }

    public async Task<PagedOrdersResponse> GetMerchantOrdersAsync(
        Guid storeId,
        int page = 1,
        int pageSize = 20,
        CancellationToken cancellationToken = default)
        => await GetMerchantOrdersAsync(storeId, new MerchantOrderFilter(), page, pageSize, cancellationToken);

    public async Task<PagedOrdersResponse> GetMerchantOrdersAsync(
        Guid storeId,
        MerchantOrderFilter filter,
        int page = 1,
        int pageSize = 20,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(filter);

        var baseQuery = _dbContext.Orders
            .AsNoTracking()
            .Where(o => o.StoreId == storeId);

        if (filter.OrderStatus.HasValue)
        {
            baseQuery = baseQuery.Where(o => o.OrderStatus == filter.OrderStatus.Value);
        }

        if (filter.FulfillmentStatus.HasValue)
        {
            baseQuery = baseQuery.Where(o => o.FulfillmentStatus == filter.FulfillmentStatus.Value);
        }

        if (filter.PaymentStatus.HasValue)
        {
            baseQuery = baseQuery.Where(o => o.PaymentStatus == filter.PaymentStatus.Value);
        }

        if (filter.FulfillmentMode.HasValue)
        {
            baseQuery = baseQuery.Where(o => o.FulfillmentMode == filter.FulfillmentMode.Value);
        }

        if (filter.CustomerId.HasValue)
        {
            baseQuery = baseQuery.Where(o => o.CustomerId == filter.CustomerId.Value);
        }

        if (filter.FromUtc.HasValue)
        {
            baseQuery = baseQuery.Where(o => o.CreatedAtUtc >= filter.FromUtc.Value);
        }

        if (filter.ToUtc.HasValue)
        {
            baseQuery = baseQuery.Where(o => o.CreatedAtUtc < filter.ToUtc.Value);
        }

        if (filter.HasPendingDisposition == true)
        {
            baseQuery = baseQuery.Where(o => o.FulfillmentAttempts.Any(a =>
                (a.Status == FulfillmentAttemptStatus.Failed || a.Status == FulfillmentAttemptStatus.Cancelled) &&
                a.Items.Any(i => i.ReturnDisposition == ReturnDisposition.Pending)));
        }
        else if (filter.HasPendingDisposition == false)
        {
            baseQuery = baseQuery.Where(o => !o.FulfillmentAttempts.Any(a =>
                (a.Status == FulfillmentAttemptStatus.Failed || a.Status == FulfillmentAttemptStatus.Cancelled) &&
                a.Items.Any(i => i.ReturnDisposition == ReturnDisposition.Pending)));
        }

        if (!string.IsNullOrWhiteSpace(filter.Query))
        {
            var trimmed = filter.Query.Trim();
            if (trimmed.Length > 64)
            {
                trimmed = trimmed[..64];
            }

            baseQuery = baseQuery.Where(o =>
                o.OrderNumber.Contains(trimmed)
                || (o.CustomerPhone != null && o.CustomerPhone.Contains(trimmed)));
        }

        return await ExecutePagedOrderQueryAsync(
            baseQuery,
            page,
            pageSize,
            cancellationToken,
            filter.SortBy,
            filter.SortDirection);
    }

    public async Task<OrderDto?> GetMerchantOrderByIdAsync(
        Guid storeId,
        Guid orderId,
        CancellationToken cancellationToken)
    {
        var order = await _dbContext.Orders
            .AsNoTracking()
            .Include(o => o.Items)
            .Include(o => o.History)
            .Include(o => o.FulfillmentAttempts)
            .ThenInclude(a => a.Items)
            .AsSplitQuery()
            .SingleOrDefaultAsync(o => o.StoreId == storeId && o.Id == orderId, cancellationToken);

        if (order is null)
        {
            return null;
        }

        var userIds = order.History
            .Where(h => h.ActorUserId.HasValue)
            .Select(h => h.ActorUserId!.Value)
            .Append(order.CustomerId)
            .Distinct()
            .ToList();

        var userNames = await _dbContext.Users
            .AsNoTracking()
            .Where(u => u.StoreId == storeId && userIds.Contains(u.Id))
            .Select(u => new { u.Id, u.DisplayName })
            .ToDictionaryAsync(u => u.Id, u => u.DisplayName, cancellationToken);

        userNames.TryGetValue(order.CustomerId, out var customerDisplayName);
        return Map(order, customerDisplayName, userNames);
    }

    public async Task<IReadOnlyList<OrderStatusHistoryDto>?> GetMerchantOrderHistoryAsync(
        Guid storeId,
        Guid orderId,
        int maxCount = 200,
        CancellationToken cancellationToken = default)
    {
        var exists = await _dbContext.Orders
            .AsNoTracking()
            .AnyAsync(o => o.StoreId == storeId && o.Id == orderId, cancellationToken);
        if (!exists)
        {
            return null;
        }

        var safeLimit = Math.Clamp(maxCount, 1, 200);
        var entries = await _dbContext.Set<OrderStatusHistory>()
            .AsNoTracking()
            .Where(h => h.StoreId == storeId && h.OrderId == orderId)
            .OrderBy(h => h.OccurredAtUtc)
            .ThenBy(h => h.Id)
            .Take(safeLimit)
            .ToListAsync(cancellationToken);

        var actorIds = entries
            .Where(h => h.ActorUserId.HasValue)
            .Select(h => h.ActorUserId!.Value)
            .Distinct()
            .ToList();

        var actorNames = actorIds.Count == 0
            ? new Dictionary<Guid, string>()
            : await _dbContext.Users
                .AsNoTracking()
                .Where(u => u.StoreId == storeId && actorIds.Contains(u.Id))
                .Select(u => new { u.Id, u.DisplayName })
                .ToDictionaryAsync(u => u.Id, u => u.DisplayName, cancellationToken);

        return MapHistory(entries, actorNames);
    }

    private static async Task<PagedOrdersResponse> ExecutePagedOrderQueryAsync(
        IQueryable<Order> baseQuery,
        int page,
        int pageSize,
        CancellationToken cancellationToken,
        MerchantOrderSortField sortBy = MerchantOrderSortField.CreatedAt,
        MerchantOrderSortDirection sortDirection = MerchantOrderSortDirection.Desc)
    {
        var normalizedPage = Math.Max(1, page);
        var normalizedPageSize = Math.Clamp(pageSize, 1, MaxPageSize);

        var totalCount = await baseQuery.CountAsync(cancellationToken);
        var totalPages = totalCount == 0 ? 0 : (int)Math.Ceiling(totalCount / (double)normalizedPageSize);

        var skipLong = (long)(normalizedPage - 1) * normalizedPageSize;
        if (skipLong > int.MaxValue || skipLong >= totalCount)
        {
            return new PagedOrdersResponse(
                normalizedPage,
                normalizedPageSize,
                totalCount,
                totalPages,
                Array.Empty<OrderDto>());
        }

        var isDescending = sortDirection == MerchantOrderSortDirection.Desc;
        var includedQuery = baseQuery.Include(o => o.Items);
        IOrderedQueryable<Order> orderedQuery = sortBy switch
        {
            MerchantOrderSortField.OrderNumber => isDescending
                ? includedQuery.OrderByDescending(o => o.OrderNumber).ThenByDescending(o => o.Id)
                : includedQuery.OrderBy(o => o.OrderNumber).ThenBy(o => o.Id),
            MerchantOrderSortField.Total => isDescending
                ? includedQuery.OrderByDescending(o => o.Total).ThenByDescending(o => o.Id)
                : includedQuery.OrderBy(o => o.Total).ThenBy(o => o.Id),
            MerchantOrderSortField.OrderStatus => isDescending
                ? includedQuery.OrderByDescending(o => o.OrderStatus).ThenByDescending(o => o.CreatedAtUtc).ThenByDescending(o => o.Id)
                : includedQuery.OrderBy(o => o.OrderStatus).ThenByDescending(o => o.CreatedAtUtc).ThenBy(o => o.Id),
            MerchantOrderSortField.FulfillmentStatus => isDescending
                ? includedQuery.OrderByDescending(o => o.FulfillmentStatus).ThenByDescending(o => o.CreatedAtUtc).ThenByDescending(o => o.Id)
                : includedQuery.OrderBy(o => o.FulfillmentStatus).ThenByDescending(o => o.CreatedAtUtc).ThenBy(o => o.Id),
            MerchantOrderSortField.PaymentStatus => isDescending
                ? includedQuery.OrderByDescending(o => o.PaymentStatus).ThenByDescending(o => o.CreatedAtUtc).ThenByDescending(o => o.Id)
                : includedQuery.OrderBy(o => o.PaymentStatus).ThenByDescending(o => o.CreatedAtUtc).ThenBy(o => o.Id),
            _ => isDescending
                ? includedQuery.OrderByDescending(o => o.CreatedAtUtc).ThenByDescending(o => o.Id)
                : includedQuery.OrderBy(o => o.CreatedAtUtc).ThenBy(o => o.Id)
        };

        var orders = await orderedQuery
            .Skip((int)skipLong)
            .Take(normalizedPageSize)
            .ToListAsync(cancellationToken);

        return new PagedOrdersResponse(
            normalizedPage,
            normalizedPageSize,
            totalCount,
            totalPages,
            orders.Select(o => Map(o)).ToList());
    }
}
