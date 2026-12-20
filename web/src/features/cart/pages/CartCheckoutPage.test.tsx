import { act, fireEvent, render, screen, waitFor } from '@testing-library/react';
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

  it('WP-01: guards two synchronous submit events inside one act()', async () => {
    let resolveCheckout: ((res: Response) => void) | null = null;
    let checkoutCalls = 0;
    const fetchMock = vi.fn(async (input: RequestInfo | URL, init?: RequestInit) => {
      const url = String(input);
      if (url === '/api/stores/cedar/cart') return jsonRes(baseCart);
      if (url === '/api/stores/cedar/delivery-zones') return jsonRes({ zones: [{ id: 'z1', name: 'Abdoun', flatFee: 2.0 }] });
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

    const form = screen.getByRole('button', { name: 'Place Order (COD)' }).closest('form')!;
    act(() => {
      fireEvent.submit(form);
      fireEvent.submit(form);
    });

    expect(checkoutCalls).toBe(1);
    resolveCheckout!(jsonRes({ title: 'Failed', status: 503 }, 503));
    await waitFor(() => expect(screen.getByRole('button', { name: 'Place Order (COD)' })).not.toBeDisabled());
  });

  it('WP-01: retains same Idempotency-Key and payload across network error, 503, and checkout_concurrent_in_flight without clearing cart, then clears on replay success', async () => {
    const onNavigate = vi.fn();
    const attempts: Array<{ key: string | null; body: unknown }> = [];
    let cartFetches = 0;

    const createdOrder = {
      id: 'ord-replay-1',
      storeId: 'store-1',
      customerId: 'cust-1',
      orderNumber: 'ORD-R1',
      fulfillmentMode: FulfillmentMode.Delivery,
      orderStatus: 1,
      fulfillmentStatus: 1,
      paymentStatus: 1,
      currencyCode: 'JOD',
      subtotal: 9.0,
      deliveryFee: 2.0,
      total: 11.0,
      deliveryZoneId: 'z1',
      deliveryZoneName: 'Abdoun',
      deliveryAddress: 'Amman St 1',
      cancellationReason: null,
      createdAtUtc: '2026-12-20T00:00:00Z',
      reservationExpiresAtUtc: '2026-12-20T01:00:00Z',
      items: [],
      reservationSummary: 1,
      version: 'v1',
      fulfillmentAttempts: null,
    };

    const fetchMock = vi.fn(async (input: RequestInfo | URL, init?: RequestInit) => {
      const url = String(input);
      if (url === '/api/stores/cedar/cart') {
        cartFetches += 1;
        // Simulate server already committed and emptied cart on later fetches
        return jsonRes(cartFetches === 1 ? baseCart : { ...baseCart, subtotal: 0, items: [] });
      }
      if (url === '/api/stores/cedar/delivery-zones') return jsonRes({ zones: [{ id: 'z1', name: 'Abdoun', flatFee: 2.0 }] });
      if (url === '/api/stores/cedar/checkout' && init?.method === 'POST') {
        const headers = new Headers(init?.headers);
        attempts.push({ key: headers.get('Idempotency-Key'), body: JSON.parse(String(init?.body)) });
        if (attempts.length === 1) throw new TypeError('Failed to fetch');
        if (attempts.length === 2) return jsonRes({ title: 'Service Unavailable', status: 503 }, 503);
        if (attempts.length === 3) {
          return jsonRes(
            { title: 'Conflict', status: 409, code: 'checkout_concurrent_in_flight', detail: 'In progress' },
            409
          );
        }
        return jsonRes(createdOrder, 200);
      }
      throw new Error(`Unexpected ${url}`);
    });
    vi.stubGlobal('fetch', fetchMock);

    render(
      <AppPreferencesContext.Provider value={enPrefs}>
        <CartCheckoutPage slug="cedar" store={sampleStore} user={sampleCustomer} onNavigate={onNavigate} step="checkout" />
      </AppPreferencesContext.Provider>
    );

    await waitFor(() => expect(screen.getByText('Arabic Coffee')).toBeInTheDocument());
    fireEvent.change(screen.getByLabelText('Contact Phone Number'), { target: { value: '0791234567' } });
    fireEvent.change(screen.getByLabelText('Delivery Address'), { target: { value: 'Amman St 1' } });

    // 1. Network error
    fireEvent.click(screen.getByRole('button', { name: 'Place Order (COD)' }));
    await waitFor(() => expect(screen.getByRole('button', { name: 'Place Order (COD)' })).not.toBeDisabled());
    expect(screen.queryByText('Your cart is currently empty.')).not.toBeInTheDocument();
    expect(cartFetches).toBe(1);

    // 2. HTTP 503
    fireEvent.click(screen.getByRole('button', { name: 'Place Order (COD)' }));
    await waitFor(() => expect(screen.getByRole('button', { name: 'Place Order (COD)' })).not.toBeDisabled());
    expect(screen.queryByText('Your cart is currently empty.')).not.toBeInTheDocument();
    expect(cartFetches).toBe(1);

    // 3. checkout_concurrent_in_flight
    fireEvent.click(screen.getByRole('button', { name: 'Place Order (COD)' }));
    await waitFor(() => expect(screen.getByRole('button', { name: 'Place Order (COD)' })).not.toBeDisabled());
    expect(screen.queryByText('Your cart is currently empty.')).not.toBeInTheDocument();
    expect(cartFetches).toBe(1);

    // 4. Successful replay
    fireEvent.click(screen.getByRole('button', { name: 'Place Order (COD)' }));
    await waitFor(() => expect(onNavigate).toHaveBeenCalledWith('/s/cedar/orders/ord-replay-1?confirmed=1'));

    expect(attempts).toHaveLength(4);
    expect(attempts[0].key).toBeTruthy();
    expect(attempts[1].key).toBe(attempts[0].key);
    expect(attempts[2].key).toBe(attempts[0].key);
    expect(attempts[3].key).toBe(attempts[0].key);
    expect(attempts[1].body).toEqual(attempts[0].body);
    expect(attempts[2].body).toEqual(attempts[0].body);
    expect(attempts[3].body).toEqual(attempts[0].body);
  });

  it('WP-01: definitive rejection releases pending key so corrected payload gets a new key', async () => {
    const attempts: Array<{ key: string | null; body: { customerPhone: string } }> = [];
    const fetchMock = vi.fn(async (input: RequestInfo | URL, init?: RequestInit) => {
      const url = String(input);
      if (url === '/api/stores/cedar/cart') return jsonRes(baseCart);
      if (url === '/api/stores/cedar/delivery-zones') return jsonRes({ zones: [{ id: 'z1', name: 'Abdoun', flatFee: 2.0 }] });
      if (url === '/api/stores/cedar/checkout' && init?.method === 'POST') {
        const headers = new Headers(init?.headers);
        attempts.push({ key: headers.get('Idempotency-Key'), body: JSON.parse(String(init?.body)) });
        if (attempts.length === 1) {
          return jsonRes(
            { title: 'Validation Failed', status: 400, code: 'checkout_validation_failed', detail: 'Invalid phone' },
            400
          );
        }
        return jsonRes({
          id: 'ord-new-1',
          storeId: 'store-1',
          customerId: 'cust-1',
          orderNumber: 'ORD-N1',
          fulfillmentMode: FulfillmentMode.Delivery,
          orderStatus: 1,
          fulfillmentStatus: 1,
          paymentStatus: 1,
          currencyCode: 'JOD',
          subtotal: 9.0,
          deliveryFee: 2.0,
          total: 11.0,
          deliveryZoneId: 'z1',
          deliveryZoneName: 'Abdoun',
          deliveryAddress: 'Amman St 1',
          cancellationReason: null,
          createdAtUtc: '2026-12-20T00:00:00Z',
          reservationExpiresAtUtc: '2026-12-20T01:00:00Z',
          items: [],
          reservationSummary: 1,
          version: 'v1',
          fulfillmentAttempts: null,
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
    fireEvent.change(screen.getByLabelText('Contact Phone Number'), { target: { value: '0791111111' } });
    fireEvent.change(screen.getByLabelText('Delivery Address'), { target: { value: 'Amman St 1' } });

    fireEvent.click(screen.getByRole('button', { name: 'Place Order (COD)' }));
    await waitFor(() => expect(attempts).toHaveLength(1));

    await waitFor(() => expect(screen.getByLabelText('Contact Phone Number')).toBeInTheDocument());
    fireEvent.change(screen.getByLabelText('Contact Phone Number'), { target: { value: '0792222222' } });
    fireEvent.click(screen.getByRole('button', { name: 'Place Order (COD)' }));
    await waitFor(() => expect(attempts).toHaveLength(2));

    expect(attempts[1].key).not.toBe(attempts[0].key);
    expect(attempts[1].body.customerPhone).toBe('0792222222');
  });

  it('WP-05B: defaults to Pickup when deliveryEnabled is false even when delivery zones exist', async () => {
    const pickupOnlyStore: PublicStoreIdentityDto = {
      ...sampleStore,
      deliveryEnabled: false,
      pickupEnabled: true,
    };

    const fetchMock = vi.fn(async (input: RequestInfo | URL) => {
      const url = String(input);
      if (url === '/api/stores/cedar/cart') return jsonRes(baseCart);
      if (url === '/api/stores/cedar/delivery-zones') return jsonRes({ zones: [{ id: 'z1', name: 'Abdoun', flatFee: 2.0 }] });
      throw new Error(`Unexpected ${url}`);
    });
    vi.stubGlobal('fetch', fetchMock);

    render(
      <AppPreferencesContext.Provider value={enPrefs}>
        <CartCheckoutPage slug="cedar" store={pickupOnlyStore} user={sampleCustomer} onNavigate={() => {}} step="checkout" />
      </AppPreferencesContext.Provider>
    );

    await waitFor(() => expect(screen.getByText('Arabic Coffee')).toBeInTheDocument());
    expect(screen.getByRole('radio', { name: 'Store Pickup' })).toBeChecked();
  });

  it('WP-01 (Critical Reload Recovery): survives unmount/remount with empty server cart, replays exact key and payload, and navigates to original order', async () => {
    sessionStorage.clear();
    const onNavigate = vi.fn();
    const checkoutRequests: Array<{ key: string | null; body: unknown }> = [];
    let cartEmpty = false;

    const committedOrder = {
      id: 'ord-committed-999',
      storeId: 'store-1',
      customerId: 'cust-1',
      orderNumber: 'ORD-999',
      fulfillmentMode: FulfillmentMode.Delivery,
      orderStatus: 1,
      fulfillmentStatus: 1,
      paymentStatus: 1,
      currencyCode: 'JOD',
      subtotal: 9.0,
      deliveryFee: 2.0,
      total: 11.0,
      deliveryZoneId: 'z1',
      deliveryZoneName: 'Abdoun',
      deliveryAddress: 'Rainbow St 42',
      cancellationReason: null,
      createdAtUtc: '2026-12-20T00:00:00Z',
      reservationExpiresAtUtc: '2026-12-20T01:00:00Z',
      items: [],
      reservationSummary: 1,
      version: 'v1',
      fulfillmentAttempts: null,
    };

    const fetchMock = vi.fn(async (input: RequestInfo | URL, init?: RequestInit) => {
      const url = String(input);
      if (url === '/api/stores/cedar/cart') {
        return jsonRes(cartEmpty ? { ...baseCart, subtotal: 0, items: [] } : baseCart);
      }
      if (url === '/api/stores/cedar/delivery-zones') {
        return jsonRes({ zones: [{ id: 'z1', name: 'Abdoun', flatFee: 2.0 }] });
      }
      if (url === '/api/stores/cedar/checkout' && init?.method === 'POST') {
        const headers = new Headers(init?.headers);
        checkoutRequests.push({
          key: headers.get('Idempotency-Key'),
          body: JSON.parse(String(init?.body)),
        });
        if (checkoutRequests.length === 1) {
          // Server commits and empties cart, but HTTP response is lost!
          cartEmpty = true;
          throw new TypeError('Failed to fetch');
        }
        // Second call replays the exact original committed order
        return jsonRes(committedOrder, 200);
      }
      throw new Error(`Unexpected ${url}`);
    });
    vi.stubGlobal('fetch', fetchMock);

    // First mount: customer submits checkout and loses response after server commit
    const firstRender = render(
      <AppPreferencesContext.Provider value={enPrefs}>
        <CartCheckoutPage slug="cedar" store={sampleStore} user={sampleCustomer} onNavigate={onNavigate} step="checkout" />
      </AppPreferencesContext.Provider>
    );

    await waitFor(() => expect(screen.getByText('Arabic Coffee')).toBeInTheDocument());
    fireEvent.change(screen.getByLabelText('Contact Phone Number'), { target: { value: '0795556677' } });
    fireEvent.change(screen.getByLabelText('Delivery Address'), { target: { value: 'Rainbow St 42' } });
    fireEvent.click(screen.getByRole('button', { name: 'Place Order (COD)' }));
    await waitFor(() => expect(checkoutRequests).toHaveLength(1));
    await waitFor(() => expect(screen.getByRole('button', { name: 'Place Order (COD)' })).not.toBeDisabled());

    // Simulate page reload (unmount + remount); backend now returns EMPTY cart!
    firstRender.unmount();

    render(
      <AppPreferencesContext.Provider value={enPrefs}>
        <CartCheckoutPage slug="cedar" store={sampleStore} user={sampleCustomer} onNavigate={onNavigate} step="checkout" />
      </AppPreferencesContext.Provider>
    );

    // Must NOT display the ordinary empty-cart state while an unresolved checkout exists
    await waitFor(() => expect(screen.getByRole('button', { name: /Retry.*Recover Order/i })).toBeInTheDocument());
    expect(screen.queryByText('Your cart is currently empty.')).not.toBeInTheDocument();

    // Refresh Cart must NOT silently delete the unresolved pending operation
    fireEvent.click(screen.getByRole('button', { name: 'Refresh Cart' }));
    await waitFor(() => expect(screen.getByRole('button', { name: /Retry.*Recover Order/i })).toBeInTheDocument());

    // Recovery action replays the EXACT original key and payload even though cart is empty
    fireEvent.click(screen.getByRole('button', { name: /Retry.*Recover Order/i }));
    await waitFor(() => expect(onNavigate).toHaveBeenCalledWith('/s/cedar/orders/ord-committed-999?confirmed=1'));

    expect(checkoutRequests).toHaveLength(2);
    expect(checkoutRequests[0].key).toBeTruthy();
    expect(checkoutRequests[1].key).toBe(checkoutRequests[0].key);
    expect(checkoutRequests[1].body).toEqual(checkoutRequests[0].body);

    // After confirmed replay, pending operation is cleared
    expect(sessionStorage.getItem('retailflow.checkout-operation.v1:cedar:cust-1')).toBeNull();
  });

  it('WP-01: scopes pending checkout operations strictly by store and user', async () => {
    sessionStorage.clear();
    const otherUser = { ...sampleCustomer, userId: 'cust-other' };
    sessionStorage.setItem(
      'retailflow.checkout-operation.v1:cedar:cust-1',
      JSON.stringify({
        idempotencyKey: 'key-for-cust-1',
        payload: {
          fulfillmentMode: FulfillmentMode.Delivery,
          deliveryZoneId: 'z1',
          deliveryAddress: 'Secret Address',
          customerPhone: '0790000000',
        },
        createdAtUtc: new Date().toISOString(),
      })
    );

    const fetchMock = vi.fn(async (input: RequestInfo | URL) => {
      const url = String(input);
      if (url === '/api/stores/cedar/cart') return jsonRes({ ...baseCart, subtotal: 0, items: [] });
      if (url === '/api/stores/cedar/delivery-zones') return jsonRes({ zones: [] });
      if (url === '/api/stores/other-store/cart') return jsonRes({ ...baseCart, subtotal: 0, items: [] });
      if (url === '/api/stores/other-store/delivery-zones') return jsonRes({ zones: [] });
      throw new Error(`Unexpected ${url}`);
    });
    vi.stubGlobal('fetch', fetchMock);

    // Different user on same store must NOT see cust-1's recovery UI
    const r1 = render(
      <AppPreferencesContext.Provider value={enPrefs}>
        <CartCheckoutPage slug="cedar" store={sampleStore} user={otherUser} onNavigate={() => {}} step="checkout" />
      </AppPreferencesContext.Provider>
    );
    await waitFor(() => expect(screen.getByText('Your cart is currently empty.')).toBeInTheDocument());
    expect(screen.queryByRole('button', { name: /Retry.*Recover Order/i })).not.toBeInTheDocument();
    r1.unmount();

    // Same user on different store must NOT see cedar's recovery UI
    render(
      <AppPreferencesContext.Provider value={enPrefs}>
        <CartCheckoutPage slug="other-store" store={sampleStore} user={sampleCustomer} onNavigate={() => {}} step="checkout" />
      </AppPreferencesContext.Provider>
    );
    await waitFor(() => expect(screen.getByText('Your cart is currently empty.')).toBeInTheDocument());
    expect(screen.queryByRole('button', { name: /Retry.*Recover Order/i })).not.toBeInTheDocument();
  });

  it('WP-01D: locks checkout form inputs and displays original immutable values while a pending checkout operation is unresolved', async () => {
    sessionStorage.clear();
    const attempts: Array<{ key: string | null; body: { customerPhone: string; deliveryAddress: string } }> = [];
    const fetchMock = vi.fn(async (input: RequestInfo | URL, init?: RequestInit) => {
      const url = String(input);
      if (url === '/api/stores/cedar/cart') return jsonRes(baseCart);
      if (url === '/api/stores/cedar/delivery-zones') return jsonRes({ zones: [{ id: 'z1', name: 'Abdoun', flatFee: 2.0 }] });
      if (url === '/api/stores/cedar/checkout' && init?.method === 'POST') {
        const headers = new Headers(init?.headers);
        attempts.push({ key: headers.get('Idempotency-Key'), body: JSON.parse(String(init?.body)) });
        if (attempts.length === 1) return jsonRes({ title: 'Service Unavailable', status: 503 }, 503);
        return jsonRes({
          id: 'ord-locked-1',
          storeId: 'store-1',
          customerId: 'cust-1',
          orderNumber: 'ORD-L1',
          fulfillmentMode: FulfillmentMode.Delivery,
          orderStatus: 1,
          fulfillmentStatus: 1,
          paymentStatus: 1,
          currencyCode: 'JOD',
          subtotal: 9.0,
          deliveryFee: 2.0,
          total: 11.0,
          deliveryZoneId: 'z1',
          deliveryZoneName: 'Abdoun',
          deliveryAddress: 'Original Address',
          cancellationReason: null,
          createdAtUtc: '2026-12-20T00:00:00Z',
          reservationExpiresAtUtc: '2026-12-20T01:00:00Z',
          items: [],
          reservationSummary: 1,
          version: 'v1',
          fulfillmentAttempts: null,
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
    fireEvent.change(screen.getByLabelText('Contact Phone Number'), { target: { value: '0791112233' } });
    fireEvent.change(screen.getByLabelText('Delivery Address'), { target: { value: 'Original Address' } });

    fireEvent.click(screen.getByRole('button', { name: 'Place Order (COD)' }));
    await waitFor(() => expect(attempts).toHaveLength(1));
    await waitFor(() => expect(screen.getByRole('button', { name: 'Place Order (COD)' })).not.toBeDisabled());

    // All form fields must be disabled while unresolved!
    expect(screen.getByLabelText('Contact Phone Number')).toBeDisabled();
    expect(screen.getByLabelText('Delivery Address')).toBeDisabled();
    expect(screen.getByRole('radio', { name: 'Delivery' })).toBeDisabled();
    expect(screen.getByRole('radio', { name: 'Store Pickup' })).toBeDisabled();

    fireEvent.click(screen.getByRole('button', { name: 'Place Order (COD)' }));
    await waitFor(() => expect(attempts).toHaveLength(2));

    expect(attempts[1].key).toBe(attempts[0].key);
    expect(attempts[1].body.customerPhone).toBe('0791112233');
    expect(attempts[1].body.deliveryAddress).toBe('Original Address');
  });

  it('WP-01A/D: blocks Checkout HTTP dispatch when storage write throws QuotaExceededError and locks cart when corrupted', async () => {
    sessionStorage.clear();
    let checkoutCalls = 0;
    const setItemSpy = vi.spyOn(Storage.prototype, 'setItem').mockImplementation(() => {
      throw new DOMException('Quota exceeded', 'QuotaExceededError');
    });

    const fetchMock = vi.fn(async (input: RequestInfo | URL, init?: RequestInit) => {
      const url = String(input);
      if (url === '/api/stores/cedar/cart') return jsonRes(baseCart);
      if (url === '/api/stores/cedar/delivery-zones') return jsonRes({ zones: [{ id: 'z1', name: 'Abdoun', flatFee: 2.0 }] });
      if (url === '/api/stores/cedar/checkout' && init?.method === 'POST') {
        checkoutCalls += 1;
        return jsonRes({}, 200);
      }
      throw new Error(`Unexpected ${url}`);
    });
    vi.stubGlobal('fetch', fetchMock);

    const first = render(
      <AppPreferencesContext.Provider value={enPrefs}>
        <CartCheckoutPage slug="cedar" store={sampleStore} user={sampleCustomer} onNavigate={() => {}} step="checkout" />
      </AppPreferencesContext.Provider>
    );
    await waitFor(() => expect(screen.getByText('Arabic Coffee')).toBeInTheDocument());
    fireEvent.change(screen.getByLabelText('Contact Phone Number'), { target: { value: '0791112233' } });
    fireEvent.change(screen.getByLabelText('Delivery Address'), { target: { value: 'Amman' } });
    fireEvent.click(screen.getByRole('button', { name: 'Place Order (COD)' }));

    await waitFor(() => expect(screen.getByText(/Could not durably save checkout recovery state/i)).toBeInTheDocument());
    expect(checkoutCalls).toBe(0);

    first.unmount();
    setItemSpy.mockRestore();

    // Corrupted record locks cart mutations and blocks new checkout without erasing record
    sessionStorage.setItem('retailflow.checkout-operation.v1:cedar:cust-1', '{corrupted-json');
    render(
      <AppPreferencesContext.Provider value={enPrefs}>
        <CartCheckoutPage slug="cedar" store={sampleStore} user={sampleCustomer} onNavigate={() => {}} step="cart" />
      </AppPreferencesContext.Provider>
    );
    await waitFor(() => expect(screen.getByText(/Recovery data for a previous checkout is corrupted/i)).toBeInTheDocument());
    expect(screen.getByRole('button', { name: 'Clear Cart' })).toBeDisabled();
    expect(screen.getByRole('button', { name: 'Increase quantity of Arabic Coffee' })).toBeDisabled();
    expect(screen.getByRole('button', { name: 'Remove Arabic Coffee' })).toBeDisabled();
    expect(sessionStorage.getItem('retailflow.checkout-operation.v1:cedar:cust-1')).toBe('{corrupted-json');
  });

  it('WP-01E: retains pending operation across real HTTP 401 and 403 responses without auto-retry loop, then replays same key on recovery', async () => {
    sessionStorage.clear();
    const onNavigate = vi.fn();
    const attempts: Array<{ key: string | null; body: unknown }> = [];
    const fetchMock = vi.fn(async (input: RequestInfo | URL, init?: RequestInit) => {
      const url = String(input);
      if (url === '/api/stores/cedar/cart') return jsonRes(baseCart);
      if (url === '/api/stores/cedar/delivery-zones') return jsonRes({ zones: [{ id: 'z1', name: 'Abdoun', flatFee: 2.0 }] });
      if (url === '/api/stores/cedar/checkout' && init?.method === 'POST') {
        const headers = new Headers(init?.headers);
        attempts.push({ key: headers.get('Idempotency-Key'), body: JSON.parse(String(init?.body)) });
        if (attempts.length === 1) return jsonRes({ title: 'Service Unavailable', status: 503 }, 503);
        if (attempts.length === 2) return jsonRes({ title: 'Unauthorized', status: 401 }, 401);
        if (attempts.length === 3) return jsonRes({ title: 'Forbidden', status: 403 }, 403);
        return jsonRes({
          id: 'ord-auth-recovered',
          storeId: 'store-1',
          customerId: 'cust-1',
          orderNumber: 'ORD-AUTH',
          fulfillmentMode: FulfillmentMode.Delivery,
          orderStatus: 1,
          fulfillmentStatus: 1,
          paymentStatus: 1,
          currencyCode: 'JOD',
          subtotal: 9.0,
          deliveryFee: 2.0,
          total: 11.0,
          deliveryZoneId: 'z1',
          deliveryZoneName: 'Abdoun',
          deliveryAddress: 'Amman Auth',
          cancellationReason: null,
          createdAtUtc: '2026-12-20T00:00:00Z',
          reservationExpiresAtUtc: '2026-12-20T01:00:00Z',
          items: [],
          reservationSummary: 1,
          version: 'v1',
          fulfillmentAttempts: null,
        });
      }
      throw new Error(`Unexpected ${url}`);
    });
    vi.stubGlobal('fetch', fetchMock);

    render(
      <AppPreferencesContext.Provider value={enPrefs}>
        <CartCheckoutPage slug="cedar" store={sampleStore} user={sampleCustomer} onNavigate={onNavigate} step="checkout" />
      </AppPreferencesContext.Provider>
    );

    await waitFor(() => expect(screen.getByText('Arabic Coffee')).toBeInTheDocument());
    fireEvent.change(screen.getByLabelText('Contact Phone Number'), { target: { value: '0793334455' } });
    fireEvent.change(screen.getByLabelText('Delivery Address'), { target: { value: 'Amman Auth' } });

    // 1. 503 -> retained
    fireEvent.click(screen.getByRole('button', { name: 'Place Order (COD)' }));
    await waitFor(() => expect(attempts).toHaveLength(1));
    await waitFor(() => expect(screen.getByRole('button', { name: 'Place Order (COD)' })).not.toBeDisabled());
    expect(sessionStorage.getItem('retailflow.checkout-operation.v1:cedar:cust-1')).not.toBeNull();

    // 2. Real HTTP 401 -> retained, no auto-retry
    fireEvent.click(screen.getByRole('button', { name: 'Place Order (COD)' }));
    await waitFor(() => expect(attempts).toHaveLength(2));
    await waitFor(() => expect(screen.getByRole('button', { name: 'Place Order (COD)' })).not.toBeDisabled());
    expect(sessionStorage.getItem('retailflow.checkout-operation.v1:cedar:cust-1')).not.toBeNull();

    // 3. Real HTTP 403 -> retained, no auto-retry
    fireEvent.click(screen.getByRole('button', { name: 'Place Order (COD)' }));
    await waitFor(() => expect(attempts).toHaveLength(3));
    await waitFor(() => expect(screen.getByRole('button', { name: 'Place Order (COD)' })).not.toBeDisabled());
    expect(sessionStorage.getItem('retailflow.checkout-operation.v1:cedar:cust-1')).not.toBeNull();

    // 4. Recovery succeeds with exact same key & payload
    fireEvent.click(screen.getByRole('button', { name: 'Place Order (COD)' }));
    await waitFor(() => expect(onNavigate).toHaveBeenCalledWith('/s/cedar/orders/ord-auth-recovered?confirmed=1'));

    expect(attempts).toHaveLength(4);
    expect(attempts[1].key).toBe(attempts[0].key);
    expect(attempts[2].key).toBe(attempts[0].key);
    expect(attempts[3].key).toBe(attempts[0].key);
    expect(attempts[3].body).toEqual(attempts[0].body);
    expect(sessionStorage.getItem('retailflow.checkout-operation.v1:cedar:cust-1')).toBeNull();
  });

  it('WP-01F: resolves expired pending operation via server endpoint (Unresolved stays locked; Completed navigates and clears)', async () => {
    sessionStorage.clear();
    const onNavigate = vi.fn();
    const expiredKey = 'expired-key-1';
    let resolveStep = 0;

    sessionStorage.setItem(
      'retailflow.checkout-operation.v1:cedar:cust-1',
      JSON.stringify({
        idempotencyKey: expiredKey,
        payload: {
          fulfillmentMode: FulfillmentMode.Delivery,
          deliveryZoneId: 'z1',
          deliveryAddress: 'Old Address',
          customerPhone: '0790001122',
        },
        createdAtUtc: new Date(Date.now() - 24 * 60 * 60 * 1000).toISOString(),
      })
    );

    const fetchMock = vi.fn(async (input: RequestInfo | URL, init?: RequestInit) => {
      const url = String(input);
      if (url === '/api/stores/cedar/cart') return jsonRes({ ...baseCart, subtotal: 0, items: [] });
      if (url === '/api/stores/cedar/delivery-zones') return jsonRes({ zones: [] });
      if (url === '/api/stores/cedar/checkout/resolve' && init?.method === 'POST') {
        resolveStep += 1;
        expect(JSON.parse(String(init?.body))).toEqual({ idempotencyKey: expiredKey });
        if (resolveStep === 1) {
          return jsonRes({ status: 4, order: null, detail: 'Unresolved' });
        }
        return jsonRes({
          status: 1,
          order: {
            id: 'ord-server-resolved-1',
            storeId: 'store-1',
            customerId: 'cust-1',
            orderNumber: 'ORD-RES-1',
            fulfillmentMode: FulfillmentMode.Delivery,
            orderStatus: 1,
            fulfillmentStatus: 1,
            paymentStatus: 1,
            currencyCode: 'JOD',
            subtotal: 9.0,
            deliveryFee: 2.0,
            total: 11.0,
            deliveryZoneId: 'z1',
            deliveryZoneName: 'Abdoun',
            deliveryAddress: 'Old Address',
            cancellationReason: null,
            createdAtUtc: '2026-12-19T00:00:00Z',
            reservationExpiresAtUtc: '2026-12-20T00:00:00Z',
            items: [],
            reservationSummary: 1,
            version: 'v1',
            fulfillmentAttempts: null,
          },
        });
      }
      throw new Error(`Unexpected ${url}`);
    });
    vi.stubGlobal('fetch', fetchMock);

    render(
      <AppPreferencesContext.Provider value={enPrefs}>
        <CartCheckoutPage slug="cedar" store={sampleStore} user={sampleCustomer} onNavigate={onNavigate} step="checkout" />
      </AppPreferencesContext.Provider>
    );

    await waitFor(() => expect(screen.getByText('Previous Recovery Window Expired')).toBeInTheDocument());
    expect(screen.queryByRole('button', { name: 'Dismiss Expired Attempt' })).not.toBeInTheDocument();

    // 1. Server returns Unresolved -> MUST stay locked and keep pending key
    fireEvent.click(screen.getByRole('button', { name: 'Check Order Status on Server' }));
    await waitFor(() => expect(screen.getByText(/could not definitively prove the outcome/i)).toBeInTheDocument());
    expect(sessionStorage.getItem('retailflow.checkout-operation.v1:cedar:cust-1')).not.toBeNull();

    // 2. Server returns Completed -> navigates to original order and clears key
    fireEvent.click(screen.getByRole('button', { name: 'Check Order Status on Server' }));
    await waitFor(() => expect(onNavigate).toHaveBeenCalledWith('/s/cedar/orders/ord-server-resolved-1?confirmed=1'));
    expect(sessionStorage.getItem('retailflow.checkout-operation.v1:cedar:cust-1')).toBeNull();
  });

  it('WP-01G: locks cart mutations and shows Re-check Storage when sessionStorage is unavailable', async () => {
    const getItemSpy = vi.spyOn(Storage.prototype, 'getItem').mockImplementation(() => {
      throw new DOMException('Blocked', 'SecurityError');
    });

    const fetchMock = vi.fn(async (input: RequestInfo | URL) => {
      const url = String(input);
      if (url === '/api/stores/cedar/cart') return jsonRes(baseCart);
      if (url === '/api/stores/cedar/delivery-zones') return jsonRes({ zones: [] });
      throw new Error(`Unexpected ${url}`);
    });
    vi.stubGlobal('fetch', fetchMock);

    render(
      <AppPreferencesContext.Provider value={enPrefs}>
        <CartCheckoutPage slug="cedar" store={sampleStore} user={sampleCustomer} onNavigate={() => {}} step="cart" />
      </AppPreferencesContext.Provider>
    );

    await waitFor(() => expect(screen.getByRole('button', { name: 'Re-check Storage' })).toBeInTheDocument());
    expect(screen.getByRole('button', { name: 'Clear Cart' })).toBeDisabled();
    expect(screen.getByRole('button', { name: 'Increase quantity of Arabic Coffee' })).toBeDisabled();
    expect(screen.getByRole('button', { name: 'Remove Arabic Coffee' })).toBeDisabled();

    // Restore storage and click Re-check -> unlocks cart
    getItemSpy.mockRestore();
    sessionStorage.clear();
    fireEvent.click(screen.getByRole('button', { name: 'Re-check Storage' }));
    await waitFor(() => expect(screen.getByRole('button', { name: 'Clear Cart' })).not.toBeDisabled());
  });

  it('WP-01H: SafeToRetrySameOperation (status 5) unlocks exact replay of expired operation with original key and payload', async () => {
    sessionStorage.clear();
    const expiredKey = 'expired-safe-retry-key';
    const savedPayload = {
      fulfillmentMode: FulfillmentMode.Delivery,
      deliveryZoneId: 'z1',
      deliveryAddress: 'Rainbow St 44',
      customerPhone: '0791234567',
    };
    sessionStorage.setItem(
      'retailflow.checkout-operation.v1:cedar:cust-1',
      JSON.stringify({
        idempotencyKey: expiredKey,
        payload: savedPayload,
        createdAtUtc: new Date(Date.now() - 25 * 60 * 60 * 1000).toISOString(),
      })
    );

    const onNavigate = vi.fn();
    const checkoutCalls: Array<{ key: string | null; body: unknown }> = [];
    const fetchMock = vi.fn(async (input: RequestInfo | URL, init?: RequestInit) => {
      const url = String(input);
      if (url === '/api/stores/cedar/cart') return jsonRes(baseCart);
      if (url === '/api/stores/cedar/delivery-zones') return jsonRes({ zones: [{ id: 'z1', name: 'Abdoun', flatFee: 2.0 }] });
      if (url === '/api/stores/cedar/checkout/resolve' && init?.method === 'POST') {
        return jsonRes({ status: 5, order: null, detail: 'Lease expired safely.' });
      }
      if (url === '/api/stores/cedar/checkout' && init?.method === 'POST') {
        const headers = new Headers(init?.headers);
        checkoutCalls.push({ key: headers.get('Idempotency-Key'), body: JSON.parse(String(init?.body)) });
        return jsonRes({
          id: 'ord-safe-retry-1',
          storeId: 'store-1',
          customerId: 'cust-1',
          orderNumber: 'ORD-SR1',
          fulfillmentMode: FulfillmentMode.Delivery,
          orderStatus: 1,
          fulfillmentStatus: 1,
          paymentStatus: 1,
          currencyCode: 'JOD',
          subtotal: 20,
          deliveryFee: 2,
          total: 22,
          createdAtUtc: new Date().toISOString(),
          reservationExpiresAtUtc: new Date().toISOString(),
          items: [],
        }, 201);
      }
      throw new Error(`Unexpected ${url}`);
    });
    vi.stubGlobal('fetch', fetchMock);

    render(
      <AppPreferencesContext.Provider value={enPrefs}>
        <CartCheckoutPage slug="cedar" store={sampleStore} user={sampleCustomer} onNavigate={onNavigate} step="checkout" />
      </AppPreferencesContext.Provider>
    );

    await waitFor(() => expect(screen.getByRole('button', { name: 'Check Order Status on Server' })).toBeInTheDocument());
    // Before server verification, main submit button is disabled for expired operation
    expect(screen.getByRole('button', { name: 'Place Order (COD)' })).toBeDisabled();

    fireEvent.click(screen.getByRole('button', { name: 'Check Order Status on Server' }));
    await waitFor(() => expect(screen.getByRole('button', { name: 'Retry Saved Operation' })).toBeInTheDocument());

    fireEvent.click(screen.getByRole('button', { name: 'Retry Saved Operation' }));
    await waitFor(() => expect(onNavigate).toHaveBeenCalledWith('/s/cedar/orders/ord-safe-retry-1?confirmed=1'));

    expect(checkoutCalls).toHaveLength(1);
    expect(checkoutCalls[0].key).toBe(expiredKey);
    expect(checkoutCalls[0].body).toEqual(savedPayload);
    expect(sessionStorage.getItem('retailflow.checkout-operation.v1:cedar:cust-1')).toBeNull();
  });
});
