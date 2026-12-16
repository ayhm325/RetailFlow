import { fireEvent, render, screen, waitFor } from '@testing-library/react';
import { afterEach, describe, expect, it, vi } from 'vitest';
import {
  FulfillmentMode,
  FulfillmentStatus,
  OrderReservationSummary,
  OrderStatus,
  PaymentStatus,
  StoreType,
  type MerchantOverviewSummaryDto,
  type PublicStoreIdentityDto,
} from '@/api/contracts';
import { AppPreferencesContext, type AppPreferencesContextValue } from '@/lib/app-preferences';
import { MerchantOverviewSection } from './MerchantOverviewSection';

function jsonRes(payload: unknown, status = 200) {
  return new Response(JSON.stringify(payload), {
    status,
    headers: { 'content-type': 'application/json' },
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

const demoStore: PublicStoreIdentityDto = {
  storeName: 'Cedar Craft Roastery',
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

function makeSummary(overrides: Partial<MerchantOverviewSummaryDto> = {}): MerchantOverviewSummaryDto {
  return {
    currencyCode: 'JOD',
    timeZoneId: 'Asia/Amman',
    periodDays: 30,
    generatedAtUtc: '2026-12-15T10:00:00Z',
    operational: {
      totalOrders: 1,
      pendingCount: 0,
      confirmedUnfulfilledCount: 0,
      preparingCount: 0,
      outForDeliveryCount: 0,
      readyForPickupCount: 1,
      deliveredAwaitingCodCount: 0,
      pickedUpAwaitingCodCount: 0,
      failedDeliveryCount: 0,
      completedCount: 0,
      cancelledCount: 0,
      rejectedCount: 0,
    },
    inventory: {
      totalProducts: 1,
      publishedProducts: 1,
      draftProducts: 0,
      archivedProducts: 0,
      outOfStockCount: 0,
      lowStockCount: 0,
      totalReservedUnits: 0,
      totalOnHandUnits: 10,
      totalAvailableUnits: 10,
      lowStockThreshold: 5,
      publishedOutOfStockCount: 0,
      publishedLowStockCount: 0,
      publishedHealthyCount: 1,
    },
    directory: {
      activeCategoriesCount: 1,
      totalCategoriesCount: 1,
      activeBrandsCount: 0,
      enabledDeliveryZonesCount: 1,
      totalDeliveryZonesCount: 1,
      registeredCustomersCount: 1,
    },
    periodMetrics: {
      periodSalesAmount: 12,
      previousPeriodSalesAmount: 0,
      salesTrendPercent: null,
      periodOrdersCount: 1,
      previousPeriodOrdersCount: 0,
      ordersTrendPercent: null,
      confirmedUnpaidCodExposure: 12,
    },
    salesSeries: [{ date: '2026-12-15', salesAmount: 12, ordersCount: 1 }],
    previousSalesSeries: [{ date: '2026-11-15', salesAmount: 0, ordersCount: 0 }],
    topProducts: [],
    recentOrders: [
      {
        id: 'ord-2',
        storeId: 's1',
        customerId: 'c123456789',
        orderNumber: 'ORD-102',
        fulfillmentMode: FulfillmentMode.Pickup,
        orderStatus: OrderStatus.Confirmed,
        fulfillmentStatus: FulfillmentStatus.ReadyForPickup,
        paymentStatus: PaymentStatus.Pending,
        currencyCode: 'JOD',
        subtotal: 12,
        deliveryFee: 0,
        total: 12,
        deliveryZoneId: null,
        deliveryZoneName: null,
        deliveryAddress: null,
        cancellationReason: null,
        createdAtUtc: '2026-12-08T00:00:00Z',
        reservationExpiresAtUtc: '2026-12-08T01:00:00Z',
        items: [],
        reservationSummary: OrderReservationSummary.Active,
        version: 'v1',
        fulfillmentAttempts: [],
      },
    ],
    periodMetadata: {
      preset: 'last30',
      fromDate: '2026-11-16',
      toDate: '2026-12-15',
      totalDays: 30,
      startUtc: '2026-11-15T21:00:00Z',
      endUtcExclusive: '2026-12-15T21:00:00Z',
      compareMode: 'previous_period',
      previousFromDate: '2026-10-17',
      previousToDate: '2026-11-15',
      chartInterval: 'daily',
    },
    salesKpis: {
      confirmedProductSales: 12,
      previousConfirmedProductSales: 0,
      confirmedProductSalesTrendPercent: null,
      hasProductSalesBaseline: false,
      confirmedOrders: 1,
      previousConfirmedOrders: 0,
      confirmedOrdersTrendPercent: null,
      hasOrdersBaseline: false,
      averageOrderValue: 12,
      previousAverageOrderValue: 0,
      averageOrderValueTrendPercent: null,
      hasAovBaseline: false,
      unitsInConfirmedOrders: 2,
      previousUnitsInConfirmedOrders: 0,
      unitsTrendPercent: null,
      hasUnitsBaseline: false,
      currencyMinorUnit: 3,
    },
    orderPipeline: {
      commercial: { pending: 0, confirmed: 1, completed: 0, rejected: 0, cancelled: 0 },
      fulfillment: { unfulfilled: 0, preparing: 0, outForDelivery: 0, readyForPickup: 1, delivered: 0, pickedUp: 0, failed: 0, cancelled: 0 },
      payment: { pending: 1, collected: 0, voided: 0 },
    },
    codSnapshot: {
      confirmedUnpaidCodExposure: 12,
      awaitingCodOrderCount: 0,
      awaitingCodOrderTotal: 0,
      collectedOrderCount: 0,
      collectedTotal: 0,
    },
    actionCenter: [],
    recentStockMovements: [],
    ...overrides,
  };
}

describe('MERCHANT-FE-01 MerchantOverviewSection', () => {
  afterEach(() => {
    vi.unstubAllGlobals();
    vi.restoreAllMocks();
  });

  it('surfaces prioritized Action Center items and navigates to filtered Orders', async () => {
    const onNavigate = vi.fn();
    const summary = makeSummary({
      actionCenter: [
        {
          id: 'pending-orders',
          queueType: 'pending_confirmation',
          severity: 'warning',
          priorityRank: 5,
          affectedCount: 2,
          oldestOccurredAtUtc: '2026-12-14T10:00:00Z',
          oldestAgeMinutes: 1440,
          oldestOrderNumber: 'ORD-101',
          oldestOrderId: 'ord-1',
          reason: 'AwaitingConfirmation',
          outstandingAmount: null,
          requiresAddressCorrection: null,
          attemptsUsed: null,
          maxAttempts: null,
          reservationExpiresAtUtc: null,
          targetRoute: 'orders?orderStatus=1',
        },
        {
          id: 'setup-no-zones',
          queueType: 'store_setup',
          severity: 'info',
          priorityRank: 8,
          affectedCount: 1,
          oldestOccurredAtUtc: null,
          oldestAgeMinutes: null,
          oldestOrderNumber: null,
          oldestOrderId: null,
          reason: 'DeliveryWithoutActiveZones',
          outstandingAmount: null,
          requiresAddressCorrection: null,
          attemptsUsed: null,
          maxAttempts: null,
          reservationExpiresAtUtc: null,
          targetRoute: 'zones',
        },
      ],
    });

    vi.stubGlobal(
      'fetch',
      vi.fn(async (input: RequestInfo | URL) => {
        const url = String(input);
        if (url.includes('/merchant/overview/summary')) return jsonRes(summary);
        if (url.includes('/merchant/orders')) return jsonRes({ page: 1, pageSize: 5, totalCount: 2, totalPages: 1, items: [] });
        if (url.includes('/merchant/products')) return jsonRes({ page: 1, pageSize: 5, totalCount: 0, totalPages: 0, items: [] });
        if (url.includes('/merchant/categories')) return jsonRes([]);
        if (url.includes('/merchant/delivery-zones')) return jsonRes([]);
        if (url.includes('/merchant/customers/count')) return jsonRes({ registeredCustomers: 0 });
        throw new Error(`Unexpected URL: ${url}`);
      })
    );

    render(
      <AppPreferencesContext.Provider value={enPrefs}>
        <MerchantOverviewSection slug="cedar" store={demoStore} onNavigate={onNavigate} />
      </AppPreferencesContext.Provider>
    );

    await waitFor(() => expect(screen.getByText('Action Center')).toBeInTheDocument());
    expect(screen.getByText('2 pending orders awaiting confirmation')).toBeInTheDocument();
    expect(screen.getByText('Delivery enabled with 0 active delivery zones')).toBeInTheDocument();

    const viewButtons = screen.getAllByRole('button', { name: 'View Queue' });
    fireEvent.click(viewButtons[0]);
    expect(onNavigate).toHaveBeenCalledWith('/s/cedar/merchant/orders?orderStatus=1');
  });

  it('shows calm caught-up status, 3-decimal JOD formatting, and opens Order Details directly on Recent Order click', async () => {
    const summary = makeSummary();
    vi.stubGlobal(
      'fetch',
      vi.fn(async (input: RequestInfo | URL) => {
        const url = String(input);
        if (url.includes('/merchant/overview/summary')) return jsonRes(summary);
        if (url.includes('/merchant/orders/ord-2')) return jsonRes(summary.recentOrders[0]);
        if (url.includes('/merchant/orders')) return jsonRes({ page: 1, pageSize: 5, totalCount: 1, totalPages: 1, items: summary.recentOrders });
        if (url.includes('/merchant/products')) return jsonRes({ page: 1, pageSize: 5, totalCount: 1, totalPages: 1, items: [] });
        if (url.includes('/merchant/categories')) return jsonRes([]);
        if (url.includes('/merchant/delivery-zones')) return jsonRes([]);
        if (url.includes('/merchant/customers/count')) return jsonRes({ registeredCustomers: 1 });
        throw new Error(`Unexpected URL: ${url}`);
      })
    );

    const { container } = render(
      <AppPreferencesContext.Provider value={enPrefs}>
        <MerchantOverviewSection slug="cedar" store={demoStore} onNavigate={() => {}} />
      </AppPreferencesContext.Provider>
    );

    await waitFor(() =>
      expect(
        screen.getByText('All caught up — no unresolved operational queues or stock alerts across the store.')
      ).toBeInTheDocument()
    );
    expect(container.querySelector('[data-slot="merchant-page-header"]')).toBeInTheDocument();
    expect(screen.getAllByRole('heading', { level: 1 })).toHaveLength(1);
    expect(screen.getByTestId('kpi-sales-card').textContent).toContain('12.000');

    fireEvent.click(screen.getByRole('button', { name: 'ORD-102' }));
    await waitFor(() => expect(screen.getByText('Order Details')).toBeInTheDocument());
  });

  it('renders MerchantEmptyState for empty recent orders and empty top products', async () => {
    const emptySummary = makeSummary({
      recentOrders: [],
      topProducts: [],
      salesSeries: [],
      previousSalesSeries: [],
    });

    vi.stubGlobal(
      'fetch',
      vi.fn(async (input: RequestInfo | URL) => {
        const url = String(input);
        if (url.includes('/merchant/overview/summary')) return jsonRes(emptySummary);
        if (url.includes('/merchant/orders')) return jsonRes({ page: 1, pageSize: 5, totalCount: 0, totalPages: 0, items: [] });
        if (url.includes('/merchant/products')) return jsonRes({ page: 1, pageSize: 5, totalCount: 0, totalPages: 0, items: [] });
        if (url.includes('/merchant/categories')) return jsonRes([]);
        if (url.includes('/merchant/delivery-zones')) return jsonRes([]);
        if (url.includes('/merchant/customers/count')) return jsonRes({ registeredCustomers: 0 });
        throw new Error(`Unexpected URL: ${url}`);
      })
    );

    const { container } = render(
      <AppPreferencesContext.Provider value={enPrefs}>
        <MerchantOverviewSection slug="cedar" store={demoStore} onNavigate={() => {}} />
      </AppPreferencesContext.Provider>
    );

    await waitFor(() =>
      expect(screen.getByText('No orders placed yet.')).toBeInTheDocument()
    );
    const emptyStates = container.querySelectorAll('[data-slot="merchant-empty-state"]');
    expect(emptyStates).toHaveLength(2);
    expect(screen.getByText('No confirmed product orders in this period.')).toBeInTheDocument();
  });

  it('displays em-dash for AOV when confirmedOrders is 0 instead of misleading 0.000', async () => {
    const zeroOrderSummary = makeSummary({
      salesKpis: {
        confirmedProductSales: 0,
        previousConfirmedProductSales: null,
        confirmedProductSalesTrendPercent: null,
        hasProductSalesBaseline: false,
        confirmedOrders: 0,
        previousConfirmedOrders: null,
        confirmedOrdersTrendPercent: null,
        hasOrdersBaseline: false,
        averageOrderValue: 0,
        previousAverageOrderValue: null,
        averageOrderValueTrendPercent: null,
        hasAovBaseline: false,
        unitsInConfirmedOrders: 0,
        previousUnitsInConfirmedOrders: null,
        unitsTrendPercent: null,
        hasUnitsBaseline: false,
        currencyMinorUnit: 3,
      },
      periodMetrics: {
        periodSalesAmount: 0,
        previousPeriodSalesAmount: 0,
        salesTrendPercent: null,
        periodOrdersCount: 0,
        previousPeriodOrdersCount: 0,
        ordersTrendPercent: null,
        confirmedUnpaidCodExposure: 0,
      },
    });

    vi.stubGlobal(
      'fetch',
      vi.fn(async (input: RequestInfo | URL) => {
        const url = String(input);
        if (url.includes('/merchant/overview/summary')) return jsonRes(zeroOrderSummary);
        if (url.includes('/merchant/orders')) return jsonRes({ page: 1, pageSize: 5, totalCount: 0, totalPages: 0, items: [] });
        if (url.includes('/merchant/products')) return jsonRes({ page: 1, pageSize: 5, totalCount: 0, totalPages: 0, items: [] });
        if (url.includes('/merchant/categories')) return jsonRes([]);
        if (url.includes('/merchant/delivery-zones')) return jsonRes([]);
        if (url.includes('/merchant/customers/count')) return jsonRes({ registeredCustomers: 0 });
        throw new Error(`Unexpected URL: ${url}`);
      })
    );

    render(
      <AppPreferencesContext.Provider value={enPrefs}>
        <MerchantOverviewSection slug="cedar" store={demoStore} onNavigate={() => {}} />
      </AppPreferencesContext.Provider>
    );

    await waitFor(() => expect(screen.getByTestId('kpi-aov-card')).toBeInTheDocument());
    expect(screen.getByTestId('kpi-aov-card').textContent).toContain('—');
    expect(screen.getByTestId('kpi-aov-card').textContent).not.toContain('0.000');
  });

  it('displays em-dash across KPI cards and renders error state when overview summary fails', async () => {
    vi.stubGlobal(
      'fetch',
      vi.fn(async (input: RequestInfo | URL) => {
        const url = String(input);
        if (url.includes('/merchant/overview/summary')) {
          return new Response(JSON.stringify({ message: 'Overview unavailable' }), {
            status: 500,
            headers: { 'Content-Type': 'application/json' },
          });
        }
        if (url.includes('/merchant/orders')) return jsonRes({ page: 1, pageSize: 5, totalCount: 0, totalPages: 0, items: [] });
        if (url.includes('/merchant/products')) return jsonRes({ page: 1, pageSize: 5, totalCount: 0, totalPages: 0, items: [] });
        if (url.includes('/merchant/categories')) return jsonRes([]);
        if (url.includes('/merchant/delivery-zones')) return jsonRes([]);
        if (url.includes('/merchant/customers/count')) return jsonRes({ registeredCustomers: 0 });
        throw new Error(`Unexpected URL: ${url}`);
      })
    );

    render(
      <AppPreferencesContext.Provider value={enPrefs}>
        <MerchantOverviewSection slug="cedar" store={demoStore} onNavigate={() => {}} />
      </AppPreferencesContext.Provider>
    );

    await waitFor(() => expect(screen.getByTestId('kpi-orders-value').textContent).toBe('—'));
    expect(screen.getByTestId('kpi-sales-card').textContent).toContain('—');
    expect(screen.getByTestId('kpi-sales-card').textContent).not.toContain('0.000');
    expect(screen.getByTestId('kpi-units-card').textContent).toContain('—');
    expect(screen.getAllByRole('button', { name: 'Retry' }).length).toBeGreaterThanOrEqual(1);
  });
});
