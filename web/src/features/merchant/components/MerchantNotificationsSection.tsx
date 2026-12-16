import { useCallback, useEffect, useState } from 'react';
import { Bell, CheckCheck, ChevronLeft, ChevronRight, Inbox } from 'lucide-react';
import type { ApiError } from '@/api/client';
import {
  MerchantNotificationSeverity,
  type MerchantNotificationDto,
} from '@/api/contracts';
import { merchantApi } from '@/api/endpoints';
import { ApiErrorBanner } from '@/components/shared/ApiErrorBanner';
import { Badge } from '@/components/ui/badge';
import { Button } from '@/components/ui/button';
import { Card, CardContent, CardDescription, CardHeader, CardTitle } from '@/components/ui/card';
import { useAppPreferences } from '@/lib/app-preferences';
import { isAbortError, toApiError } from './merchant-labels';
import {
  formatNotificationContent,
  formatRelativeNotificationTime,
} from './notifications/notification-labels';
import { MerchantEmptyState } from './shared/MerchantEmptyState';

type NotificationReadFilter = 'all' | 'unread' | 'read';

interface MerchantNotificationsSectionProps {
  slug: string;
  onNavigate: (to: string) => void;
}

export function MerchantNotificationsSection({ slug, onNavigate }: MerchantNotificationsSectionProps) {
  const { isAr } = useAppPreferences();
  const [filter, setFilter] = useState<NotificationReadFilter>('all');
  const [page, setPage] = useState(1);
  const [items, setItems] = useState<MerchantNotificationDto[]>([]);
  const [totalCount, setTotalCount] = useState(0);
  const [unreadCount, setUnreadCount] = useState(0);
  const [totalPages, setTotalPages] = useState(0);
  const [loading, setLoading] = useState(true);
  const [error, setError] = useState<ApiError | null>(null);
  const [markingAll, setMarkingAll] = useState(false);

  const loadNotifications = useCallback(
    async (signal?: AbortSignal) => {
      setLoading(true);
      setError(null);
      try {
        const unreadOnly = filter === 'unread' ? true : filter === 'read' ? false : undefined;
        const res = await merchantApi.getNotifications(
          slug,
          { unreadOnly, page, pageSize: 20 },
          signal
        );
        if (signal?.aborted) return;
        setItems(Array.isArray(res.items) ? res.items : []);
        setTotalCount(res.totalCount ?? 0);
        setUnreadCount(res.unreadCount ?? 0);
        setTotalPages(res.totalPages ?? 0);
      } catch (err) {
        if (signal?.aborted || isAbortError(err)) return;
        setError(toApiError(err, 'Failed to load notification history'));
      } finally {
        if (!signal?.aborted) setLoading(false);
      }
    },
    [slug, filter, page]
  );

  useEffect(() => {
    const controller = new AbortController();
    void Promise.resolve().then(() => {
      if (!controller.signal.aborted) {
        return loadNotifications(controller.signal);
      }
      return undefined;
    });
    return () => controller.abort();
  }, [loadNotifications]);

  const handleMarkAsRead = async (notification: MerchantNotificationDto) => {
    if (!notification.isRead) {
      try {
        const updated = await merchantApi.markNotificationRead(slug, notification.id);
        setItems(prev => prev.map(n => (n.id === notification.id ? updated : n)));
        setUnreadCount(prev => Math.max(0, prev - 1));
      } catch {
        // Still allow navigation even if background mark-read fails transiently.
      }
    }
    const { href } = formatNotificationContent(notification, slug, isAr);
    onNavigate(href);
  };

  const handleMarkAllRead = async () => {
    setMarkingAll(true);
    try {
      await merchantApi.markAllNotificationsRead(slug);
      const nowIso = new Date().toISOString();
      setUnreadCount(0);
      if (filter === 'unread') {
        setItems([]);
        setTotalCount(0);
        setTotalPages(0);
      } else {
        setItems(prev =>
          prev.map(item => (item.isRead ? item : { ...item, isRead: true, readAtUtc: nowIso }))
        );
      }
    } catch (err) {
      setError(toApiError(err, 'Failed to mark all notifications as read'));
    } finally {
      setMarkingAll(false);
    }
  };

  return (
    <Card>
      <CardHeader className="flex flex-col gap-3 sm:flex-row sm:items-center sm:justify-between">
        <div>
          <CardTitle className="flex items-center gap-2 text-lg">
            <Bell className="size-5 text-primary" aria-hidden="true" />
            <span>{isAr ? 'مركز الإشعارات' : 'Notification Center'}</span>
            {unreadCount > 0 && (
              <Badge variant="default">
                {isAr ? `${unreadCount} غير مقروء` : `${unreadCount} unread`}
              </Badge>
            )}
          </CardTitle>
          <CardDescription>
            {isAr
              ? 'تنبيهات الطلبات والتوصيل والتحصيل المسجلة لمتجرك.'
              : 'Persistent operational alerts for orders, delivery attempts, and COD collection.'}
          </CardDescription>
        </div>

        <div className="flex flex-wrap items-center gap-2">
          <div className="inline-flex rounded-[var(--radius-control)] border border-border bg-well/40 p-0.5">
            {(['all', 'unread', 'read'] as const).map(tab => (
              <Button
                key={tab}
                type="button"
                size="sm"
                variant={filter === tab ? 'default' : 'ghost'}
                className="h-7 px-2.5 text-xs"
                onClick={() => {
                  setFilter(tab);
                  setPage(1);
                }}
              >
                {tab === 'all'
                  ? isAr
                    ? 'الكل'
                    : 'All'
                  : tab === 'unread'
                    ? isAr
                      ? 'غير مقروء'
                      : 'Unread'
                    : isAr
                      ? 'مقروء'
                      : 'Read'}
              </Button>
            ))}
          </div>

          <Button
            type="button"
            size="sm"
            variant="outline"
            disabled={markingAll || unreadCount === 0}
            onClick={() => void handleMarkAllRead()}
          >
            <CheckCheck className="size-4" aria-hidden="true" />
            <span>{isAr ? 'تحديد الكل كمقروء' : 'Mark all as read'}</span>
          </Button>
        </div>
      </CardHeader>

      <CardContent className="space-y-4">
        {error && (
          <div className="space-y-2">
            <ApiErrorBanner error={error} />
            <Button type="button" size="sm" variant="outline" onClick={() => void loadNotifications()}>
              {isAr ? 'إعادة المحاولة' : 'Retry'}
            </Button>
          </div>
        )}

        {loading ? (
          <div className="py-8 text-center text-sm text-muted-foreground" role="status">
            {isAr ? 'جاري تحميل الإشعارات...' : 'Loading notifications...'}
          </div>
        ) : items.length === 0 ? (
          <MerchantEmptyState
            icon={Inbox}
            title={isAr ? 'لا توجد إشعارات' : 'No notifications found'}
            description={
              filter === 'unread'
                ? isAr
                  ? 'لا توجد إشعارات غير مقروءة حالياً.'
                  : 'You have no unread notifications.'
                : isAr
                  ? 'ستظهر هنا أحداث الطلبات والتوصيل الجديدة عند حدوثها.'
                  : 'New order, delivery, and COD notifications will appear here.'
            }
          />
        ) : (
          <ul className="space-y-2">
            {items.map(item => {
              const { title, body, severityLabel } = formatNotificationContent(item, slug, isAr);
              const badgeVariant =
                item.severity === MerchantNotificationSeverity.Critical
                  ? 'destructive'
                  : item.severity === MerchantNotificationSeverity.Warning
                    ? 'secondary'
                    : 'outline';

              return (
                <li
                  key={item.id}
                  className={`flex flex-col gap-2 rounded-[var(--radius-control)] border p-3 sm:flex-row sm:items-center sm:justify-between ${
                    item.isRead
                      ? 'border-border bg-card/60'
                      : 'border-primary/35 bg-primary/5'
                  }`}
                >
                  <div className="min-w-0 space-y-1">
                    <div className="flex flex-wrap items-center gap-2">
                      {!item.isRead && (
                        <span
                          className="size-2 shrink-0 rounded-full bg-primary"
                          aria-label={isAr ? 'غير مقروء' : 'Unread'}
                        />
                      )}
                      <span className="text-sm font-semibold text-foreground">{title}</span>
                      <Badge variant={badgeVariant} className="text-[11px]">
                        {severityLabel}
                      </Badge>
                    </div>
                    <p className="text-xs text-muted-foreground">{body}</p>
                    <span className="block text-[11px] text-muted-foreground">
                      {formatRelativeNotificationTime(item.createdAtUtc, isAr)}
                    </span>
                  </div>

                  <div className="flex shrink-0 items-center gap-2">
                    <Button
                      type="button"
                      size="sm"
                      variant="outline"
                      onClick={() => void handleMarkAsRead(item)}
                    >
                      {isAr ? 'فتح' : 'Open'}
                    </Button>
                  </div>
                </li>
              );
            })}
          </ul>
        )}

        {totalPages > 1 && (
          <div className="flex items-center justify-between border-t border-border pt-3 text-xs text-muted-foreground">
            <span>
              {isAr
                ? `صفحة ${page} من ${totalPages} (${totalCount})`
                : `Page ${page} of ${totalPages} (${totalCount})`}
            </span>
            <div className="flex items-center gap-1.5">
              <Button
                type="button"
                size="sm"
                variant="outline"
                disabled={page <= 1}
                onClick={() => setPage(p => Math.max(1, p - 1))}
              >
                <ChevronLeft className="size-4 rtl:rotate-180" aria-hidden="true" />
                <span>{isAr ? 'السابق' : 'Previous'}</span>
              </Button>
              <Button
                type="button"
                size="sm"
                variant="outline"
                disabled={page >= totalPages}
                onClick={() => setPage(p => Math.min(totalPages, p + 1))}
              >
                <span>{isAr ? 'التالي' : 'Next'}</span>
                <ChevronRight className="size-4 rtl:rotate-180" aria-hidden="true" />
              </Button>
            </div>
          </div>
        )}
      </CardContent>
    </Card>
  );
}
