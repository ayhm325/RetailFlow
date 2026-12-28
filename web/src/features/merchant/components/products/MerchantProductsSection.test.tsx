import { fireEvent, render, screen, waitFor, within } from '@testing-library/react';
import { afterEach, describe, expect, it, vi } from 'vitest';
import { ApiError } from '@/api/client';
import {
  MerchantProductAvailabilityFilter,
  ProductStatus,
  StoreType,
  type MerchantBrandDto,
  type MerchantCategoryDto,
  type MerchantPagedProductsDto,
  type MerchantProductDto,
  type PublicStoreIdentityDto,
} from '@/api/contracts';
import { merchantApi } from '@/api/endpoints';
import { AppPreferencesContext, type AppPreferencesContextValue } from '@/lib/app-preferences';
import { MerchantProductsSection } from './MerchantProductsSection';

const enPrefs: AppPreferencesContextValue = {
  lang: 'en',
  toggleLang: () => {},
  density: 'sculpted',
  toggleDensity: () => {},
  isAr: false,
  locale: 'en-US',
};

const demoStore: PublicStoreIdentityDto = {
  storeName: 'Cedar Craft',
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

const catId = '11111111-1111-1111-1111-111111111111';
const brandId = '22222222-2222-2222-2222-222222222222';

const categories: MerchantCategoryDto[] = [
  {
    id: catId,
    storeId: 'store-1',
    name: 'Ceramics',
    slug: 'ceramics',
    sortOrder: 1,
    isActive: true,
    version: 'cat-v1',
  },
];

const brands: MerchantBrandDto[] = [
  {
    id: brandId,
    storeId: 'store-1',
    name: 'KilnHouse',
    slug: 'kilnhouse',
    logoUrl: null,
    description: null,
    sortOrder: 1,
    isActive: true,
    version: 'brand-v1',
  },
];

function makeProduct(overrides: Partial<MerchantProductDto> = {}): MerchantProductDto {
  return {
    id: 'prod-1',
    storeId: 'store-1',
    categoryId: catId,
    brandId,
    name: 'Clay Espresso Cup',
    description: 'Hand-glazed ceramic cup',
    sku: 'SKU-CUP-01',
    price: 12.5,
    compareAtPrice: 15,
    currencyCode: 'JOD',
    status: ProductStatus.Published,
    onHand: 18,
    reserved: 3,
    inventoryVersion: 'inv-v1',
    productVersion: 'prod-v1',
    hasVariants: false,
    ...overrides,
  };
}

function makePage(items: MerchantProductDto[]): MerchantPagedProductsDto {
  return {
    items,
    totalCount: items.length,
    page: 1,
    pageSize: 20,
  };
}

function renderSection() {
  return render(
    <AppPreferencesContext.Provider value={enPrefs}>
      <MerchantProductsSection slug="cedar" store={demoStore} onNavigate={vi.fn()} />
    </AppPreferencesContext.Provider>
  );
}

describe('CAT-009 MerchantProductsSection', () => {
  afterEach(() => {
    vi.restoreAllMocks();
    window.history.replaceState(null, '', '/');
  });

  it('renders loading state, populated product metrics/data, empty catalog, and API error with retry', async () => {
    vi.spyOn(merchantApi, 'getCategories').mockResolvedValue(categories);
    vi.spyOn(merchantApi, 'getBrands').mockResolvedValue(brands);

    let rejectFirst!: (err: unknown) => void;
    const getProductsSpy = vi
      .spyOn(merchantApi, 'getProducts')
      .mockImplementationOnce(
        () =>
          new Promise((_resolve, reject) => {
            rejectFirst = reject;
          })
      )
      .mockResolvedValueOnce(makePage([makeProduct()]))
      .mockResolvedValueOnce(makePage([]));

    renderSection();

    // Loading state
    expect(screen.getByRole('status')).toHaveTextContent('Loading products...');

    // Initial load API failure -> SectionErrorState with Retry
    rejectFirst(new ApiError(503, { title: 'Backend unavailable', detail: 'Backend unavailable' }));
    expect(await screen.findByText('The service is temporarily unavailable. Please try again shortly.')).toBeInTheDocument();

    // Retry -> Populated product list & data correctness
    fireEvent.click(screen.getByRole('button', { name: /Retry/i }));
    expect(await screen.findByText('Clay Espresso Cup')).toBeInTheDocument();
    const table = screen.getByRole('table');
    expect(within(table).getByText('SKU-CUP-01')).toBeInTheDocument();
    expect(within(table).getByText('Ceramics')).toBeInTheDocument();
    expect(within(table).getByText(/12\.500/)).toBeInTheDocument();
    expect(within(table).getByText('Published')).toBeInTheDocument();
    expect(within(table).getByText(/On hand:\s*18/)).toBeInTheDocument();
    expect(within(table).getByText(/Reserved:\s*3/)).toBeInTheDocument();
    expect(screen.getByTestId('product-available-prod-1')).toHaveTextContent('15');

    // Refresh -> Empty catalog
    fireEvent.click(screen.getByRole('button', { name: 'Refresh' }));
    expect(await screen.findByText(/No products/i)).toBeInTheDocument();
    expect(getProductsSpy).toHaveBeenCalledTimes(3);
  });

  it('applies search, status, availability, category, brand, and reservations filters and clears them', async () => {
    vi.spyOn(merchantApi, 'getCategories').mockResolvedValue(categories);
    vi.spyOn(merchantApi, 'getBrands').mockResolvedValue(brands);
    const getProductsSpy = vi.spyOn(merchantApi, 'getProducts').mockResolvedValue(makePage([makeProduct()]));

    renderSection();
    await screen.findByText('Clay Espresso Cup');

    fireEvent.change(screen.getByRole('searchbox', { name: /search products/i }), {
      target: { value: 'Espresso' },
    });
    fireEvent.submit(screen.getByRole('searchbox', { name: /search products/i }).closest('form')!);

    fireEvent.click(screen.getByRole('tab', { name: 'Draft' }));
    fireEvent.click(screen.getByRole('button', { name: /Filters/i }));
    fireEvent.change(screen.getByLabelText('Filter by stock availability'), {
      target: { value: String(MerchantProductAvailabilityFilter.InStock) },
    });
    fireEvent.change(screen.getByLabelText('Filter by category'), {
      target: { value: catId },
    });
    fireEvent.change(screen.getByLabelText('Filter by brand'), {
      target: { value: brandId },
    });
    fireEvent.change(screen.getByLabelText('Filter by reservations'), {
      target: { value: 'true' },
    });

    await waitFor(() => {
      const lastCall = getProductsSpy.mock.calls.at(-1);
      expect(lastCall?.[1]).toBe(ProductStatus.Draft);
      expect(lastCall?.[5]).toEqual({
        categoryId: catId,
        brandId,
        availabilityStatus: MerchantProductAvailabilityFilter.InStock,
        hasReservations: true,
        q: 'Espresso',
      });
    });

    // Clear resets all filters
    fireEvent.click(screen.getByRole('button', { name: 'Clear' }));
    await waitFor(() => {
      const lastCall = getProductsSpy.mock.calls.at(-1);
      expect(lastCall?.[1]).toBeUndefined();
      expect(lastCall?.[5]).toBeUndefined();
    });
  });

  it('supports create, edit, publish/draft, archive, inventory, media, and variants actions + 412 conflict handling', async () => {
    const draftProduct = makeProduct({
      id: 'prod-draft',
      name: 'Raw Stoneware Bowl',
      sku: 'SKU-BWL-01',
      status: ProductStatus.Draft,
    });

    let currentStatus: ProductStatus = ProductStatus.Draft;
    vi.spyOn(merchantApi, 'getCategories').mockResolvedValue(categories);
    vi.spyOn(merchantApi, 'getBrands').mockResolvedValue(brands);
    vi.spyOn(merchantApi, 'getProducts').mockImplementation(async () =>
      makePage([{ ...draftProduct, status: currentStatus }])
    );

    const createSpy = vi.spyOn(merchantApi, 'createProduct').mockResolvedValue(
      makeProduct({ id: 'prod-new', name: 'New Teapot', sku: 'SKU-POT-01' })
    );
    const updateSpy = vi.spyOn(merchantApi, 'updateProduct').mockResolvedValue(
      makeProduct({ ...draftProduct, name: 'Glazed Stoneware Bowl' })
    );
    const publishSpy = vi.spyOn(merchantApi, 'publishProduct').mockImplementation(async () => {
      currentStatus = ProductStatus.Published;
    });
    const draftSpy = vi.spyOn(merchantApi, 'moveProductToDraft').mockImplementation(async () => {
      currentStatus = ProductStatus.Draft;
    });
    const archiveSpy = vi.spyOn(merchantApi, 'archiveProduct').mockImplementation(async () => {
      currentStatus = ProductStatus.Archived;
    });

    renderSection();
    await screen.findByText('Raw Stoneware Bowl');

    const openRowMenuItem = async (productName: string, itemLabel: string | RegExp) => {
      const trigger = await screen.findByRole('button', { name: new RegExp(`Actions for ${productName}`, 'i') });
      trigger.focus();
      fireEvent.pointerDown(trigger, { button: 0, ctrlKey: false, pointerType: 'mouse' });
      const item = await screen.findByRole('menuitem', { name: itemLabel });
      fireEvent.click(item);
    };

    // 1. Create product
    fireEvent.click(screen.getByRole('button', { name: /New Product/i }));
    const createDialog = screen.getByRole('dialog');
    fireEvent.change(within(createDialog).getByLabelText(/Product name/i), { target: { value: 'New Teapot' } });
    fireEvent.change(within(createDialog).getByLabelText(/SKU/i), { target: { value: 'SKU-POT-01' } });
    fireEvent.change(within(createDialog).getByLabelText(/^Price/i), { target: { value: '22.000' } });
    fireEvent.click(within(createDialog).getByRole('button', { name: /Create Product/i }));
    await waitFor(() => expect(createSpy).toHaveBeenCalledTimes(1));
    await waitFor(() => expect(screen.queryByRole('dialog')).toBeNull());

    // 2. Edit product (via quick Edit icon button)
    fireEvent.click(await screen.findByRole('button', { name: 'Edit Raw Stoneware Bowl' }));
    const editDialog = screen.getByRole('dialog');
    fireEvent.change(within(editDialog).getByLabelText(/Product name/i), {
      target: { value: 'Glazed Stoneware Bowl' },
    });
    fireEvent.click(within(editDialog).getByRole('button', { name: /Save Changes/i }));
    await waitFor(() => expect(updateSpy).toHaveBeenCalledTimes(1));
    await waitFor(() => expect(screen.queryByRole('dialog')).toBeNull());

    // 3. Publish -> Draft (via DropdownMenu; after Publish refetches mock, row name is Raw Stoneware Bowl again)
    await openRowMenuItem('Glazed Stoneware Bowl', 'Publish');
    await waitFor(() => expect(publishSpy).toHaveBeenCalledWith('cedar', 'prod-draft', 'prod-v1'));

    await openRowMenuItem('Raw Stoneware Bowl', 'Draft');
    await waitFor(() => expect(draftSpy).toHaveBeenCalledWith('cedar', 'prod-draft', 'prod-v1'));

    // 4. Open Stock, Media, and Variants dialogs (via DropdownMenu)
    await openRowMenuItem('Raw Stoneware Bowl', 'Stock');
    expect(await screen.findByRole('dialog')).toBeInTheDocument();
    fireEvent.keyDown(screen.getByRole('dialog'), { key: 'Escape' });
    await waitFor(() => expect(screen.queryByRole('dialog')).toBeNull());

    await openRowMenuItem('Raw Stoneware Bowl', 'Media');
    expect(await screen.findByRole('dialog')).toBeInTheDocument();
    fireEvent.keyDown(screen.getByRole('dialog'), { key: 'Escape' });
    await waitFor(() => expect(screen.queryByRole('dialog')).toBeNull());

    await openRowMenuItem('Raw Stoneware Bowl', 'Variants');
    expect(await screen.findByRole('dialog')).toBeInTheDocument();
    fireEvent.keyDown(screen.getByRole('dialog'), { key: 'Escape' });
    await waitFor(() => expect(screen.queryByRole('dialog')).toBeNull());

    // 5. Archive confirmation dialog (via DropdownMenu)
    await openRowMenuItem('Raw Stoneware Bowl', 'Archive');
    const archiveDialog = await screen.findByRole('dialog');
    fireEvent.click(within(archiveDialog).getByRole('button', { name: /Archive/i }));
    await waitFor(() => expect(archiveSpy).toHaveBeenCalledWith('cedar', 'prod-draft', 'prod-v1'));
    await waitFor(() => expect(screen.queryByRole('dialog')).toBeNull());

    // 6. 412 Concurrency conflict on inventory update refreshes page and surfaces banner
    vi.spyOn(merchantApi, 'setInventory').mockRejectedValueOnce(
      new ApiError(412, { title: 'Version mismatch', detail: 'Version mismatch' })
    );
    await openRowMenuItem('Raw Stoneware Bowl', 'Stock');
    const invDialog = screen.getByRole('dialog');
    fireEvent.change(within(invDialog).getByRole('textbox'), { target: { value: '42' } });
    fireEvent.click(within(invDialog).getByRole('button', { name: /Update Inventory/i }));

    expect(await screen.findByTestId('concurrency-conflict-alert')).toBeInTheDocument();
  });
});
