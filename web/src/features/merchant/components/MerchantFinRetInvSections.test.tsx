import { fireEvent, render, screen, waitFor } from '@testing-library/react';
import { beforeEach, describe, expect, it, vi } from 'vitest';
import {
  CashSessionStatus,
  CodLedgerEntryType,
  ReturnItemDisposition,
  ReturnRefundStatus,
  ReturnRequestStatus,
  StockCountLineStatus,
  StockCountStatus,
  VarianceReasonCode,
} from '@/api/contracts';
import { merchantApi } from '@/api/endpoints';
import { AppPreferencesContext, type AppPreferencesContextValue } from '@/lib/app-preferences';
import { MerchantFinanceSection } from './MerchantFinanceSection';
import { MerchantReturnsSection } from './MerchantReturnsSection';
import { MerchantStockCountsSection } from './inventory/MerchantStockCountsSection';

vi.mock('@/api/endpoints', () => ({
  merchantApi: {
    getFinancialOverview: vi.fn(),
    getCodLedger: vi.fn(),
    getCashSessions: vi.fn(),
    openCashSession: vi.fn(),
    closeCashSession: vi.fn(),
    getReturns: vi.fn(),
    approveReturn: vi.fn(),
    inspectReturn: vi.fn(),
    getStockCounts: vi.fn(),
    createStockCount: vi.fn(),
    beginStockCountLine: vi.fn(),
    renewStockCountLine: vi.fn(),
    cancelStockCountLine: vi.fn(),
    submitStockCountLine: vi.fn(),
    reconcileStockCount: vi.fn(),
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

describe('WP-FIN-01, WP-RET-01, WP-INV-01 Frontend Sections', () => {
  beforeEach(() => {
    vi.clearAllMocks();
  });

  it('renders Finance overview, ledger, and opens/closes cash session', async () => {
    mockedApi.getFinancialOverview.mockResolvedValue({
      currencyCode: 'JOD',
      minorUnit: 3,
      expectedCodUncollectedAmount: 20,
      totalLedgerCollectedAmount: 55,
      unsettledCollectedAmount: 55,
      totalSettledAmount: 0,
      netVarianceAmount: 0,
      openSessionsCount: 1,
      discrepancySessionsCount: 0,
    });
    mockedApi.getCodLedger.mockResolvedValue({
      items: [
        {
          id: 'e1',
          orderId: 'o1',
          orderNumber: 'RF-100',
          entryType: CodLedgerEntryType.Collection,
          expectedAmount: 55,
          collectedAmount: 55,
          currencyCode: 'JOD',
          collectionReference: 'COD-100',
          parentEntryId: null,
          cashSessionId: null,
          actorUserId: 'u1',
          reason: null,
          occurredAtUtc: '2026-12-16T00:00:00Z',
        },
      ],
      totalCount: 1,
      page: 1,
      pageSize: 20,
      totalPages: 1,
    });
    mockedApi.getCashSessions.mockResolvedValue({
      items: [
        {
          id: 's1',
          sessionReference: 'CS-100',
          status: CashSessionStatus.Open,
          currencyCode: 'JOD',
          expectedAmount: 55,
          countedRemittedAmount: 0,
          varianceAmount: 0,
          varianceReason: null,
          openedByUserId: 'u1',
          openedAtUtc: '2026-12-16T00:00:00Z',
          closedByUserId: null,
          closedAtUtc: null,
          attachedEntriesCount: 1,
          version: 'v1',
        },
      ],
      totalCount: 1,
      page: 1,
      pageSize: 20,
      totalPages: 1,
    });
    mockedApi.closeCashSession.mockResolvedValueOnce({} as never);

    render(
      <AppPreferencesContext.Provider value={enPrefs}>
        <MerchantFinanceSection slug="cedar" />
      </AppPreferencesContext.Provider>
    );

    expect((await screen.findAllByText('CS-100')).length).toBeGreaterThan(0);
    fireEvent.click(screen.getAllByRole('button', { name: 'Close' })[0]);
    fireEvent.click(await screen.findByRole('button', { name: 'Confirm Close' }));
    await waitFor(() => {
      expect(mockedApi.closeCashSession).toHaveBeenCalledWith(
        'cedar',
        's1',
        { countedRemittedAmount: 55, varianceReason: undefined },
        'v1'
      );
    });
  });

  it('renders Returns list and approves a requested return', async () => {
    mockedApi.getReturns.mockResolvedValue({
      items: [
        {
          id: 'r1',
          orderId: 'o1',
          orderNumber: 'RF-200',
          customerId: 'c1',
          returnNumber: 'RET-200',
          status: ReturnRequestStatus.Requested,
          reason: 'Size issue',
          rejectionReason: null,
          currencyCode: 'JOD',
          eligibleRefundAmount: 25,
          refundStatus: ReturnRefundStatus.Requested,
          refundReference: null,
          createdAtUtc: '2026-12-16T00:00:00Z',
          updatedAtUtc: '2026-12-16T00:00:00Z',
          completedAtUtc: null,
          items: [],
          version: 'rv1',
        },
      ],
      totalCount: 1,
      page: 1,
      pageSize: 20,
      totalPages: 1,
    });
    mockedApi.approveReturn.mockResolvedValueOnce({} as never);

    render(
      <AppPreferencesContext.Provider value={enPrefs}>
        <MerchantReturnsSection slug="cedar" onNavigate={vi.fn()} />
      </AppPreferencesContext.Provider>
    );

    expect(await screen.findByText('RET-200')).toBeInTheDocument();
    fireEvent.click(screen.getByRole('button', { name: 'Approve' }));
    await waitFor(() => {
      expect(mockedApi.approveReturn).toHaveBeenCalledWith('cedar', 'r1', 'rv1');
    });
  });

  it('requires target variant selection for converted simple-product returns and omits it for damaged items', async () => {
    mockedApi.getReturns.mockResolvedValue({
      items: [
        {
          id: 'r-conv',
          orderId: 'o1',
          orderNumber: 'RF-300',
          customerId: 'c1',
          returnNumber: 'RET-300',
          status: ReturnRequestStatus.Received,
          reason: 'Size issue',
          rejectionReason: null,
          currencyCode: 'JOD',
          eligibleRefundAmount: 30,
          refundStatus: ReturnRefundStatus.Approved,
          refundReference: null,
          createdAtUtc: '2026-12-19T00:00:00Z',
          updatedAtUtc: '2026-12-19T00:00:00Z',
          completedAtUtc: null,
          items: [
            {
              id: 'ri-1',
              orderItemId: 'oi-1',
              productId: 'p-1',
              variantId: null,
              restockedVariantId: null,
              requiresRestockTarget: true,
              availableRestockTargets: [
                { variantId: 'var-s', sku: 'TEE-S', optionSummary: 'Size: S' },
                { variantId: 'var-m', sku: 'TEE-M', optionSummary: 'Size: M' },
              ],
              productName: 'Convertible Tee',
              unitPrice: 15,
              quantity: 2,
              disposition: ReturnItemDisposition.PendingInspection,
            },
          ],
          version: 'rv-conv',
        },
      ],
      totalCount: 1,
      page: 1,
      pageSize: 20,
      totalPages: 1,
    });
    mockedApi.inspectReturn.mockResolvedValueOnce({} as never);

    render(
      <AppPreferencesContext.Provider value={enPrefs}>
        <MerchantReturnsSection slug="cedar" onNavigate={vi.fn()} />
      </AppPreferencesContext.Provider>
    );

    expect(await screen.findByText('RET-300')).toBeInTheDocument();
    fireEvent.click(screen.getByRole('button', { name: 'Inspect Items' }));

    // Target variant selector must appear because requiresRestockTarget is true and disposition is Restockable
    const targetSelect = await screen.findByRole('combobox', { name: /Convertible Tee.*Restock Target/i });
    const submitBtn = screen.getByRole('button', { name: 'Save Inspection' });
    expect(submitBtn).toBeDisabled();

    fireEvent.change(targetSelect, { target: { value: 'var-s' } });
    expect(submitBtn).not.toBeDisabled();

    fireEvent.click(submitBtn);
    await waitFor(() => {
      expect(mockedApi.inspectReturn).toHaveBeenCalledWith(
        'cedar',
        'r-conv',
        [{ returnItemId: 'ri-1', disposition: ReturnItemDisposition.Restockable, targetVariantId: 'var-s' }],
        'rv-conv'
      );
    });
  });

  it('omits targetVariantId for normal simple products and when switching converted item to Damaged', async () => {
    mockedApi.getReturns.mockResolvedValue({
      items: [
        {
          id: 'r-mix',
          orderId: 'o2',
          orderNumber: 'RF-301',
          customerId: 'c1',
          returnNumber: 'RET-301',
          status: ReturnRequestStatus.Received,
          reason: 'Mixed',
          rejectionReason: null,
          currencyCode: 'JOD',
          eligibleRefundAmount: 20,
          refundStatus: ReturnRefundStatus.Approved,
          refundReference: null,
          createdAtUtc: '2026-12-19T00:00:00Z',
          updatedAtUtc: '2026-12-19T00:00:00Z',
          completedAtUtc: null,
          items: [
            {
              id: 'ri-simple',
              orderItemId: 'oi-simple',
              productId: 'p-simple',
              variantId: null,
              requiresRestockTarget: false,
              availableRestockTargets: [],
              productName: 'Active Simple Mug',
              unitPrice: 10,
              quantity: 1,
              disposition: ReturnItemDisposition.PendingInspection,
            },
            {
              id: 'ri-conv',
              orderItemId: 'oi-conv',
              productId: 'p-conv',
              variantId: null,
              requiresRestockTarget: true,
              availableRestockTargets: [{ variantId: 'var-a', sku: 'A', optionSummary: 'Color: Red' }],
              productName: 'Converted Shirt',
              unitPrice: 10,
              quantity: 1,
              disposition: ReturnItemDisposition.PendingInspection,
            },
          ],
          version: 'rv-mix',
        },
      ],
      totalCount: 1,
      page: 1,
      pageSize: 20,
      totalPages: 1,
    });
    mockedApi.inspectReturn.mockResolvedValueOnce({} as never);

    render(
      <AppPreferencesContext.Provider value={enPrefs}>
        <MerchantReturnsSection slug="cedar" onNavigate={vi.fn()} />
      </AppPreferencesContext.Provider>
    );

    expect(await screen.findByText('RET-301')).toBeInTheDocument();
    fireEvent.click(screen.getByRole('button', { name: 'Inspect Items' }));

    // Normal simple product must NOT have a target variant selector
    expect(screen.queryByRole('combobox', { name: /Active Simple Mug.*Restock Target/i })).not.toBeInTheDocument();

    // Switch converted item to Damaged -> target selector disappears and submit enables without targetVariantId
    const convDisp = screen.getByRole('combobox', { name: 'Converted Shirt' });
    fireEvent.change(convDisp, { target: { value: String(ReturnItemDisposition.Damaged) } });

    expect(screen.queryByRole('combobox', { name: /Converted Shirt.*Restock Target/i })).not.toBeInTheDocument();
    const submitBtn = screen.getByRole('button', { name: 'Save Inspection' });
    expect(submitBtn).not.toBeDisabled();

    fireEvent.click(submitBtn);
    await waitFor(() => {
      expect(mockedApi.inspectReturn).toHaveBeenCalledWith(
        'cedar',
        'r-mix',
        [
          { returnItemId: 'ri-simple', disposition: ReturnItemDisposition.Restockable },
          { returnItemId: 'ri-conv', disposition: ReturnItemDisposition.Damaged },
        ],
        'rv-mix'
      );
    });
  });

  it('shows Arabic labels, empty targets warning, and backend error on rejection', async () => {
    const arPrefs: AppPreferencesContextValue = {
      lang: 'ar',
      toggleLang: () => {},
      density: 'sculpted',
      toggleDensity: () => {},
      isAr: true,
      locale: 'ar-JO',
    };

    mockedApi.getReturns.mockResolvedValue({
      items: [
        {
          id: 'r-ar',
          orderId: 'o3',
          orderNumber: 'RF-302',
          customerId: 'c1',
          returnNumber: 'RET-302',
          status: ReturnRequestStatus.Received,
          reason: 'عيب',
          rejectionReason: null,
          currencyCode: 'JOD',
          eligibleRefundAmount: 10,
          refundStatus: ReturnRefundStatus.Approved,
          refundReference: null,
          createdAtUtc: '2026-12-19T00:00:00Z',
          updatedAtUtc: '2026-12-19T00:00:00Z',
          completedAtUtc: null,
          items: [
            {
              id: 'ri-empty',
              orderItemId: 'oi-empty',
              productId: 'p-empty',
              variantId: null,
              requiresRestockTarget: true,
              availableRestockTargets: [],
              productName: 'منتج محول',
              unitPrice: 10,
              quantity: 1,
              disposition: ReturnItemDisposition.PendingInspection,
            },
          ],
          version: 'rv-ar',
        },
      ],
      totalCount: 1,
      page: 1,
      pageSize: 20,
      totalPages: 1,
    });

    render(
      <AppPreferencesContext.Provider value={arPrefs}>
        <MerchantReturnsSection slug="cedar" onNavigate={vi.fn()} />
      </AppPreferencesContext.Provider>
    );

    expect(await screen.findByText('RET-302')).toBeInTheDocument();
    fireEvent.click(screen.getByRole('button', { name: 'فحص وتحديد المصير' }));
    expect(await screen.findByRole('alert')).toHaveTextContent('لا توجد متغيرات نشطة');
    expect(screen.getByRole('button', { name: 'اعتماد الفحص' })).toBeDisabled();
  });

  it('renders Stock Counts, acquires per-item lock, and submits physical count', async () => {
    const initialSession = {
      id: 'sc1',
      countReference: 'CNT-100',
      status: StockCountStatus.Counting,
      note: null,
      createdByUserId: 'u1',
      createdAtUtc: '2026-12-16T00:00:00Z',
      completedByUserId: null,
      completedAtUtc: null,
      lines: [
        {
          id: 'l1',
          productId: 'p1',
          variantId: null,
          productName: 'Espresso Beans',
          sku: 'ESP-1',
          snapshotOnHand: 10,
          snapshotReserved: 2,
          observedOnHand: null,
          observedReserved: null,
          countObservedAtUtc: null,
          hasActiveLease: false,
          leaseOwnerUserId: null,
          leaseExpiresAtUtc: null,
          varianceReasonCode: null,
          countedOnHand: null,
          varianceAtCount: null,
          liveOnHandAtReconciliation: null,
          appliedAdjustmentDelta: null,
          inventoryAdjustmentId: null,
          lineStatus: StockCountLineStatus.PendingCount,
          decisionNote: null,
        },
      ],
      version: 'scv1',
    };

    const lockedSession = {
      ...initialSession,
      lines: [
        {
          ...initialSession.lines[0],
          observedOnHand: 10,
          observedReserved: 2,
          countObservedAtUtc: '2026-12-16T00:01:00Z',
          hasActiveLease: true,
          leaseOwnerUserId: 'u1',
          leaseExpiresAtUtc: '2026-12-16T00:16:00Z',
        },
      ],
      version: 'scv2',
    };

    const countedSession = {
      ...initialSession,
      status: StockCountStatus.PendingReview,
      lines: [
        {
          ...initialSession.lines[0],
          observedOnHand: 10,
          observedReserved: 2,
          countObservedAtUtc: '2026-12-16T00:01:00Z',
          hasActiveLease: false,
          varianceReasonCode: VarianceReasonCode.Shrinkage,
          countedOnHand: 9,
          varianceAtCount: -1,
          lineStatus: StockCountLineStatus.Counted,
        },
      ],
      version: 'scv3',
    };

    mockedApi.getStockCounts
      .mockResolvedValueOnce({
        items: [initialSession],
        totalCount: 1,
        page: 1,
        pageSize: 20,
        totalPages: 1,
      })
      .mockResolvedValueOnce({
        items: [lockedSession],
        totalCount: 1,
        page: 1,
        pageSize: 20,
        totalPages: 1,
      })
      .mockResolvedValueOnce({
        items: [countedSession],
        totalCount: 1,
        page: 1,
        pageSize: 20,
        totalPages: 1,
      });

    mockedApi.beginStockCountLine.mockResolvedValueOnce(lockedSession);
    mockedApi.submitStockCountLine.mockResolvedValueOnce(countedSession);

    render(
      <AppPreferencesContext.Provider value={enPrefs}>
        <MerchantStockCountsSection slug="cedar" />
      </AppPreferencesContext.Provider>
    );

    const beginBtn = await screen.findByRole('button', { name: 'Begin Count' });
    expect(screen.queryByRole('button', { name: 'Submit Counts' })).not.toBeInTheDocument();
    expect(screen.queryByLabelText('Espresso Beans')).not.toBeInTheDocument();

    fireEvent.click(beginBtn);
    await waitFor(() => {
      expect(mockedApi.beginStockCountLine).toHaveBeenCalledWith('cedar', 'sc1', 'l1', 'scv1');
    });

    const input = await screen.findByLabelText('Espresso Beans');
    fireEvent.change(input, { target: { value: '9' } });

    const reasonSelect = await screen.findByLabelText('Variance reason');
    fireEvent.change(reasonSelect, { target: { value: String(VarianceReasonCode.Shrinkage) } });

    fireEvent.click(screen.getByRole('button', { name: 'Save Count' }));

    await waitFor(() => {
      expect(mockedApi.submitStockCountLine).toHaveBeenCalledWith(
        'cedar',
        'sc1',
        'l1',
        {
          countedOnHand: 9,
          reasonCode: VarianceReasonCode.Shrinkage,
          note: null,
        },
        'scv2'
      );
    });
  });
});
