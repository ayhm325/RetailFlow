import { useEffect, useId, useRef, useState } from 'react';
import { Bell, CheckCheck, ChevronRight, Inbox } from 'lucide-react';
import { Button } from '@/components/ui/button';
import { useAppPreferences } from '@/lib/app-preferences';
import { useMerchantNotifications } from '../../hooks/useMerchantNotifications';
import {
  formatNotificationContent,
  formatRelativeNotificationTime,
} from './notification-labels';

interface MerchantNotificationBellProps {
  slug: string;
  onNavigate: (to: string) => void;
}

export function MerchantNotificationBell({ slug, onNavigate }: MerchantNotificationBellProps) {
  const { isAr } = useAppPreferences();
  const [open, setOpen] = useState(false);
  const containerRef = useRef<HTMLDivElement | null>(null);
  const triggerRef = useRef<HTMLButtonElement | null>(null);
  const panelId = useId();

  const {
    unreadCount,
    previewItems,
    loadingPreview,
    previewError,
    loadPreview,
    markAsRead,
    markAllAsRead,
  } = useMerchantNotifications({ slug });

  useEffect(() => {
    if (!open) return;

    const handleKeyDown = (e: KeyboardEvent) => {
      if (e.key === 'Escape') {
        setOpen(false);
        triggerRef.current?.focus();
      }
    };
    const handlePointerDown = (e: MouseEvent) => {
      if (containerRef.current && !containerRef.current.contains(e.target as Node)) {
        setOpen(false);
      }
    };

    document.addEventListener('keydown', handleKeyDown);
    document.addEventListener('mousedown', handlePointerDown);
    return () => {
      document.removeEventListener('keydown', handleKeyDown);
      document.removeEventListener('mousedown', handlePointerDown);
    };
  }, [open]);

  const toggleOpen = () => {
    const next = !open;
    setOpen(next);
    if (next) {
      void loadPreview();
    }
  };

  const badgeText = unreadCount > 99 ? '99+' : String(unreadCount);

  return (
    <div ref={containerRef} className="relative inline-flex items-center">
      <Button
        ref={triggerRef}
        type="button"
        variant="outline"
        size="sm"
        data-testid="merchant-notification-bell-trigger"
        className="relative h-8 w-8 p-0"
        aria-expanded={open}
        aria-controls={open ? panelId : undefined}
        onClick={toggleOpen}
      >
        <Bell className="size-4" aria-hidden="true" />
        <span className="sr-only">
          {isAr
            ? unreadCount > 0
              ? 'الإشعارات ('
              : 'الإشعارات (لا توجد إشعارات غير مقروءة)'
            : unreadCount > 0
              ? 'Notifications ('
              : 'Notifications (no unread notifications)'}
        </span>
        {unreadCount > 0 && (
          <>
            <span
              data-testid="notification-unread-badge"
              className="absolute -end-1.5 -top-1.5 inline-flex min-w-4 items-center justify-center rounded-full bg-[var(--sidebar-active-accent,#22201d)] px-1 text-[10px] font-bold leading-4 text-[#1f1d1a]"
            >
              {badgeText}
            </span>
            {' '}
            <span className="sr-only">
              {isAr ? 'غير مقروءة)' : 'unread)'}
            </span>
          </>
        )}
      </Button>

      {open && (
        <div
          id={panelId}
          role="dialog"
          aria-label={isAr ? 'معاينة الإشعارات' : 'Notification preview'}
          className="absolute end-0 top-full z-50 mt-2 w-[min(92vw,24rem)] rounded-[var(--radius-card)] border border-border bg-card p-3 shadow-lg"
        >
          <div className="mb-2 flex items-center justify-between gap-2 border-b border-border pb-2">
            <h2 className="text-sm font-semibold text-foreground">
              {isAr ? 'الإشعارات' : 'Notifications'}
            </h2>
            {unreadCount > 0 && (
              <Button
                type="button"
                size="sm"
                variant="ghost"
                className="h-7 px-2 text-xs"
                onClick={() => void markAllAsRead()}
              >
                <CheckCheck className="size-3.5" aria-hidden="true" />
                {isAr ? 'تحديد الكل كمقروء' : 'Mark all read'}
              </Button>
            )}
          </div>

          {loadingPreview ? (
            <div className="py-6 text-center text-xs text-muted-foreground" role="status">
              {isAr ? 'جاري تحميل الإشعارات...' : 'Loading notifications...'}
            </div>
          ) : previewError ? (
            <div className="space-y-2 py-4 text-center">
              <p className="text-xs text-destructive">
                {isAr ? 'تعذر تحميل الإشعارات.' : 'Failed to load notifications.'}
              </p>
              <Button type="button" size="sm" variant="outline" onClick={() => void loadPreview()}>
                {isAr ? 'إعادة المحاولة' : 'Retry'}
              </Button>
            </div>
          ) : previewItems.length === 0 ? (
            <div className="flex flex-col items-center gap-1.5 py-6 text-center text-xs text-muted-foreground">
              <Inbox className="size-5 opacity-70" aria-hidden="true" />
              <span>{isAr ? 'لا توجد إشعارات حالياً.' : 'No notifications yet.'}</span>
            </div>
          ) : (
            <ul className="max-h-80 space-y-1.5 overflow-y-auto">
              {previewItems.map(item => {
                const { title, body, href } = formatNotificationContent(item, slug, isAr);
                return (
                  <li key={item.id}>
                    <button
                      type="button"
                      className={`w-full rounded-[var(--radius-control)] border p-2.5 text-start transition-colors hover:bg-accent/50 ${
                        item.isRead
                          ? 'border-transparent bg-transparent opacity-80'
                          : 'border-primary/25 bg-primary/5'
                      }`}
                      onClick={() => {
                        if (!item.isRead) {
                          void markAsRead(item.id);
                        }
                        setOpen(false);
                        onNavigate(href);
                      }}
                    >
                      <div className="flex items-start justify-between gap-2">
                        <span className="text-xs font-semibold text-foreground">{title}</span>
                        {!item.isRead && (
                          <span
                            className="mt-1 size-2 shrink-0 rounded-full bg-primary"
                            aria-label={isAr ? 'غير مقروء' : 'Unread'}
                          />
                        )}
                      </div>
                      <p className="mt-0.5 line-clamp-2 text-xs text-muted-foreground">{body}</p>
                      <span className="mt-1 block text-[11px] text-muted-foreground">
                        {formatRelativeNotificationTime(item.createdAtUtc, isAr)}
                      </span>
                    </button>
                  </li>
                );
              })}
            </ul>
          )}

          <div className="mt-2 border-t border-border pt-2">
            <Button
              type="button"
              variant="ghost"
              size="sm"
              className="w-full justify-between text-xs"
              onClick={() => {
                setOpen(false);
                onNavigate(`/s/${encodeURIComponent(slug)}/merchant/notifications`);
              }}
            >
              <span>{isAr ? 'عرض جميع الإشعارات' : 'View all notifications'}</span>
              <ChevronRight className="size-3.5 rtl:rotate-180" aria-hidden="true" />
            </Button>
          </div>
        </div>
      )}
    </div>
  );
}
