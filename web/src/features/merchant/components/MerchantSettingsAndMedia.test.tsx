import { fireEvent, render, screen, waitFor } from '@testing-library/react';
import { afterEach, describe, expect, it, vi } from 'vitest';
import { ProductStatus, StoreType, type PublicStoreIdentityDto } from '@/api/contracts';
import { AppPreferencesContext, type AppPreferencesContextValue } from '@/lib/app-preferences';
import { MerchantSettingsSection } from '@/features/merchant/components/settings/MerchantSettingsSection';
import { ProductMediaDialog } from '@/features/merchant/components/products/ProductMediaDialog';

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
    const baseSettings = {
      storeId: 's1',
      storeName: 'Cedar Craft',
      storeType: StoreType.Physical,
      logoUrl: null,
      primaryColor: '#5B213A',
      contactEmail: 'hello@cedar.test',
      contactPhone: '+962790000000',
      publicAddress: '',
      fulfillmentAddress: 'Amman Warehouse 7',
      deliveryEnabled: true,
      pickupEnabled: true,
      newProductBadgeDays: 14,
      minDiscountBadgePercent: 5,
      lowStockThreshold: 5,
      currencyCode: 'JOD',
      timeZoneId: 'Asia/Amman',
      storeVersion: 'sv-1',
      settingsVersion: 'stv-1',
    };

    const fetchMock = vi.fn(async (input: RequestInfo | URL, init?: RequestInit) => {
      const url = String(input);
      if (url === '/api/stores/cedar/merchant/delivery-zones') {
        return jsonRes([]);
      }
      if (url.startsWith('/api/stores/cedar/merchant/products?')) {
        return jsonRes({ items: [], totalCount: 0, page: 1, pageSize: 1 });
      }
      if (url === '/api/stores/cedar/merchant/settings') {
        return jsonRes(baseSettings);
      }
      if (url === '/api/stores/cedar/merchant/branding') {
        expect(new Headers(init?.headers).get('If-Match')).toBe('"sv-1"');
        expect(JSON.parse(String(init?.body)).logoUrl).toBe('https://cdn.example.com/logo.png');
        return jsonRes({ ...baseSettings, storeName: 'Cedar Craft Roastery', storeVersion: 'sv-2' });
      }
      if (url === '/api/stores/cedar/merchant/addresses') {
        expect(new Headers(init?.headers).get('If-Match')).toBe('"stv-1"');
        return jsonRes({
          ...baseSettings,
          publicAddress: 'Amman, 7th Circle',
          fulfillmentAddress: 'Amman Warehouse 7',
          settingsVersion: 'stv-2',
        });
      }
      if (url === '/api/stores/cedar/merchant/fulfillment-options') {
        expect(new Headers(init?.headers).get('If-Match')).toBe('"stv-2"');
        return jsonRes({ ...baseSettings, settingsVersion: 'stv-3' });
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

    // Persisted FulfillmentAddress & TimeZoneId load from GET /merchant/settings
    await waitFor(() =>
      expect(screen.getByLabelText('Fulfillment / Dispatch Address (internal only)')).toHaveValue('Amman Warehouse 7')
    );
    expect(screen.getByText('Asia/Amman')).toBeInTheDocument();

    // Delivery enabled with 0 active zones triggers warning and checklist attention
    await waitFor(() =>
      expect(screen.getByText(/0 delivery zones are active/)).toBeInTheDocument()
    );
    expect(screen.getByText('At least 1 active delivery zone is required for Delivery')).toBeInTheDocument();

    // Primary Color field removed from branding settings
    expect(screen.queryByLabelText('Primary Color (#Hex)')).not.toBeInTheDocument();

    // Empty store name rejected client-side without calling API
    fireEvent.change(screen.getByLabelText('Store Name'), { target: { value: '   ' } });
    expect(screen.getByText('Unsaved changes')).toBeInTheDocument();
    fireEvent.click(screen.getByRole('button', { name: 'Save Branding' }));
    expect(
      fetchMock.mock.calls.some(([u]) => String(u) === '/api/stores/cedar/merchant/branding')
    ).toBe(false);

    // Reset restores original value and clears dirty badge
    fireEvent.click(screen.getByRole('button', { name: 'Reset' }));
    expect(screen.getByLabelText('Store Name')).toHaveValue('Cedar Craft');
    expect(screen.queryByText('Unsaved changes')).not.toBeInTheDocument();

    // Store logo URLs are limited to the same 500 characters accepted by the domain and SQL column.
    fireEvent.change(screen.getByLabelText('Store Name'), { target: { value: 'Cedar Craft Roastery' } });
    fireEvent.change(screen.getByLabelText('Logo URL'), {
      target: { value: 'https://cdn.example.com/' + 'a'.repeat(500) },
    });
    fireEvent.click(screen.getByRole('button', { name: 'Save Branding' }));
    expect(screen.getByRole('alert')).toHaveTextContent(/Logo URL must not exceed 500 characters/i);
    expect(
      fetchMock.mock.calls.some(([u]) => String(u) === '/api/stores/cedar/merchant/branding')
    ).toBe(false);

    // Unsafe image schemes are rejected before the branding API is called.
    fireEvent.change(screen.getByLabelText('Logo URL'), { target: { value: 'javascript:alert(1)' } });
    fireEvent.change(screen.getByLabelText('Logo URL'), { target: { value: 'javascript:alert(1)' } });
    fireEvent.click(screen.getByRole('button', { name: 'Save Branding' }));
    expect(screen.getByRole('alert')).toHaveTextContent(/Logo URL must be HTTPS/i);
    expect(
      fetchMock.mock.calls.some(([u]) => String(u) === '/api/stores/cedar/merchant/branding')
    ).toBe(false);

    // A valid HTTPS logo is persisted after passing the same validator.
    fireEvent.change(screen.getByLabelText('Logo URL'), {
      target: { value: 'https://cdn.example.com/logo.png' },
    });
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

  it('shows error state on settings load failure and preserves unsaved edits on 412 concurrency conflict', async () => {
    let settingsAttempts = 0;
    const baseSettings = {
      storeId: 's1',
      storeName: 'Cedar Craft',
      storeType: StoreType.Physical,
      logoUrl: null,
      primaryColor: '#5B213A',
      contactEmail: 'hello@cedar.test',
      contactPhone: '+962790000000',
      publicAddress: 'Old Public',
      fulfillmentAddress: 'Persisted Warehouse',
      deliveryEnabled: true,
      pickupEnabled: true,
      newProductBadgeDays: 14,
      minDiscountBadgePercent: 5,
      lowStockThreshold: 5,
      currencyCode: 'JOD',
      timeZoneId: 'Asia/Amman',
      storeVersion: 'sv-1',
      settingsVersion: 'stv-1',
    };

    const fetchMock = vi.fn(async (input: RequestInfo | URL) => {
      const url = String(input);
      if (url === '/api/stores/cedar/merchant/delivery-zones') return jsonRes([]);
      if (url.startsWith('/api/stores/cedar/merchant/products?')) {
        return jsonRes({ items: [], totalCount: 0, page: 1, pageSize: 1 });
      }
      if (url === '/api/stores/cedar/merchant/settings') {
        settingsAttempts += 1;
        if (settingsAttempts === 1) {
          return jsonRes({ title: 'Service unavailable' }, 503);
        }
        return jsonRes(
          settingsAttempts === 2
            ? baseSettings
            : { ...baseSettings, fulfillmentAddress: 'Remote Updated Warehouse', settingsVersion: 'stv-2' }
        );
      }
      if (url === '/api/stores/cedar/merchant/addresses') {
        return jsonRes({ title: 'Precondition Failed', detail: 'Settings modified concurrently.' }, 412);
      }
      throw new Error(`Unexpected URL: ${url}`);
    });
    vi.stubGlobal('fetch', fetchMock);

    render(
      <AppPreferencesContext.Provider value={enPrefs}>
        <MerchantSettingsSection slug="cedar" store={sampleStore} onNavigate={vi.fn()} />
      </AppPreferencesContext.Provider>
    );

    await waitFor(() => expect(screen.getByText('The service is temporarily unavailable. Please try again shortly.')).toBeInTheDocument());
    fireEvent.click(screen.getByRole('button', { name: 'Retry' }));

    const fulfillmentInput = screen.getByLabelText('Fulfillment / Dispatch Address (internal only)');
    await waitFor(() => expect(fulfillmentInput).toHaveValue('Persisted Warehouse'));

    // Edit and hit 412 conflict -> user input must NOT be wiped
    fireEvent.change(fulfillmentInput, { target: { value: 'My Unsaved Warehouse Edit' } });
    fireEvent.click(screen.getByRole('button', { name: 'Save Addresses' }));
    await waitFor(() => expect(screen.getByText(/This record was changed elsewhere/i)).toBeInTheDocument());
    expect(fulfillmentInput).toHaveValue('My Unsaved Warehouse Edit');
  });

  it('loads settings when zones and published product count fail independently', async () => {
    const settings = {
      storeId: 's1', storeName: 'Cedar Craft', storeType: StoreType.Physical,
      logoUrl: null, primaryColor: '#5B213A', contactEmail: null, contactPhone: null,
      publicAddress: '', fulfillmentAddress: 'Warehouse 12', deliveryEnabled: true, pickupEnabled: true,
      newProductBadgeDays: 14, minDiscountBadgePercent: 5, lowStockThreshold: 5,
      currencyCode: 'JOD', timeZoneId: 'UTC', storeVersion: 'sv1', settingsVersion: 'stv1',
    };
    vi.stubGlobal('fetch', vi.fn(async (input: RequestInfo | URL) => {
      const url = String(input);
      if (url === '/api/stores/cedar/merchant/delivery-zones') return jsonRes({ title: 'Unavailable' }, 503);
      if (url.startsWith('/api/stores/cedar/merchant/products?')) return jsonRes({ title: 'Unavailable' }, 503);
      if (url === '/api/stores/cedar/merchant/settings') return jsonRes(settings);
      throw new Error(`Unexpected URL: ${url}`);
    }));

    render(
      <AppPreferencesContext.Provider value={enPrefs}>
        <MerchantSettingsSection slug="cedar" store={sampleStore} onNavigate={vi.fn()} />
      </AppPreferencesContext.Provider>
    );

    expect(await screen.findByLabelText('Fulfillment / Dispatch Address (internal only)')).toHaveValue('Warehouse 12');
    expect(screen.getAllByText('The service is temporarily unavailable. Please try again shortly.')).toHaveLength(2);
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

  it('distinguishes failed media loading from an empty product and retries', async () => {
    let attempts = 0;
    vi.stubGlobal('fetch', vi.fn(async (input: RequestInfo | URL) => {
      if (String(input) === '/api/stores/cedar/merchant/products/p3/images') {
        attempts += 1;
        return attempts === 1 ? jsonRes({ title: 'Unavailable' }, 503) : jsonRes([]);
      }
      throw new Error(`Unexpected URL: ${String(input)}`);
    }));

    render(
      <AppPreferencesContext.Provider value={enPrefs}>
        <ProductMediaDialog
          slug="cedar"
          product={{
            id: 'p3', storeId: 's1', categoryId: 'c1', name: 'Tea', description: null,
            sku: 'TEA-1', price: 3, currencyCode: 'JOD', status: ProductStatus.Published,
            onHand: 4, reserved: 0, inventoryVersion: 'iv1', productVersion: 'pv1',
          }}
          onClose={() => {}}
        />
      </AppPreferencesContext.Provider>
    );

    expect(await screen.findByText(/Could not load images/)).toBeInTheDocument();
    expect(screen.queryByText('No images added for this product yet.')).not.toBeInTheDocument();
    fireEvent.click(screen.getByRole('button', { name: 'Retry' }));
    await waitFor(() => expect(screen.getByText('No images added for this product yet.')).toBeInTheDocument());
    expect(attempts).toBe(2);
  });
});
