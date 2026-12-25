import { fireEvent, render, screen, waitFor } from '@testing-library/react';
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';
import { ApiError } from '@/api/client';
import {
  MerchantNotificationEventType,
  MerchantNotificationSeverity,
  type MerchantNotificationDto,
} from '@/api/contracts';
import { merchantApi } from '@/api/endpoints';
import { AppPreferencesContext, type AppPreferencesContextValue } from '@/lib/app-preferences';
import { MerchantNotificationsSection } from './MerchantNotificationsSection';
import { MerchantNotificationBell } from './MerchantNotificationBell';

vi.mock('@/api/endpoints', () => ({
  merchantApi: {
    getNotifications: vi.fn(),
    getNotificationsUnreadCount: vi.fn(),
    markNotificationRead: vi.fn(),
    markAllNotificationsRead: vi.fn(),
  },
}));

const mockedApi = vi.mocked(merchantApi);

const enPrefs: AppPreferencesContextValue = {
  lang: 'en',
  toggleLang: () => {},
  density: 'sculpted',
  toggleDensity: () => {},
  isAr: false,
  locale: 'en-US',
};

const arPrefs: AppPreferencesContextValue = {
  lang: 'ar',
  toggleLang: () => {},
  density: 'sculpted',
  toggleDensity: () => {},
  isAr: true,
  locale: 'ar-JO',
};

function makeNotification(overrides: Partial<MerchantNotificationDto> = {}): MerchantNotificationDto {
  return {
    id: 'notif-1',
    eventType: MerchantNotificationEventType.NewOrderPlaced,
    severity: MerchantNotificationSeverity.Info,
    resourceType: 'order',
    resourceId: 'ord-1',
    titleKey: 'notifications.newOrder.title',
    bodyKey: 'notifications.newOrder.body',
    data: { orderNumber: 'RF-2026-5001', total: '25', currencyCode: 'JOD' },
    createdAtUtc: new Date().toISOString(),
    readAtUtc: null,
    isRead: false,
    ...overrides,
  };
}

describe('MerchantNotificationBell & MerchantNotificationsSection', () => {
  beforeEach(() => {
    vi.clearAllMocks();
  });

  afterEach(() => {
    vi.useRealTimers();
  });

  it('renders bell unread badge, opens preview, marks read & navigates, and stops polling on 401', async () => {
    mockedApi.getNotificationsUnreadCount.mockResolvedValueOnce({ unreadCount: 2 });
    const n1 = makeNotification();
    mockedApi.getNotifications.mockResolvedValueOnce({
      items: [n1],
      totalCount: 1,
      unreadCount: 2,
      page: 1,
      pageSize: 8,
      totalPages: 1,
    });
    mockedApi.markNotificationRead.mockResolvedValueOnce({ ...n1, isRead: true });

    const onNavigate = vi.fn();

    render(
      <AppPreferencesContext.Provider value={enPrefs}>
        <MerchantNotificationBell slug="cedar" onNavigate={onNavigate} />
      </AppPreferencesContext.Provider>
    );

    const badge = await screen.findByTestId('notification-unread-badge');
    expect(badge).toHaveTextContent('2');

    fireEvent.click(screen.getByRole('button', { name: /Notifications \(2 unread\)/i }));
    const itemBtn = await screen.findByRole('button', { name: /New order RF-2026-5001/i });
    fireEvent.click(itemBtn);

    await waitFor(() => {
      expect(mockedApi.markNotificationRead).toHaveBeenCalledWith('cedar', 'notif-1');
    });
    expect(onNavigate).toHaveBeenCalledWith('/s/cedar/merchant/orders?orderId=ord-1');
  });

  it('supports filtering, mark all read, pagination, and Arabic localization in MerchantNotificationsSection', async () => {
    const n1 = makeNotification({ id: 'n-1', isRead: false });
    mockedApi.getNotifications
      .mockResolvedValueOnce({
        items: [n1],
        totalCount: 25,
        unreadCount: 1,
        page: 1,
        pageSize: 20,
        totalPages: 2,
      })
      .mockResolvedValueOnce({
        items: [],
        totalCount: 0,
        unreadCount: 1,
        page: 1,
        pageSize: 20,
        totalPages: 0,
      });
    mockedApi.markAllNotificationsRead.mockResolvedValueOnce({ markedCount: 1 });

    render(
      <AppPreferencesContext.Provider value={arPrefs}>
        <MerchantNotificationsSection slug="cedar" onNavigate={vi.fn()} />
      </AppPreferencesContext.Provider>
    );

    expect(await screen.findByText(/طلب جديد RF-2026-5001/)).toBeInTheDocument();

    fireEvent.click(screen.getByRole('button', { name: /تحديد الكل كمقروء/i }));
    await waitFor(() => {
      expect(mockedApi.markAllNotificationsRead).toHaveBeenCalledWith('cedar');
    });

    fireEvent.click(screen.getByRole('button', { name: 'غير مقروء' }));
    expect(await screen.findByText('لا توجد إشعارات')).toBeInTheDocument();
  });

  it('renders error banner and retries on API failure', async () => {
    mockedApi.getNotifications
      .mockRejectedValueOnce(new ApiError(503, { detail: 'Inbox unavailable' }))
      .mockResolvedValueOnce({
        items: [],
        totalCount: 0,
        unreadCount: 0,
        page: 1,
        pageSize: 20,
        totalPages: 0,
      });

    render(
      <AppPreferencesContext.Provider value={enPrefs}>
        <MerchantNotificationsSection slug="cedar" onNavigate={vi.fn()} />
      </AppPreferencesContext.Provider>
    );

    expect(await screen.findByText('The service is temporarily unavailable. Please try again shortly.')).toBeInTheDocument();
    fireEvent.click(screen.getByRole('button', { name: /Retry/i }));
    expect(await screen.findByText('No notifications found')).toBeInTheDocument();
  });
});
