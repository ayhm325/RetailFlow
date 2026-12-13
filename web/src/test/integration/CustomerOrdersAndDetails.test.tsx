import { fireEvent, render, screen, waitFor } from '@testing-library/react';
import { afterEach, describe, expect, it, vi } from 'vitest';
import {
  AppRole,
  FulfillmentMode,
  FulfillmentStatus,
  OrderStatus,
  PaymentStatus,
} from '@/api/contracts';
import { AppPreferencesContext, type AppPreferencesContextValue } from '@/lib/app-preferences';
import { CustomerOrderDetailPage } from '@/features/customer-orders/pages/CustomerOrderDetailPage';
import { CustomerOrdersPage } from '@/features/customer-orders/pages/CustomerOrdersPage';

function jsonRes(payload: unknown, status = 200) {
  return new Response(JSON.stringify(payload), {
    status,
    headers: { 'content-type': status >= 400 ? 'application/problem+json' : 'application/json' },
  });
}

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

const sampleCustomer = {
  userId: 'cust-1',
  storeId: 'store-1',
  email: 'cust@cedar.test',
  displayName: 'Customer One',
  role: AppRole.Customer,
};

function makeOrder(overrides: Partial<Record<string, unknown>> = {}) {
  return {
    id: 'ord-1',
    storeId: 'store-1',
    customerId: 'cust-1',
    orderNumber: 'ORD-501',
    fulfillmentMode: FulfillmentMode.Delivery,
    orderStatus: OrderStatus.Pending,
    fulfillmentStatus: FulfillmentStatus.Unfulfilled,
    paymentStatus: PaymentStatus.Pending,
    currencyCode: 'JOD',
    subtotal: 25.0,
    deliveryFee: 2.0,
    total: 27.0,
    deliveryZoneId: 'z1',
    deliveryZoneName: 'Abdoun',
    deliveryAddress: 'Amman, Rainbow St 42',
    cancellationReason: null,
    createdAtUtc: '2026-12-08T00:00:00Z',
    reservationExpiresAtUtc: '2026-12-08T01:00:00Z',
    items: [
      {
        orderItemId: 'oi-1',
        productId: 'p1',
        productName: 'Ethiopian Yirgacheffe Reserve',
        sku: 'RF-COF-001',
        unitPrice: 12.5,
        quantity: 2,
        lineTotal: 25.0,
        reservationStatus: 1,
      },
    ],
    reservationSummary: 1,
    version: 'v1',
    fulfillmentAttempts: null,
    ...overrides,
  };
}

describe('STORE-FE-03 Customer Orders, Confirmation & Cancellation', () => {
  afterEach(() => {
    window.history.replaceState(null, '', '/');
    vi.unstubAllGlobals();
    vi.restoreAllMocks();
  });

  it('renders My Orders empty state, pagination, and API error retry', async () => {
    const onNavigate = vi.fn();
    let mode: 'error' | 'empty' | 'paged' = 'error';

    vi.stubGlobal(
      'fetch',
      vi.fn(async (input: RequestInfo | URL) => {
        const url = String(input);
        if (url.includes('/orders?page=1')) {
          if (mode === 'error') return jsonRes({ title: 'Server error', status: 500 }, 500);
          if (mode === 'empty') {
            return jsonRes({ page: 1, pageSize: 20, totalCount: 0, totalPages: 0, items: [] });
          }
          return jsonRes({
            page: 1,
            pageSize: 20,
            totalCount: 25,
            totalPages: 2,
            items: [makeOrder()],
          });
        }
        if (url.includes('/orders?page=2')) {
          return jsonRes({
            page: 2,
            pageSize: 20,
            totalCount: 25,
            totalPages: 2,
            items: [makeOrder({ id: 'ord-2', orderNumber: 'ORD-502', orderStatus: OrderStatus.Confirmed })],
          });
        }
        throw new Error(`Unexpected URL: ${url}`);
      })
    );

    render(
      <AppPreferencesContext.Provider value={enPrefs}>
        <CustomerOrdersPage slug="cedar" user={sampleCustomer} onNavigate={onNavigate} />
      </AppPreferencesContext.Provider>
    );

    // 1. Error + Retry
    await waitFor(() => expect(screen.getByRole('button', { name: 'Retry' })).toBeInTheDocument());
    mode = 'empty';
    fireEvent.click(screen.getByRole('button', { name: 'Retry' }));

    // 2. Empty state
    await waitFor(() => expect(screen.getByText('No orders yet.')).toBeInTheDocument());
    fireEvent.click(screen.getByRole('button', { name: 'Back to Storefront' }));
    expect(onNavigate).toHaveBeenCalledWith('/s/cedar');
  });

  it('renders My Orders pagination and hides Cancel button for non-Pending orders', async () => {
    vi.stubGlobal(
      'fetch',
      vi.fn(async (input: RequestInfo | URL) => {
        const url = String(input);
        if (url.includes('/orders?page=1')) {
          return jsonRes({
            page: 1,
            pageSize: 20,
            totalCount: 25,
            totalPages: 2,
            items: [makeOrder({ orderStatus: OrderStatus.Pending })],
          });
        }
        if (url.includes('/orders?page=2')) {
          return jsonRes({
            page: 2,
            pageSize: 20,
            totalCount: 25,
            totalPages: 2,
            items: [makeOrder({ id: 'ord-2', orderNumber: 'ORD-502', orderStatus: OrderStatus.Confirmed })],
          });
        }
        throw new Error(`Unexpected URL: ${url}`);
      })
    );

    render(
      <AppPreferencesContext.Provider value={enPrefs}>
        <CustomerOrdersPage slug="cedar" user={sampleCustomer} onNavigate={() => {}} />
      </AppPreferencesContext.Provider>
    );

    await waitFor(() => expect(screen.getByText('ORD-501')).toBeInTheDocument());
    expect(screen.getByRole('button', { name: 'Cancel' })).toBeInTheDocument();
    expect(screen.getByText('1 / 2')).toBeInTheDocument();

    fireEvent.click(screen.getByRole('button', { name: 'Next' }));
    await waitFor(() => expect(screen.getByText('ORD-502')).toBeInTheDocument());
    expect(screen.queryByRole('button', { name: 'Cancel' })).not.toBeInTheDocument();
  });

  it('renders Order Confirmation (?confirmed=1) with COD messaging, handles unavailable order, and cancels with reason + If-Match', async () => {
    window.history.replaceState(null, '', '/s/cedar/orders/ord-1?confirmed=1');
    let cancelBody: unknown = null;
    let cancelIfMatch: string | null = null;

    vi.stubGlobal(
      'fetch',
      vi.fn(async (input: RequestInfo | URL, init?: RequestInit) => {
        const url = String(input);
        if (url === '/api/stores/cedar/orders/ord-1') {
          return jsonRes(makeOrder());
        }
        if (url === '/api/stores/cedar/orders/ord-1/cancel') {
          cancelBody = JSON.parse(String(init?.body));
          cancelIfMatch = new Headers(init?.headers).get('If-Match');
          return jsonRes(
            makeOrder({
              orderStatus: OrderStatus.Cancelled,
              fulfillmentStatus: FulfillmentStatus.Cancelled,
              paymentStatus: PaymentStatus.Voided,
              cancellationReason: 'Ordered by mistake',
              version: 'v2',
            })
          );
        }
        throw new Error(`Unexpected URL: ${url}`);
      })
    );

    render(
      <AppPreferencesContext.Provider value={enPrefs}>
        <CustomerOrderDetailPage slug="cedar" orderId="ord-1" user={sampleCustomer} onNavigate={() => {}} />
      </AppPreferencesContext.Provider>
    );

    await waitFor(() => expect(screen.getByText(/Order ORD-501 placed successfully/)).toBeInTheDocument());
    expect(screen.getByText(/Cash on Delivery \(COD\) — payment is due upon delivery or pickup/)).toBeInTheDocument();
    expect(screen.getByText('Ethiopian Yirgacheffe Reserve')).toBeInTheDocument();
    expect(screen.getByText('27.000')).toBeInTheDocument();

    fireEvent.click(screen.getByRole('button', { name: 'Cancel Order' }));
    fireEvent.change(screen.getByLabelText('Cancellation reason (optional)'), {
      target: { value: 'Ordered by mistake' },
    });
    fireEvent.click(screen.getByRole('button', { name: 'Confirm Cancellation' }));

    await waitFor(() => expect(screen.getByText('Order cancelled successfully.')).toBeInTheDocument());
    expect(cancelIfMatch).toBe('"v1"');
    expect(cancelBody).toEqual({ reason: 'Ordered by mistake' });
    expect(screen.queryByRole('button', { name: 'Cancel Order' })).not.toBeInTheDocument();
  });

  it('renders safe Order not found state when order cannot be retrieved', async () => {
    vi.stubGlobal(
      'fetch',
      vi.fn(async () => jsonRes({ title: 'Not Found', status: 404 }, 404))
    );

    render(
      <AppPreferencesContext.Provider value={enPrefs}>
        <CustomerOrderDetailPage slug="cedar" orderId="missing-id" user={sampleCustomer} onNavigate={() => {}} />
      </AppPreferencesContext.Provider>
    );

    await waitFor(() => expect(screen.getByText('Order not found.')).toBeInTheDocument());
  });

  it('keeps Loading, Error (HTTP 500 / Network), Empty, and Orders states strictly mutually exclusive', async () => {
    let resolvePending: ((res: Response) => void) | null = null;
    let phase: 'pending' | 'network' | 'orders' = 'pending';

    vi.stubGlobal(
      'fetch',
      vi.fn(async () => {
        if (phase === 'pending') {
          return new Promise<Response>(resolve => {
            resolvePending = resolve;
          });
        }
        if (phase === 'network') {
          throw new TypeError('Failed to fetch');
        }
        return jsonRes({
          page: 1,
          pageSize: 20,
          totalCount: 2,
          totalPages: 1,
          items: [
            makeOrder({ id: 'ord-1', orderNumber: 'ORD-501' }),
            makeOrder({ id: 'ord-2', orderNumber: 'ORD-502' }),
          ],
        });
      })
    );

    render(
      <AppPreferencesContext.Provider value={enPrefs}>
        <CustomerOrdersPage slug="cedar" user={sampleCustomer} onNavigate={() => {}} />
      </AppPreferencesContext.Provider>
    );

    // 1. Initial loading: skeleton status shown, no empty state, no error
    expect(screen.getByRole('status', { name: 'Loading orders' })).toBeInTheDocument();
    expect(screen.queryByText('No orders yet.')).not.toBeInTheDocument();
    expect(screen.queryByRole('button', { name: 'Retry' })).not.toBeInTheDocument();

    // 2. HTTP 500 error: error + Retry shown, empty state MUST NOT appear
    resolvePending!(jsonRes({ title: 'Server error', status: 500 }, 500));
    await waitFor(() => expect(screen.getByRole('button', { name: 'Retry' })).toBeInTheDocument());
    expect(screen.queryByText('No orders yet.')).not.toBeInTheDocument();

    // 3. Retry -> Network failure: error + Retry shown, empty state MUST NOT appear
    phase = 'network';
    fireEvent.click(screen.getByRole('button', { name: 'Retry' }));
    await waitFor(() => expect(screen.getByRole('button', { name: 'Retry' })).toBeInTheDocument());
    expect(screen.queryByText('No orders yet.')).not.toBeInTheDocument();

    // 4. Retry -> Success with multiple orders: cards shown, no error, no empty state
    phase = 'orders';
    fireEvent.click(screen.getByRole('button', { name: 'Retry' }));
    await waitFor(() => expect(screen.getByText('ORD-501')).toBeInTheDocument());
    expect(screen.getByText('ORD-502')).toBeInTheDocument();
    expect(screen.queryByText('No orders yet.')).not.toBeInTheDocument();
    expect(screen.queryByRole('button', { name: 'Retry' })).not.toBeInTheDocument();
  });

  it('isolates Arabic confirmation order identifier in <bdi dir="ltr"> with whitespace-nowrap', async () => {
    window.history.replaceState(null, '', '/s/cedar/orders/ord-1?confirmed=1');
    vi.stubGlobal(
      'fetch',
      vi.fn(async () => jsonRes(makeOrder({ orderNumber: 'ORD-2026-0091' })))
    );

    render(
      <AppPreferencesContext.Provider value={arPrefs}>
        <CustomerOrderDetailPage slug="cedar" orderId="ord-1" user={sampleCustomer} onNavigate={() => {}} />
      </AppPreferencesContext.Provider>
    );

    await waitFor(() => expect(screen.getByRole('heading', { level: 1 })).toBeInTheDocument());
    const h1 = screen.getByRole('heading', { level: 1 });
    const bdi = h1.querySelector('bdi[dir="ltr"]');
    expect(bdi).not.toBeNull();
    expect(bdi?.textContent).toBe('ORD-2026-0091');
    expect(bdi?.className).toContain('whitespace-nowrap');
  });
});
