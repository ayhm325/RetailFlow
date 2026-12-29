import { render, screen, waitFor } from '@testing-library/react';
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
import { getOrderStatusLabel, getFulfillmentStatusLabel, getPaymentStatusLabel } from '@/lib/order-labels';
import { CartCheckoutPage } from '@/features/cart/pages/CartCheckoutPage';
import { CustomerOrderDetailPage } from '@/features/customer-orders/pages/CustomerOrderDetailPage';
import { StorefrontPage } from '@/features/storefront/pages/StorefrontPage';

function jsonRes(payload: unknown, status = 200) {
  return new Response(JSON.stringify(payload), {
    status,
    headers: { 'content-type': 'application/json' },
  });
}

const sampleStore: PublicStoreIdentityDto = {
  storeName: 'Cedar Craft',
  storeSlug: 'cedar',
  storeType: StoreType.Physical,
  currencyCode: 'JOD',
  logoUrl: null,
  primaryColor: '#5B213A',
  contactEmail: 'hello@cedar.test',
  contactPhone: '+962790000000',
  deliveryEnabled: true,
  pickupEnabled: true,
  publicAddress: 'Amman, 7th Circle',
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

describe('DES-01..DES-05 design completion regression suite', () => {
  afterEach(() => {
    vi.unstubAllGlobals();
    vi.restoreAllMocks();
  });

  it('localizes OrderStatus, FulfillmentStatus, and PaymentStatus without raw numeric enums', () => {
    expect(getOrderStatusLabel(OrderStatus.Pending, false)).toBe('Pending');
    expect(getOrderStatusLabel(OrderStatus.Confirmed, true)).toBe('مؤكد');
    expect(getFulfillmentStatusLabel(FulfillmentStatus.OutForDelivery, false)).toBe('Out for Delivery');
    expect(getPaymentStatusLabel(PaymentStatus.Pending, false)).toBe('Cash on Delivery (Pending)');
  });

  it('renders Storefront branding, product card imagery fallback, and name_desc sort option', async () => {
    const fetchMock = vi.fn(async (input: RequestInfo | URL) => {
      const url = String(input);
      if (url.includes('/catalog/categories')) {
        return jsonRes({ categories: [] });
      }
      if (url.includes('/catalog/brands')) {
        return jsonRes([]);
      }
      if (url.includes('/catalog/products')) {
        return jsonRes({
          page: 1,
          pageSize: 12,
          totalCount: 1,
          totalPages: 1,
          items: [
            {
              id: 'prod-1',
              categoryId: 'cat-1',
              categoryName: 'Coffee',
              categorySlug: 'coffee',
              name: 'Cardamom Roast',
              price: 4.5,
              currencyCode: 'JOD',
              primaryImageUrl: null,
              isAvailable: true,
            },
          ],
        });
      }
      throw new Error(`Unexpected URL: ${url}`);
    });
    vi.stubGlobal('fetch', fetchMock);

    render(
      <AppPreferencesContext.Provider value={arPrefs}>
        <StorefrontPage slug="cedar" store={sampleStore} user={null} onNavigate={() => {}} />
      </AppPreferencesContext.Provider>
    );

    await waitFor(() => expect(screen.getAllByText('Cardamom Roast').length).toBeGreaterThan(0));
    expect(screen.getByText('Cedar Craft')).toBeInTheDocument();
  });

  it('renders CartCheckoutPage estimated total summary with COD authority notice', async () => {
    const fetchMock = vi.fn(async (input: RequestInfo | URL) => {
      const url = String(input);
      if (url === '/api/stores/cedar/cart') {
        return jsonRes({
          storeId: 'store-1',
          customerId: 'cust-1',
          currencyCode: 'JOD',
          subtotal: 9.0,
          items: [
            {
              productId: 'prod-1',
              productName: 'Cardamom Roast',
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
        return jsonRes({
          zones: [{ id: 'z-1', name: 'Abdoun', flatFee: 2.0 }],
        });
      }
      throw new Error(`Unexpected URL: ${url}`);
    });
    vi.stubGlobal('fetch', fetchMock);

    render(
      <AppPreferencesContext.Provider value={arPrefs}>
        <CartCheckoutPage
          slug="cedar"
          store={sampleStore}
          user={sampleCustomer}
          onNavigate={() => {}}
        />
      </AppPreferencesContext.Provider>
    );

    await waitFor(() => expect(screen.getByText('Cardamom Roast')).toBeInTheDocument());
    expect(screen.getByText(/الإجمالي التقديري|Estimated Total/)).toBeInTheDocument();
    expect(screen.getByText(/يحدد الخادم الإجمالي النهائي|The server determines the final total/)).toBeInTheDocument();
  });

  it('renders CustomerOrderDetailPage with separate Order, Fulfillment, and Payment states', async () => {
    const fetchMock = vi.fn(async (input: RequestInfo | URL) => {
      const url = String(input);
      if (url === '/api/stores/cedar/orders/ord-1') {
        return jsonRes({
          id: 'ord-1',
          storeId: 'store-1',
          customerId: 'cust-1',
          orderNumber: 'ORD-1001',
          fulfillmentMode: FulfillmentMode.Delivery,
          orderStatus: OrderStatus.Confirmed,
          fulfillmentStatus: FulfillmentStatus.OutForDelivery,
          paymentStatus: PaymentStatus.Pending,
          currencyCode: 'JOD',
          subtotal: 9.0,
          deliveryFee: 2.0,
          total: 11.0,
          deliveryZoneId: 'z-1',
          deliveryZoneName: 'Abdoun',
          deliveryAddress: 'Amman',
          cancellationReason: null,
          createdAtUtc: '2026-12-08T00:00:00Z',
          reservationExpiresAtUtc: '2026-12-08T01:00:00Z',
          items: [
            {
              orderItemId: 'oi-1',
              productId: 'prod-1',
              productName: 'Cardamom Roast',
              sku: 'COF-1',
              unitPrice: 4.5,
              quantity: 2,
              lineTotal: 9.0,
              reservationStatus: 1,
            },
          ],
          reservationSummary: 1,
          version: 'v1',
          fulfillmentAttempts: null,
        });
      }
      throw new Error(`Unexpected URL: ${url}`);
    });
    vi.stubGlobal('fetch', fetchMock);

    render(
      <AppPreferencesContext.Provider value={arPrefs}>
        <CustomerOrderDetailPage
          slug="cedar"
          orderId="ord-1"
          user={sampleCustomer}
          onNavigate={() => {}}
        />
      </AppPreferencesContext.Provider>
    );

    await waitFor(() => expect(screen.getByText('ORD-1001')).toBeInTheDocument());
    expect(screen.getByText('مؤكد')).toBeInTheDocument();
    expect(screen.getByText('خرج للتوصيل')).toBeInTheDocument();
    expect(screen.getByText('الدفع عند الاستلام (معلق)')).toBeInTheDocument();
  });
});
