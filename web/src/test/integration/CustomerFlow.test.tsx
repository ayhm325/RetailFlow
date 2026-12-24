import { fireEvent, render, screen, waitFor } from '@testing-library/react';
import { afterEach, describe, expect, it, vi } from 'vitest';
import {
  AppRole,
  FulfillmentMode,
  FulfillmentStatus,
  OrderStatus,
  PaymentStatus,
  StoreType,
  type PublicStoreIdentityDto,
} from '@/api/contracts';
import { AppPreferencesContext, type AppPreferencesContextValue } from '@/lib/app-preferences';
import { CartCheckoutPage } from '@/features/cart/pages/CartCheckoutPage';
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

const sampleStore: PublicStoreIdentityDto = {
  storeName: 'Cedar Craft',
  storeSlug: 'cedar',
  storeType: StoreType.Physical,
  currencyCode: 'JOD',
  logoUrl: null,
  primaryColor: '#5B213A',
  contactEmail: null,
  contactPhone: null,
  deliveryEnabled: true,
  pickupEnabled: true,
  publicAddress: 'Amman, 7th Circle',
};

const sampleCustomer = {
  userId: 'cust-1',
  storeId: 'store-1',
  email: 'cust@cedar.test',
  displayName: 'Customer One',
  role: AppRole.Customer,
};

describe('DES-02 Customer Journey (Cart, Checkout, Orders, Details, Cancel)', () => {
  afterEach(() => {
    vi.unstubAllGlobals();
    vi.restoreAllMocks();
  });

  it('shows empty cart state with Back to Storefront action', async () => {
    const onNavigate = vi.fn();
    vi.stubGlobal(
      'fetch',
      vi.fn(async (input: RequestInfo | URL) => {
        const url = String(input);
        if (url === '/api/stores/cedar/cart') {
          return jsonRes({
            storeId: 'store-1',
            customerId: 'cust-1',
            currencyCode: 'JOD',
            subtotal: 0,
            items: [],
            version: 'v1',
          });
        }
        if (url === '/api/stores/cedar/delivery-zones') {
          return jsonRes({ zones: [] });
        }
        throw new Error(`Unexpected URL: ${url}`);
      })
    );

    render(
      <AppPreferencesContext.Provider value={enPrefs}>
        <CartCheckoutPage slug="cedar" store={sampleStore} user={sampleCustomer} onNavigate={onNavigate} />
      </AppPreferencesContext.Provider>
    );

    await waitFor(() => expect(screen.getByText('Your cart is currently empty.')).toBeInTheDocument());
    fireEvent.click(screen.getByRole('button', { name: 'Back to Storefront' }));
    expect(onNavigate).toHaveBeenCalledWith('/s/cedar');
  });

  it('submits COD checkout with Idempotency-Key and navigates to confirmed order detail', async () => {
    const onNavigate = vi.fn();
    const fetchMock = vi.fn(async (input: RequestInfo | URL, init?: RequestInit) => {
      const url = String(input);
      if (url === '/api/stores/cedar/cart') {
        return jsonRes({
          storeId: 'store-1',
          customerId: 'cust-1',
          currencyCode: 'JOD',
          subtotal: 9.0,
          items: [
            {
              productId: 'p1',
              productName: 'Arabic Coffee',
              sku: 'COF-1',
              unitPrice: 4.5,
              quantity: 2,
              lineTotal: 9.0,
              isAvailable: true,
            },
          ],
          version: 'v1',
        });
      }
      if (url === '/api/stores/cedar/delivery-zones') {
        return jsonRes({ zones: [{ id: 'z1', name: 'Abdoun', flatFee: 2.0 }] });
      }
      if (url === '/api/stores/cedar/checkout') {
        const headers = new Headers(init?.headers);
        expect(headers.get('Idempotency-Key')).toBeTruthy();
        return jsonRes({
          id: 'ord-99',
          storeId: 'store-1',
          customerId: 'cust-1',
          orderNumber: 'ORD-99',
          fulfillmentMode: FulfillmentMode.Delivery,
          orderStatus: OrderStatus.Pending,
          fulfillmentStatus: FulfillmentStatus.Unfulfilled,
          paymentStatus: PaymentStatus.Pending,
          currencyCode: 'JOD',
          subtotal: 9.0,
          deliveryFee: 2.0,
          total: 11.0,
          deliveryZoneId: 'z1',
          deliveryZoneName: 'Abdoun',
          deliveryAddress: 'Amman',
          cancellationReason: null,
          createdAtUtc: '2026-12-08T00:00:00Z',
          reservationExpiresAtUtc: '2026-12-08T01:00:00Z',
          items: [],
          reservationSummary: 1,
          version: 'v1',
          fulfillmentAttempts: null,
        });
      }
      throw new Error(`Unexpected URL: ${url}`);
    });
    vi.stubGlobal('fetch', fetchMock);

    render(
      <AppPreferencesContext.Provider value={enPrefs}>
        <CartCheckoutPage slug="cedar" store={sampleStore} user={sampleCustomer} onNavigate={onNavigate} step="checkout" />
      </AppPreferencesContext.Provider>
    );

    await waitFor(() => expect(screen.getByText('Arabic Coffee')).toBeInTheDocument());
    fireEvent.change(screen.getByLabelText('Contact Phone Number'), { target: { value: '0791234567' } });
    fireEvent.change(screen.getByLabelText('Delivery Address'), { target: { value: 'Amman, Street 1' } });
    fireEvent.click(screen.getByRole('button', { name: 'Place Order (COD)' }));

    await waitFor(() => expect(onNavigate).toHaveBeenCalledWith('/s/cedar/orders/ord-99?confirmed=1'));
  });

  it('renders CustomerOrdersPage with localized labels and confirmation dialog for cancellation', async () => {
    const onNavigate = vi.fn();
    let cancelled = false;
    vi.stubGlobal(
      'fetch',
      vi.fn(async (input: RequestInfo | URL) => {
        const url = String(input);
        if (url.startsWith('/api/stores/cedar/orders?')) {
          return jsonRes({
            page: 1,
            pageSize: 20,
            totalCount: 1,
            totalPages: 1,
            items: [
              {
                id: 'ord-1',
                storeId: 'store-1',
                customerId: 'cust-1',
                orderNumber: 'ORD-101',
                fulfillmentMode: FulfillmentMode.Pickup,
                orderStatus: cancelled ? OrderStatus.Cancelled : OrderStatus.Pending,
                fulfillmentStatus: cancelled ? FulfillmentStatus.Cancelled : FulfillmentStatus.Unfulfilled,
                paymentStatus: cancelled ? PaymentStatus.Voided : PaymentStatus.Pending,
                currencyCode: 'JOD',
                subtotal: 4.5,
                deliveryFee: 0,
                total: 4.5,
                deliveryZoneId: null,
                deliveryZoneName: null,
                deliveryAddress: null,
                cancellationReason: null,
                createdAtUtc: '2026-12-08T00:00:00Z',
                reservationExpiresAtUtc: '2026-12-08T01:00:00Z',
                items: [],
                reservationSummary: 1,
                version: 'v1',
                fulfillmentAttempts: null,
              },
            ],
          });
        }
        if (url === '/api/stores/cedar/orders/ord-1/cancel') {
          cancelled = true;
          return jsonRes({
            id: 'ord-1',
            orderNumber: 'ORD-101',
            orderStatus: OrderStatus.Cancelled,
            fulfillmentStatus: FulfillmentStatus.Cancelled,
            paymentStatus: PaymentStatus.Voided,
            version: 'v2',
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

    await waitFor(() => expect(screen.getByText('ORD-101')).toBeInTheDocument());
    expect(screen.getByText('Store Pickup')).toBeInTheDocument();
    expect(screen.getByText('Pending')).toBeInTheDocument();

    fireEvent.click(screen.getByRole('button', { name: 'Cancel' }));
    await waitFor(() => expect(screen.getByText('Confirm Order Cancellation')).toBeInTheDocument());
    fireEvent.click(screen.getByRole('button', { name: 'Confirm Cancellation' }));

    await waitFor(() => expect(screen.getByText('Order cancelled successfully.')).toBeInTheDocument());
  });

  it('renders CustomerOrderDetailPage confirmation banner on ?confirmed=1 and handles cancellation conflict', async () => {
    window.history.replaceState(null, '', '/s/cedar/orders/ord-1?confirmed=1');
    vi.stubGlobal(
      'fetch',
      vi.fn(async (input: RequestInfo | URL) => {
        const url = String(input);
        if (url === '/api/stores/cedar/orders/ord-1') {
          return jsonRes({
            id: 'ord-1',
            storeId: 'store-1',
            customerId: 'cust-1',
            orderNumber: 'ORD-101',
            fulfillmentMode: FulfillmentMode.Delivery,
            orderStatus: OrderStatus.Pending,
            fulfillmentStatus: FulfillmentStatus.Unfulfilled,
            paymentStatus: PaymentStatus.Pending,
            currencyCode: 'JOD',
            subtotal: 9.0,
            deliveryFee: 2.0,
            total: 11.0,
            deliveryZoneId: 'z1',
            deliveryZoneName: 'Abdoun',
            deliveryAddress: 'Amman',
            cancellationReason: null,
            createdAtUtc: '2026-12-08T00:00:00Z',
            reservationExpiresAtUtc: '2026-12-08T01:00:00Z',
            items: [],
            reservationSummary: 1,
            version: 'v1',
            fulfillmentAttempts: null,
          });
        }
        if (url === '/api/stores/cedar/orders/ord-1/cancel') {
          return jsonRes({ title: 'Precondition Failed', status: 412, code: 'order_precondition_failed' }, 412);
        }
        throw new Error(`Unexpected URL: ${url}`);
      })
    );

    render(
      <AppPreferencesContext.Provider value={enPrefs}>
        <CustomerOrderDetailPage slug="cedar" orderId="ord-1" user={sampleCustomer} onNavigate={() => {}} />
      </AppPreferencesContext.Provider>
    );

    await waitFor(() =>
      expect(screen.getByText(/Order ORD-101 placed successfully/)).toBeInTheDocument()
    );
    fireEvent.click(screen.getByRole('button', { name: 'Cancel Order' }));
    fireEvent.click(screen.getByRole('button', { name: 'Confirm Cancellation' }));

    await waitFor(() => expect(screen.getByText(/This data was changed elsewhere/)).toBeInTheDocument());
  });
});
