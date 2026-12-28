import { useCallback, useEffect, useState, type ButtonHTMLAttributes } from 'react';
import { Bell, CheckCheck, ChevronLeft, ChevronRight, Inbox, MailOpen } from 'lucide-react';
import type { ApiError } from '@/api/client';
import {
  MerchantNotificationSeverity,
  type MerchantNotificationDto,
} from '@/api/contracts';
import { merchantApi } from '@/api/endpoints';
import PillNav from '@/components/effects/PillNav';
import { ApiErrorBanner } from '@/components/shared/ApiErrorBanner';
import { Badge } from '@/components/ui/badge';
import { Button } from '@/components/ui/button';
import { Card, CardContent } from '@/components/ui/card';
import { useAppPreferences } from '@/lib/app-preferences';
import { isAbortError, toApiError } from '../merchant-labels';
import {
  formatNotificationContent,
  formatRelativeNotificationTime,
} from './notification-labels';
import { MerchantEmptyState } from '../shared/MerchantEmptyState';
import { MerchantKpiCard } from '../shared/MerchantKpiCard';
import { MerchantPageHeader } from '../shared/MerchantPageHeader';

type NotificationReadFilter = 'all' | 'unread' | 'read';

function PillNavTabButton({
  href: _href,
  ...props
}: ButtonHTMLAttributes<HTMLButtonElement> & { href?: string }) {
  void _href;
  return <button type="button" {...props} />;
}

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
        window.dispatchEvent(new CustomEvent('rf:merchant-notifications-updated', { detail: { slug } }));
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
      window.dispatchEvent(new CustomEvent('rf:merchant-notifications-updated', { detail: { slug } }));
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
    <div className="space-y-5">
      <MerchantPageHeader
        eyebrow={isAr ? 'التنبيهات' : 'Inbox'}
        title={isAr ? 'مركز الإشعارات' : 'Notification Center'}
        description={
          isAr
            ? 'تنبيهات الطلبات والتوصيل والتحصيل المسجلة لمتجرك.'
            : 'Persistent operational alerts for orders, delivery attempts, and COD collection.'
        }
        leading={
          <span className="inline-flex size-10 items-center justify-center rounded-xl border border-[var(--merchant-primary)]/30 bg-[var(--merchant-primary-soft)] text-[var(--merchant-primary)]">
            <Bell className="size-5" aria-hidden="true" />
          </span>
        }
        actions={
          <>
            <PillNav
              items={[
                {
                  label: isAr ? 'الكل' : 'All',
                  href: '#all',
                  icon: <Inbox className="size-3.5" aria-hidden="true" />,
                },
                {
                  label: isAr ? 'غير مقروء' : 'Unread',
                  href: '#unread',
                  icon: <Bell className="size-3.5" aria-hidden="true" />,
                },
                {
                  label: isAr ? 'مقروء' : 'Read',
                  href: '#read',
                  icon: <MailOpen className="size-3.5" aria-hidden="true" />,
                },
              ]}
              activeHref={`#${filter}`}
              linkComponent={PillNavTabButton}
              onItemClick={item => {
                const next = (item.href ?? '').replace('#', '') as NotificationReadFilter;
                if (next === 'all' || next === 'unread' || next === 'read') {
                  setFilter(next);
                  setPage(1);
                }
              }}
              theme="light"
              size="sm"
              surface="solid"
              indicator="none"
              highlightColor="var(--merchant-primary)"
              highlightTextColor="var(--merchant-primary-foreground)"
              barColor="var(--merchant-surface-secondary)"
              textColor="var(--merchant-text-secondary)"
              collapse="never"
              intro={false}
              ariaLabel={isAr ? 'تصفية الإشعارات' : 'Filter notifications'}
            />

            <Button
              type="button"
              size="sm"
              variant="outline"
              className="min-h-11 sm:min-h-[2.375rem]"
              disabled={markingAll || unreadCount === 0}
              onClick={() => void handleMarkAllRead()}
            >
              <CheckCheck className="size-4" aria-hidden="true" />
              <span>{isAr ? 'تحديد الكل كمقروء' : 'Mark all as read'}</span>
            </Button>
          </>
        }
      />

      <div className="grid grid-cols-1 gap-3 sm:grid-cols-2">
        <MerchantKpiCard
          label={isAr ? 'إجمالي الإشعارات' : 'Total Alerts'}
          numericValue={totalCount}
          icon={Bell}
          loading={loading && items.length === 0}
        />
        <MerchantKpiCard
          label={isAr ? 'غير مقروءة' : 'Unread Alerts'}
          numericValue={unreadCount}
          icon={Inbox}
          loading={loading && items.length === 0}
        />
      </div>

      <Card>
        <CardContent className="space-y-4 pt-6">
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
                  className={`flex flex-col gap-2.5 rounded-[var(--radius-control)] border p-3.5 transition-colors sm:flex-row sm:items-center sm:justify-between ${
                    item.isRead
                      ? 'border-border bg-card'
                      : 'border-[var(--merchant-primary)]/40 bg-[var(--merchant-primary-soft)]'
                  }`}
                >
                  <div className="min-w-0 space-y-1">
                    <div className="flex flex-wrap items-center gap-2">
                      {!item.isRead && (
                        <span
                          className="size-2 shrink-0 rounded-full bg-[var(--merchant-primary)]"
                          aria-label={isAr ? 'غير مقروء' : 'Unread'}
                        />
                      )}
                      <span className="text-sm font-semibold text-foreground">{title}</span>
                      <Badge variant={badgeVariant} className="text-[11px]">
                        {severityLabel}
                      </Badge>
                    </div>
                    <p className="text-xs text-[var(--merchant-text-secondary)]">{body}</p>
                    <span className="block text-[11px] font-medium text-[var(--merchant-text-muted)] tabular-nums">
                      {formatRelativeNotificationTime(item.createdAtUtc, isAr)}
                    </span>
                  </div>

                  <div className="flex shrink-0 items-center gap-2">
                    <Button
                      type="button"
                      size="sm"
                      variant="outline"
                      className="min-h-11 px-4 sm:min-h-8 sm:px-3"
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
          <div className="flex flex-wrap items-center justify-between gap-2 border-t border-border pt-3 text-xs text-[var(--merchant-text-muted)]">
            <span className="tabular-nums">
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
    </div>
  );
}
