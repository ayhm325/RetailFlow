import { Suspense } from 'react';
import { cleanup, render, screen, waitFor } from '@testing-library/react';
import { afterEach, describe, expect, it, vi } from 'vitest';
import type { AppPreferencesContextValue } from '@/lib/app-preferences';
import { AppPreferencesContext } from '@/lib/app-preferences';
import { StoreCommercePages } from './StoreCommercePages';

const api = vi.hoisted(() => ({
  getCategories: vi.fn(),
  getBrands: vi.fn(),
  getCatalogFilters: vi.fn(),
  getProducts: vi.fn(),
  getProductDetails: vi.fn(),
  addCartItem: vi.fn(),
}));

vi.mock('@/api/endpoints', () => ({
  customerApi: {
    addCartItem: api.addCartItem,
  },
  storePublicApi: {
    getCategories: api.getCategories,
    getBrands: api.getBrands,
    getCatalogFilters: api.getCatalogFilters,
    getProducts: api.getProducts,
    getProductDetails: api.getProductDetails,
  },
}));

vi.mock('@/features/storefront/state/saved-products', () => ({
  useSavedProducts: () => ({
    products: [],
    count: 0,
    isSaved: () => false,
    toggle: vi.fn(),
  }),
}));

vi.mock('@/features/storefront/state/compare-products', () => ({
  useCompareProducts: () => ({
    products: [],
    count: 0,
    isCompared: () => false,
    toggle: vi.fn(),
    clear: vi.fn(),
    remove: vi.fn(),
  }),
}));

const preferences: AppPreferencesContextValue = {
  lang: 'en',
  isAr: false,
  locale: 'en-US',
  density: 'sculpted',
  toggleLang: vi.fn(),
  toggleDensity: vi.fn(),
};

describe('StoreCommercePages async product archive boundary', () => {
  afterEach(() => {
    cleanup();
    vi.clearAllMocks();
  });

  it('loads the product archive chunk and preserves the empty catalog state', async () => {
    api.getCategories.mockResolvedValue({ categories: [] });
    api.getBrands.mockResolvedValue([]);
    api.getCatalogFilters.mockResolvedValue(null);
    api.getProducts.mockResolvedValue({
      items: [],
      totalCount: 0,
      totalPages: 0,
    });

    render(
      <AppPreferencesContext.Provider value={preferences}>
        <Suspense fallback={<div role="status">Loading storefront page</div>}>
          <StoreCommercePages
            slug="cedar"
            store={null}
            user={null}
            view="shop"
            onNavigate={vi.fn()}
          />
        </Suspense>
      </AppPreferencesContext.Provider>,
    );

    expect(await screen.findByRole('heading', { name: 'Shop all products' })).toBeInTheDocument();
    expect(await screen.findByRole('heading', { name: 'No products found' })).toBeInTheDocument();

    await waitFor(() => expect(api.getProducts).toHaveBeenCalledTimes(1));
    expect(api.getProducts).toHaveBeenCalledWith(
      'cedar',
      expect.objectContaining({ page: 1, pageSize: 15 }),
      expect.any(AbortSignal),
    );
  });
});
