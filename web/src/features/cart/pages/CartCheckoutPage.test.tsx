import { fireEvent, render, screen, waitFor } from '@testing-library/react';
import { afterEach, describe, expect, it, vi } from 'vitest';
import {
  AppRole,
  FulfillmentMode,
  StoreType,
  type PublicStoreIdentityDto,
} from '@/api/contracts';
import { AppPreferencesContext, type AppPreferencesContextValue } from '@/lib/app-preferences';
import { CartCheckoutPage } from '@/features/cart/pages/CartCheckoutPage';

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
  primaryColor: '#8A2432',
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

const baseCart = {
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
};

describe('STORE-FE-02 CartCheckoutPage', () => {
  afterEach(() => {
    vi.unstubAllGlobals();
    vi.restoreAllMocks();
  });

  it('updates item quantity via stepper, removes item, and handles mutation error', async () => {
    let failNextRemove = true;
    const fetchMock = vi.fn(async (input: RequestInfo | URL, init?: RequestInit) => {
      const url = String(input);
      const method = init?.method ?? 'GET';
      if (url === '/api/stores/cedar/cart' && method === 'GET') {
        return jsonRes(baseCart);
      }
      if (url === '/api/stores/cedar/delivery-zones') {
        return jsonRes({ zones: [{ id: 'z1', name: 'Abdoun', flatFee: 2.0 }] });
      }
      if (url === '/api/stores/cedar/cart/items' && method === 'PUT') {
        const headers = new Headers(init?.headers);
        expect(headers.get('If-Match')).toBe('"v1"');
        const body = JSON.parse(String(init?.body));
        expect(body).toEqual({ productId: 'p1', quantity: 3, variantId: null });
        return jsonRes({
          ...baseCart,
          subtotal: 13.5,
          items: [{ ...baseCart.items[0], quantity: 3, lineTotal: 13.5 }],
          version: 'v2',
        });
      }
      if (url === '/api/stores/cedar/cart/items/p1' && method === 'DELETE') {
        if (failNextRemove) {
          failNextRemove = false;
          return jsonRes({ title: 'Conflict', status: 409 }, 409);
        }
        return jsonRes({ ...baseCart, subtotal: 0, items: [], version: 'v3' });
      }
      throw new Error(`Unexpected ${method} ${url}`);
    });
    vi.stubGlobal('fetch', fetchMock);

    render(
      <AppPreferencesContext.Provider value={enPrefs}>
        <CartCheckoutPage slug="cedar" store={sampleStore} user={sampleCustomer} onNavigate={() => {}} />
      </AppPreferencesContext.Provider>
    );

    await waitFor(() => expect(screen.getByText('Arabic Coffee')).toBeInTheDocument());
    expect(screen.getByText('COF-1')).toBeInTheDocument();

    // Increase quantity 2 -> 3
    fireEvent.click(screen.getByRole('button', { name: 'Increase quantity of Arabic Coffee' }));
    await waitFor(() => expect(screen.getByText('Quantity updated.')).toBeInTheDocument());

    // First remove fails -> shows error
    fireEvent.click(screen.getByRole('button', { name: 'Remove Arabic Coffee' }));
    await waitFor(() => expect(screen.getByRole('button', { name: 'Refresh Cart' })).toBeInTheDocument());

    // Second remove succeeds -> empty cart
    fireEvent.click(screen.getByRole('button', { name: 'Remove Arabic Coffee' }));
    await waitFor(() => expect(screen.getByText('Your cart is currently empty.')).toBeInTheDocument());
  });

  it('validates delivery address, preserves input across Pickup toggle, and submits Pickup without delivery fields', async () => {
    const onNavigate = vi.fn();
    let checkoutBody: unknown = null;
    const fetchMock = vi.fn(async (input: RequestInfo | URL, init?: RequestInit) => {
      const url = String(input);
      const method = init?.method ?? 'GET';
      if (url === '/api/stores/cedar/cart' && method === 'GET') {
        return jsonRes(baseCart);
      }
      if (url === '/api/stores/cedar/delivery-zones') {
        return jsonRes({ zones: [{ id: 'z1', name: 'Abdoun', flatFee: 2.0 }] });
      }
      if (url === '/api/stores/cedar/checkout' && method === 'POST') {
        checkoutBody = JSON.parse(String(init?.body));
        return jsonRes({
          id: 'ord-200',
          storeId: 'store-1',
          customerId: 'cust-1',
          orderNumber: 'ORD-200',
          fulfillmentMode: FulfillmentMode.Pickup,
          orderStatus: 1,
          fulfillmentStatus: 1,
          paymentStatus: 1,
          currencyCode: 'JOD',
          subtotal: 9.0,
          deliveryFee: 0,
          total: 9.0,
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
        });
      }
      throw new Error(`Unexpected ${method} ${url}`);
    });
    vi.stubGlobal('fetch', fetchMock);

    render(
      <AppPreferencesContext.Provider value={enPrefs}>
        <CartCheckoutPage slug="cedar" store={sampleStore} user={sampleCustomer} onNavigate={onNavigate} step="checkout" />
      </AppPreferencesContext.Provider>
    );

    await waitFor(() => expect(screen.getByText('Arabic Coffee')).toBeInTheDocument());

    // Add the contact number used for order verification; delivery address is still empty.
    fireEvent.change(screen.getByLabelText('Contact Phone Number'), { target: { value: '0791234567' } });

    // Submit with empty delivery address -> shows validation error
    fireEvent.click(screen.getByRole('button', { name: 'Place Order (COD)' }));
    await waitFor(() =>
      expect(screen.getByText('Select an active delivery zone and enter a delivery address.')).toBeInTheDocument()
    );

    // Enter address, switch to Pickup, switch back to Delivery -> address is preserved
    const addrInput = screen.getByLabelText('Delivery Address') as HTMLTextAreaElement;
    fireEvent.change(addrInput, { target: { value: 'Rainbow St 10' } });

    fireEvent.click(screen.getByRole('radio', { name: 'Store Pickup' }));
    expect(screen.queryByLabelText('Delivery Address')).not.toBeInTheDocument();
    expect(screen.getByText(/Amman, 7th Circle/)).toBeInTheDocument();

    fireEvent.click(screen.getByRole('radio', { name: 'Delivery' }));
    expect((screen.getByLabelText('Delivery Address') as HTMLTextAreaElement).value).toBe('Rainbow St 10');

    // Switch back to Pickup and submit -> delivery fields are null
    fireEvent.click(screen.getByRole('radio', { name: 'Store Pickup' }));
    fireEvent.click(screen.getByRole('button', { name: 'Place Order (COD)' }));

    await waitFor(() => expect(onNavigate).toHaveBeenCalledWith('/s/cedar/orders/ord-200?confirmed=1'));
    expect(checkoutBody).toEqual({
      fulfillmentMode: FulfillmentMode.Pickup,
      deliveryZoneId: null,
      deliveryAddress: null,
      customerPhone: '0791234567',
    });
  });

  it('prevents duplicate checkout submissions while in-flight and handles inventory conflict', async () => {
    let resolveCheckout: ((res: Response) => void) | null = null;
    let checkoutCalls = 0;
    const fetchMock = vi.fn(async (input: RequestInfo | URL, init?: RequestInit) => {
      const url = String(input);
      if (url === '/api/stores/cedar/cart') {
        return jsonRes(baseCart);
      }
      if (url === '/api/stores/cedar/delivery-zones') {
        return jsonRes({ zones: [{ id: 'z1', name: 'Abdoun', flatFee: 2.0 }] });
      }
      if (url === '/api/stores/cedar/checkout' && init?.method === 'POST') {
        checkoutCalls += 1;
        return new Promise<Response>(resolve => {
          resolveCheckout = resolve;
        });
      }
      throw new Error(`Unexpected ${url}`);
    });
    vi.stubGlobal('fetch', fetchMock);

    render(
      <AppPreferencesContext.Provider value={enPrefs}>
        <CartCheckoutPage slug="cedar" store={sampleStore} user={sampleCustomer} onNavigate={() => {}} step="checkout" />
      </AppPreferencesContext.Provider>
    );

    await waitFor(() => expect(screen.getByText('Arabic Coffee')).toBeInTheDocument());
    fireEvent.change(screen.getByLabelText('Contact Phone Number'), { target: { value: '0791234567' } });
    fireEvent.change(screen.getByLabelText('Delivery Address'), { target: { value: 'Amman' } });

    const submitBtn = screen.getByRole('button', { name: 'Place Order (COD)' });
    fireEvent.click(submitBtn);
    expect(screen.getByRole('button', { name: 'Placing Order...' })).toBeDisabled();
    fireEvent.click(screen.getByRole('button', { name: 'Placing Order...' }));
    expect(checkoutCalls).toBe(1);

    resolveCheckout!(jsonRes({ title: 'Insufficient inventory', status: 409 }, 409));
    await waitFor(() => expect(screen.getByRole('button', { name: 'Refresh Cart' })).toBeInTheDocument());
  });
});
