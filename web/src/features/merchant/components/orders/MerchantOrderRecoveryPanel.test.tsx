import { act, fireEvent, render, screen, waitFor } from '@testing-library/react';
import { afterEach, describe, expect, it, vi } from 'vitest';
import {
  DeliveryFailureCategory,
  DeliveryFailureReasonCode,
  FulfillmentAttemptStatus,
  FulfillmentMode,
  FulfillmentStatus,
  InventoryReservationStatus,
  OrderReservationSummary,
  OrderStatus,
  PaymentStatus,
  ReturnDisposition,
  type OrderDto,
} from '@/api/contracts';
import { AppPreferencesContext, type AppPreferencesContextValue } from '@/lib/app-preferences';
import { MerchantOrderRecoveryPanel } from '@/features/merchant/components/orders/MerchantOrderRecoveryPanel';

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

function makeFailedOrder(overrides: Partial<OrderDto> = {}): OrderDto {
  return {
    id: 'ord-1',
    storeId: 's-1',
    customerId: 'c-1',
    orderNumber: 'ORD-500',
    fulfillmentMode: FulfillmentMode.Delivery,
    orderStatus: OrderStatus.Confirmed,
    fulfillmentStatus: FulfillmentStatus.Failed,
    paymentStatus: PaymentStatus.Pending,
    currencyCode: 'JOD',
    subtotal: 10,
    deliveryFee: 2,
    total: 12,
    deliveryZoneId: 'z-1',
    deliveryZoneName: 'Abdoun',
    deliveryAddress: 'Old Address',
    cancellationReason: null,
    createdAtUtc: '2026-12-08T00:00:00Z',
    reservationExpiresAtUtc: '2026-12-08T01:00:00Z',
    items: [
      {
        orderItemId: 'oi-1',
        productId: 'p-1',
        productName: 'Arabic Coffee',
        sku: 'COF-1',
        unitPrice: 5,
        quantity: 2,
        lineTotal: 10,
        reservationStatus: InventoryReservationStatus.Active,
      },
    ],
    reservationSummary: OrderReservationSummary.ReturnPending,
    version: 'v5',
    fulfillmentAttempts: [
      {
        id: 'att-1',
        attemptNumber: 1,
        status: FulfillmentAttemptStatus.Failed,
        isActive: false,
        preparedAtUtc: '2026-12-08T00:10:00Z',
        dispatchedAtUtc: '2026-12-08T00:20:00Z',
        deliveredAtUtc: null,
        failedAtUtc: '2026-12-08T00:30:00Z',
        cancelledAtUtc: null,
        failureReasonCode: DeliveryFailureReasonCode.IncompleteAddress,
        failureCategory: DeliveryFailureCategory.RequiresCorrection,
        failureNote: 'Missing building number',
        resolvedAtUtc: null,
        resolvedByUserId: null,
        resolutionNote: null,
        items: [
          {
            id: 'ai-1',
            orderItemId: 'oi-1',
            productId: 'p-1',
            quantity: 2,
            returnDisposition: ReturnDisposition.Pending,
            returnedAtUtc: null,
            resolvedAtUtc: null,
            resolvedByUserId: null,
            resolutionNote: null,
          },
        ],
      },
    ],
    ...overrides,
  };
}

describe('DES-04 MerchantOrderRecoveryPanel', () => {
  afterEach(() => {
    vi.unstubAllGlobals();
    vi.restoreAllMocks();
  });

  it('blocks Retry before correction is resolved, updates destination, resolves correction, and submits disposition', async () => {
    const onOrderUpdated = vi.fn();
    const fetchMock = vi.fn(async (input: RequestInfo | URL, init?: RequestInit) => {
      const url = String(input);
      if (url === '/api/stores/cedar/merchant/delivery-zones') {
        return jsonRes([
          { id: 'z-1', storeId: 's-1', name: 'Abdoun', flatFee: 2, isEnabled: true, createdAtUtc: '', version: '1' },
        ]);
      }
      if (url === '/api/stores/cedar/merchant/orders/ord-1/delivery/destination') {
        expect(new Headers(init?.headers).get('If-Match')).toBe('"v5"');
        return jsonRes(makeFailedOrder({ deliveryAddress: 'Building 12', version: 'v6' }));
      }
      if (url === '/api/stores/cedar/merchant/orders/ord-1/delivery/correction') {
        return jsonRes(makeFailedOrder({ version: 'v6' }));
      }
      if (url === '/api/stores/cedar/merchant/orders/ord-1/inventory-disposition/resolve') {
        return jsonRes(makeFailedOrder({ version: 'v6' }));
      }
      throw new Error(`Unexpected URL: ${url}`);
    });
    vi.stubGlobal('fetch', fetchMock);

    render(
      <AppPreferencesContext.Provider value={enPrefs}>
        <MerchantOrderRecoveryPanel slug="cedar" order={makeFailedOrder()} onOrderUpdated={onOrderUpdated} />
      </AppPreferencesContext.Provider>
    );

    await waitFor(() =>
      expect(
        screen.getByText('Resolve the delivery correction before initiating a delivery retry.')
      ).toBeInTheDocument()
    );
    expect(screen.queryByRole('button', { name: 'Initiate Delivery Retry' })).not.toBeInTheDocument();

    // Update destination
    fireEvent.change(screen.getByLabelText('Delivery Address'), { target: { value: 'Building 12' } });
    fireEvent.click(screen.getByRole('button', { name: 'Save Destination' }));
    await waitFor(() =>
      expect(screen.getByText('Order delivery destination updated.')).toBeInTheDocument()
    );

    // Resolve correction
    fireEvent.change(screen.getByLabelText('Resolution Note'), { target: { value: 'Confirmed Bldg 12' } });
    fireEvent.click(screen.getByRole('button', { name: 'Resolve Correction' }));
    await waitFor(() =>
      expect(screen.getByText('Delivery correction resolved.')).toBeInTheDocument()
    );

    // Submit inventory disposition
    fireEvent.click(screen.getByRole('button', { name: 'Submit Disposition' }));
    await waitFor(() =>
      expect(screen.getByText('Inventory disposition resolved.')).toBeInTheDocument()
    );
    expect(onOrderUpdated).toHaveBeenCalledTimes(3);
  });

  it('allows Retry Delivery with confirmation dialog when Temporary failure and triggers onRefreshOrder on 412 conflict', async () => {
    const onOrderUpdated = vi.fn();
    const onRefreshOrder = vi.fn();
    let returnConflict = true;

    const order = makeFailedOrder({
      fulfillmentAttempts: [
        {
          id: 'att-1',
          attemptNumber: 1,
          status: FulfillmentAttemptStatus.Failed,
          isActive: false,
          preparedAtUtc: '2026-12-08T00:10:00Z',
          dispatchedAtUtc: null,
          deliveredAtUtc: null,
          failedAtUtc: '2026-12-08T00:30:00Z',
          cancelledAtUtc: null,
          failureReasonCode: DeliveryFailureReasonCode.CustomerUnavailable,
          failureCategory: DeliveryFailureCategory.Temporary,
          failureNote: null,
          resolvedAtUtc: null,
          resolvedByUserId: null,
          resolutionNote: null,
          items: [],
        },
      ],
    });

    vi.stubGlobal(
      'fetch',
      vi.fn(async (input: RequestInfo | URL, init?: RequestInit) => {
        const url = String(input);
        if (url === '/api/stores/cedar/merchant/delivery-zones') return jsonRes([]);
        if (url === '/api/stores/cedar/merchant/orders/ord-1/delivery/retry') {
          const headers = new Headers(init?.headers);
          expect(headers.get('If-Match')).toBe('"v5"');
          expect(headers.get('Idempotency-Key')).toBeTruthy();
          if (returnConflict) {
            returnConflict = false;
            return jsonRes({ title: 'Precondition Failed', status: 412, code: 'order_precondition_failed' }, 412);
          }
          return jsonRes(makeFailedOrder({ fulfillmentStatus: FulfillmentStatus.Preparing, version: 'v6' }));
        }
        throw new Error(`Unexpected URL: ${url}`);
      })
    );

    render(
      <AppPreferencesContext.Provider value={enPrefs}>
        <MerchantOrderRecoveryPanel
          slug="cedar"
          order={order}
          onOrderUpdated={onOrderUpdated}
          onRefreshOrder={onRefreshOrder}
        />
      </AppPreferencesContext.Provider>
    );

    fireEvent.click(screen.getByRole('button', { name: 'Initiate Delivery Retry' }));
    fireEvent.click(screen.getByRole('button', { name: 'Confirm Retry' }));

    await waitFor(() => expect(onRefreshOrder).toHaveBeenCalled());

    fireEvent.click(screen.getByRole('button', { name: 'Confirm Retry' }));
    await waitFor(() => expect(screen.getByText('Delivery retry initiated.')).toBeInTheDocument());
  });

  it('requires confirmation and reason for Merchant Cancellation and hides panel for Delivered orders', async () => {
    const onOrderUpdated = vi.fn();
    vi.stubGlobal(
      'fetch',
      vi.fn(async (input: RequestInfo | URL) => {
        const url = String(input);
        if (url === '/api/stores/cedar/merchant/delivery-zones') return jsonRes([]);
        if (url === '/api/stores/cedar/merchant/orders/ord-1/cancel') {
          return jsonRes(makeFailedOrder({ orderStatus: OrderStatus.Cancelled, version: 'v6' }));
        }
        throw new Error(`Unexpected URL: ${url}`);
      })
    );

    const { rerender } = render(
      <AppPreferencesContext.Provider value={enPrefs}>
        <MerchantOrderRecoveryPanel slug="cedar" order={makeFailedOrder()} onOrderUpdated={onOrderUpdated} />
      </AppPreferencesContext.Provider>
    );

    fireEvent.click(screen.getByRole('button', { name: 'Cancel Order' }));
    expect(screen.getByText('Cancellation reason is required.')).toBeInTheDocument();

    fireEvent.change(screen.getByLabelText('Cancellation Reason'), { target: { value: 'Customer unreachable' } });
    fireEvent.click(screen.getByRole('button', { name: 'Cancel Order' }));
    fireEvent.click(screen.getByRole('button', { name: 'Confirm Cancel' }));

    await waitFor(() => expect(screen.getByText('Order cancelled by merchant.')).toBeInTheDocument());

    rerender(
      <AppPreferencesContext.Provider value={enPrefs}>
        <MerchantOrderRecoveryPanel
          slug="cedar"
          order={makeFailedOrder({
            orderStatus: OrderStatus.Completed,
            fulfillmentStatus: FulfillmentStatus.Delivered,
            fulfillmentAttempts: [],
          })}
          onOrderUpdated={onOrderUpdated}
        />
      </AppPreferencesContext.Provider>
    );
    expect(screen.queryByText('Exception & Recovery Operations')).not.toBeInTheDocument();
  });

  it('WP-02: guards two synchronous Confirm Retry clicks inside one act() and reuses key across 503 and network errors', async () => {
    const attempts: Array<{ key: string | null; body: unknown }> = [];
    let resolveFirst: ((res: Response) => void) | null = null;
    const onOrderUpdated = vi.fn();

    const makeRetryableOrder = (attemptId: string, version: string) =>
      makeFailedOrder({
        version,
        fulfillmentAttempts: [
          {
            id: attemptId,
            attemptNumber: 1,
            status: FulfillmentAttemptStatus.Failed,
            isActive: false,
            preparedAtUtc: '2026-12-08T00:10:00Z',
            dispatchedAtUtc: null,
            deliveredAtUtc: null,
            failedAtUtc: '2026-12-08T00:30:00Z',
            cancelledAtUtc: null,
            failureReasonCode: DeliveryFailureReasonCode.CustomerUnavailable,
            failureCategory: DeliveryFailureCategory.Temporary,
            failureNote: null,
            resolvedAtUtc: null,
            resolvedByUserId: null,
            resolutionNote: null,
            items: [],
          },
        ],
      });

    vi.stubGlobal(
      'fetch',
      vi.fn(async (input: RequestInfo | URL, init?: RequestInit) => {
        const url = String(input);
        if (url === '/api/stores/cedar/merchant/delivery-zones') return jsonRes([]);
        if (url === '/api/stores/cedar/merchant/orders/ord-1/delivery/retry') {
          const headers = new Headers(init?.headers);
          attempts.push({ key: headers.get('Idempotency-Key'), body: JSON.parse(String(init?.body ?? '{}')) });
          if (attempts.length === 1) {
            return new Promise<Response>(resolve => {
              resolveFirst = resolve;
            });
          }
          if (attempts.length === 2) throw new TypeError('Failed to fetch');
          if (attempts.length === 3) {
            return jsonRes(makeRetryableOrder('att-1', 'v6'));
          }
          return jsonRes(makeRetryableOrder('att-2', 'v7'));
        }
        throw new Error(`Unexpected URL: ${url}`);
      })
    );

    const { rerender } = render(
      <AppPreferencesContext.Provider value={enPrefs}>
        <MerchantOrderRecoveryPanel slug="cedar" order={makeRetryableOrder('att-1', 'v5')} onOrderUpdated={onOrderUpdated} />
      </AppPreferencesContext.Provider>
    );

    fireEvent.click(screen.getByRole('button', { name: 'Initiate Delivery Retry' }));
    const confirmBtn = screen.getByRole('button', { name: 'Confirm Retry' });

    act(() => {
      fireEvent.click(confirmBtn);
      fireEvent.click(confirmBtn);
    });
    expect(attempts).toHaveLength(1);

    resolveFirst!(jsonRes({ title: 'Service Unavailable', status: 503 }, 503));
    await waitFor(() => expect(screen.getByRole('button', { name: 'Confirm Retry' })).not.toBeDisabled());

    // Network failure retry
    fireEvent.click(screen.getByRole('button', { name: 'Confirm Retry' }));
    await waitFor(() => expect(attempts).toHaveLength(2));
    await waitFor(() => expect(screen.getByRole('button', { name: 'Confirm Retry' })).not.toBeDisabled());

    // Successful replay
    fireEvent.click(screen.getByRole('button', { name: 'Confirm Retry' }));
    await waitFor(() => expect(attempts).toHaveLength(3));
    await waitFor(() => expect(screen.getByText('Delivery retry initiated.')).toBeInTheDocument());

    expect(attempts[0].key).toBeTruthy();
    expect(attempts[1].key).toBe(attempts[0].key);
    expect(attempts[2].key).toBe(attempts[0].key);
    expect(attempts[1].body).toEqual(attempts[0].body);
    expect(attempts[2].body).toEqual(attempts[0].body);

    // New failed attempt gets a new key
    rerender(
      <AppPreferencesContext.Provider value={enPrefs}>
        <MerchantOrderRecoveryPanel slug="cedar" order={makeRetryableOrder('att-2', 'v6')} onOrderUpdated={onOrderUpdated} />
      </AppPreferencesContext.Provider>
    );
    fireEvent.click(screen.getByRole('button', { name: 'Initiate Delivery Retry' }));
    fireEvent.click(screen.getByRole('button', { name: 'Confirm Retry' }));
    await waitFor(() => expect(attempts).toHaveLength(4));
    expect(attempts[3].key).not.toBe(attempts[0].key);
  });
});
