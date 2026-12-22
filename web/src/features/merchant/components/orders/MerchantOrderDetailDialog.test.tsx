import { fireEvent, render, screen } from '@testing-library/react';
import { afterEach, describe, expect, it, vi } from 'vitest';
import {
  FulfillmentMode,
  FulfillmentStatus,
  InventoryReservationStatus,
  OrderReservationSummary,
  OrderStatus,
  PaymentStatus,
  type OrderDto,
} from '@/api/contracts';
import { AppPreferencesContext, type AppPreferencesContextValue } from '@/lib/app-preferences';
import { MerchantOrderDetailDialog } from '@/features/merchant/components/orders/MerchantOrderDetailDialog';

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

const sampleOrder: OrderDto = {
  id: 'ord-1',
  storeId: 'store-1',
  customerId: 'cust-1',
  customerDisplayName: 'Rami Khoury',
  customerPhone: '+962790001122',
  orderNumber: 'ORD-2026-0042',
  fulfillmentMode: FulfillmentMode.Delivery,
  orderStatus: OrderStatus.Confirmed,
  fulfillmentStatus: FulfillmentStatus.Preparing,
  paymentStatus: PaymentStatus.Pending,
  currencyCode: 'JOD',
  subtotal: 50,
  deliveryFee: 4,
  total: 54,
  deliveryZoneId: 'zone-1',
  deliveryZoneName: 'Abdoun',
  deliveryAddress: '88 Abdoun Circle',
  cancellationReason: null,
  createdAtUtc: '2026-12-13T10:00:00Z',
  reservationExpiresAtUtc: '2026-12-13T10:15:00Z',
  reservationSummary: OrderReservationSummary.Active,
  version: 'v1',
  items: [
    {
      orderItemId: 'item-1',
      productId: 'prod-1',
      productName: 'Mechanical Keyboard',
      sku: 'KB-001',
      unitPrice: 25,
      quantity: 2,
      lineTotal: 50,
      reservationStatus: InventoryReservationStatus.Active,
    },
  ],
  fulfillmentAttempts: [],
  history: [
    {
      id: 'h1',
      actorRole: 'Customer',
      actorDisplayName: 'Rami Khoury',
      fromOrderStatus: null,
      toOrderStatus: OrderStatus.Pending,
      fromFulfillmentStatus: null,
      toFulfillmentStatus: FulfillmentStatus.Unfulfilled,
      note: null,
      occurredAtUtc: '2026-12-13T10:00:00Z',
    },
    {
      id: 'h2',
      actorRole: 'MerchantOwner',
      actorDisplayName: 'Alpha Merchant',
      fromOrderStatus: OrderStatus.Pending,
      toOrderStatus: OrderStatus.Confirmed,
      fromFulfillmentStatus: FulfillmentStatus.Unfulfilled,
      toFulfillmentStatus: FulfillmentStatus.Unfulfilled,
      note: 'Verified stock',
      occurredAtUtc: '2026-12-13T10:05:00Z',
    },
  ],
};

describe('WP-MD-06 MerchantOrderDetailDialog & Packing Slip', () => {
  afterEach(() => {
    vi.restoreAllMocks();
  });

  it('renders customer name, historical breakdown, COD amount due, and chronological history timeline', () => {
    render(
      <AppPreferencesContext.Provider value={enPrefs}>
        <MerchantOrderDetailDialog
          slug="alpha-store"
          isAr={false}
          locale="en-US"
          detailsOrder={sampleOrder}
          detailsLoading={false}
          onClose={vi.fn()}
          onOrderUpdated={vi.fn()}
          onRefreshOrder={vi.fn()}
        />
      </AppPreferencesContext.Provider>
    );

    expect(screen.getByText('ORD-2026-0042')).toBeTruthy();
    expect(screen.getByText('Rami Khoury')).toBeTruthy();
    expect(screen.getByText('Cash on Delivery (COD)')).toBeTruthy();
    expect(screen.getByText('COD Amount Due')).toBeTruthy();
    expect(screen.getByText('Order Placed')).toBeTruthy();
    expect(screen.getByText('Order Confirmed')).toBeTruthy();
    expect(screen.getByText('Verified stock')).toBeTruthy();
    expect(screen.getByText(/Alpha Merchant/)).toBeTruthy();
  });

  it('switches to Packing Slip preview and triggers window.print()', () => {
    const printSpy = vi.spyOn(window, 'print').mockImplementation(() => {});

    render(
      <AppPreferencesContext.Provider value={arPrefs}>
        <MerchantOrderDetailDialog
          slug="alpha-store"
          isAr={true}
          locale="ar-JO"
          detailsOrder={sampleOrder}
          detailsLoading={false}
          onClose={vi.fn()}
          onOrderUpdated={vi.fn()}
          onRefreshOrder={vi.fn()}
        />
      </AppPreferencesContext.Provider>
    );

    fireEvent.click(screen.getByRole('button', { name: 'بوليصة التجهيز' }));
    const sheet = screen.getByTestId('packing-slip-sheet');
    expect(sheet.getAttribute('dir')).toBe('rtl');
    expect(screen.getByText('Mechanical Keyboard')).toBeTruthy();
    expect(screen.getByText(/المبلغ المطلوب تحصيله عند التسليم/)).toBeTruthy();

    fireEvent.click(screen.getByRole('button', { name: 'طباعة' }));
    expect(printSpy).toHaveBeenCalledTimes(1);

    fireEvent.click(screen.getByRole('button', { name: 'رجوع للتفاصيل' }));
    expect(screen.queryByTestId('packing-slip-sheet')).toBeNull();
  });

  it('renders honest empty state when legacy order has no history events', () => {
    render(
      <AppPreferencesContext.Provider value={enPrefs}>
        <MerchantOrderDetailDialog
          slug="alpha-store"
          isAr={false}
          locale="en-US"
          detailsOrder={{ ...sampleOrder, history: [] }}
          detailsLoading={false}
          onClose={vi.fn()}
          onOrderUpdated={vi.fn()}
          onRefreshOrder={vi.fn()}
        />
      </AppPreferencesContext.Provider>
    );

    expect(screen.getByText('No historical status events recorded for this order.')).toBeTruthy();
  });

  it('marks all 5 stepper steps including Completed as complete when orderStatus is Completed', () => {
    render(
      <AppPreferencesContext.Provider value={arPrefs}>
        <MerchantOrderDetailDialog
          slug="alpha-store"
          isAr={true}
          locale="ar-JO"
          detailsOrder={{
            ...sampleOrder,
            orderStatus: OrderStatus.Completed,
            fulfillmentStatus: FulfillmentStatus.Delivered,
            paymentStatus: PaymentStatus.Collected,
            reservationSummary: OrderReservationSummary.Settled,
          }}
          detailsLoading={false}
          onClose={vi.fn()}
          onOrderUpdated={vi.fn()}
          onRefreshOrder={vi.fn()}
        />
      </AppPreferencesContext.Provider>
    );

    const step5 = screen.getByRole('button', { name: 'Step 5: مكتمل' });
    expect(step5.getAttribute('data-status')).toBe('complete');
  });
});
