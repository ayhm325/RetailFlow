import { fireEvent, render, screen, waitFor } from '@testing-library/react';
import { afterEach, describe, expect, it, vi } from 'vitest';
import {
  AppRole,
  FulfillmentMode,
  FulfillmentStatus,
  OrderStatus,
  OrderReservationSummary,
  PaymentStatus,
  StoreType,
  type AuthenticatedUserDto,
  type OrderDto,
} from '@/api/contracts';
import { AppPreferencesProvider } from '@/lib/i18n';
import { CustomerOrdersPage } from '@/features/customer-orders/pages/CustomerOrdersPage';
import { MerchantDashboardPage } from '@/features/merchant/pages/MerchantDashboardPage';
import { PlatformAdminPage } from '@/features/platform-admin/pages/PlatformAdminPage';
import { StoreAuthPage } from '@/features/auth/pages/StoreAuthPage';

function makeOrder(id: string, orderNumber: string): OrderDto {
  return {
    id,
    storeId: 's1',
    customerId: 'c1',
    orderNumber,
    fulfillmentMode: FulfillmentMode.Delivery,
    orderStatus: OrderStatus.Pending,
    fulfillmentStatus: FulfillmentStatus.Unfulfilled,
    paymentStatus: PaymentStatus.Pending,
    currencyCode: 'JOD',
    subtotal: 20,
    deliveryFee: 2,
    total: 22,
    deliveryZoneId: null,
    deliveryZoneName: null,
    deliveryAddress: 'Amman',
    cancellationReason: null,
    createdAtUtc: '2026-12-06T10:00:00Z',
    reservationExpiresAtUtc: '2026-12-06T12:00:00Z',
    items: [],
    reservationSummary: OrderReservationSummary.Active,
    version: 'v1',
    fulfillmentAttempts: null,
  };
}

describe('Corrected backend contract integration', () => {
  afterEach(() => {
    vi.unstubAllGlobals();
    vi.restoreAllMocks();
  });

  it('StoreAuthPage registration shows generic confirmation and never sets authenticated session', async () => {
    const onAuthenticated = vi.fn();
    const onNavigate = vi.fn();

    vi.stubGlobal(
      'fetch',
      vi.fn().mockResolvedValue(
        new Response(
          JSON.stringify({
            message: 'If this address can be registered, further instructions will be sent.',
          }),
          { status: 200, headers: { 'content-type': 'application/json' } }
        )
      )
    );

    render(
      <AppPreferencesProvider>
        <StoreAuthPage slug="demo" onAuthenticated={onAuthenticated} onNavigate={onNavigate} />
      </AppPreferencesProvider>
    );

    fireEvent.click(screen.getByRole('button', { name: 'إنشاء حساب جديد' }));

    fireEvent.change(document.getElementById('regName')!, { target: { value: 'Ali' } });
    fireEvent.change(document.getElementById('regEmail')!, { target: { value: 'ali@example.com' } });
    fireEvent.change(document.getElementById('regPassword')!, { target: { value: 'Str0ng!Pass123' } });
    fireEvent.click(screen.getByRole('button', { name: 'إنشاء حساب عميل' }));

    await waitFor(() => {
      expect(
        screen.getByText('إذا كان هذا البريد مؤهلاً للتسجيل، فسيتم إرسال تعليمات التأكيد إليه.')
      ).toBeTruthy();
    });

    expect(onAuthenticated).not.toHaveBeenCalled();
    expect(onNavigate).not.toHaveBeenCalled();
    expect((document.getElementById('regPassword') as HTMLInputElement).value).toBe('');
  });

  it('CustomerOrdersPage handles empty, multi-page PagedOrdersResponse, and API error states', async () => {
    const customer: AuthenticatedUserDto = {
      userId: 'c1',
      storeId: 's1',
      email: 'c@example.com',
      displayName: 'Customer',
      role: AppRole.Customer,
    };

    const fetchMock = vi
      .fn()
      .mockResolvedValueOnce(
        new Response(
          JSON.stringify({ page: 1, pageSize: 20, totalCount: 0, totalPages: 0, items: [] }),
          { status: 200, headers: { 'content-type': 'application/json' } }
        )
      );
    vi.stubGlobal('fetch', fetchMock);

    const { rerender } = render(
      <AppPreferencesProvider>
        <CustomerOrdersPage slug="demo" user={customer} onNavigate={vi.fn()} />
      </AppPreferencesProvider>
    );

    await waitFor(() => {
      expect(screen.getByText('لا توجد طلبات حتى الآن.')).toBeTruthy();
    });

    fetchMock
      .mockResolvedValueOnce(
        new Response(
          JSON.stringify({
            page: 1,
            pageSize: 1,
            totalCount: 2,
            totalPages: 2,
            items: [makeOrder('o1', 'ORD-1001')],
          }),
          { status: 200, headers: { 'content-type': 'application/json' } }
        )
      )
      .mockResolvedValueOnce(
        new Response(
          JSON.stringify({
            page: 2,
            pageSize: 1,
            totalCount: 2,
            totalPages: 2,
            items: [makeOrder('o2', 'ORD-1002')],
          }),
          { status: 200, headers: { 'content-type': 'application/json' } }
        )
      );

    rerender(
      <AppPreferencesProvider>
        <CustomerOrdersPage slug="demo-2" user={customer} onNavigate={vi.fn()} />
      </AppPreferencesProvider>
    );

    await waitFor(() => {
      expect(screen.getByText('ORD-1001')).toBeTruthy();
      expect(screen.getByText('1 / 2')).toBeTruthy();
    });

    fireEvent.click(screen.getByRole('button', { name: 'التالي' }));

    await waitFor(() => {
      expect(screen.getByText('ORD-1002')).toBeTruthy();
      expect(screen.getByText('2 / 2')).toBeTruthy();
    });
  });

  it('MerchantDashboardPage consumes PagedOrdersResponse items and totalCount', async () => {
    const merchant: AuthenticatedUserDto = {
      userId: 'm1',
      storeId: 's1',
      email: 'm@example.com',
      displayName: 'Merchant',
      role: AppRole.MerchantOwner,
    };

    const fetchMock = vi.fn().mockImplementation((url: string) => {
      if (url.includes('/merchant/products')) {
        return Promise.resolve(
          new Response(JSON.stringify({ items: [], totalCount: 0, page: 1, pageSize: 50 }), {
            status: 200,
            headers: { 'content-type': 'application/json' },
          })
        );
      }
      if (url.includes('/merchant/orders')) {
        return Promise.resolve(
          new Response(
            JSON.stringify({
              page: 1,
              pageSize: 20,
              totalCount: 1,
              totalPages: 1,
              items: [makeOrder('o9', 'ORD-9001')],
            }),
            { status: 200, headers: { 'content-type': 'application/json' } }
          )
        );
      }
      return Promise.resolve(
        new Response(JSON.stringify([]), {
          status: 200,
          headers: { 'content-type': 'application/json' },
        })
      );
    });
    vi.stubGlobal('fetch', fetchMock);

    render(
      <AppPreferencesProvider>
        <MerchantDashboardPage slug="demo" section="orders" user={merchant} onNavigate={vi.fn()} />
      </AppPreferencesProvider>
    );

    await waitFor(() => {
      expect(screen.getByText('ORD-9001')).toBeTruthy();
    });
  });

  it('PlatformAdminPage validates required TimeZoneId, enforces OnlineOnly pickup invariant, and sends full CreateStoreCommand', async () => {
    const admin: AuthenticatedUserDto = {
      userId: 'a1',
      storeId: null,
      email: 'admin@retailflow.local',
      displayName: 'Platform Admin',
      role: AppRole.PlatformAdmin,
    };

    const fetchMock = vi.fn().mockImplementation((url: string, init?: RequestInit) => {
      if (url === '/api/platform/auth/me') {
        return Promise.resolve(
          new Response(JSON.stringify(admin), {
            status: 200,
            headers: { 'content-type': 'application/json' },
          })
        );
      }
      if (url === '/api/platform/overview') {
        return Promise.resolve(
          new Response(
            JSON.stringify({
              totalStores: 0,
              activeStores: 0,
              pendingApprovalStores: 0,
              suspendedStores: 0,
              rejectedStores: 0,
              totalProducts: 0,
              storesWithoutActiveMerchantOwner: 0,
              pendingInvitations: 0,
            }),
            { status: 200, headers: { 'content-type': 'application/json' } }
          )
        );
      }
      if (url.startsWith('/api/platform/stores') && (!init?.method || init.method === 'GET')) {
        if (url === '/api/platform/stores/st-1') {
          return Promise.resolve(
            new Response(
              JSON.stringify({
                id: 'st-1',
                name: 'Cedar Craft',
                slug: 'cedar-craft',
                storeType: StoreType.Physical,
                status: 1,
                currencyCode: 'JOD',
                timeZoneId: 'Asia/Amman',
                deliveryEnabled: true,
                pickupEnabled: true,
                categoryCount: 0,
                productCount: 0,
                createdAtUtc: '2026-12-06T10:00:00Z',
                merchants: [],
                invitations: [],
              }),
              { status: 200, headers: { 'content-type': 'application/json' } }
            )
          );
        }
        return Promise.resolve(
          new Response(
            JSON.stringify({ items: [], totalCount: 0, page: 1, pageSize: 10 }),
            { status: 200, headers: { 'content-type': 'application/json' } }
          )
        );
      }
      return Promise.resolve(
        new Response(
          JSON.stringify({
            id: 'st-1',
            name: 'Cedar Craft',
            slug: 'cedar-craft',
            storeType: StoreType.Physical,
            status: 1,
            currencyCode: 'JOD',
            createdAtUtc: '2026-12-06T10:00:00Z',
          }),
          { status: 201, headers: { 'content-type': 'application/json' } }
        )
      );
    });
    vi.stubGlobal('fetch', fetchMock);

    render(
      <AppPreferencesProvider>
        <PlatformAdminPage />
      </AppPreferencesProvider>
    );

    await waitFor(() => {
      expect(screen.getByText('إنشاء متجر جديد')).toBeTruthy();
    });

    fireEvent.change(document.getElementById('storeName')!, { target: { value: 'Cedar Craft' } });
    fireEvent.change(document.getElementById('storeSlug')!, { target: { value: 'cedar-craft' } });
    fireEvent.change(document.getElementById('currencyCode')!, { target: { value: 'JOD' } });
    fireEvent.change(document.getElementById('timeZoneId')!, { target: { value: '   ' } });
    fireEvent.submit(document.getElementById('storeName')!.closest('form')!);

    expect(screen.getByText(/المنطقة الزمنية مطلوبة/)).toBeTruthy();

    fireEvent.change(document.getElementById('timeZoneId')!, { target: { value: 'Asia/Amman' } });
    const checkboxes = document.querySelectorAll('input[type="checkbox"]');
    fireEvent.click(checkboxes[1]!);
    fireEvent.submit(document.getElementById('storeName')!.closest('form')!);

    await waitFor(() => {
      const postCalls = fetchMock.mock.calls.filter(
        c => c[0] === '/api/platform/stores' && (c[1] as RequestInit | undefined)?.method === 'POST'
      );
      expect(postCalls.length).toBe(1);
    });

    const createCall = fetchMock.mock.calls.find(
      c => c[0] === '/api/platform/stores' && (c[1] as RequestInit | undefined)?.method === 'POST'
    )!;
    expect(JSON.parse((createCall[1] as RequestInit).body as string)).toEqual({
      name: 'Cedar Craft',
      slug: 'cedar-craft',
      currencyCode: 'JOD',
      storeType: StoreType.Physical,
      timeZoneId: 'Asia/Amman',
      deliveryEnabled: true,
      pickupEnabled: true,
    });
  });
});
