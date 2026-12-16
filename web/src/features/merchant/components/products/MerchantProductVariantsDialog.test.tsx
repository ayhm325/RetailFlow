import { fireEvent, render, screen, waitFor } from '@testing-library/react';
import { afterEach, describe, expect, it, vi } from 'vitest';
import { ProductStatus, type MerchantProductDto } from '@/api/contracts';
import { AppPreferencesContext, type AppPreferencesContextValue } from '@/lib/app-preferences';
import { MerchantProductVariantsDialog } from '@/features/merchant/components/products/MerchantProductVariantsDialog';
import { ProductDetailsPage } from '@/features/storefront/pages/ProductDetailsPage';

function jsonRes(payload: unknown, status = 200) {
  return new Response(JSON.stringify(payload), {
    status,
    headers: { 'content-type': status >= 400 ? 'application/problem+json' : 'application/json' },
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

const sampleSimpleProduct: MerchantProductDto = {
  id: 'prod-1',
  storeId: 'store-1',
  categoryId: 'cat-1',
  name: 'Classic Tee',
  description: 'Cotton',
  sku: 'TEE-BASE',
  price: 20,
  currencyCode: 'JOD',
  status: ProductStatus.Published,
  onHand: 5,
  reserved: 0,
  inventoryVersion: 'inv-1',
  productVersion: 'pv-1',
  hasVariants: false,
  options: null,
  variants: null,
};

describe('WP-MD-07 Product Variants UI & Storefront Selection', () => {
  afterEach(() => {
    vi.unstubAllGlobals();
    vi.restoreAllMocks();
  });

  it('MerchantProductVariantsDialog generates combinations, validates duplicate SKU, and saves with If-Match', async () => {
    const savedBodies: Array<{ hasVariants: boolean; variants: Array<{ sku: string | null }> }> = [];
    const fetchMock = vi.fn(async (input: RequestInfo | URL, init?: RequestInit) => {
      const url = String(input);
      if (url.endsWith('/merchant/products/prod-1/variants') && init?.method === 'PUT') {
        expect(new Headers(init.headers).get('If-Match')).toBe('"pv-1"');
        savedBodies.push(JSON.parse(String(init.body)));
        return jsonRes({ ...sampleSimpleProduct, hasVariants: true, productVersion: 'pv-2' });
      }
      return jsonRes({ title: 'Unexpected' }, 500);
    });
    vi.stubGlobal('fetch', fetchMock);

    const onSaved = vi.fn();
    render(
      <AppPreferencesContext.Provider value={enPrefs}>
        <MerchantProductVariantsDialog
          slug="alpha-store"
          product={sampleSimpleProduct}
          isAr={false}
          locale="en-US"
          onClose={vi.fn()}
          onSaved={onSaved}
          onConcurrencyConflict={vi.fn()}
        />
      </AppPreferencesContext.Provider>
    );

    fireEvent.click(screen.getByRole('button', { name: 'With Variants' }));
    fireEvent.change(screen.getByLabelText('Option 1 Name'), { target: { value: 'Color' } });
    fireEvent.change(screen.getByLabelText('Values (comma-separated)'), { target: { value: 'Black, White' } });

    expect(screen.getByText(/Estimated combinations: 2/)).toBeTruthy();
    fireEvent.click(screen.getByRole('button', { name: 'Generate & Preview Combinations' }));

    await screen.findByText('Color: Black');
    expect(screen.getByText('Color: White')).toBeTruthy();

    const skuInputs = screen.getAllByLabelText('SKU');
    fireEvent.change(skuInputs[0], { target: { value: 'DUP-SKU' } });
    fireEvent.change(skuInputs[1], { target: { value: 'DUP-SKU' } });
    fireEvent.click(screen.getByRole('button', { name: 'Save Variants' }));
    expect(screen.getByText(/Duplicate variant SKU: DUP-SKU/)).toBeTruthy();

    fireEvent.change(skuInputs[1], { target: { value: 'TEE-WHT' } });
    fireEvent.click(screen.getByRole('button', { name: 'Save Variants' }));

    await waitFor(() => {
      expect(onSaved).toHaveBeenCalledTimes(1);
    });
    expect(savedBodies[0]?.hasVariants).toBe(true);
    expect(savedBodies[0]?.variants.map(v => v.sku)).toEqual(['DUP-SKU', 'TEE-WHT']);
  });

  it('Storefront ProductDetailsPage selects valid variant, updates price/SKU, blocks invalid combo, and passes variantId to cart', async () => {
    const cartPayloads: Array<{ productId: string; quantity: number; variantId?: string | null }> = [];
    const fetchMock = vi.fn(async (input: RequestInfo | URL, init?: RequestInit) => {
      const url = String(input);
      if (url.endsWith('/catalog/products/prod-var-1')) {
        return jsonRes({
          id: 'prod-var-1',
          categoryId: 'cat-1',
          categoryName: 'Apparel',
          categorySlug: 'apparel',
          name: 'Classic Tee',
          description: 'Cotton',
          sku: null,
          price: 20,
          currencyCode: 'JOD',
          isAvailable: true,
          images: [],
          hasVariants: true,
          options: [
            { id: 'opt-c', name: 'Color', sortOrder: 0, values: ['Black', 'White'] },
            { id: 'opt-s', name: 'Size', sortOrder: 1, values: ['M', 'L'] },
          ],
          variants: [
            {
              id: 'var-blk-m',
              sku: 'TEE-BLK-M',
              combinationKey: 'COLOR=BLACK|SIZE=M',
              optionSummary: 'Color: Black / Size: M',
              price: 22,
              isActive: true,
              inStock: true,
              availableQuantity: 3,
              optionValues: [
                { optionId: 'opt-c', optionName: 'Color', value: 'Black' },
                { optionId: 'opt-s', optionName: 'Size', value: 'M' },
              ],
            },
            {
              id: 'var-wht-l',
              sku: 'TEE-WHT-L',
              combinationKey: 'COLOR=WHITE|SIZE=L',
              optionSummary: 'Color: White / Size: L',
              price: 25,
              isActive: true,
              inStock: true,
              availableQuantity: 2,
              optionValues: [
                { optionId: 'opt-c', optionName: 'Color', value: 'White' },
                { optionId: 'opt-s', optionName: 'Size', value: 'L' },
              ],
            },
          ],
        });
      }
      if (url.includes('/catalog/products?')) {
        return jsonRes({ page: 1, pageSize: 4, totalCount: 0, totalPages: 0, items: [] });
      }
      if (url.endsWith('/cart/items/add') && init?.method === 'POST') {
        cartPayloads.push(JSON.parse(String(init.body)));
        return jsonRes({ storeId: 's1', customerId: 'c1', currencyCode: 'JOD', subtotal: 22, items: [] });
      }
      return jsonRes({ title: 'Unexpected' }, 500);
    });
    vi.stubGlobal('fetch', fetchMock);

    render(
      <AppPreferencesContext.Provider value={enPrefs}>
        <ProductDetailsPage
          slug="alpha-store"
          productId="prod-var-1"
          store={{ slug: 'alpha-store', name: 'Alpha', currencyCode: 'JOD', deliveryEnabled: true, pickupEnabled: true } as never}
          user={{ userId: 'c1', storeId: 's1', email: 'c@test', displayName: 'Buyer', role: 1 } as never}
          onNavigate={vi.fn()}
        />
      </AppPreferencesContext.Provider>
    );

    await screen.findByTestId('storefront-variant-selector');
    const addBtn = screen.getByRole('button', { name: 'Add to cart' }) as HTMLButtonElement;
    expect(addBtn.disabled).toBe(true);

    // Select invalid combo Black + L
    fireEvent.click(screen.getByRole('button', { name: 'Black' }));
    fireEvent.click(screen.getByRole('button', { name: 'L' }));
    expect(screen.getByText('This combination is currently unavailable.')).toBeTruthy();
    expect(addBtn.disabled).toBe(true);

    // Select valid combo Black + M
    fireEvent.click(screen.getByRole('button', { name: 'M' }));
    expect(screen.getByText('TEE-BLK-M')).toBeTruthy();
    expect(addBtn.disabled).toBe(false);

    const increase = screen.getByRole('button', { name: 'Increase quantity' });
    fireEvent.click(increase);
    fireEvent.click(increase);
    expect(screen.getByLabelText('Selected quantity').textContent).toBe('3');
    expect((increase as HTMLButtonElement).disabled).toBe(true);

    fireEvent.click(screen.getByRole('button', { name: 'White' }));
    fireEvent.click(screen.getByRole('button', { name: 'L' }));
    expect(screen.getByLabelText('Selected quantity').textContent).toBe('2');
    expect((increase as HTMLButtonElement).disabled).toBe(true);

    fireEvent.click(addBtn);
    await waitFor(() => {
      expect(cartPayloads).toHaveLength(1);
    });
    expect(cartPayloads[0]).toEqual({ productId: 'prod-var-1', quantity: 2, variantId: 'var-wht-l' });
  });
});
