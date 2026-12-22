import { fireEvent, render, screen, waitFor } from '@testing-library/react';
import { afterEach, describe, expect, it, vi } from 'vitest';
import { AppPreferencesContext, type AppPreferencesContextValue } from '@/lib/app-preferences';
import { MerchantCategoriesSection } from '@/features/merchant/components/categories/MerchantCategoriesSection';
import { MerchantBrandsSection } from '@/features/merchant/components/brands/MerchantBrandsSection';
import { MerchantDeliveryZonesSection } from '@/features/merchant/components/delivery-zones/MerchantDeliveryZonesSection';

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

describe('WP-MD-05 Catalog Management (Categories, Brands, Delivery Zones)', () => {
  afterEach(() => {
    vi.unstubAllGlobals();
    vi.restoreAllMocks();
  });

  it('Categories: renders hierarchy, product count navigation, delete guard when in use, and deletes unused category', async () => {
    const parentId = '11111111-1111-1111-1111-111111111111';
    const childId = '22222222-2222-2222-2222-222222222222';
    const unusedId = '33333333-3333-3333-3333-333333333333';

    const categories = [
      {
        id: parentId,
        storeId: 's1',
        name: 'Electronics',
        slug: 'electronics',
        sortOrder: 10,
        isActive: true,
        version: 'v1',
        parentCategoryId: null,
        productCount: 0,
        childCategoryCount: 1,
      },
      {
        id: childId,
        storeId: 's1',
        name: 'Laptops',
        slug: 'laptops',
        sortOrder: 20,
        isActive: true,
        version: 'v2',
        parentCategoryId: parentId,
        productCount: 3,
        childCategoryCount: 0,
      },
      {
        id: unusedId,
        storeId: 's1',
        name: 'Unused Leaf',
        slug: 'unused-leaf',
        sortOrder: 30,
        isActive: false,
        version: 'v3',
        parentCategoryId: null,
        productCount: 0,
        childCategoryCount: 0,
      },
    ];

    const fetchMock = vi.fn(async (input: RequestInfo | URL, init?: RequestInit) => {
      const url = String(input);
      if (url.endsWith('/merchant/categories') && (!init?.method || init.method === 'GET')) {
        return jsonRes(categories);
      }
      if (url.endsWith(`/merchant/categories/${unusedId}`) && init?.method === 'DELETE') {
        expect(new Headers(init.headers).get('If-Match')).toBe('"v3"');
        return new Response(null, { status: 204 });
      }
      return jsonRes({ title: 'Unexpected' }, 500);
    });
    vi.stubGlobal('fetch', fetchMock);

    const onNavigate = vi.fn();
    render(
      <AppPreferencesContext.Provider value={enPrefs}>
        <MerchantCategoriesSection slug="test-store" onNavigate={onNavigate} />
      </AppPreferencesContext.Provider>
    );

    await screen.findByText('Laptops');
    expect(screen.getByText('(Electronics)')).toBeTruthy();

    // Clicking product count navigates to filtered Products
    fireEvent.click(screen.getByRole('button', { name: '3' }));
    expect(onNavigate).toHaveBeenCalledWith(`/s/test-store/merchant/products?categoryId=${childId}`);

    // Used category cannot be confirmed for delete
    fireEvent.click(screen.getByRole('button', { name: 'Delete Laptops' }));
    expect(screen.getByText(/cannot be deleted because it has assigned products or child categories/i)).toBeTruthy();
    expect((screen.getByRole('button', { name: 'Confirm Delete' }) as HTMLButtonElement).disabled).toBe(true);
    fireEvent.click(screen.getByRole('button', { name: 'Cancel' }));

    // Unused category deletes with If-Match
    fireEvent.click(screen.getByRole('button', { name: 'Delete Unused Leaf' }));
    const confirmBtn = screen.getByRole('button', { name: 'Confirm Delete' }) as HTMLButtonElement;
    expect(confirmBtn.disabled).toBe(false);
    fireEvent.click(confirmBtn);

    await waitFor(() => {
      expect(screen.queryByText('Unused Leaf')).toBeNull();
    });
  });

  it('Brands: preserves logo on edit, navigates by brandId, and deletes unused brand', async () => {
    const usedBrandId = '44444444-4444-4444-4444-444444444444';
    const unusedBrandId = '55555555-5555-5555-5555-555555555555';

    const brands = [
      {
        id: usedBrandId,
        storeId: 's1',
        name: 'ThinkGear',
        slug: 'thinkgear',
        logoUrl: 'https://cdn.example.test/think.png',
        description: 'Hardware',
        isActive: true,
        sortOrder: 1,
        version: 'b1',
        productCount: 4,
      },
      {
        id: unusedBrandId,
        storeId: 's1',
        name: 'OldBrand',
        slug: 'oldbrand',
        logoUrl: null,
        description: null,
        isActive: false,
        sortOrder: 2,
        version: 'b2',
        productCount: 0,
      },
    ];

    const capturedBodies: Array<{ logoUrl?: string | null }> = [];
    const fetchMock = vi.fn(async (input: RequestInfo | URL, init?: RequestInit) => {
      const url = String(input);
      if (url.endsWith('/merchant/brands') && (!init?.method || init.method === 'GET')) {
        return jsonRes(brands);
      }
      if (url.endsWith(`/merchant/brands/${usedBrandId}`) && init?.method === 'PUT') {
        capturedBodies.push(JSON.parse(String(init.body)));
        return jsonRes({ ...brands[0], name: 'ThinkGear Pro', version: 'b1-next' });
      }
      if (url.endsWith(`/merchant/brands/${unusedBrandId}`) && init?.method === 'DELETE') {
        expect(new Headers(init.headers).get('If-Match')).toBe('"b2"');
        return new Response(null, { status: 204 });
      }
      return jsonRes({ title: 'Unexpected' }, 500);
    });
    vi.stubGlobal('fetch', fetchMock);

    const onNavigate = vi.fn();
    render(
      <AppPreferencesContext.Provider value={enPrefs}>
        <MerchantBrandsSection slug="test-store" onNavigate={onNavigate} />
      </AppPreferencesContext.Provider>
    );

    await screen.findByText('ThinkGear');
    fireEvent.click(screen.getByRole('button', { name: '4 products' }));
    expect(onNavigate).toHaveBeenCalledWith(`/s/test-store/merchant/products?brandId=${usedBrandId}`);

    // Edit brand name only -> logoUrl preserved
    fireEvent.click(screen.getByRole('button', { name: 'Edit ThinkGear' }));
    fireEvent.change(screen.getByLabelText('Brand name'), { target: { value: 'ThinkGear Pro' } });
    fireEvent.click(screen.getByRole('button', { name: 'Save brand' }));
    await screen.findByText('ThinkGear Pro');
    expect(capturedBodies[0]?.logoUrl).toBe('https://cdn.example.test/think.png');

    // Delete unused brand
    fireEvent.click(screen.getByRole('button', { name: 'Delete OldBrand' }));
    fireEvent.click(screen.getByRole('button', { name: 'Confirm Delete' }));
    await waitFor(() => {
      expect(screen.queryByText('OldBrand')).toBeNull();
    });
  });

  it('Delivery Zones: filters by search, guards delete on orderCount > 0, and deletes unused zone', async () => {
    const usedZoneId = '66666666-6666-6666-6666-666666666666';
    const unusedZoneId = '77777777-7777-7777-7777-777777777777';

    const zones = [
      {
        id: usedZoneId,
        storeId: 's1',
        name: 'Amman West',
        flatFee: 3.5,
        isEnabled: true,
        createdAtUtc: '2026-12-01T10:00:00Z',
        version: 'z1',
        orderCount: 2,
      },
      {
        id: unusedZoneId,
        storeId: 's1',
        name: 'Zarqa',
        flatFee: 5.0,
        isEnabled: false,
        createdAtUtc: '2026-12-02T10:00:00Z',
        version: 'z2',
        orderCount: 0,
      },
    ];

    const fetchMock = vi.fn(async (input: RequestInfo | URL, init?: RequestInit) => {
      const url = String(input);
      if (url.endsWith('/merchant/delivery-zones') && (!init?.method || init.method === 'GET')) {
        return jsonRes(zones);
      }
      if (url.endsWith(`/merchant/delivery-zones/${unusedZoneId}`) && init?.method === 'DELETE') {
        expect(new Headers(init.headers).get('If-Match')).toBe('"z2"');
        return new Response(null, { status: 204 });
      }
      return jsonRes({ title: 'Unexpected' }, 500);
    });
    vi.stubGlobal('fetch', fetchMock);

    render(
      <AppPreferencesContext.Provider value={enPrefs}>
        <MerchantDeliveryZonesSection
          slug="test-store"
          store={{ currencyCode: 'JOD' } as never}
          onNavigate={vi.fn()}
        />
      </AppPreferencesContext.Provider>
    );

    await screen.findByText('Amman West');
    expect(screen.getByText('Zarqa')).toBeTruthy();

    // Search filters list
    fireEvent.change(screen.getByLabelText('Search delivery zones'), { target: { value: 'Zarqa' } });
    expect(screen.queryByText('Amman West')).toBeNull();
    expect(screen.getAllByText('Zarqa').length).toBeGreaterThanOrEqual(1);
    expect(screen.getByRole('button', { name: 'Remove filter Search: Zarqa' })).toBeTruthy();
    fireEvent.click(screen.getByRole('button', { name: 'Clear search' }));
    expect(screen.getByText('Amman West')).toBeTruthy();

    // Used zone cannot be deleted
    fireEvent.click(screen.getByRole('button', { name: 'Delete Amman West' }));
    expect(screen.getByText(/referenced by 2 existing order/i)).toBeTruthy();
    expect((screen.getByRole('button', { name: 'Confirm Delete' }) as HTMLButtonElement).disabled).toBe(true);
    fireEvent.click(screen.getByRole('button', { name: 'Cancel' }));

    // Unused zone deletes with If-Match
    fireEvent.click(screen.getByRole('button', { name: 'Delete Zarqa' }));
    fireEvent.click(screen.getByRole('button', { name: 'Confirm Delete' }));
    await waitFor(() => {
      expect(screen.queryByText('Zarqa')).toBeNull();
    });
  });
});
