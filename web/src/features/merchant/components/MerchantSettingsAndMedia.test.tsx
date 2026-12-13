import { fireEvent, render, screen, waitFor } from '@testing-library/react';
import { afterEach, describe, expect, it, vi } from 'vitest';
import { ProductStatus, StoreType, type PublicStoreIdentityDto } from '@/api/contracts';
import { AppPreferencesContext, type AppPreferencesContextValue } from '@/lib/app-preferences';
import { MerchantSettingsSection } from '@/features/merchant/components/MerchantSettingsSection';
import { ProductMediaDialog } from '@/features/merchant/components/ProductMediaDialog';

function jsonRes(payload: unknown, status = 200) {
  return new Response(status === 204 ? null : JSON.stringify(payload), {
    status,
    headers:
      status === 204
        ? {}
        : { 'content-type': status >= 400 ? 'application/problem+json' : 'application/json' },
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
  contactEmail: 'hello@cedar.test',
  contactPhone: '+962790000000',
  deliveryEnabled: true,
  pickupEnabled: true,
  publicAddress: '',
};

describe('DES-03 Store Settings, Checklist & Product Media', () => {
  afterEach(() => {
    vi.unstubAllGlobals();
    vi.restoreAllMocks();
  });

  it('derives checklist from real zones/products, validates branding, saves & resets unsaved changes', async () => {
    const onNavigate = vi.fn();
    const onRefreshStore = vi.fn();
    const fetchMock = vi.fn(async (input: RequestInfo | URL) => {
      const url = String(input);
      if (url === '/api/stores/cedar/merchant/delivery-zones') {
        return jsonRes([]);
      }
      if (url.startsWith('/api/stores/cedar/merchant/products?')) {
        return jsonRes({ items: [], totalCount: 0, page: 1, pageSize: 1 });
      }
      if (url === '/api/stores/cedar/merchant/branding') {
        return jsonRes(null, 204);
      }
      if (url === '/api/stores/cedar/merchant/addresses') {
        return jsonRes(null, 204);
      }
      if (url === '/api/stores/cedar/merchant/fulfillment-options') {
        return jsonRes(null, 204);
      }
      throw new Error(`Unexpected URL: ${url}`);
    });
    vi.stubGlobal('fetch', fetchMock);

    render(
      <AppPreferencesContext.Provider value={enPrefs}>
        <MerchantSettingsSection
          slug="cedar"
          store={sampleStore}
          onRefreshStore={onRefreshStore}
          onNavigate={onNavigate}
        />
      </AppPreferencesContext.Provider>
    );

    // Delivery enabled with 0 active zones triggers warning and checklist attention
    await waitFor(() =>
      expect(screen.getByText(/0 delivery zones are active/)).toBeInTheDocument()
    );
    expect(screen.getByText('At least 1 active delivery zone is required for Delivery')).toBeInTheDocument();

    // Invalid hex color rejected client-side without calling API
    fireEvent.change(screen.getByLabelText('Primary Color (#Hex)'), { target: { value: 'blue' } });
    expect(screen.getByText('Unsaved changes')).toBeInTheDocument();
    fireEvent.click(screen.getByRole('button', { name: 'Save Branding' }));
    expect(screen.getByText(/6-digit hex code/)).toBeInTheDocument();

    // Reset restores original value and clears dirty badge
    fireEvent.click(screen.getByRole('button', { name: 'Reset' }));
    expect(screen.getByLabelText('Primary Color (#Hex)')).toHaveValue('#5B213A');

    // Valid branding save calls PUT /branding and refreshes store
    fireEvent.change(screen.getByLabelText('Store Name'), { target: { value: 'Cedar Craft Roastery' } });
    fireEvent.click(screen.getByRole('button', { name: 'Save Branding' }));
    await waitFor(() => expect(screen.getByText('Store branding saved.')).toBeInTheDocument());
    expect(onRefreshStore).toHaveBeenCalled();

    // Addresses save
    fireEvent.change(screen.getByLabelText('Public Address (customer-facing)'), {
      target: { value: 'Amman, 7th Circle' },
    });
    fireEvent.click(screen.getByRole('button', { name: 'Save Addresses' }));
    await waitFor(() => expect(screen.getByText('Store addresses saved.')).toBeInTheDocument());

    // Fulfillment options save
    fireEvent.click(screen.getByRole('button', { name: 'Save Fulfillment Options' }));
    await waitFor(() => expect(screen.getByText('Fulfillment options saved.')).toBeInTheDocument());
  });

  it('validates image URL, adds product image via POST /images, and removes via DELETE', async () => {
    const fetchMock = vi.fn(async (input: RequestInfo | URL, init?: RequestInit) => {
      const url = String(input);
      if (url === '/api/stores/cedar/merchant/products/p1/images' && (!init?.method || init.method === 'GET')) {
        return jsonRes([]);
      }
      if (url === '/api/stores/cedar/merchant/products/p1/images' && init?.method === 'POST') {
        return jsonRes({
          id: 'img-1',
          storeId: 's1',
          productId: 'p1',
          imageUrl: 'https://example.com/coffee.jpg',
          altText: 'Coffee bag',
          sortOrder: 0,
        });
      }
      if (url === '/api/stores/cedar/merchant/products/p1/images/img-1' && init?.method === 'DELETE') {
        return jsonRes(null, 204);
      }
      throw new Error(`Unexpected URL: ${url}`);
    });
    vi.stubGlobal('fetch', fetchMock);

    render(
      <AppPreferencesContext.Provider value={enPrefs}>
        <ProductMediaDialog
          slug="cedar"
          product={{
            id: 'p1',
            storeId: 's1',
            categoryId: 'c1',
            name: 'Arabic Coffee',
            description: null,
            sku: 'COF-1',
            price: 4.5,
            currencyCode: 'JOD',
            status: ProductStatus.Published,
            onHand: 10,
            reserved: 0,
            inventoryVersion: 'iv1',
            productVersion: 'pv1',
          }}
          onClose={() => {}}
        />
      </AppPreferencesContext.Provider>
    );

    await waitFor(() =>
      expect(screen.getByText('No images added for this product yet.')).toBeInTheDocument()
    );

    // No fake binary file input exists
    expect(document.querySelector('input[type="file"]')).toBeNull();

    // Invalid URL rejected
    fireEvent.change(screen.getByLabelText('Image URL'), { target: { value: 'invalid-url' } });
    fireEvent.click(screen.getByRole('button', { name: 'Add Image' }));
    expect(screen.getByText(/must be an absolute URL/)).toBeInTheDocument();

    // Valid URL added and then removed
    fireEvent.change(screen.getByLabelText('Image URL'), { target: { value: 'https://example.com/coffee.jpg' } });
    fireEvent.change(screen.getByLabelText('Alt Text'), { target: { value: 'Coffee bag' } });
    fireEvent.click(screen.getByRole('button', { name: 'Add Image' }));

    await waitFor(() => expect(screen.getByRole('button', { name: 'Remove' })).toBeInTheDocument());
    fireEvent.click(screen.getByRole('button', { name: 'Remove' }));
    await waitFor(() => expect(screen.queryByRole('button', { name: 'Remove' })).not.toBeInTheDocument());
  });

  it('loads pre-existing images with delete buttons and defaults sort order to max + 1', async () => {
    const fetchMock = vi.fn(async (input: RequestInfo | URL, init?: RequestInit) => {
      const url = String(input);
      if (url === '/api/stores/cedar/merchant/products/p2/images' && (!init?.method || init.method === 'GET')) {
        return jsonRes([
          { id: 'img-a', storeId: 's1', productId: 'p2', imageUrl: 'https://example.com/a.jpg', altText: 'Front', sortOrder: 0 },
          { id: 'img-b', storeId: 's1', productId: 'p2', imageUrl: 'https://example.com/b.jpg', altText: 'Back', sortOrder: 1 },
        ]);
      }
      if (url === '/api/stores/cedar/merchant/products/p2/images/img-a' && init?.method === 'DELETE') {
        return jsonRes(null, 204);
      }
      throw new Error(`Unexpected URL: ${url}`);
    });
    vi.stubGlobal('fetch', fetchMock);

    render(
      <AppPreferencesContext.Provider value={enPrefs}>
        <ProductMediaDialog
          slug="cedar"
          product={{
            id: 'p2',
            storeId: 's1',
            categoryId: 'c1',
            name: 'Phone Pro',
            description: null,
            sku: 'PH-1',
            price: 199,
            currencyCode: 'JOD',
            status: ProductStatus.Published,
            onHand: 5,
            reserved: 0,
            inventoryVersion: 'iv1',
            productVersion: 'pv1',
          }}
          onClose={() => {}}
        />
      </AppPreferencesContext.Provider>
    );

    await waitFor(() =>
      expect(screen.getByLabelText('Sort Order')).toHaveValue('2')
    );

    const removeButtons = screen.getAllByRole('button', { name: 'Remove' });
    expect(removeButtons).toHaveLength(2);

    fireEvent.click(removeButtons[0]);
    await waitFor(() =>
      expect(screen.getAllByRole('button', { name: 'Remove' })).toHaveLength(1)
    );
  });
});
