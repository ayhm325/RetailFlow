import { fireEvent, render, screen, waitFor, within } from '@testing-library/react';
import { beforeEach, describe, expect, it, vi } from 'vitest';
import { ApiError } from '@/api/client';
import type { MerchantSavedOrderViewDto } from '@/api/contracts';
import { merchantApi } from '@/api/endpoints';
import type { MerchantOrdersFilterState } from '../merchant-filters';
import { AppPreferencesContext, type AppPreferencesContextValue } from '@/lib/app-preferences';
import { MerchantSavedOrderViewsBar } from './MerchantSavedOrderViewsBar';

const enPrefs: AppPreferencesContextValue = {
  lang: 'en',
  toggleLang: () => {},
  density: 'sculpted',
  toggleDensity: () => {},
  isAr: false,
  locale: 'en-US',
};

const arPrefs: AppPreferencesContextValue = {
  lang: 'ar',
  toggleLang: () => {},
  density: 'sculpted',
  toggleDensity: () => {},
  isAr: true,
  locale: 'ar-JO',
};
import {
  filterStateToSavedDefinition,
  savedDefinitionToFilterPatch,
} from './saved-order-views';

vi.mock('@/api/endpoints', () => ({
  merchantApi: {
    getSavedOrderViews: vi.fn(),
    createSavedOrderView: vi.fn(),
    updateSavedOrderView: vi.fn(),
    duplicateSavedOrderView: vi.fn(),
    setSavedOrderViewDefault: vi.fn(),
    deleteSavedOrderView: vi.fn(),
  },
}));

const mockedApi = vi.mocked(merchantApi);

const baseFilterState: MerchantOrdersFilterState = {
  q: '0791234567',
  orderStatus: '1',
  fulfillmentStatus: 'all',
  paymentStatus: '1',
  fulfillmentMode: 'all',
  hasPendingDisposition: 'all',
  fromDate: '2026-12-01',
  toDate: '2026-12-31',
  sortBy: 'total',
  sortDir: 'desc',
  page: 3,
};

function makeView(overrides: Partial<MerchantSavedOrderViewDto> = {}): MerchantSavedOrderViewDto {
  return {
    id: 'view-1',
    name: 'Pending COD',
    definition: {
      version: 1,
      orderStatus: 1,
      fulfillmentStatus: null,
      paymentStatus: 1,
      fulfillmentMode: 1,
      hasPendingDisposition: null,
      fromDate: null,
      toDate: null,
      sortBy: 'createdAt',
      sortDir: 'desc',
    },
    definitionVersion: 1,
    isDefault: false,
    createdUtc: '2026-12-16T00:00:00Z',
    updatedUtc: '2026-12-16T00:00:00Z',
    version: 'etag-v1',
    ...overrides,
  };
}

describe('MerchantSavedOrderViewsBar', () => {
  beforeEach(() => {
    vi.clearAllMocks();
  });

  it('excludes q, page, and selectedIds from saved definition and restores safe defaults for obsolete definitions', () => {
    const def = filterStateToSavedDefinition(baseFilterState);
    expect(def).toEqual({
      version: 1,
      orderStatus: 1,
      fulfillmentStatus: null,
      paymentStatus: 1,
      fulfillmentMode: null,
      hasPendingDisposition: null,
      fromDate: '2026-12-01',
      toDate: '2026-12-31',
      sortBy: 'total',
      sortDir: 'desc',
    });
    expect('q' in def).toBe(false);
    expect('page' in def).toBe(false);

    const patch = savedDefinitionToFilterPatch({
      version: 99,
      sortBy: 'unknownField' as never,
      sortDir: 'sideways' as never,
    });
    expect(patch.sortBy).toBe('createdAt');
    expect(patch.sortDir).toBe('desc');
    expect(patch.orderStatus).toBe('all');
  });

  it('auto-activates default view only when no explicit URL params exist and supports switching back to Built-in All Orders', async () => {
    const defaultView = makeView({ id: 'view-def', name: 'Default COD', isDefault: true });
    mockedApi.getSavedOrderViews.mockResolvedValueOnce([defaultView]);

    const onApplyDefinition = vi.fn();
    const onResetToAllOrders = vi.fn();

    render(
      <AppPreferencesContext.Provider value={enPrefs}>
        <MerchantSavedOrderViewsBar
          slug="demo-store"
          isAr={false}
          filterState={baseFilterState}
          hasExplicitUrlParams={false}
          onApplyDefinition={onApplyDefinition}
          onResetToAllOrders={onResetToAllOrders}
          onConflictError={vi.fn()}
        />
      </AppPreferencesContext.Provider>
    );

    await waitFor(() => {
      expect(onApplyDefinition).toHaveBeenCalledTimes(1);
    });
    expect(onApplyDefinition).toHaveBeenCalledWith(savedDefinitionToFilterPatch(defaultView.definition));

    const select = await screen.findByLabelText('Select saved order view');
    expect((select as HTMLSelectElement).value).toBe('view-def');

    fireEvent.change(select, { target: { value: '__all__' } });
    expect(onResetToAllOrders).toHaveBeenCalledTimes(1);
  });

  it('supports create, rename, duplicate, update view, set default, and delete lifecycle', async () => {
    const initialView = makeView({ id: 'view-1', name: 'Confirmed High', version: 'v1' });
    const createdView = makeView({ id: 'view-2', name: 'Urgent COD', version: 'v1', isDefault: false });
    const renamedView = { ...createdView, name: 'Urgent COD Renamed', version: 'v2' };
    const duplicatedView = makeView({ id: 'view-3', name: 'Urgent COD Renamed (Copy)', version: 'v1' });
    const updatedView = { ...duplicatedView, version: 'v2' };
    const defaultedView = { ...updatedView, isDefault: true, version: 'v3' };

    mockedApi.getSavedOrderViews.mockResolvedValueOnce([initialView]);
    mockedApi.createSavedOrderView.mockResolvedValueOnce(createdView);
    mockedApi.updateSavedOrderView
      .mockResolvedValueOnce(renamedView)
      .mockResolvedValueOnce(updatedView);
    mockedApi.duplicateSavedOrderView.mockResolvedValueOnce(duplicatedView);
    mockedApi.setSavedOrderViewDefault.mockResolvedValueOnce(defaultedView);
    mockedApi.deleteSavedOrderView.mockResolvedValueOnce(undefined);

    render(
      <AppPreferencesContext.Provider value={enPrefs}>
        <MerchantSavedOrderViewsBar
          slug="demo-store"
          isAr={false}
          filterState={baseFilterState}
          hasExplicitUrlParams={true}
          onApplyDefinition={vi.fn()}
          onResetToAllOrders={vi.fn()}
          onConflictError={vi.fn()}
        />
      </AppPreferencesContext.Provider>
    );

    // 1. Create
    fireEvent.click(await screen.findByRole('button', { name: /Save View/i }));
    const createDialog = await screen.findByRole('dialog');
    fireEvent.change(within(createDialog).getByLabelText('View Name'), { target: { value: 'Urgent COD' } });
    fireEvent.click(within(createDialog).getByRole('button', { name: 'Save View' }));

    await waitFor(() => {
      expect(mockedApi.createSavedOrderView).toHaveBeenCalledWith('demo-store', {
        name: 'Urgent COD',
        definition: filterStateToSavedDefinition(baseFilterState),
        isDefault: false,
      });
    });

    // 2. Rename
    fireEvent.click(await screen.findByRole('button', { name: /Rename/i }));
    const renameDialog = await screen.findByRole('dialog');
    fireEvent.change(within(renameDialog).getByLabelText('New Name'), { target: { value: 'Urgent COD Renamed' } });
    fireEvent.click(within(renameDialog).getByRole('button', { name: 'Save Name' }));

    await waitFor(() => {
      expect(mockedApi.updateSavedOrderView).toHaveBeenCalledWith(
        'demo-store',
        'view-2',
        { name: 'Urgent COD Renamed' },
        'v1'
      );
    });

    // 3. Duplicate
    fireEvent.click(await screen.findByRole('button', { name: /Duplicate/i }));
    await waitFor(() => {
      expect(mockedApi.duplicateSavedOrderView).toHaveBeenCalledWith('demo-store', 'view-2');
    });

    // 4. Update View
    fireEvent.click(await screen.findByRole('button', { name: /Update View/i }));
    await waitFor(() => {
      expect(mockedApi.updateSavedOrderView).toHaveBeenCalledWith(
        'demo-store',
        'view-3',
        { definition: filterStateToSavedDefinition(baseFilterState) },
        'v1'
      );
    });

    // 5. Set Default
    fireEvent.click(await screen.findByRole('button', { name: /Set Default/i }));
    await waitFor(() => {
      expect(mockedApi.setSavedOrderViewDefault).toHaveBeenCalledWith('demo-store', 'view-3', true, 'v2');
    });

    // 6. Delete with confirmation
    fireEvent.click(await screen.findByRole('button', { name: /Delete/i }));
    const deleteDialog = await screen.findByRole('dialog');
    fireEvent.click(within(deleteDialog).getByRole('button', { name: 'Delete View' }));

    await waitFor(() => {
      expect(mockedApi.deleteSavedOrderView).toHaveBeenCalledWith('demo-store', 'view-3', 'v3');
    });
  });

  it('renders error banner and retries loading saved views', async () => {
    const err = new ApiError(500, { title: 'Server error', detail: 'Load failed' });
    mockedApi.getSavedOrderViews
      .mockRejectedValueOnce(err)
      .mockResolvedValueOnce([makeView({ id: 'v-ar', name: 'طلبات الدفع عند الاستلام' })]);

    render(
      <AppPreferencesContext.Provider value={arPrefs}>
        <MerchantSavedOrderViewsBar
          slug="demo-store"
          isAr={true}
          filterState={baseFilterState}
          hasExplicitUrlParams={true}
          onApplyDefinition={vi.fn()}
          onResetToAllOrders={vi.fn()}
          onConflictError={vi.fn()}
        />
      </AppPreferencesContext.Provider>
    );

    const retryBtn = await screen.findByRole('button', { name: /إعادة المحاولة/i });
    fireEvent.click(retryBtn);

    const select = await screen.findByLabelText('اختيار عرض محفوظ');
    expect(select).toHaveTextContent('طلبات الدفع عند الاستلام');
  });
});
