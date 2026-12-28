import { render, screen, waitFor } from '@testing-library/react';
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';
import {
  CashSessionStatus,
  CodLedgerEntryType,
  FulfillmentMode,
  FulfillmentStatus,
  OrderStatus,
  PaymentStatus,
  StockCountLineStatus,
  StockCountStatus,
  StoreType,
} from '@/api/contracts';
import { merchantApi, platformApi } from '@/api/endpoints';
import { AppPreferencesContext, type AppPreferencesContextValue } from '@/lib/app-preferences';
import { PlatformAdminAuditLogCard } from '@/features/platform-admin/components/PlatformAdminAuditLogCard';
import { PlatformAdminStoreDirectoryCard } from '@/features/platform-admin/components/PlatformAdminStoreDirectoryCard';
import { MerchantFinanceSection } from '../MerchantFinanceSection';
import { MerchantReportsSection } from '../MerchantReportsSection';
import { MerchantStockCountsSection } from '../inventory/MerchantStockCountsSection';

vi.mock('@/api/endpoints', () => ({
  merchantApi: {
    getFinancialOverview: vi.fn(),
    getCodLedger: vi.fn(),
    getCashSessions: vi.fn(),
    getSalesReport: vi.fn(),
    getOrdersReport: vi.fn(),
    getInventoryReport: vi.fn(),
    getStockCounts: vi.fn(),
  },
  platformApi: {
    listStores: vi.fn(),
    listAuditLogs: vi.fn(),
  },
}));

const mockedMerchantApi = vi.mocked(merchantApi);
const mockedPlatformApi = vi.mocked(platformApi);

const enPrefs: AppPreferencesContextValue = {
  lang: 'en',
  toggleLang: () => {},
  density: 'sculpted',
  toggleDensity: () => {},
  isAr: false,
  locale: 'en-US',
};

function stubViewportWidth(widthPx: number) {
  vi.stubGlobal(
    'matchMedia',
    vi.fn((query: string) => {
      const maxMatch = query.match(/\(max-width:\s*(\d+)px\)/);
      const matches = maxMatch ? widthPx <= Number(maxMatch[1]) : false;
      return {
        matches,
        media: query,
        onchange: null,
        addListener: () => {},
        removeListener: () => {},
        addEventListener: () => {},
        removeEventListener: () => {},
        dispatchEvent: () => false,
      };
    })
  );
}

describe('Phase 03.4.1 — Single-DOM Responsive Rendering & Table Captions', () => {
  beforeEach(() => {
    vi.clearAllMocks();
    stubViewportWidth(1440);
  });

  afterEach(() => {
    vi.unstubAllGlobals();
  });

  it.each([390, 767])('Finance mounts only mobile cards (0 tables, 1 Close button) at %dpx', async width => {
    stubViewportWidth(width);
    mockedMerchantApi.getFinancialOverview.mockResolvedValue({
      currencyCode: 'JOD',
      minorUnit: 3,
      expectedCodUncollectedAmount: 0,
      totalLedgerCollectedAmount: 55,
      unsettledCollectedAmount: 55,
      totalSettledAmount: 0,
      netVarianceAmount: 0,
      openSessionsCount: 1,
      discrepancySessionsCount: 0,
    });
    mockedMerchantApi.getCodLedger.mockResolvedValue({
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
    mockedMerchantApi.getCashSessions.mockResolvedValue({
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

    render(
      <AppPreferencesContext.Provider value={enPrefs}>
        <MerchantFinanceSection slug="cedar" />
      </AppPreferencesContext.Provider>
    );

    await waitFor(() => expect(screen.getByText('CS-100')).toBeInTheDocument());
    expect(screen.queryAllByRole('table')).toHaveLength(0);
    expect(screen.getAllByRole('button', { name: 'Close' })).toHaveLength(1);
    expect(screen.getAllByText('RF-100')).toHaveLength(1);
  });

  it.each([768, 1023, 1024, 1440])(
    'Finance mounts only desktop captioned tables (1 Close button) at %dpx',
    async width => {
      stubViewportWidth(width);
      mockedMerchantApi.getFinancialOverview.mockResolvedValue({
        currencyCode: 'JOD',
        minorUnit: 3,
        expectedCodUncollectedAmount: 0,
        totalLedgerCollectedAmount: 55,
        unsettledCollectedAmount: 55,
        totalSettledAmount: 0,
        netVarianceAmount: 0,
        openSessionsCount: 1,
        discrepancySessionsCount: 0,
      });
      mockedMerchantApi.getCodLedger.mockResolvedValue({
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
      mockedMerchantApi.getCashSessions.mockResolvedValue({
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

      render(
        <AppPreferencesContext.Provider value={enPrefs}>
          <MerchantFinanceSection slug="cedar" />
        </AppPreferencesContext.Provider>
      );

      await waitFor(() =>
        expect(
          screen.getByRole('table', { name: 'Cash reconciliation sessions' })
        ).toBeInTheDocument()
      );
      expect(screen.getByRole('table', { name: 'COD collection ledger' })).toBeInTheDocument();
      expect(screen.getAllByRole('button', { name: 'Close' })).toHaveLength(1);
      expect(screen.getAllByText('RF-100')).toHaveLength(1);
    }
  );

  it('Reports mounts single-DOM tables with captions on desktop and mobile cards on compact', async () => {
    mockedMerchantApi.getSalesReport.mockResolvedValue({
      currencyCode: 'JOD',
      minorUnit: 3,
      timeZoneId: 'Asia/Amman',
      preset: 'last30',
      fromDate: '2026-11-17',
      toDate: '2026-12-16',
      previousFromDate: '2026-10-18',
      previousToDate: '2026-11-16',
      confirmedProductSales: 120,
      previousConfirmedProductSales: 80,
      confirmedOrders: 3,
      previousConfirmedOrders: 2,
      unitsSold: 6,
      previousUnitsSold: 4,
      averageOrderValue: 40,
      previousAverageOrderValue: 40,
      dailySeries: [],
      byCategory: [
        {
          categoryId: 'c1',
          categoryName: 'Coffee',
          orderCount: 3,
          unitsSold: 6,
          confirmedProductSales: 120,
        },
      ],
      topProducts: [
        {
          productId: 'p1',
          productName: 'Espresso Beans',
          sku: 'ESP-1',
          unitsSold: 6,
          confirmedProductSales: 120,
        },
      ],
    });
    mockedMerchantApi.getOrdersReport.mockResolvedValue({
      currencyCode: 'JOD',
      minorUnit: 3,
      timeZoneId: 'Asia/Amman',
      preset: 'last30',
      fromDate: '2026-11-17',
      toDate: '2026-12-16',
      totalOrders: 2,
      codCollectedAmount: 50,
      confirmedUnpaidCodExposure: 70,
      pendingAwaitingCodAmount: 20,
      byOrderStatus: [{ orderStatus: OrderStatus.Confirmed, count: 2, orderTotalSum: 120 }],
      byFulfillmentStatus: [{ fulfillmentStatus: FulfillmentStatus.Preparing, count: 2 }],
      byPaymentStatus: [{ paymentStatus: PaymentStatus.Pending, count: 2, orderTotalSum: 70 }],
      byFulfillmentMode: [{ fulfillmentMode: FulfillmentMode.Delivery, count: 2, orderTotalSum: 120 }],
    });

    stubViewportWidth(768);
    const { unmount } = render(
      <AppPreferencesContext.Provider value={enPrefs}>
        <MerchantReportsSection slug="cedar" onNavigate={vi.fn()} />
      </AppPreferencesContext.Provider>
    );

    await waitFor(() =>
      expect(screen.getByRole('table', { name: 'Sales by category' })).toBeInTheDocument()
    );
    expect(screen.getByRole('table', { name: 'Top products by sales' })).toBeInTheDocument();
    unmount();

    stubViewportWidth(767);
    render(
      <AppPreferencesContext.Provider value={enPrefs}>
        <MerchantReportsSection slug="cedar" onNavigate={vi.fn()} />
      </AppPreferencesContext.Provider>
    );

    await waitFor(() => expect(screen.getAllByText('Coffee').length).toBeGreaterThan(0));
    expect(screen.queryAllByRole('table')).toHaveLength(0);
  });

  it('StockCounts exposes semantic TableCaption on desktop', async () => {
    stubViewportWidth(1440);
    mockedMerchantApi.getStockCounts.mockResolvedValue({
      items: [
        {
          id: 'sc1',
          sessionReference: 'SC-1',
          status: StockCountStatus.Counting,
          startedByUserId: 'u1',
          startedAtUtc: '2026-12-16T00:00:00Z',
          reviewedByUserId: null,
          reviewedAtUtc: null,
          reconciledAtUtc: null,
          cancelledAtUtc: null,
          nextCursorInventoryItemId: null,
          hasMoreLines: false,
          version: 'v1',
          lines: [
            {
              id: 'ln1',
              inventoryItemId: 'inv1',
              productId: 'p1',
              productName: 'Grinder Pro',
              sku: 'GR-1',
              snapshotOnHand: 5,
              snapshotReserved: 0,
              observedOnHand: null,
              countedOnHand: null,
              varianceAtCount: null,
              appliedAdjustmentDelta: null,
              varianceReasonCode: null,
              decisionNote: null,
              lineStatus: StockCountLineStatus.PendingCount,
              hasActiveLease: false,
              leaseExpiresAtUtc: null,
              countObservedAtUtc: null,
            },
          ],
        } as never,
      ],
      totalCount: 1,
      page: 1,
      pageSize: 20,
      totalPages: 1,
    });

    render(
      <AppPreferencesContext.Provider value={enPrefs}>
        <MerchantStockCountsSection slug="cedar" />
      </AppPreferencesContext.Provider>
    );

    await waitFor(() =>
      expect(screen.getByRole('table', { name: 'Stock count session lines' })).toBeInTheDocument()
    );
  });

  it('PlatformAdminStoreDirectoryCard mounts exactly one Manage action per store on desktop and mobile', () => {
    const storesPage = {
      items: [
        {
          id: 'st-1',
          name: 'Cedar Store',
          slug: 'cedar',
          storeType: StoreType.OnlineOnly,
          currencyCode: 'JOD',
          status: 2,
          primaryMerchantEmail: 'owner@cedar.test',
          activeMerchantCount: 1,
          pendingInvitationCount: 0,
          categoryCount: 4,
          productCount: 12,
          createdAtUtc: '2026-12-01T00:00:00Z',
        },
      ],
      totalCount: 1,
      page: 1,
      pageSize: 10,
    };

    stubViewportWidth(768);
    const { unmount } = render(
      <PlatformAdminStoreDirectoryCard
        isAr={false}
        locale="en-US"
        searchTerm=""
        statusFilter="all"
        typeFilter="all"
        sortBy="created_desc"
        page={1}
        totalPages={1}
        storesPage={storesPage}
        storesLoading={false}
        selectedStoreId={null}
        onSearchTermChange={vi.fn()}
        onStatusFilterChange={vi.fn()}
        onTypeFilterChange={vi.fn()}
        onSortByChange={vi.fn()}
        onPageChange={vi.fn()}
        onSelectStore={vi.fn()}
      />
    );

    expect(screen.getByRole('table', { name: 'Store management directory' })).toBeInTheDocument();
    expect(screen.getAllByRole('button', { name: /Manage/i })).toHaveLength(1);
    unmount();

    stubViewportWidth(767);
    render(
      <PlatformAdminStoreDirectoryCard
        isAr={false}
        locale="en-US"
        searchTerm=""
        statusFilter="all"
        typeFilter="all"
        sortBy="created_desc"
        page={1}
        totalPages={1}
        storesPage={storesPage}
        storesLoading={false}
        selectedStoreId={null}
        onSearchTermChange={vi.fn()}
        onStatusFilterChange={vi.fn()}
        onTypeFilterChange={vi.fn()}
        onSortByChange={vi.fn()}
        onPageChange={vi.fn()}
        onSelectStore={vi.fn()}
      />
    );

    expect(screen.queryAllByRole('table')).toHaveLength(0);
    expect(screen.getAllByRole('button', { name: 'Manage Store' })).toHaveLength(1);
  });

  it('PlatformAdminAuditLogCard mounts single-DOM captioned table on desktop and cards on compact', async () => {
    mockedPlatformApi.listStores.mockResolvedValue({
      items: [],
      totalCount: 0,
      page: 1,
      pageSize: 50,
    });
    mockedPlatformApi.listAuditLogs.mockResolvedValue({
      items: [
        {
          id: 'log-1',
          action: 'StoreApproved',
          outcome: 'Succeeded',
          actorUserId: 'admin-1',
          actorEmail: 'admin@retailflow.test',
          targetType: 'Store',
          targetId: 'st-1',
          targetStoreSlug: 'cedar',
          summary: 'Approved Cedar Store',
          reason: null,
          correlationId: 'trace-123',
          createdAtUtc: '2026-12-16T00:00:00Z',
        } as never,
      ],
      totalCount: 1,
      page: 1,
      pageSize: 15,
    });

    stubViewportWidth(1024);
    const { unmount } = render(
      <AppPreferencesContext.Provider value={enPrefs}>
        <PlatformAdminAuditLogCard isAr={false} locale="en-US" stores={[]} />
      </AppPreferencesContext.Provider>
    );

    await waitFor(() =>
      expect(screen.getByRole('table', { name: 'Platform audit log' })).toBeInTheDocument()
    );
    expect(screen.getAllByText('Approved Cedar Store')).toHaveLength(1);
    unmount();

    stubViewportWidth(390);
    render(
      <AppPreferencesContext.Provider value={enPrefs}>
        <PlatformAdminAuditLogCard isAr={false} locale="en-US" stores={[]} />
      </AppPreferencesContext.Provider>
    );

    await waitFor(() => expect(screen.getByText('Approved Cedar Store')).toBeInTheDocument());
    expect(screen.queryAllByRole('table')).toHaveLength(0);
    expect(screen.getAllByText('Approved Cedar Store')).toHaveLength(1);
  });
});
