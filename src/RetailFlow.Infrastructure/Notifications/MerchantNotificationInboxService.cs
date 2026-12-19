using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using RetailFlow.Application.Notifications;
using RetailFlow.Domain.Notifications;
using RetailFlow.Infrastructure.Persistence;

namespace RetailFlow.Infrastructure.Notifications;

public sealed class MerchantNotificationInboxService : IMerchantNotificationInboxService
{
    public const int DefaultPageSize = 20;
    public const int MaxPageSize = 50;

    private readonly RetailFlowDbContext _dbContext;

    public MerchantNotificationInboxService(RetailFlowDbContext dbContext)
    {
        _dbContext = dbContext;
    }

    public async Task<PagedMerchantNotificationsResponse> GetInboxAsync(
        Guid storeId,
        Guid recipientUserId,
        bool? unreadOnly,
        int page,
        int pageSize,
        CancellationToken cancellationToken = default)
    {
        var safePage = Math.Max(1, page);
        var safePageSize = Math.Clamp(pageSize <= 0 ? DefaultPageSize : pageSize, 1, MaxPageSize);

        var baseQuery = _dbContext.MerchantNotifications
            .AsNoTracking()
            .Where(n => n.StoreId == storeId && n.RecipientUserId == recipientUserId);

        // Compute unread and read totals in one grouped SQL aggregate. The previous
        // implementation issued two separate COUNT round-trips before loading the page.
        var counts = await baseQuery
            .GroupBy(_ => 1)
            .Select(group => new
            {
                UnreadCount = group.Count(notification => !notification.IsRead),
                ReadCount = group.Count(notification => notification.IsRead)
            })
            .SingleOrDefaultAsync(cancellationToken);

        var unreadCount = counts?.UnreadCount ?? 0;
        var readCount = counts?.ReadCount ?? 0;
        var totalCount = unreadOnly switch
        {
            true => unreadCount,
            false => readCount,
            null => unreadCount + readCount
        };
        var filtered = unreadOnly switch
        {
            true => baseQuery.Where(n => !n.IsRead),
            false => baseQuery.Where(n => n.IsRead),
            null => baseQuery
        };

        var totalPages = totalCount == 0 ? 0 : (int)Math.Ceiling(totalCount / (double)safePageSize);

        var rows = await filtered
            .OrderByDescending(n => n.CreatedAtUtc)
            .ThenByDescending(n => n.Id)
            .Skip((safePage - 1) * safePageSize)
            .Take(safePageSize)
            .ToListAsync(cancellationToken);

        return new PagedMerchantNotificationsResponse(
            rows.Select(Map).ToList(),
            totalCount,
            unreadCount,
            safePage,
            safePageSize,
            totalPages);
    }

    public Task<int> GetUnreadCountAsync(
        Guid storeId,
        Guid recipientUserId,
        CancellationToken cancellationToken = default)
    {
        return _dbContext.MerchantNotifications
            .AsNoTracking()
            .CountAsync(
                n => n.StoreId == storeId && n.RecipientUserId == recipientUserId && !n.IsRead,
                cancellationToken);
    }

    public async Task<MerchantNotificationDto?> MarkAsReadAsync(
        Guid storeId,
        Guid recipientUserId,
        Guid notificationId,
        CancellationToken cancellationToken = default)
    {
        var entity = await _dbContext.MerchantNotifications
            .SingleOrDefaultAsync(
                n => n.StoreId == storeId && n.RecipientUserId == recipientUserId && n.Id == notificationId,
                cancellationToken);

        if (entity is null)
        {
            return null;
        }

        if (entity.MarkAsRead(DateTimeOffset.UtcNow))
        {
            await _dbContext.SaveChangesAsync(cancellationToken);
        }

        return Map(entity);
    }

    public async Task<int> MarkAllAsReadAsync(
        Guid storeId,
        Guid recipientUserId,
        CancellationToken cancellationToken = default)
    {
        var now = DateTimeOffset.UtcNow;
        if (_dbContext.Database.IsRelational())
        {
            return await _dbContext.MerchantNotifications
                .Where(n => n.StoreId == storeId && n.RecipientUserId == recipientUserId && !n.IsRead)
                .ExecuteUpdateAsync(s => s
                    .SetProperty(n => n.IsRead, true)
                    .SetProperty(n => n.ReadAtUtc, now),
                    cancellationToken);
        }

        var unread = await _dbContext.MerchantNotifications
            .Where(n => n.StoreId == storeId && n.RecipientUserId == recipientUserId && !n.IsRead)
            .ToListAsync(cancellationToken);
        foreach (var item in unread)
        {
            item.MarkAsRead(now);
        }

        if (unread.Count > 0)
        {
            await _dbContext.SaveChangesAsync(cancellationToken);
        }

        return unread.Count;
    }

    private static MerchantNotificationDto Map(MerchantNotification entity)
    {
        IReadOnlyDictionary<string, string> data;
        try
        {
            data = JsonSerializer.Deserialize<Dictionary<string, string>>(entity.DataJson)
                   ?? new Dictionary<string, string>();
        }
        catch (JsonException)
        {
            data = new Dictionary<string, string>();
        }

        return new MerchantNotificationDto(
            entity.Id,
            entity.EventType,
            entity.Severity,
            entity.ResourceType,
            entity.ResourceId,
            entity.TitleKey,
            entity.BodyKey,
            data,
            entity.CreatedAtUtc,
            entity.ReadAtUtc,
            entity.IsRead);
    }
}
