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
      periodCollectedOrderCount: 2,
      periodCollectedTotal: 45.5,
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

  it('places period and comparison controls inside the sales card, hides compact chart, and syncs API queries', async () => {
    const fetchMock = vi.fn(async (input: RequestInfo | URL) => {
      const url = String(input);
      if (url.includes('/merchant/overview/summary')) {
        return jsonRes(
          makeSummary({
            salesKpis: {
              confirmedProductSales: 150,
              previousConfirmedProductSales: 100,
              confirmedProductSalesTrendPercent: 50,
              hasProductSalesBaseline: true,
              confirmedOrders: 3,
              previousConfirmedOrders: 2,
              confirmedOrdersTrendPercent: 50,
              hasOrdersBaseline: true,
              averageOrderValue: 50,
              previousAverageOrderValue: 50,
              averageOrderValueTrendPercent: 0,
              hasAovBaseline: true,
              unitsInConfirmedOrders: 5,
              previousUnitsInConfirmedOrders: 4,
              unitsTrendPercent: 25,
              hasUnitsBaseline: true,
              currencyMinorUnit: 3,
            },
          })
        );
      }
      if (url.includes('/merchant/orders')) return jsonRes({ page: 1, pageSize: 5, totalCount: 1, totalPages: 1, items: [] });
      if (url.includes('/merchant/products')) return jsonRes({ page: 1, pageSize: 5, totalCount: 1, totalPages: 1, items: [] });
      if (url.includes('/merchant/categories')) return jsonRes([]);
      if (url.includes('/merchant/delivery-zones')) return jsonRes([]);
      if (url.includes('/merchant/customers/count')) return jsonRes({ registeredCustomers: 1 });
      throw new Error(`Unexpected URL: ${url}`);
    });

    vi.stubGlobal('fetch', fetchMock);

    const { container } = render(
      <AppPreferencesContext.Provider value={enPrefs}>
        <MerchantOverviewSection slug="cedar" store={demoStore} onNavigate={() => {}} />
      </AppPreferencesContext.Provider>
    );

    await waitFor(() => expect(screen.getByTestId('overview-period-controls')).toBeInTheDocument());

    // Hero header stays focused: has Refresh button, no date preset group inside hero
    const heroHeader = container.querySelector('[data-slot="merchant-page-header"]')!;
    expect(heroHeader).toBeInTheDocument();
    expect(heroHeader.querySelector('[data-testid="overview-period-controls"]')).toBeNull();

    // Period controls live inside kpi-sales-card, and no chart lives inside kpi-sales-card
    const salesCard = screen.getByTestId('kpi-sales-card');
    expect(salesCard.querySelector('[data-testid="overview-period-controls"]')).toBeInTheDocument();
    expect(salesCard.querySelector('[role="listbox"]')).toBeNull();

    // Compact sales snapshot shows previous value and absolute diff when baseline is valid
    expect(salesCard.textContent).toContain('150.000');
    expect(salesCard.textContent).toContain('100.000');
    expect(salesCard.textContent).toContain('+50.000');

    // Exactly one main daily/time-series chart remains on the page
    expect(container.querySelectorAll('[aria-label="Daily sales column chart"]')).toHaveLength(1);

    // Custom date pickers are hidden until Custom is selected
    expect(screen.queryByLabelText('From date')).not.toBeInTheDocument();
    fireEvent.click(screen.getByRole('button', { name: 'Custom' }));
    expect(screen.getByLabelText('From date')).toBeInTheDocument();
    expect(screen.getByLabelText('To date')).toBeInTheDocument();

    // Selecting a preset updates the summary API query
    fireEvent.click(screen.getByRole('button', { name: '7 Days' }));
    await waitFor(() =>
      expect(
        fetchMock.mock.calls.some(([u]) => String(u).includes('/merchant/overview/summary') && String(u).includes('preset=last7'))
      ).toBe(true)
    );

    // Switching to No Comparison updates the summary API query
    fireEvent.click(screen.getByRole('button', { name: 'No Comparison' }));
    await waitFor(() =>
      expect(
        fetchMock.mock.calls.some(([u]) => String(u).includes('/merchant/overview/summary') && String(u).includes('compare=none'))
      ).toBe(true)
    );
  });

  it('prevents stale period data and keeps Counter, Prev, Diff, and Percentage synchronized on rapid switching', async () => {
    let resolveLast7!: (res: Response) => void;
    const summary30 = makeSummary({
      salesKpis: {
        confirmedProductSales: 2165,
        previousConfirmedProductSales: 0,
        confirmedProductSalesTrendPercent: null,
        hasProductSalesBaseline: false,
        confirmedOrders: 10,
        previousConfirmedOrders: 0,
        confirmedOrdersTrendPercent: null,
        hasOrdersBaseline: false,
        averageOrderValue: 216.5,
        previousAverageOrderValue: 0,
        averageOrderValueTrendPercent: null,
        hasAovBaseline: false,
        unitsInConfirmedOrders: 15,
        previousUnitsInConfirmedOrders: 0,
        unitsTrendPercent: null,
        hasUnitsBaseline: false,
        currencyMinorUnit: 3,
      },
      periodMetadata: {
        preset: 'last30',
        fromDate: '2026-11-18',
        toDate: '2026-12-17',
        totalDays: 30,
        startUtc: '2026-11-17T21:00:00Z',
        endUtcExclusive: '2026-12-17T21:00:00Z',
        compareMode: 'previous_period',
        previousFromDate: '2026-10-19',
        previousToDate: '2026-11-17',
        chartInterval: 'daily',
      },
    });
    const summary7 = makeSummary({
      salesKpis: {
        confirmedProductSales: 2007,
        previousConfirmedProductSales: 158,
        confirmedProductSalesTrendPercent: 1170.3,
        hasProductSalesBaseline: true,
        confirmedOrders: 8,
        previousConfirmedOrders: 2,
        confirmedOrdersTrendPercent: 300,
        hasOrdersBaseline: true,
        averageOrderValue: 250.875,
        previousAverageOrderValue: 79,
        averageOrderValueTrendPercent: 217.6,
        hasAovBaseline: true,
        unitsInConfirmedOrders: 12,
        previousUnitsInConfirmedOrders: 3,
        unitsTrendPercent: 300,
        hasUnitsBaseline: true,
        currencyMinorUnit: 3,
      },
      periodMetadata: {
        preset: 'last7',
        fromDate: '2026-12-11',
        toDate: '2026-12-17',
        totalDays: 7,
        startUtc: '2026-12-10T21:00:00Z',
        endUtcExclusive: '2026-12-17T21:00:00Z',
        compareMode: 'previous_period',
        previousFromDate: '2026-12-04',
        previousToDate: '2026-12-10',
        chartInterval: 'daily',
      },
    });

    vi.stubGlobal(
      'fetch',
      vi.fn((input: RequestInfo | URL) => {
        const url = String(input);
        if (url.includes('/merchant/overview/summary') && url.includes('preset=last7')) {
          return new Promise<Response>(resolve => {
            resolveLast7 = resolve;
          });
        }
        if (url.includes('/merchant/overview/summary')) return Promise.resolve(jsonRes(summary30));
        if (url.includes('/merchant/orders')) return Promise.resolve(jsonRes({ page: 1, pageSize: 5, totalCount: 1, totalPages: 1, items: [] }));
        if (url.includes('/merchant/products')) return Promise.resolve(jsonRes({ page: 1, pageSize: 5, totalCount: 1, totalPages: 1, items: [] }));
        if (url.includes('/merchant/categories')) return Promise.resolve(jsonRes([]));
        if (url.includes('/merchant/delivery-zones')) return Promise.resolve(jsonRes([]));
        if (url.includes('/merchant/customers/count')) return Promise.resolve(jsonRes({ registeredCustomers: 1 }));
        throw new Error(`Unexpected URL: ${url}`);
      })
    );

    render(
      <AppPreferencesContext.Provider value={enPrefs}>
        <MerchantOverviewSection slug="cedar" store={demoStore} onNavigate={() => {}} />
      </AppPreferencesContext.Provider>
    );

    await waitFor(() => expect(screen.getByTestId('kpi-sales-card').textContent).toContain('2,165.000'));

    // Switch to 7 Days: stale 30-day value must NOT remain visible while 7-day request is in flight
    fireEvent.click(screen.getByRole('button', { name: '7 Days' }));
    await waitFor(() => expect(screen.getByTestId('kpi-sales-card').textContent).not.toContain('2,165.000'));

    // Resolve 7-day response: Counter, Prev, Diff, and Percentage must all agree (158 + 1849 = 2007)
    resolveLast7(jsonRes(summary7));
    await waitFor(() => expect(screen.getByTestId('kpi-sales-card').textContent).toContain('2,007.000'));
    const cardText = screen.getByTestId('kpi-sales-card').textContent ?? '';
    expect(cardText).toContain('158.000');
    expect(cardText).toContain('+1,849.000');
    expect(cardText).toContain('+1170.3%');
  });
});
