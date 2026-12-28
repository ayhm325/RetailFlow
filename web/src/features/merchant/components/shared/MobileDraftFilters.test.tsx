import { useState } from 'react';
import { fireEvent, render, screen, waitFor, within } from '@testing-library/react';
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';
import {
  CashSessionStatus,
  CodLedgerEntryType,
  InventoryAdjustmentOperationType,
  ReturnRefundStatus,
  ReturnRequestStatus,
} from '@/api/contracts';
import { merchantApi } from '@/api/endpoints';
import { AppPreferencesContext, type AppPreferencesContextValue } from '@/lib/app-preferences';
import { MerchantCustomersSection } from '../MerchantCustomersSection';
import { MerchantFinanceSection } from '../MerchantFinanceSection';
import { MerchantReportsSection } from '../MerchantReportsSection';
import { MerchantReturnsSection } from '../MerchantReturnsSection';
import { MerchantInventoryMovementsFilters } from '../inventory/MerchantInventoryMovementsFilters';
import { MerchantOrdersToolbar } from '../orders/MerchantOrdersToolbar';
import { MerchantProductsFiltersBar } from '../products/MerchantProductsFiltersBar';
import {
  type MerchantOrdersFilterState,
  type MerchantProductsFilterState,
} from '../merchant-filters';

const INITIAL_ORDERS_FILTERS: MerchantOrdersFilterState = {
  q: '',
  orderStatus: 'all',
  fulfillmentStatus: 'all',
  fulfillmentMode: 'all',
  paymentStatus: 'all',
  hasPendingDisposition: 'all',
  fromDate: '',
  toDate: '',
  sortBy: 'createdAt',
  sortDir: 'desc',
  page: 1,
};

const INITIAL_PRODUCTS_FILTERS: MerchantProductsFilterState = {
  q: '',
  status: 'all',
  availabilityStatus: 'all',
  categoryId: 'all',
  brandId: 'all',
  hasReservations: 'all',
  page: 1,
};

vi.mock('@/api/endpoints', () => ({
  merchantApi: {
    getCustomers: vi.fn(),
    getFinancialOverview: vi.fn(),
    getCodLedger: vi.fn(),
    getCashSessions: vi.fn(),
    getSalesReport: vi.fn(),
    getOrdersReport: vi.fn(),
    getInventoryReport: vi.fn(),
    getReturns: vi.fn(),
    getSavedOrderViews: vi.fn().mockResolvedValue([]),
  },
}));

const mockedApi = vi.mocked(merchantApi);

const enPrefs: AppPreferencesContextValue = {
  lang: 'en',
  toggleLang: () => {},
  density: 'sculpted',
  toggleDensity: () => {},
  isAr: false,
  locale: 'en-US',
};

describe('Phase 03.3.2 — Mobile Draft Filters & External State Invalidation', () => {
  beforeEach(() => {
    vi.clearAllMocks();
    window.history.replaceState(null, '', '/');
  });

  afterEach(() => {
    vi.unstubAllGlobals();
  });

  it('Inventory Movements: edits draft only, Reset keeps Sheet open, Cancel discards, Apply commits once', async () => {
    const onApplyMobileFilters = vi.fn();
    const onFromDateChange = vi.fn();
    const onToDateChange = vi.fn();
    const onProductFilterChange = vi.fn();
    const onOperationFilterChange = vi.fn();
    const onResetAllFilters = vi.fn();

    render(
      <AppPreferencesContext.Provider value={enPrefs}>
        <MerchantInventoryMovementsFilters
          isAr={false}
          searchInput="SKU-1"
          productFilter="all"
          operationFilter="all"
          fromDate=""
          toDate=""
          products={[{ id: 'p1', name: 'Espresso', sku: 'ESP-1' } as never]}
          productsHaveMore={false}
          loadingMoreProducts={false}
          productsLoadError={false}
          hasActiveFilters={false}
          dateRangeInvalid={false}
          activeFilterChips={[]}
          onSearchInputChange={vi.fn()}
          onSearchSubmit={vi.fn()}
          onFromDateChange={onFromDateChange}
          onToDateChange={onToDateChange}
          onProductFilterChange={onProductFilterChange}
          onOperationFilterChange={onOperationFilterChange}
          onLoadMoreProducts={vi.fn()}
          onApplyMobileFilters={onApplyMobileFilters}
          onResetAllFilters={onResetAllFilters}
        />
      </AppPreferencesContext.Provider>
    );

    fireEvent.click(screen.getByRole('button', { name: /Filter Movements/i }));
    const productSelect = await screen.findByLabelText('Product (mobile)');
    const opSelect = screen.getByLabelText('Operation type (mobile)');

    fireEvent.change(productSelect, { target: { value: 'p1' } });
    fireEvent.change(opSelect, {
      target: { value: String(InventoryAdjustmentOperationType.ManualIncrease) },
    });

    // Zero side effects before Apply
    expect(onApplyMobileFilters).not.toHaveBeenCalled();
    expect(onProductFilterChange).not.toHaveBeenCalled();
    expect(onOperationFilterChange).not.toHaveBeenCalled();

    // Reset updates draft only & keeps Sheet open
    fireEvent.click(screen.getByRole('button', { name: 'Reset' }));
    expect(screen.getByLabelText('Product (mobile)')).toHaveValue('all');
    expect(screen.getByLabelText('Operation type (mobile)')).toHaveValue('all');
    expect(onResetAllFilters).not.toHaveBeenCalled();

    // Escape discards draft
    fireEvent.change(screen.getByLabelText('Product (mobile)'), { target: { value: 'p1' } });
    fireEvent.keyDown(screen.getByRole('dialog'), { key: 'Escape' });
    await waitFor(() => expect(screen.queryByRole('dialog')).not.toBeInTheDocument());
    expect(onApplyMobileFilters).not.toHaveBeenCalled();

    // Reopen starts fresh from applied state
    fireEvent.click(screen.getByRole('button', { name: /Filter Movements/i }));
    expect(await screen.findByLabelText('Product (mobile)')).toHaveValue('all');

    fireEvent.change(screen.getByLabelText('Product (mobile)'), { target: { value: 'p1' } });
    fireEvent.change(screen.getByLabelText('Operation type (mobile)'), {
      target: { value: String(InventoryAdjustmentOperationType.WriteOffDamaged) },
    });
    fireEvent.click(screen.getByRole('button', { name: 'Apply' }));

    await waitFor(() => expect(screen.queryByRole('dialog')).not.toBeInTheDocument());
    expect(onApplyMobileFilters).toHaveBeenCalledTimes(1);
    expect(onApplyMobileFilters).toHaveBeenCalledWith({
      fromDate: '',
      toDate: '',
      productId: 'p1',
      operationType: String(InventoryAdjustmentOperationType.WriteOffDamaged),
    });
  });

  it('Customers: draft edits issue zero API calls, Reset keeps Sheet open, Apply commits once', async () => {
    mockedApi.getCustomers.mockResolvedValue({
      items: [],
      totalCount: 0,
      page: 1,
      pageSize: 20,
    });

    render(
      <AppPreferencesContext.Provider value={enPrefs}>
        <MerchantCustomersSection slug="cedar" onNavigate={vi.fn()} />
      </AppPreferencesContext.Provider>
    );

    await waitFor(() => expect(mockedApi.getCustomers).toHaveBeenCalledTimes(1));

    fireEvent.click(screen.getByRole('button', { name: /Filter Customers/i }));
    fireEvent.change(await screen.findByLabelText('Order activity (mobile)'), {
      target: { value: 'true' },
    });
    fireEvent.change(screen.getByLabelText('Account status (mobile)'), {
      target: { value: 'false' },
    });

    // Zero API requests before Apply
    expect(mockedApi.getCustomers).toHaveBeenCalledTimes(1);

    // Reset keeps Sheet open and clears draft only
    fireEvent.click(screen.getByRole('button', { name: 'Reset' }));
    expect(screen.getByLabelText('Order activity (mobile)')).toHaveValue('all');
    expect(mockedApi.getCustomers).toHaveBeenCalledTimes(1);

    // Select again and Apply
    fireEvent.change(screen.getByLabelText('Order activity (mobile)'), {
      target: { value: 'true' },
    });
    fireEvent.click(screen.getByRole('button', { name: 'Apply' }));

    await waitFor(() => expect(mockedApi.getCustomers).toHaveBeenCalledTimes(2));
    expect(mockedApi.getCustomers).toHaveBeenLastCalledWith(
      'cedar',
      1,
      20,
      expect.any(AbortSignal),
      { hasOrders: true, isActive: undefined }
    );
  });

  it('Finance: client-side ledger draft stays deferred until Apply and preserves search', async () => {
    mockedApi.getFinancialOverview.mockResolvedValue({
      currencyCode: 'JOD',
      minorUnit: 3,
      expectedCodUncollectedAmount: 0,
      totalLedgerCollectedAmount: 100,
      unsettledCollectedAmount: 100,
      totalSettledAmount: 0,
      netVarianceAmount: 0,
      openSessionsCount: 0,
      discrepancySessionsCount: 0,
    });
    mockedApi.getCodLedger.mockResolvedValue({
      items: [
        {
          id: 'e1',
          orderId: 'o1',
          orderNumber: 'RF-COL-1',
          entryType: CodLedgerEntryType.Collection,
          expectedAmount: 50,
          collectedAmount: 50,
          currencyCode: 'JOD',
          collectionReference: 'COD-1',
          parentEntryId: null,
          cashSessionId: null,
          actorUserId: 'u1',
          reason: null,
          occurredAtUtc: '2026-12-16T00:00:00Z',
        },
        {
          id: 'e2',
          orderId: 'o2',
          orderNumber: 'RF-REV-2',
          entryType: CodLedgerEntryType.Reversal,
          expectedAmount: -20,
          collectedAmount: -20,
          currencyCode: 'JOD',
          collectionReference: 'COD-2',
          parentEntryId: 'e1',
          cashSessionId: null,
          actorUserId: 'u1',
          reason: 'Returned',
          occurredAtUtc: '2026-12-17T00:00:00Z',
        },
      ],
      totalCount: 2,
      page: 1,
      pageSize: 20,
      totalPages: 1,
    });
    mockedApi.getCashSessions.mockResolvedValue({
      items: [
        {
          id: 's1',
          sessionReference: 'CS-1',
          status: CashSessionStatus.Open,
          currencyCode: 'JOD',
          expectedAmount: 30,
          countedRemittedAmount: 0,
          varianceAmount: 0,
          varianceReason: null,
          openedByUserId: 'u1',
          openedAtUtc: '2026-12-16T00:00:00Z',
          closedByUserId: null,
          closedAtUtc: null,
          attachedEntriesCount: 2,
          version: 'v1',
        },
      ],
      totalCount: 1,
      page: 1,
      pageSize: 20,
      totalPages: 1,
    });

    render(
      <AppPreferencesContext.Provider value={enPrefs}>
        <MerchantFinanceSection slug="cedar" />
      </AppPreferencesContext.Provider>
    );

    await waitFor(() => expect(screen.getAllByText('RF-COL-1').length).toBeGreaterThan(0));
    fireEvent.click(screen.getByRole('button', { name: /Filter Ledger/i }));

    const dialog = await screen.findByRole('dialog');
    const typeSelect = within(dialog).getByLabelText('Entry type');
    fireEvent.change(typeSelect, { target: { value: String(CodLedgerEntryType.Reversal) } });

    // Before Apply, RF-COL-1 is still visible
    expect(screen.getAllByText('RF-COL-1').length).toBeGreaterThan(0);

    fireEvent.click(within(dialog).getByRole('button', { name: 'Apply' }));
    await waitFor(() => expect(screen.queryByRole('dialog')).not.toBeInTheDocument());
    expect(screen.queryByText('RF-COL-1')).not.toBeInTheDocument();
    expect(screen.getAllByText('RF-REV-2').length).toBeGreaterThan(0);
  });

  it('Reports: draft edits make zero API calls and Apply triggers exactly one request', async () => {
    const sampleReport = {
      currencyCode: 'JOD',
      minorUnit: 3,
      timeZoneId: 'Asia/Amman',
      preset: 'last30' as const,
      fromDate: '2026-11-17',
      toDate: '2026-12-16',
      previousFromDate: '2026-10-18',
      previousToDate: '2026-11-16',
      confirmedProductSales: 100,
      previousConfirmedProductSales: 80,
      confirmedOrders: 2,
      previousConfirmedOrders: 1,
      unitsSold: 4,
      previousUnitsSold: 2,
      averageOrderValue: 50,
      previousAverageOrderValue: 80,
      dailySeries: [],
      byCategory: [],
      topProducts: [],
    };
    mockedApi.getSalesReport.mockResolvedValue(sampleReport);

    render(
      <AppPreferencesContext.Provider value={enPrefs}>
        <MerchantReportsSection slug="cedar" onNavigate={vi.fn()} />
      </AppPreferencesContext.Provider>
    );

    await waitFor(() => expect(mockedApi.getSalesReport).toHaveBeenCalledTimes(1));

    fireEvent.click(screen.getByRole('button', { name: /Filter Reports/i }));
    const dialog = await screen.findByRole('dialog');
    const presetSelect = within(dialog).getByLabelText('Date range');
    fireEvent.change(presetSelect, { target: { value: 'last90' } });
    fireEvent.change(within(dialog).getByLabelText('Comparison'), { target: { value: 'none' } });

    // Still only initial request
    expect(mockedApi.getSalesReport).toHaveBeenCalledTimes(1);

    // Reset keeps Sheet open
    fireEvent.click(within(dialog).getByRole('button', { name: 'Reset' }));
    expect(within(dialog).getByLabelText('Date range')).toHaveValue('last30');
    expect(mockedApi.getSalesReport).toHaveBeenCalledTimes(1);

    // Change & Apply -> exactly ONE additional request (no duplicate loadActiveReport!)
    fireEvent.change(within(dialog).getByLabelText('Date range'), { target: { value: 'last7' } });
    fireEvent.click(within(dialog).getByRole('button', { name: 'Apply' }));

    await waitFor(() => expect(mockedApi.getSalesReport).toHaveBeenCalledTimes(2));
    expect(mockedApi.getSalesReport).toHaveBeenLastCalledWith(
      'cedar',
      { preset: 'last7', compare: 'previous' },
      expect.any(AbortSignal)
    );
  });

  it('Returns: draft edits make zero API calls and Apply commits once', async () => {
    mockedApi.getReturns.mockResolvedValue({
      items: [
        {
          id: 'r1',
          returnNumber: 'RET-1',
          orderId: 'o1',
          orderNumber: 'ORD-1',
          status: ReturnRequestStatus.Requested,
          refundStatus: ReturnRefundStatus.PendingManualCod,
          eligibleRefundAmount: 10,
          currencyCode: 'JOD',
          rejectionReason: null,
          refundReference: null,
          completedAtUtc: null,
          version: 'v1',
          items: [],
        } as never,
      ],
      totalCount: 1,
      page: 1,
      pageSize: 20,
      totalPages: 1,
    });

    render(
      <AppPreferencesContext.Provider value={enPrefs}>
        <MerchantReturnsSection slug="cedar" onNavigate={vi.fn()} />
      </AppPreferencesContext.Provider>
    );

    await waitFor(() => expect(mockedApi.getReturns).toHaveBeenCalledTimes(1));

    fireEvent.click(screen.getByRole('button', { name: /Filter Returns/i }));
    fireEvent.change(await screen.findByLabelText('Return status'), {
      target: { value: String(ReturnRequestStatus.Approved) },
    });
    expect(mockedApi.getReturns).toHaveBeenCalledTimes(1);

    fireEvent.click(screen.getByRole('button', { name: 'Apply' }));
    await waitFor(() => expect(mockedApi.getReturns).toHaveBeenCalledTimes(2));
    expect(mockedApi.getReturns).toHaveBeenLastCalledWith(
      'cedar',
      { status: ReturnRequestStatus.Approved, page: 1, pageSize: 20 },
      expect.any(AbortSignal)
    );
  });

  it('Orders: external applied-state change invalidates stale draft & store switch closes Sheet', async () => {
    const onUpdate = vi.fn();
    function Harness() {
      const [slug, setSlug] = useState('cedar');
      const [state, setState] = useState<MerchantOrdersFilterState>({
        ...INITIAL_ORDERS_FILTERS,
        q: 'secret-phone',
      });
      return (
        <AppPreferencesContext.Provider value={enPrefs}>
          <button
            type="button"
            onClick={() => setState(prev => ({ ...prev, orderStatus: '2' }))}
          >
            External Saved View
          </button>
          <button type="button" onClick={() => setSlug('pine')}>
            Switch Store
          </button>
          <MerchantOrdersToolbar
            slug={slug}
            isAr={false}
            filterState={state}
            searchInput={state.q}
            hasActiveFilters={false}
            hasExplicitUrlParams={false}
            activeFilterChips={[]}
            onSearchInputChange={vi.fn()}
            onUpdateFilterState={updater => {
              onUpdate(updater);
              setState(updater);
            }}
            onApplySavedViewDefinition={vi.fn()}
            onResetAllFilters={vi.fn()}
            onConflictError={vi.fn()}
          />
        </AppPreferencesContext.Provider>
      );
    }

    render(<Harness />);

    // Open and edit stale draft to Cancelled (4)
    fireEvent.click(screen.getByRole('button', { name: /Filter Orders/i }));
    fireEvent.change(await screen.findByLabelText('Order status (mobile)'), {
      target: { value: '4' },
    });

    // External Saved View changes applied orderStatus to Confirmed (2)
    fireEvent.click(screen.getByRole('button', { name: 'External Saved View', hidden: true }));

    // Effective draft must reflect new applied value '2', NOT stale '4'
    expect(screen.getByLabelText('Order status (mobile)')).toHaveValue('2');

    // Switch store closes Sheet cleanly
    fireEvent.click(screen.getByRole('button', { name: 'Switch Store', hidden: true }));
    await waitFor(() => expect(screen.queryByRole('dialog')).not.toBeInTheDocument());

    // Privacy check: q never leaked to URL
    expect(window.location.search).not.toContain('secret-phone');
  });

  it('Products: external applied-state change invalidates stale mobile draft', async () => {
    function Harness() {
      const [state, setState] = useState<MerchantProductsFilterState>(INITIAL_PRODUCTS_FILTERS);
      return (
        <AppPreferencesContext.Provider value={enPrefs}>
          <button
            type="button"
            onClick={() => setState(prev => ({ ...prev, availabilityStatus: '2' }))}
          >
            External Filter Reset
          </button>
          <MerchantProductsFiltersBar
            isAr={false}
            filterState={state}
            searchInput=""
            hasExtraFilters={false}
            categories={[]}
            brands={[]}
            activeFilterChips={[]}
            onSearchInputChange={vi.fn()}
            onUpdateFilterState={setState}
            onClearAll={vi.fn()}
          />
        </AppPreferencesContext.Provider>
      );
    }

    render(<Harness />);

    fireEvent.click(screen.getByRole('button', { name: /Filter Products/i }));
    fireEvent.change(await screen.findByLabelText('Stock level (mobile)'), {
      target: { value: '3' },
    });

    fireEvent.click(screen.getByRole('button', { name: 'External Filter Reset', hidden: true }));
    expect(screen.getByLabelText('Stock level (mobile)')).toHaveValue('2');
  });
});
