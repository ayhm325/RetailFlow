import { fireEvent, render, screen, waitFor } from '@testing-library/react';
import { beforeEach, describe, expect, it, vi } from 'vitest';
import {
  CashSessionStatus,
  CodLedgerEntryType,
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
import { MerchantStockCountsSection } from './MerchantStockCountsSection';

vi.mock('@/api/endpoints', () => ({
  merchantApi: {
    getFinancialOverview: vi.fn(),
    getCodLedger: vi.fn(),
    getCashSessions: vi.fn(),
    openCashSession: vi.fn(),
    closeCashSession: vi.fn(),
    getReturns: vi.fn(),
    approveReturn: vi.fn(),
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

    expect(await screen.findByText('CS-100')).toBeInTheDocument();
    fireEvent.click(screen.getByRole('button', { name: 'Close' }));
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
