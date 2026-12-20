import { StrictMode } from 'react';
import { fireEvent, render, screen, waitFor, within } from '@testing-library/react';
import { afterEach, describe, expect, it, vi } from 'vitest';
import { StoreType, type PublicStoreIdentityDto } from '@/api/contracts';
import { AppPreferencesContext, type AppPreferencesContextValue } from '@/lib/app-preferences';
import { StorefrontPage } from '@/features/storefront/pages/StorefrontPage';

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

const arPrefs: AppPreferencesContextValue = {
  ...enPrefs,
  lang: 'ar',
  isAr: true,
  locale: 'ar-JO',
};

const nexaStore: PublicStoreIdentityDto = {
  storeName: 'NexaCore',
  storeSlug: 'nexacore',
  storeType: StoreType.OnlineOnly,
  currencyCode: 'JOD',
  logoUrl: null,
  primaryColor: '#EF343B',
  contactEmail: 'support@nexacore.test',
  contactPhone: '+962790000000',
  deliveryEnabled: true,
  pickupEnabled: false,
  publicAddress: null,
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

    const { container } = render(
      <AppPreferencesContext.Provider value={enPrefs}>
        <StorefrontPage slug="cedar" store={storeWithLogo} user={null} onNavigate={() => {}} />
      </AppPreferencesContext.Provider>
    );

    const catalogList = container.querySelector('#rf-product-list');
    expect(catalogList).toHaveAttribute('data-catalog-status', 'loading');
    expect(catalogList).toHaveAttribute('aria-busy', 'true');

    await waitFor(() => expect(screen.getByText('Arabic Coffee')).toBeInTheDocument());
    expect(catalogList).toHaveAttribute('data-catalog-status', 'ready');
    expect(catalogList).toHaveAttribute('aria-busy', 'false');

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
    fireEvent.click(screen.getByRole('button', { name: 'Quick view Arabic Coffee' }));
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

    const { container } = render(
      <AppPreferencesContext.Provider value={enPrefs}>
        <StorefrontPage slug="cedar" store={storeWithLogo} user={null} onNavigate={() => {}} />
      </AppPreferencesContext.Provider>
    );

    const catalogList = container.querySelector('#rf-product-list');

    // 1. Catalog request failure shows error + Retry button
    await waitFor(() => expect(screen.getByRole('button', { name: 'Retry' })).toBeInTheDocument());
    expect(catalogList).toHaveAttribute('data-catalog-status', 'error');

    // 2. Retry succeeds with empty catalog
    failProducts = false;
    fireEvent.click(screen.getByRole('button', { name: 'Retry' }));
    await waitFor(() =>
      expect(screen.getByText('No published products are available in this store yet.')).toBeInTheDocument()
    );
    expect(catalogList).toHaveAttribute('data-catalog-status', 'empty');

    // 3. Search query with 0 results shows distinct no-search-results message + Clear Filters
    fireEvent.change(screen.getByLabelText('Search products'), { target: { value: 'matcha' } });
    await waitFor(() =>
      expect(screen.getByText('No products match your search query.')).toBeInTheDocument()
    );
    expect(screen.getByRole('button', { name: 'Clear Filters' })).toBeInTheDocument();
  });
  it('renders the NexaCore home composition and an interactive hero carousel', async () => {
    const fetchMock = vi.fn(async (input: RequestInfo | URL) => {
      const url = String(input);
      if (url === '/api/stores/nexacore/catalog/categories') {
        return jsonRes({
          categories: [
            { id: 'gpu', name: 'كروت الشاشة', slug: 'graphics-cards', sortOrder: 1, productCount: 1, featuredProductImageUrl: '/images/demo-gpu.png' },
            { id: 'laptop', name: 'اللابتوبات', slug: 'laptops', sortOrder: 2, productCount: 0 },
          ],
        });
      }
      if (url === '/api/stores/nexacore/catalog/brands') {
        return jsonRes([
          { id: 'brand-msi', slug: 'msi', name: 'MSI', logoUrl: null, productCount: 5 },
          { id: 'brand-asus', slug: 'asus', name: 'ASUS', logoUrl: null, productCount: 3 },
        ]);
      }
      if (url.startsWith('/api/stores/nexacore/catalog/products?')) {
        const dealProduct = {
          id: 'gpu-1',
          categoryId: 'gpu',
          categoryName: 'كروت الشاشة',
          categorySlug: 'graphics-cards',
          name: 'Demo Graphics Card',
          price: 189,
          currencyCode: 'JOD',
          primaryImageUrl: '/images/demo-gpu.png',
          isAvailable: true,
        };
        return jsonRes({
          page: 1,
          pageSize: url.includes('onSale=true') ? 10 : 12,
          totalCount: 1,
          totalPages: 1,
          items: [dealProduct],
        });
      }
      throw new Error(`Unexpected URL: ${url}`);
    });
    vi.stubGlobal('fetch', fetchMock);

    const { container, rerender } = render(
      <StrictMode>
        <AppPreferencesContext.Provider value={arPrefs}>
          <StorefrontPage slug="nexacore" store={nexaStore} user={null} onNavigate={() => {}} />
        </AppPreferencesContext.Provider>
      </StrictMode>
    );

    await waitFor(() => expect(screen.getByRole('heading', { name: 'ارتقِ بتجربتك التقنية مع NexaCore' })).toBeInTheDocument());
    expect(screen.getByRole('heading', { name: 'استكشف أقسامنا' })).toBeInTheDocument();
    expect(screen.getByRole('heading', { name: 'وصل حديثًا' })).toBeInTheDocument();
    expect(container.querySelector('.rf-nexa-benefits')).not.toBeInTheDocument();
    expect(container.querySelector('.rf-nexa-arrivals__timer')).not.toBeInTheDocument();
    expect(container.querySelector('.rf-nexa-arrival-card__discount')).not.toBeInTheDocument();
    expect(container.querySelector('.rf-nexa-arrival-card__old-price')).not.toBeInTheDocument();
    expect(container.querySelector('.rf-nexa-hero')).toBeInTheDocument();
    const arrivalsSection = container.querySelector<HTMLElement>('#rf-nexa-arrivals');
    expect(arrivalsSection).toBeInTheDocument();
    expect(within(arrivalsSection!).getByRole('button', { name: 'أضف للسلة' })).toBeInTheDocument();
    await waitFor(() => expect(container.querySelector('.rf-category-showcase__symbol img')).toHaveAttribute('src', '/images/demo-gpu.png'));
    const productListRequests = fetchMock.mock.calls.filter(([input]) =>
      String(input).startsWith('/api/stores/nexacore/catalog/products?')
    );
    // Only the main listing and deals rail should load products. Category imagery
    // is supplied by the categories response, not a product request per category.
    expect(productListRequests).toHaveLength(2);
    expect(productListRequests.some(([input]) => String(input).includes('categorySlug='))).toBe(false);
    expect(fetchMock.mock.calls.filter(([input]) =>
      String(input) === '/api/stores/nexacore/catalog/categories'
    )).toHaveLength(1);
    expect(fetchMock.mock.calls.filter(([input]) =>
      String(input) === '/api/stores/nexacore/catalog/brands'
    )).toHaveLength(1);

    // Updating the public store DTO without changing the tenant identity must not
    // reload the home deals or brands. The page depends on the derived store kind,
    // not the object identity of the entire DTO.
    rerender(
      <StrictMode>
        <AppPreferencesContext.Provider value={arPrefs}>
          <StorefrontPage slug="nexacore" store={{ ...nexaStore }} user={null} onNavigate={() => {}} />
        </AppPreferencesContext.Provider>
      </StrictMode>
    );
    await waitFor(() => expect(container.querySelector('#rf-nexa-deals')).toBeInTheDocument());
    expect(fetchMock.mock.calls.filter(([input]) =>
      String(input).startsWith('/api/stores/nexacore/catalog/products?')
    )).toHaveLength(2);
    expect(fetchMock.mock.calls.filter(([input]) =>
      String(input) === '/api/stores/nexacore/catalog/brands'
    )).toHaveLength(1);

    const categoriesSection = container.querySelector<HTMLElement>('#rf-nexa-categories')!;
    expect(within(categoriesSection).getAllByRole('button', { name: /كروت الشاشة/ })).toHaveLength(1);
    expect(within(categoriesSection).queryByRole('button', { name: /اللابتوبات/ })).not.toBeInTheDocument();
    expect(categoriesSection.querySelector('.rf-category-showcase__subtitle')).not.toBeInTheDocument();
    const tile = categoriesSection.querySelector('.rf-category-showcase__tile')!;
    expect(tile.firstElementChild).toHaveClass('rf-category-showcase__name');
    await waitFor(() => {
      expect(container.querySelector('#rf-nexa-deals')).toBeInTheDocument();
      expect(container.querySelector('#rf-nexa-brands')).toBeInTheDocument();
    });
    const orderedSections = [
      container.querySelector('.rf-nexa-hero'),
      container.querySelector('#rf-nexa-categories'),
      container.querySelector('#rf-nexa-deals'),
      container.querySelector('#rf-nexa-arrivals'),
      container.querySelector('#rf-nexa-brands'),
    ];
    expect(orderedSections.every(Boolean)).toBe(true);
    expect(container.querySelector('.rf-store-benefits')).not.toBeInTheDocument();
    for (let index = 0; index < orderedSections.length - 1; index += 1) {
      expect(orderedSections[index]!.compareDocumentPosition(orderedSections[index + 1]!) & Node.DOCUMENT_POSITION_FOLLOWING).toBeTruthy();
    }
    expect(container.querySelector('.rf-nexa-campaign')).not.toBeInTheDocument();

    fireEvent.click(screen.getByRole('button', { name: 'الشريحة التالية' }));
    expect(screen.getByRole('heading', { name: 'صورة أوضح. تجربة أقوى. NexaCore' })).toBeInTheDocument();
  });

  it('navigates with ?category= when selecting a category sphere and resets to store root when clearing filters', async () => {
    const onNavigate = vi.fn();
    const fetchMock = vi.fn(async (input: RequestInfo | URL) => {
      const url = String(input);
      if (url === '/api/stores/nexacore/catalog/categories') {
        return jsonRes({
          categories: [
            { id: 'storage', name: 'Storage', nameAr: 'Storage', slug: 'storage', sortOrder: 1 },
            { id: 'gpu', name: 'Graphics Cards', nameAr: 'Graphics Cards', slug: 'graphics-cards', sortOrder: 2 },
          ],
        });
      }
      if (url === '/api/stores/nexacore/catalog/brands') {
        return jsonRes([]);
      }
      if (url.startsWith('/api/stores/nexacore/catalog/products?')) {
        return jsonRes({
          page: 1,
          pageSize: 12,
          totalCount: 1,
          totalPages: 1,
          items: [
            {
              id: 'ssd-1',
              categoryId: 'storage',
              categoryName: 'Storage',
              categorySlug: 'storage',
              name: 'NVMe SSD 1TB',
              price: 65,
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
        <StorefrontPage slug="nexacore" store={nexaStore} user={null} onNavigate={onNavigate} locationSearch="?category=storage" />
      </AppPreferencesContext.Provider>
    );

    await waitFor(() => expect(screen.getByRole('heading', { name: 'اكتشف المنتجات' })).toBeInTheDocument());
    expect(screen.getByRole('button', { name: 'Storage', pressed: true })).toBeInTheDocument();

    fireEvent.click(screen.getByRole('button', { name: 'مسح الفلاتر' }));
    expect(onNavigate).toHaveBeenCalledWith('/s/nexacore');
  });

  it('pushes ?category= URL when clicking a category sphere on the NexaCore home view', async () => {
    const onNavigate = vi.fn();
    const fetchMock = vi.fn(async (input: RequestInfo | URL) => {
      const url = String(input);
      if (url === '/api/stores/nexacore/catalog/categories') {
        return jsonRes({
          categories: [
            { id: 'storage', name: 'Storage', nameAr: 'Storage', slug: 'storage', sortOrder: 1, productCount: 2 },
          ],
        });
      }
      if (url === '/api/stores/nexacore/catalog/brands') {
        return jsonRes([]);
      }
      if (url.startsWith('/api/stores/nexacore/catalog/products?')) {
        return jsonRes({
          page: 1,
          pageSize: 12,
          totalCount: 1,
          totalPages: 1,
          items: [],
        });
      }
      throw new Error(`Unexpected URL: ${url}`);
    });
    vi.stubGlobal('fetch', fetchMock);

    const { container } = render(
      <AppPreferencesContext.Provider value={arPrefs}>
        <StorefrontPage slug="nexacore" store={nexaStore} user={null} onNavigate={onNavigate} />
      </AppPreferencesContext.Provider>
    );

    await waitFor(() => expect(container.querySelector('#rf-nexa-categories')).toBeInTheDocument());
    const sphereButton = within(container.querySelector('#rf-nexa-categories') as HTMLElement).getByRole('button', { name: /Storage/ });
    fireEvent.click(sphereButton);
    expect(onNavigate).toHaveBeenCalledWith('/s/nexacore?category=storage');
  });

  it('skips NexaCore home-only deals and brands requests on filtered category views', async () => {
    const requestedUrls: string[] = [];
    const fetchMock = vi.fn(async (input: RequestInfo | URL) => {
      const url = String(input);
      requestedUrls.push(url);
      if (url === '/api/stores/nexacore/catalog/categories') {
        return jsonRes({
          categories: [
            { id: 'storage', name: 'Storage', nameAr: 'Storage', slug: 'storage', sortOrder: 1, productCount: 2 },
          ],
        });
      }
      if (url.startsWith('/api/stores/nexacore/catalog/products?')) {
        return jsonRes({
          page: 1,
          pageSize: 15,
          totalCount: 0,
          totalPages: 1,
          items: [],
        });
      }
      throw new Error(`Unexpected home-only request on filtered view: ${url}`);
    });
    vi.stubGlobal('fetch', fetchMock);

    render(
      <AppPreferencesContext.Provider value={arPrefs}>
        <StorefrontPage
          slug="nexacore"
          store={nexaStore}
          user={null}
          onNavigate={vi.fn()}
          locationSearch="?category=storage"
        />
      </AppPreferencesContext.Provider>,
    );

    await waitFor(() => {
      expect(requestedUrls.some(url => url.includes('categorySlug=storage'))).toBe(true);
    });
    expect(requestedUrls.some(url => url.includes('/catalog/brands'))).toBe(false);
    expect(requestedUrls.some(url => url.includes('onSale=true'))).toBe(false);
  });

});
