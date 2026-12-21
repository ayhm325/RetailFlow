import { render, screen, waitFor } from '@testing-library/react';
import { afterEach, describe, expect, it, vi } from 'vitest';
import {
  AppRole,
  FulfillmentMode,
  FulfillmentStatus,
  InventoryReservationStatus,
  OrderReservationSummary,
  OrderStatus,
  PaymentStatus,
  type OrderDto,
} from '@/api/contracts';
import { getPaymentStatusLabel } from '@/lib/order-labels';
import { AppPreferencesContext, type AppPreferencesContextValue } from '@/lib/app-preferences';
import { CustomerOrderDetailPage } from './CustomerOrderDetailPage';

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

const sampleUser = {
  userId: 'cust-1',
  storeId: 'store-1',
  email: 'cust@cedar.test',
  displayName: 'Customer One',
  role: AppRole.Customer,
};

function makeOrder(paymentStatus: PaymentStatus): OrderDto {
  return {
    id: 'ord-1',
    storeId: 'store-1',
    customerId: 'cust-1',
    orderNumber: 'ORD-100',
    fulfillmentMode: FulfillmentMode.Delivery,
    orderStatus: paymentStatus === PaymentStatus.Voided ? OrderStatus.Cancelled : OrderStatus.Confirmed,
    fulfillmentStatus: FulfillmentStatus.Unfulfilled,
    paymentStatus,
    currencyCode: 'JOD',
    subtotal: 10,
    deliveryFee: 2,
    total: 12,
    deliveryZoneId: 'z1',
    deliveryZoneName: 'Abdoun',
    deliveryAddress: 'Amman',
    cancellationReason: paymentStatus === PaymentStatus.Voided ? 'Customer cancelled' : null,
    createdAtUtc: '2026-12-20T00:00:00Z',
    reservationExpiresAtUtc: '2026-12-20T01:00:00Z',
    items: [],
    reservationSummary: OrderReservationSummary.Active,
    version: 'v1',
    fulfillmentAttempts: [],
  };
}

describe('WP-05A CustomerOrderDetailPage payment status copy', () => {
  afterEach(() => {
    vi.unstubAllGlobals();
    vi.restoreAllMocks();
  });

  it('displays Voided label (not COD pending message) for PaymentStatus.Voided in English', async () => {
    vi.stubGlobal('fetch', vi.fn(async () => new Response(JSON.stringify(makeOrder(PaymentStatus.Voided)), {
      status: 200,
      headers: { 'content-type': 'application/json' },
    })));

    render(
      <AppPreferencesContext.Provider value={enPrefs}>
        <CustomerOrderDetailPage slug="cedar" orderId="ord-1" user={sampleUser} onNavigate={() => {}} />
      </AppPreferencesContext.Provider>
    );

    await waitFor(() => expect(screen.getByText('Financial Summary')).toBeInTheDocument());
    expect(screen.queryByText(/collected upon fulfillment/i)).not.toBeInTheDocument();
    expect(screen.getAllByText(getPaymentStatusLabel(PaymentStatus.Voided, false)).length).toBeGreaterThanOrEqual(2);
  });

  it('displays Arabic voided label (not COD pending message) for PaymentStatus.Voided in Arabic', async () => {
    vi.stubGlobal('fetch', vi.fn(async () => new Response(JSON.stringify(makeOrder(PaymentStatus.Voided)), {
      status: 200,
      headers: { 'content-type': 'application/json' },
    })));

    render(
      <AppPreferencesContext.Provider value={arPrefs}>
        <CustomerOrderDetailPage slug="cedar" orderId="ord-1" user={sampleUser} onNavigate={() => {}} />
      </AppPreferencesContext.Provider>
    );

    await waitFor(() => expect(screen.getByText('الملخص المالي')).toBeInTheDocument());
    expect(screen.queryByText(/يُحصّل المبلغ عند التسليم/)).not.toBeInTheDocument();
    expect(screen.getAllByText(getPaymentStatusLabel(PaymentStatus.Voided, true)).length).toBeGreaterThanOrEqual(2);
  });

  it('displays variantSummary on order line items when present', async () => {
    const order = makeOrder(PaymentStatus.Pending);
    order.items = [
      {
        orderItemId: 'oi-1',
        productId: 'prod-1',
        variantId: 'var-1',
        productName: 'Classic Tee',
        sku: 'TEE-BLK-M',
        variantSummary: 'Color: Black / Size: M',
        unitPrice: 10,
        quantity: 1,
        lineTotal: 10,
        reservationStatus: InventoryReservationStatus.Active,
      },
    ];
    vi.stubGlobal('fetch', vi.fn(async () => new Response(JSON.stringify(order), {
      status: 200,
      headers: { 'content-type': 'application/json' },
    })));

    render(
      <AppPreferencesContext.Provider value={enPrefs}>
        <CustomerOrderDetailPage slug="cedar" orderId="ord-1" user={sampleUser} onNavigate={() => {}} />
      </AppPreferencesContext.Provider>
    );

    await waitFor(() => expect(screen.getByText('Classic Tee')).toBeInTheDocument());
    expect(screen.getByText('Color: Black / Size: M')).toBeInTheDocument();
  });
});
