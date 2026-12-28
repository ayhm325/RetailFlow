import { fireEvent, render, screen, waitFor } from '@testing-library/react';
import { beforeEach, describe, expect, it, vi } from 'vitest';
import { ApiError } from '@/api/client';
import {
  BulkCatalogItemOutcomeStatus,
  BulkCatalogStateTarget,
  FulfillmentMode,
  FulfillmentStatus,
  InventoryAdjustmentOperationType,
  OrderStatus,
  PaymentStatus,
  ProductStatus,
} from '@/api/contracts';
import { merchantApi } from '@/api/endpoints';
import { AppPreferencesContext, type AppPreferencesContextValue } from '@/lib/app-preferences';
import { MerchantProductsSection } from './products/MerchantProductsSection';
import { MerchantReportsSection } from './MerchantReportsSection';

vi.mock('@/api/endpoints', () => ({
  merchantApi: {
    getSalesReport: vi.fn(),
    getOrdersReport: vi.fn(),
    getInventoryReport: vi.fn(),
    getProducts: vi.fn(),
    getCategories: vi.fn(),
    getBrands: vi.fn(),
    bulkUpdateProductState: vi.fn(),
    exportProductsCsv: vi.fn(),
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

describe('WP-MD-12 MerchantReportsSection & WP-MD-13 Catalog Productivity', () => {
  beforeEach(() => {
    vi.clearAllMocks();
  });

  it('switches between Sales, Orders, and Inventory reports and recovers from errors', async () => {
    mockedApi.getSalesReport
      .mockRejectedValueOnce(new ApiError(503, { detail: 'Reports unavailable' }))
      .mockResolvedValueOnce({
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
        dailySeries: [{ date: '2026-12-16', salesAmount: 120, ordersCount: 3 }],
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

    mockedApi.getOrdersReport.mockResolvedValueOnce({
      currencyCode: 'JOD',
      minorUnit: 3,
      timeZoneId: 'Asia/Amman',
      preset: 'last30',
      fromDate: '2026-11-17',
      toDate: '2026-12-16',
      totalOrders: 5,
      codCollectedAmount: 50,
      confirmedUnpaidCodExposure: 70,
      pendingAwaitingCodAmount: 20,
      byOrderStatus: [{ orderStatus: OrderStatus.Confirmed, count: 3, orderTotalSum: 120 }],
      byFulfillmentStatus: [{ fulfillmentStatus: FulfillmentStatus.Preparing, count: 2 }],
      byPaymentStatus: [{ paymentStatus: PaymentStatus.Pending, count: 4, orderTotalSum: 90 }],
      byFulfillmentMode: [{ fulfillmentMode: FulfillmentMode.Delivery, count: 5, orderTotalSum: 140 }],
    });

    mockedApi.getInventoryReport.mockResolvedValueOnce({
      timeZoneId: 'Asia/Amman',
      preset: 'last30',
      fromDate: '2026-11-17',
      toDate: '2026-12-16',
      snapshot: {
        totalProducts: 10,
        publishedProducts: 8,
        draftProducts: 2,
        archivedProducts: 0,
        outOfStockCount: 1,
        lowStockCount: 2,
        totalReservedUnits: 4,
        totalOnHandUnits: 50,
        totalAvailableUnits: 46,
        lowStockThreshold: 5,
        publishedOutOfStockCount: 1,
        publishedLowStockCount: 2,
        publishedHealthyCount: 5,
      },
      movementSummary: [
        {
          operationType: InventoryAdjustmentOperationType.ManualIncrease,
          eventCount: 2,
          netQuantityDelta: 15,
        },
      ],
      attentionProducts: [
        { productId: 'p-low', name: 'Filter Papers', sku: 'FLT-1', onHand: 2, reserved: 0, available: 2 },
      ],
    });

    render(
      <AppPreferencesContext.Provider value={enPrefs}>
        <MerchantReportsSection slug="cedar" onNavigate={vi.fn()} />
      </AppPreferencesContext.Provider>
    );

    expect(await screen.findByText('The service is temporarily unavailable. Please try again shortly.')).toBeInTheDocument();
    fireEvent.click(screen.getByRole('button', { name: 'Retry' }));
    expect((await screen.findAllByText('Espresso Beans')).length).toBeGreaterThan(0);

    fireEvent.click(screen.getByRole('button', { name: 'Orders' }));
    expect(await screen.findByText('Confirmed Unpaid COD Exposure')).toBeInTheDocument();

    fireEvent.click(screen.getByRole('button', { name: 'Inventory' }));
    expect(await screen.findByText('Filter Papers')).toBeInTheDocument();
  });

  it('supports bulk product state operations with partial-success notice and CSV export', async () => {
    mockedApi.getCategories.mockResolvedValue([{ id: 'c1', storeId: 's1', name: 'Coffee', slug: 'coffee', isActive: true, sortOrder: 1, parentCategoryId: null, version: 'v1' }]);
    mockedApi.getBrands.mockResolvedValue([]);
    mockedApi.getProducts.mockResolvedValue({
      items: [
        {
          id: 'p1',
          storeId: 's1',
          categoryId: 'c1',
          name: 'Draft Coffee',
          description: null,
          sku: 'COF-1',
          price: 10,
          currencyCode: 'JOD',
          status: ProductStatus.Draft,
          onHand: 10,
          reserved: 0,
          inventoryVersion: 'iv1',
          productVersion: 'pv1',
        },
      ],
      totalCount: 1,
      page: 1,
      pageSize: 20,
    });
    mockedApi.bulkUpdateProductState.mockResolvedValueOnce({
      succeededCount: 1,
      failedCount: 0,
      results: [
        {
          productId: 'p1',
          status: BulkCatalogItemOutcomeStatus.Succeeded,
          newVersion: 'pv2',
          errorMessage: null,
        },
      ],
    });
    mockedApi.exportProductsCsv.mockResolvedValueOnce(new Blob(['Name,SKU\n'], { type: 'text/csv' }));

    const origCreateObjectURL = URL.createObjectURL;
    const origRevokeObjectURL = URL.revokeObjectURL;
    URL.createObjectURL = vi.fn(() => 'blob:mock-url');
    URL.revokeObjectURL = vi.fn();

    try {
      render(
        <AppPreferencesContext.Provider value={enPrefs}>
          <MerchantProductsSection
            slug="cedar"
            store={{
              id: 's1',
              name: 'Cedar',
              slug: 'cedar',
              currencyCode: 'JOD',
              minorUnit: 3,
              timeZoneId: 'Asia/Amman',
              logoUrl: null,
              storeType: 1,
              lowStockThreshold: 5,
            } as never}
            onNavigate={vi.fn()}
          />
        </AppPreferencesContext.Provider>
      );

      const rowCheckbox = await screen.findByRole('checkbox', { name: 'Select product Draft Coffee' });
      fireEvent.click(rowCheckbox);

      fireEvent.click(await screen.findByRole('button', { name: 'Bulk Publish' }));
      await waitFor(() => {
        expect(mockedApi.bulkUpdateProductState).toHaveBeenCalledWith('cedar', {
          targetState: BulkCatalogStateTarget.Publish,
          items: [{ productId: 'p1', expectedVersion: 'pv1' }],
        });
      });

      expect(await screen.findByText(/Updated 1 product\(s\)/)).toBeInTheDocument();

      fireEvent.click(screen.getByRole('button', { name: 'Export CSV' }));
      await waitFor(() => {
        expect(mockedApi.exportProductsCsv).toHaveBeenCalledTimes(1);
      });
    } finally {
      URL.createObjectURL = origCreateObjectURL;
      URL.revokeObjectURL = origRevokeObjectURL;
    }
  });
});
