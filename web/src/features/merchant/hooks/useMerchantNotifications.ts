import { useCallback, useEffect, useRef, useState } from 'react';
import type { ApiError } from '@/api/client';
import type { MerchantNotificationDto } from '@/api/contracts';
import { merchantApi } from '@/api/endpoints';
import { isAbortError, toApiError } from '../components/merchant-labels';

export const DEFAULT_NOTIFICATION_POLL_MS = 30_000;

interface UseMerchantNotificationsOptions {
  slug: string;
  enabled?: boolean;
  pollIntervalMs?: number;
}

export function useMerchantNotifications({
  slug,
  enabled = true,
  pollIntervalMs = DEFAULT_NOTIFICATION_POLL_MS,
}: UseMerchantNotificationsOptions) {
  const [unreadCount, setUnreadCount] = useState(0);
  const [previewItems, setPreviewItems] = useState<MerchantNotificationDto[]>([]);
  const [loadingPreview, setLoadingPreview] = useState(false);
  const [previewError, setPreviewError] = useState<ApiError | null>(null);
  const [authStopped, setAuthStopped] = useState(false);

  const inFlightCountRef = useRef(false);
  const inFlightPreviewRef = useRef(false);

  const refreshUnreadCount = useCallback(
    async (signal?: AbortSignal) => {
      if (!enabled || authStopped) return;
      if (typeof merchantApi.getNotificationsUnreadCount !== 'function') return;
      if (inFlightCountRef.current) return;

      inFlightCountRef.current = true;
      try {
        const res = await merchantApi.getNotificationsUnreadCount(slug, signal);
        if (!signal?.aborted) {
          setUnreadCount(typeof res?.unreadCount === 'number' ? res.unreadCount : 0);
        }
      } catch (err) {
        if (signal?.aborted || isAbortError(err)) return;
        const apiErr = toApiError(err, 'Failed to check unread notifications');
        if (apiErr.status === 401 || apiErr.status === 403) {
          setAuthStopped(true);
        }
      } finally {
        inFlightCountRef.current = false;
      }
    },
    [slug, enabled, authStopped]
  );

  const loadPreview = useCallback(
    async (signal?: AbortSignal) => {
      if (!enabled || authStopped) return;
      if (typeof merchantApi.getNotifications !== 'function') return;
      if (inFlightPreviewRef.current) return;

      inFlightPreviewRef.current = true;
      setLoadingPreview(true);
      setPreviewError(null);
      try {
        const res = await merchantApi.getNotifications(
          slug,
          { page: 1, pageSize: 8 },
          signal
        );
        if (!signal?.aborted) {
          setPreviewItems(Array.isArray(res?.items) ? res.items : []);
          setUnreadCount(typeof res?.unreadCount === 'number' ? res.unreadCount : 0);
        }
      } catch (err) {
        if (signal?.aborted || isAbortError(err)) return;
        const apiErr = toApiError(err, 'Failed to load notifications');
        if (apiErr.status === 401 || apiErr.status === 403) {
          setAuthStopped(true);
        }
        setPreviewError(apiErr);
      } finally {
        inFlightPreviewRef.current = false;
        if (!signal?.aborted) {
          setLoadingPreview(false);
        }
      }
    },
    [slug, enabled, authStopped]
  );

  const markAsRead = useCallback(
    async (notificationId: string) => {
      if (typeof merchantApi.markNotificationRead !== 'function') return;
      try {
        const updated = await merchantApi.markNotificationRead(slug, notificationId);
        setPreviewItems(prev => {
          const wasUnread = prev.some(item => item.id === notificationId && !item.isRead);
          if (wasUnread) {
            setUnreadCount(c => Math.max(0, c - 1));
          }
          return prev.map(item => (item.id === notificationId ? updated : item));
        });
      } catch {
        // Non-fatal: next poll reconciles unread count
      }
    },
    [slug]
  );

  const markAllAsRead = useCallback(async () => {
    if (typeof merchantApi.markAllNotificationsRead !== 'function') return;
    try {
      await merchantApi.markAllNotificationsRead(slug);
      const nowIso = new Date().toISOString();
      setUnreadCount(0);
      setPreviewItems(prev =>
        prev.map(item => (item.isRead ? item : { ...item, isRead: true, readAtUtc: nowIso }))
      );
    } catch {
      // Non-fatal: next poll reconciles unread count
    }
  }, [slug]);

  useEffect(() => {
    if (!enabled || authStopped) return;
    const controller = new AbortController();

    void Promise.resolve().then(() => {
      if (!controller.signal.aborted) {
        return refreshUnreadCount(controller.signal);
      }
      return undefined;
    });

    const intervalId = window.setInterval(() => {
      if (document.visibilityState === 'visible') {
        void refreshUnreadCount(controller.signal);
      }
    }, Math.max(5_000, pollIntervalMs));

    const handleVisibilityChange = () => {
      if (document.visibilityState === 'visible') {
        void refreshUnreadCount(controller.signal);
      }
    };
    const handleSyncEvent = (event: Event) => {
      const detail = (event as CustomEvent<{ slug?: string }>).detail;
      if (!detail?.slug || detail.slug === slug) {
        void refreshUnreadCount(controller.signal);
      }
    };
    document.addEventListener('visibilitychange', handleVisibilityChange);
    window.addEventListener('rf:merchant-notifications-updated', handleSyncEvent);

    return () => {
      controller.abort();
      window.clearInterval(intervalId);
      document.removeEventListener('visibilitychange', handleVisibilityChange);
      window.removeEventListener('rf:merchant-notifications-updated', handleSyncEvent);
    };
  }, [enabled, authStopped, pollIntervalMs, refreshUnreadCount, slug]);

  return {
    unreadCount,
    previewItems,
    loadingPreview,
    previewError,
    refreshUnreadCount,
    loadPreview,
    markAsRead,
    markAllAsRead,
  };
}
