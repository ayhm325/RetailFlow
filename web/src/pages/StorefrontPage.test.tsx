import { fireEvent, render, screen, waitFor } from '@testing-library/react';
import { afterEach, describe, expect, it, vi } from 'vitest';
import { StoreType, type PublicStoreIdentityDto } from '@/api/contracts';
import { AppPreferencesContext, type AppPreferencesContextValue } from '@/lib/app-preferences';
import { StorefrontPage } from '@/pages/StorefrontPage';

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

const storeWithLogo: PublicStoreIdentityDto = {
  storeName: 'Cedar Craft',
  storeSlug: 'cedar',
  storeType: StoreType.Physical,
  currencyCode: 'JOD',
  logoUrl: '/images/cedar-logo.png',
  primaryColor: '#5B213A',
  contactEmail: 'hello@cedar.test',
  contactPhone: '+962790000000',
  deliveryEnabled: true,
  pickupEnabled: true,
  publicAddress: 'Amman, 7th Circle',
};

describe('DES-01 StorefrontPage & ProductImage', () => {
  afterEach(() => {
    vi.unstubAllGlobals();
    vi.restoreAllMocks();
  });

  it('renders store logo with fallback on error, product image with error fallback, and gallery navigation', async () => {
    const fetchMock = vi.fn(async (input: RequestInfo | URL) => {
      const url = String(input);
      if (url === '/api/stores/cedar/catalog/categories') {
        return jsonRes({
          categories: [{ id: 'c1', name: 'Coffee', slug: 'coffee', sortOrder: 1 }],
        });
      }
      if (url.startsWith('/api/stores/cedar/catalog/products?')) {
        return jsonRes({
          page: 1,
          pageSize: 12,
          totalCount: 1,
          totalPages: 1,
          items: [
            {
              id: 'p1',
              categoryId: 'c1',
              categoryName: 'Coffee',
              categorySlug: 'coffee',
              name: 'Arabic Coffee',
              price: 4.5,
              currencyCode: 'JOD',
              primaryImageUrl: '/images/coffee-1.jpg',
              isAvailable: true,
            },
          ],
        });
      }
      if (url === '/api/stores/cedar/catalog/products/p1') {
        return jsonRes({
          id: 'p1',
          categoryId: 'c1',
          categoryName: 'Coffee',
          categorySlug: 'coffee',
          name: 'Arabic Coffee',
          description: 'Cardamom roast',
          sku: 'COF-1',
          price: 4.5,
          currencyCode: 'JOD',
          isAvailable: true,
          images: [
            { imageUrl: '/images/coffee-1.jpg', altText: 'Front bag', sortOrder: 0 },
            { imageUrl: '/images/coffee-2.jpg', altText: 'Roast beans', sortOrder: 1 },
          ],
        });
      }
      throw new Error(`Unexpected URL: ${url}`);
    });
    vi.stubGlobal('fetch', fetchMock);

    render(
      <AppPreferencesContext.Provider value={enPrefs}>
        <StorefrontPage slug="cedar" store={storeWithLogo} user={null} onNavigate={() => {}} />
      </AppPreferencesContext.Provider>
    );

    await waitFor(() => expect(screen.getByText('Arabic Coffee')).toBeInTheDocument());

    // Store logo renders and falls back cleanly on image error
    const logoImg = screen.getByAltText('Cedar Craft');
    expect(logoImg).toHaveAttribute('src', '/images/cedar-logo.png');
    fireEvent.error(logoImg);
    expect(screen.queryByAltText('Cedar Craft')).not.toBeInTheDocument();

    // Product image renders and falls back to Image unavailable on error
    const prodImg = screen.getByAltText('Arabic Coffee');
    expect(prodImg).toHaveAttribute('src', '/images/coffee-1.jpg');
    fireEvent.error(prodImg);
    expect(screen.getByText('Image unavailable')).toBeInTheDocument();

    // Open Product Details dialog and navigate gallery
    fireEvent.click(screen.getByRole('button', { name: 'Details' }));
    await waitFor(() => expect(screen.getByText('Cardamom roast')).toBeInTheDocument());
    expect(screen.getByAltText('Front bag')).toBeInTheDocument();
    expect(screen.getByText('1 / 2')).toBeInTheDocument();

    fireEvent.click(screen.getByRole('button', { name: 'Next image' }));
    expect(screen.getByAltText('Roast beans')).toBeInTheDocument();
    expect(screen.getByText('2 / 2')).toBeInTheDocument();
  });

  it('distinguishes empty catalog, no search results, and API error with retry', async () => {
    let failProducts = true;
    const fetchMock = vi.fn(async (input: RequestInfo | URL) => {
      const url = String(input);
      if (url === '/api/stores/cedar/catalog/categories') {
        return jsonRes({ categories: [] });
      }
      if (url.startsWith('/api/stores/cedar/catalog/products?')) {
        if (failProducts) {
          return jsonRes({ title: 'Server Error', status: 500 }, 500);
        }
        return jsonRes({
          page: 1,
          pageSize: 12,
          totalCount: 0,
          totalPages: 0,
          items: [],
        });
      }
      throw new Error(`Unexpected URL: ${url}`);
    });
    vi.stubGlobal('fetch', fetchMock);

    render(
      <AppPreferencesContext.Provider value={enPrefs}>
        <StorefrontPage slug="cedar" store={storeWithLogo} user={null} onNavigate={() => {}} />
      </AppPreferencesContext.Provider>
    );

    // 1. Catalog request failure shows error + Retry button
    await waitFor(() => expect(screen.getByRole('button', { name: 'Retry' })).toBeInTheDocument());

    // 2. Retry succeeds with empty catalog
    failProducts = false;
    fireEvent.click(screen.getByRole('button', { name: 'Retry' }));
    await waitFor(() =>
      expect(screen.getByText('No published products are available in this store yet.')).toBeInTheDocument()
    );

    // 3. Search query with 0 results shows distinct no-search-results message + Clear Filters
    fireEvent.change(screen.getByLabelText('Search products'), { target: { value: 'matcha' } });
    await waitFor(() =>
      expect(screen.getByText('No products match your search query.')).toBeInTheDocument()
    );
    expect(screen.getByRole('button', { name: 'Clear Filters' })).toBeInTheDocument();
  });
});
