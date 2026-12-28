import { act, fireEvent, render, screen, waitFor, within } from '@testing-library/react';
import { afterEach, describe, expect, it, vi } from 'vitest';
import { ApiError } from '@/api/client';
import {
  FulfillmentMode,
  FulfillmentStatus,
  OrderReservationSummary,
  OrderStatus,
  PaymentStatus,
  type OrderDto,
  type OrderStatusHistoryDto,
  type PagedOrdersResponse,
} from '@/api/contracts';
import { merchantApi } from '@/api/endpoints';
import { AppPreferencesContext, type AppPreferencesContextValue } from '@/lib/app-preferences';
import { MerchantOrdersSection } from './MerchantOrdersSection';

const enPrefs: AppPreferencesContextValue = {
  lang: 'en',
  toggleLang: () => {},
  density: 'sculpted',
  toggleDensity: () => {},
  isAr: false,
  locale: 'en-US',
};

function makeOrder(overrides: Partial<OrderDto> = {}): OrderDto {
  return {
    id: 'ord-1',
    storeId: 'store-1',
    customerId: 'cust-1',
    orderNumber: 'RF-2026-2001',
    fulfillmentMode: FulfillmentMode.Delivery,
    orderStatus: OrderStatus.Pending,
    fulfillmentStatus: FulfillmentStatus.Unfulfilled,
    paymentStatus: PaymentStatus.Pending,
    currencyCode: 'JOD',
    subtotal: 20,
    deliveryFee: 2,
    total: 22,
    deliveryZoneId: 'zone-1',
    deliveryZoneName: 'West Amman',
    deliveryAddress: 'Abdoun St 10',
    cancellationReason: null,
    createdAtUtc: '2026-12-10T10:00:00Z',
    reservationExpiresAtUtc: '2026-12-10T10:30:00Z',
    items: [
      {
        orderItemId: 'oi-1',
        productId: 'prod-1',
        productName: 'Ceramic Vase',
        sku: 'SKU-VAS-01',
        unitPrice: 20,
        quantity: 1,
        lineTotal: 20,
        reservationStatus: 1,
      },
    ],
    reservationSummary: OrderReservationSummary.Active,
    version: 'ord-v1',
    fulfillmentAttempts: [],
    ...overrides,
  };
}

function makePage(items: OrderDto[], totalCount = items.length): PagedOrdersResponse {
  return {
    items,
    totalCount,
    page: 1,
    pageSize: 20,
    totalPages: totalCount > 0 ? Math.ceil(totalCount / 20) : 0,
  };
}

describe('WP-MD-10 / ORD-001..013 MerchantOrdersSection', () => {
  afterEach(() => {
    vi.restoreAllMocks();
    window.history.replaceState(null, '', '/');
  });

  it('handles initial loading, 503 API failure, Retry recovery, populated list, and empty state', async () => {
    vi.spyOn(merchantApi, 'getSavedOrderViews').mockResolvedValue([]);
    let rejectFirst!: (err: unknown) => void;
    vi.spyOn(merchantApi, 'getOrders')
      .mockImplementationOnce(
        () =>
          new Promise((_resolve, reject) => {
            rejectFirst = reject;
          })
      )
      .mockResolvedValueOnce(makePage([makeOrder()]))
      .mockResolvedValueOnce(makePage([]));

    render(
      <AppPreferencesContext.Provider value={enPrefs}>
        <MerchantOrdersSection slug="cedar" onNavigate={vi.fn()} />
      </AppPreferencesContext.Provider>
    );

    expect(screen.getByRole('status')).toHaveTextContent('Loading orders...');

    rejectFirst(new ApiError(503, { title: 'Orders unavailable', detail: 'Orders unavailable' }));
    expect(await screen.findByText('The service is temporarily unavailable. Please try again shortly.')).toBeInTheDocument();

    fireEvent.click(screen.getByRole('button', { name: /Retry/i }));
    expect(await screen.findByText('RF-2026-2001')).toBeInTheDocument();

    fireEvent.click(screen.getByRole('button', { name: 'Refresh' }));
    expect(await screen.findByText(/No orders yet/i)).toBeInTheDocument();
  });

  it('ORD-003: sanitizes legacy ?q= via replaceState, preserves safe params and #hash, and handles popstate safely', async () => {
    window.history.replaceState(
      { keep: true },
      '',
      '/s/cedar/merchant/orders?q=0791234567&paymentStatus=1#orders-top'
    );
    const replaceSpy = vi.spyOn(window.history, 'replaceState');
    const pushSpy = vi.spyOn(window.history, 'pushState');

    vi.spyOn(merchantApi, 'getOrders').mockResolvedValue(makePage([makeOrder()]));

    render(
      <AppPreferencesContext.Provider value={enPrefs}>
        <MerchantOrdersSection slug="cedar" onNavigate={vi.fn()} />
      </AppPreferencesContext.Provider>
    );

    await waitFor(() => {
      expect(window.location.search).toBe('?paymentStatus=1');
      expect(window.location.hash).toBe('#orders-top');
    });
    expect(replaceSpy).toHaveBeenCalled();
    expect(pushSpy).not.toHaveBeenCalled();

    // Back/forward popstate to a legacy ?q= URL also sanitizes via replaceState while preserving safe params & hash
    act(() => {
      window.history.replaceState(
        null,
        '',
        '/s/cedar/merchant/orders?q=secret@customer.test&orderStatus=2#orders-top'
      );
      window.dispatchEvent(new PopStateEvent('popstate'));
    });

    await waitFor(() => {
      expect(window.location.search).toBe('?orderStatus=2');
      expect(window.location.hash).toBe('#orders-top');
    });
  });

  it('ORD-002 / ORD-004: searches via POST /orders/search without URL PII and applies status filters', async () => {
    const getOrdersSpy = vi.spyOn(merchantApi, 'getOrders').mockResolvedValue(makePage([makeOrder()]));
    const searchSpy = vi.spyOn(merchantApi, 'searchOrders').mockResolvedValue(makePage([makeOrder()]));

    render(
      <AppPreferencesContext.Provider value={enPrefs}>
        <MerchantOrdersSection slug="cedar" onNavigate={vi.fn()} />
      </AppPreferencesContext.Provider>
    );

    await screen.findByText('RF-2026-2001');

    const searchInput = screen.getByRole('searchbox', { name: /search orders/i });
    fireEvent.change(searchInput, { target: { value: '0791234567' } });
    fireEvent.submit(searchInput.closest('form')!);

    await waitFor(() => {
      expect(searchSpy).toHaveBeenCalledWith(
        'cedar',
        expect.objectContaining({ q: '0791234567', page: 1, pageSize: 20 }),
        expect.any(AbortSignal)
      );
    });
    expect(window.location.search).toBe('');

    // Apply orderStatus filter while keeping search active (expand collapsible Filters panel first)
    fireEvent.click(screen.getByRole('button', { name: /Filters/i }));
    fireEvent.change(screen.getByLabelText('Filter by order status'), {
      target: { value: String(OrderStatus.Confirmed) },
    });
    await waitFor(() => {
      expect(window.location.search).toBe('?orderStatus=2');
      expect(searchSpy).toHaveBeenLastCalledWith(
        'cedar',
        expect.objectContaining({ q: '0791234567', orderStatus: OrderStatus.Confirmed }),
        expect.any(AbortSignal)
      );
    });
    expect(getOrdersSpy).toHaveBeenCalledTimes(1);
  });

  it('ORD-009: confirms pending order with If-Match and validates reject reason before calling API', async () => {
    const pendingOrder = makeOrder();
    const confirmedOrder = makeOrder({ orderStatus: OrderStatus.Confirmed, version: 'ord-v2' });

    vi.spyOn(merchantApi, 'getOrders').mockResolvedValue(makePage([pendingOrder]));
    const confirmSpy = vi.spyOn(merchantApi, 'confirmOrder').mockResolvedValue(confirmedOrder);
    const rejectSpy = vi.spyOn(merchantApi, 'rejectOrder').mockResolvedValue(
      makeOrder({ orderStatus: OrderStatus.Rejected, version: 'ord-v2' })
    );

    render(
      <AppPreferencesContext.Provider value={enPrefs}>
        <MerchantOrdersSection slug="cedar" onNavigate={vi.fn()} />
      </AppPreferencesContext.Provider>
    );

    await screen.findByText('RF-2026-2001');

    // Blank reject reason blocked client-side
    fireEvent.click(screen.getByRole('button', { name: 'Reject' }));
    const rejectDialog = screen.getByRole('dialog');
    fireEvent.click(within(rejectDialog).getByRole('button', { name: /Confirm Rejection/i }));
    expect(within(rejectDialog).getByRole('alert')).toHaveTextContent(/Rejection reason is required/i);
    expect(rejectSpy).not.toHaveBeenCalled();
    fireEvent.keyDown(rejectDialog, { key: 'Escape' });

    // Confirm pending order passes exact If-Match version
    fireEvent.click(screen.getByRole('button', { name: 'Confirm' }));
    await waitFor(() => expect(confirmSpy).toHaveBeenCalledWith('cedar', 'ord-1', 'ord-v1'));
    expect(await screen.findByText(/Order RF-2026-2001 confirmed/i)).toBeInTheDocument();
  });

  it('ORD-010 / FIN-002: advances fulfillment, collects COD when eligible, and hides invalid actions', async () => {
    const confirmedDelivery = makeOrder({
      orderStatus: OrderStatus.Confirmed,
      fulfillmentStatus: FulfillmentStatus.Unfulfilled,
      paymentStatus: PaymentStatus.Pending,
      version: 'ord-v2',
    });
    const deliveredOrder = makeOrder({
      orderStatus: OrderStatus.Confirmed,
      fulfillmentStatus: FulfillmentStatus.Delivered,
      paymentStatus: PaymentStatus.Pending,
      version: 'ord-v3',
    });
    const collectedOrder = makeOrder({
      orderStatus: OrderStatus.Confirmed,
      fulfillmentStatus: FulfillmentStatus.Delivered,
      paymentStatus: PaymentStatus.Collected,
      version: 'ord-v4',
    });

    vi.spyOn(merchantApi, 'getOrders').mockResolvedValue(makePage([confirmedDelivery]));
    const advanceSpy = vi.spyOn(merchantApi, 'advanceFulfillment').mockResolvedValue(deliveredOrder);
    const collectSpy = vi.spyOn(merchantApi, 'collectPayment').mockResolvedValue(collectedOrder);

    render(
      <AppPreferencesContext.Provider value={enPrefs}>
        <MerchantOrdersSection slug="cedar" onNavigate={vi.fn()} />
      </AppPreferencesContext.Provider>
    );

    // Confirm/Reject/Collect COD must NOT be shown on unfulfilled confirmed order
    await screen.findByText('RF-2026-2001');
    expect(screen.queryByRole('button', { name: 'Confirm' })).not.toBeInTheDocument();
    expect(screen.queryByRole('button', { name: 'Collect COD' })).not.toBeInTheDocument();

    fireEvent.click(screen.getByRole('button', { name: /Start Preparing/i }));
    await waitFor(() =>
      expect(advanceSpy).toHaveBeenCalledWith('cedar', 'ord-1', { nextStatus: FulfillmentStatus.Preparing }, 'ord-v2')
    );

    // Once Delivered + Payment Pending, Collect COD appears
    fireEvent.click(await screen.findByRole('button', { name: 'Collect COD' }));
    await waitFor(() => expect(collectSpy).toHaveBeenCalledWith('cedar', 'ord-1', 'ord-v3'));

    // Once Payment Collected, Collect COD disappears
    await waitFor(() => {
      expect(screen.queryByRole('button', { name: 'Collect COD' })).not.toBeInTheDocument();
    });
  });

  it('ORD-007 / ORD-008: opens Order Details dialog and renders persisted history timeline', async () => {
    const history: OrderStatusHistoryDto[] = [
      {
        id: 'hist-1',
        actorRole: 'MerchantOwner',
        actorDisplayName: 'Cedar Owner',
        fromOrderStatus: OrderStatus.Pending,
        toOrderStatus: OrderStatus.Confirmed,
        fromFulfillmentStatus: FulfillmentStatus.Unfulfilled,
        toFulfillmentStatus: FulfillmentStatus.Unfulfilled,
        note: 'Order confirmed by merchant',
        occurredAtUtc: '2026-12-10T10:05:00Z',
      },
    ];
    const order = makeOrder({
      orderStatus: OrderStatus.Confirmed,
      version: 'ord-v2',
      history,
    });

    vi.spyOn(merchantApi, 'getOrders').mockResolvedValue(makePage([order]));
    const getByIdSpy = vi.spyOn(merchantApi, 'getOrderById').mockResolvedValue(order);

    render(
      <AppPreferencesContext.Provider value={enPrefs}>
        <MerchantOrdersSection slug="cedar" onNavigate={vi.fn()} />
      </AppPreferencesContext.Provider>
    );

    await screen.findByText('RF-2026-2001');
    fireEvent.click(screen.getByRole('button', { name: /Order details for RF-2026-2001/i }));

    await waitFor(() => {
      expect(getByIdSpy).toHaveBeenCalledWith('cedar', 'ord-1');
    });
    const dialog = await screen.findByRole('dialog');
    expect(within(dialog).getByText('Ceramic Vase')).toBeInTheDocument();
    expect(await within(dialog).findByText(/Order confirmed by merchant/i)).toBeInTheDocument();
  });

  it('surfaces HTTP 412 concurrency conflict banner and refreshes authoritative order state', async () => {
    const staleOrder = makeOrder({ version: 'ord-v1' });
    const freshOrder = makeOrder({ orderStatus: OrderStatus.Confirmed, version: 'ord-v2' });

    const getOrdersSpy = vi
      .spyOn(merchantApi, 'getOrders')
      .mockResolvedValueOnce(makePage([staleOrder]))
      .mockResolvedValueOnce(makePage([freshOrder]));
    vi.spyOn(merchantApi, 'confirmOrder').mockRejectedValueOnce(
      new ApiError(412, { title: 'Version conflict', detail: 'Stale ETag' })
    );

    render(
      <AppPreferencesContext.Provider value={enPrefs}>
        <MerchantOrdersSection slug="cedar" onNavigate={vi.fn()} />
      </AppPreferencesContext.Provider>
    );

    fireEvent.click(await screen.findByRole('button', { name: 'Confirm' }));

    expect(await screen.findByTestId('concurrency-conflict-alert')).toBeInTheDocument();
    await waitFor(() => expect(getOrdersSpy).toHaveBeenCalledTimes(2));
  });

  it('ORD-014: sends allowlisted server-side sortBy and sortDir and syncs non-default sort to URL', async () => {
    const getOrdersSpy = vi.spyOn(merchantApi, 'getOrders').mockResolvedValue(makePage([makeOrder()]));

    render(
      <AppPreferencesContext.Provider value={enPrefs}>
        <MerchantOrdersSection slug="cedar" onNavigate={vi.fn()} />
      </AppPreferencesContext.Provider>
    );

    await screen.findByText('RF-2026-2001');

    fireEvent.click(screen.getByRole('button', { name: /Filters/i }));
    fireEvent.change(screen.getByLabelText('Sort orders by'), { target: { value: 'total' } });
    fireEvent.change(screen.getByLabelText('Sort direction'), { target: { value: 'asc' } });

    await waitFor(() => {
      expect(window.location.search).toBe('?sortBy=total&sortDir=asc');
      expect(getOrdersSpy).toHaveBeenLastCalledWith(
        'cedar',
        1,
        20,
        expect.any(AbortSignal),
        expect.objectContaining({ sortBy: 'total', sortDir: 'asc' })
      );
    });
  });

  it('ORD-016: supports multi-order selection, batch packing-slip printing, clear, and filter/store invalidation without mutating state', async () => {
    const order1 = makeOrder({ id: 'ord-1', orderNumber: 'RF-2026-2001' });
    const order2 = makeOrder({ id: 'ord-2', orderNumber: 'RF-2026-2002', total: 35 });
    const printSpy = vi.spyOn(window, 'print').mockImplementation(() => {});

    vi.spyOn(merchantApi, 'getOrders').mockResolvedValue(makePage([order1, order2]));

    const { rerender } = render(
      <AppPreferencesContext.Provider value={enPrefs}>
        <MerchantOrdersSection slug="cedar" onNavigate={vi.fn()} />
      </AppPreferencesContext.Provider>
    );

    await screen.findByText('RF-2026-2001');

    // Indeterminate state when 1 of 2 visible orders is selected
    const selectAll = screen.getByRole('checkbox', { name: 'Select all orders on page' });
    fireEvent.click(screen.getByRole('checkbox', { name: 'Select order RF-2026-2001' }));
    expect(selectAll).toHaveAttribute('aria-checked', 'mixed');
    expect(selectAll).toHaveAttribute('data-state', 'indeterminate');
    expect(screen.getByRole('region', { name: 'Selected orders' })).toHaveTextContent('1 selected');

    // Select all on page
    fireEvent.click(selectAll);
    expect(selectAll).toHaveAttribute('aria-checked', 'true');
    expect(selectAll).toHaveAttribute('data-state', 'checked');
    const selectionBar = screen.getByRole('region', { name: 'Selected orders' });
    expect(within(selectionBar).getByText('2 selected')).toBeInTheDocument();

    // No state-mutating bulk buttons exist
    expect(within(selectionBar).queryByRole('button', { name: /Confirm/i })).not.toBeInTheDocument();
    expect(within(selectionBar).queryByRole('button', { name: /Reject/i })).not.toBeInTheDocument();

    // Open Batch Packing Slips dialog -> Print All -> Close
    fireEvent.click(within(selectionBar).getByRole('button', { name: 'Print Packing Slips' }));
    const dialog = screen.getByRole('dialog');
    expect(within(dialog).getAllByTestId('packing-slip-sheet')).toHaveLength(2);
    fireEvent.click(within(dialog).getByRole('button', { name: 'Print All' }));
    expect(printSpy).toHaveBeenCalledTimes(1);
    fireEvent.keyDown(dialog, { key: 'Escape' });

    // Clear selection
    fireEvent.click(within(selectionBar).getByRole('button', { name: 'Clear selection' }));
    expect(screen.queryByRole('region', { name: 'Selected orders' })).not.toBeInTheDocument();

    // Filter change invalidates selection (expand collapsible Filters panel first)
    fireEvent.click(screen.getByRole('checkbox', { name: 'Select order RF-2026-2001' }));
    expect(screen.getByRole('region', { name: 'Selected orders' })).toBeInTheDocument();
    fireEvent.click(screen.getByRole('button', { name: /Filters/i }));
    fireEvent.change(screen.getByLabelText('Filter by order status'), {
      target: { value: String(OrderStatus.Confirmed) },
    });
    expect(screen.queryByRole('region', { name: 'Selected orders' })).not.toBeInTheDocument();

    // Store change invalidates selection (no cross-store selection leakage)
    fireEvent.click(screen.getByRole('checkbox', { name: 'Select order RF-2026-2001' }));
    expect(screen.getByRole('region', { name: 'Selected orders' })).toBeInTheDocument();
    rerender(
      <AppPreferencesContext.Provider value={enPrefs}>
        <MerchantOrdersSection slug="olive" onNavigate={vi.fn()} />
      </AppPreferencesContext.Provider>
    );
    expect(screen.queryByRole('region', { name: 'Selected orders' })).not.toBeInTheDocument();
  });
});
