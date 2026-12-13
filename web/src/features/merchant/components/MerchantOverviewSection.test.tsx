import { fireEvent, render, screen, waitFor } from '@testing-library/react';
import { afterEach, describe, expect, it, vi } from 'vitest';
import {
  FulfillmentMode,
  FulfillmentStatus,
  OrderReservationSummary,
  OrderStatus,
  PaymentStatus,
  ProductStatus,
  StoreType,
  type PublicStoreIdentityDto,
} from '@/api/contracts';
import { AppPreferencesContext, type AppPreferencesContextValue } from '@/lib/app-preferences';
import { MerchantOverviewSection } from './MerchantOverviewSection';

function jsonRes(payload: unknown, status = 200) {
  return new Response(JSON.stringify(payload), {
    status,
    headers: { 'content-type': 'application/json' },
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

const demoStore: PublicStoreIdentityDto = {
  storeName: 'Cedar Craft Roastery',
  storeSlug: 'cedar',
  storeType: StoreType.Physical,
  currencyCode: 'JOD',
  logoUrl: null,
  primaryColor: null,
  contactEmail: 'info@cedar.local',
  contactPhone: null,
  deliveryEnabled: true,
  pickupEnabled: true,
  publicAddress: 'Amman',
};

describe('MERCHANT-FE-01 MerchantOverviewSection', () => {
  afterEach(() => {
    vi.unstubAllGlobals();
    vi.restoreAllMocks();
  });

  it('surfaces real Action Required items for pending orders, 0 active zones, and empty catalog', async () => {
    const onNavigate = vi.fn();
    vi.stubGlobal(
      'fetch',
      vi.fn(async (input: RequestInfo | URL) => {
        const url = String(input);
        if (url.includes('/merchant/orders')) {
          return jsonRes({
            page: 1,
            pageSize: 5,
            totalCount: 1,
            totalPages: 1,
            items: [
              {
                id: 'ord-1',
                storeId: 's1',
                customerId: 'c1',
                orderNumber: 'ORD-101',
                fulfillmentMode: FulfillmentMode.Delivery,
                orderStatus: OrderStatus.Pending,
                fulfillmentStatus: FulfillmentStatus.Unfulfilled,
                paymentStatus: PaymentStatus.Pending,
                currencyCode: 'JOD',
                subtotal: 10,
                deliveryFee: 2,
                total: 12,
                deliveryZoneId: null,
                deliveryZoneName: null,
                deliveryAddress: null,
                cancellationReason: null,
                createdAtUtc: '2026-12-08T00:00:00Z',
                reservationExpiresAtUtc: '2026-12-08T01:00:00Z',
                items: [],
                reservationSummary: OrderReservationSummary.Active,
                version: 'v1',
                fulfillmentAttempts: [],
              },
            ],
          });
        }
        if (url.includes('/merchant/products')) {
          return jsonRes({ page: 1, pageSize: 5, totalCount: 0, totalPages: 0, items: [] });
        }
        if (url.includes('/merchant/categories')) {
          return jsonRes([]);
        }
        if (url.includes('/merchant/delivery-zones')) {
          return jsonRes([
            {
              id: 'z1',
              storeId: 's1',
              name: 'Abdoun',
              flatFee: 2,
              isEnabled: false,
              createdAtUtc: '2026-12-08T00:00:00Z',
              version: 'zv1',
            },
          ]);
        }
        throw new Error(`Unexpected URL: ${url}`);
      })
    );

    render(
      <AppPreferencesContext.Provider value={enPrefs}>
        <MerchantOverviewSection slug="cedar" store={demoStore} onNavigate={onNavigate} />
      </AppPreferencesContext.Provider>
    );

    await waitFor(() => expect(screen.getByText('Action Required')).toBeInTheDocument());
    expect(screen.getByText(/1 pending order in recent activity/i)).toBeInTheDocument();
    expect(screen.getByText('Delivery is enabled with 0 active zones')).toBeInTheDocument();
    expect(screen.getByText('No products in catalog yet')).toBeInTheDocument();

    fireEvent.click(screen.getByRole('button', { name: 'Review Orders' }));
    expect(onNavigate).toHaveBeenCalledWith('/s/cedar/merchant/orders');
  });

  it('shows calm caught-up status when no pending actions or config gaps exist', async () => {
    vi.stubGlobal(
      'fetch',
      vi.fn(async (input: RequestInfo | URL) => {
        const url = String(input);
        if (url.includes('/merchant/orders')) {
          return jsonRes({
            page: 1,
            pageSize: 5,
            totalCount: 1,
            totalPages: 1,
            items: [
              {
                id: 'ord-2',
                storeId: 's1',
                customerId: 'c1',
                orderNumber: 'ORD-102',
                fulfillmentMode: FulfillmentMode.Pickup,
                orderStatus: OrderStatus.Confirmed,
                fulfillmentStatus: FulfillmentStatus.ReadyForPickup,
                paymentStatus: PaymentStatus.Pending,
                currencyCode: 'JOD',
                subtotal: 12,
                deliveryFee: 0,
                total: 12,
                deliveryZoneId: null,
                deliveryZoneName: null,
                deliveryAddress: null,
                cancellationReason: null,
                createdAtUtc: '2026-12-08T00:00:00Z',
                reservationExpiresAtUtc: '2026-12-08T01:00:00Z',
                items: [],
                reservationSummary: OrderReservationSummary.Active,
                version: 'v1',
                fulfillmentAttempts: [],
              },
            ],
          });
        }
        if (url.includes('/merchant/products')) {
          return jsonRes({
            page: 1,
            pageSize: 5,
            totalCount: 1,
            totalPages: 1,
            items: [
              {
                id: 'p1',
                storeId: 's1',
                categoryId: 'c1',
                name: 'Arabic Coffee',
                description: null,
                sku: 'COF-1',
                price: 12,
                currencyCode: 'JOD',
                status: ProductStatus.Published,
                onHand: 10,
                reserved: 0,
                inventoryVersion: 'iv1',
                productVersion: 'pv1',
              },
            ],
          });
        }
        if (url.includes('/merchant/categories')) {
          return jsonRes([{ id: 'c1', storeId: 's1', name: 'Coffee', slug: 'coffee', sortOrder: 1, isActive: true, version: 'cv1' }]);
        }
        if (url.includes('/merchant/delivery-zones')) {
          return jsonRes([
            {
              id: 'z1',
              storeId: 's1',
              name: 'Abdoun',
              flatFee: 2,
              isEnabled: true,
              createdAtUtc: '2026-12-08T00:00:00Z',
              version: 'zv1',
            },
          ]);
        }
        throw new Error(`Unexpected URL: ${url}`);
      })
    );

    render(
      <AppPreferencesContext.Provider value={enPrefs}>
        <MerchantOverviewSection slug="cedar" store={demoStore} onNavigate={() => {}} />
      </AppPreferencesContext.Provider>
    );

    await waitFor(() =>
      expect(
        screen.getByText('All caught up — no pending actions in recent orders or store configuration.')
      ).toBeInTheDocument()
    );
    expect(screen.queryByText('Action Required')).not.toBeInTheDocument();
  });
});
