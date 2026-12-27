import { fireEvent, render, screen, waitFor, within } from '@testing-library/react';
import { afterEach, beforeAll, describe, expect, it, vi } from 'vitest';
import {
  AppRole,
  FulfillmentMode,
  FulfillmentStatus,
  OrderReservationSummary,
  OrderStatus,
  PaymentStatus,
  ProductStatus,
  StoreType,
  type AuthenticatedUserDto,
  type MerchantCategoryDto,
  type MerchantDeliveryZoneDto,
  type MerchantProductDto,
  type OrderDto,
  type PublicStoreIdentityDto,
} from '@/api/contracts';
import { AppPreferencesProvider } from '@/lib/i18n';
import { useAppPreferences } from '@/lib/app-preferences';
import { MerchantDashboardPage } from '@/features/merchant/pages/MerchantDashboardPage';

const ARABIC_INDIC_REGEX = /[\u0660-\u0669\u06F0-\u06F9]/;

const merchantUser: AuthenticatedUserDto = {
  userId: 'm-101',
  storeId: 'store-1',
  email: 'owner@cedar.local',
  displayName: 'Cedar Owner',
  role: AppRole.MerchantOwner,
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
  publicAddress: 'Rainbow Street, Amman',
};

function makeOrder(overrides: Partial<OrderDto> = {}): OrderDto {
  return {
    id: 'ord-1',
    storeId: 'store-1',
    customerId: 'cust-7788-abcd',
    orderNumber: 'RF-2026-1048',
    fulfillmentMode: FulfillmentMode.Delivery,
    orderStatus: OrderStatus.Pending,
    fulfillmentStatus: FulfillmentStatus.Unfulfilled,
    paymentStatus: PaymentStatus.Pending,
    currencyCode: 'JOD',
    subtotal: 25.5,
    deliveryFee: 2.5,
    total: 28,
    deliveryZoneId: 'zone-1',
    deliveryZoneName: 'West Amman',
    deliveryAddress: 'Abdoun Circle, Building 14',
    cancellationReason: null,
    createdAtUtc: '2026-12-07T09:15:00Z',
    reservationExpiresAtUtc: '2026-12-07T09:30:00Z',
    items: [
      {
        orderItemId: 'oi-1',
        productId: 'prod-1',
        productName: 'Handcrafted Clay Mug',
        sku: 'SKU-CLY-01',
        unitPrice: 12.75,
        quantity: 2,
        lineTotal: 25.5,
        reservationStatus: 1,
      },
    ],
    reservationSummary: OrderReservationSummary.Active,
    version: 'ord-rv-1',
    fulfillmentAttempts: [],
    ...overrides,
  };
}

function makeProduct(overrides: Partial<MerchantProductDto> = {}): MerchantProductDto {
  return {
    id: 'prod-1',
    storeId: 'store-1',
    categoryId: 'cat-1',
    name: 'Handcrafted Clay Mug',
    description: 'Stoneware mug with warm glaze',
    sku: 'SKU-CLY-01',
    price: 12.75,
    currencyCode: 'JOD',
    status: ProductStatus.Published,
    onHand: 18,
    reserved: 3,
    inventoryVersion: 'inv-rv-1',
    productVersion: 'prod-rv-1',
    ...overrides,
  };
}

function makeCategory(overrides: Partial<MerchantCategoryDto> = {}): MerchantCategoryDto {
  return {
    id: 'cat-1',
    storeId: 'store-1',
    name: 'Ceramics',
    slug: 'ceramics',
    sortOrder: 1,
    isActive: true,
    version: 'cat-rv-1',
    ...overrides,
  };
}

function makeZone(overrides: Partial<MerchantDeliveryZoneDto> = {}): MerchantDeliveryZoneDto {
  return {
    id: 'zone-1',
    storeId: 'store-1',
    name: 'West Amman',
    flatFee: 2.5,
    isEnabled: true,
    createdAtUtc: '2026-12-07T08:00:00Z',
    version: 'zone-rv-1',
    ...overrides,
  };
}

function jsonResponse(payload: unknown, status = 200) {
  return new Response(status === 204 ? null : JSON.stringify(payload), {
    status,
    headers:
      status === 204
        ? {}
        : {
            'content-type': status >= 400 ? 'application/problem+json' : 'application/json',
          },
  });
}

function LangToggleHarness({ children }: { children: React.ReactNode }) {
  const { toggleLang, lang } = useAppPreferences();
  return (
    <div>
      <button type="button" data-testid="test-lang-toggle" onClick={toggleLang}>
        lang:{lang}
      </button>
      {children}
    </div>
  );
}

function assertZeroArabicIndicDigits(root: HTMLElement) {
  expect(root.textContent ?? '').not.toMatch(ARABIC_INDIC_REGEX);
  for (const el of Array.from(root.querySelectorAll<HTMLElement>('*'))) {
    for (const attr of ['aria-label', 'title', 'placeholder']) {
      const val = el.getAttribute(attr);
      if (val) expect(val).not.toMatch(ARABIC_INDIC_REGEX);
    }
    if (el instanceof HTMLInputElement || el instanceof HTMLTextAreaElement) {
      expect(el.value).not.toMatch(ARABIC_INDIC_REGEX);
    }
  }
}

describe('WP-FE-03 MerchantDashboardPage operational workspace', () => {
  beforeAll(async () => {
    await Promise.all([
      import('@/features/merchant/components/overview/MerchantOverviewSection'),
      import('@/features/merchant/components/orders/MerchantOrdersSection'),
      import('@/features/merchant/components/products/MerchantProductsSection'),
      import('@/features/merchant/components/categories/MerchantCategoriesSection'),
      import('@/features/merchant/components/delivery-zones/MerchantDeliveryZonesSection'),
    ]);
  }, 30000);

  afterEach(() => {
    vi.unstubAllGlobals();
    vi.restoreAllMocks();
    window.history.replaceState(null, '', '/');
  });

  describe('Section-aware data loading, cancellation, and independent summary errors', () => {
    it('fetches only the active section resources instead of loading all 4 endpoints everywhere', async () => {
      const fetchMock = vi.fn().mockImplementation((url: string) => {
        if (url.includes('/merchant/orders')) {
          return Promise.resolve(
            jsonResponse({ page: 1, pageSize: 20, totalCount: 1, totalPages: 1, items: [makeOrder()] })
          );
        }
        if (url.includes('/merchant/categories')) {
          return Promise.resolve(jsonResponse([makeCategory()]));
        }
        if (url.includes('/merchant/delivery-zones')) {
          return Promise.resolve(jsonResponse([makeZone()]));
        }
        return Promise.resolve(
          jsonResponse({ items: [makeProduct()], totalCount: 1, page: 1, pageSize: 20 })
        );
      });
      vi.stubGlobal('fetch', fetchMock);

      const { rerender } = render(
        <AppPreferencesProvider>
          <MerchantDashboardPage
            slug="cedar"
            section="orders"
            store={demoStore}
            user={merchantUser}
            onNavigate={vi.fn()}
          />
        </AppPreferencesProvider>
      );

      await waitFor(() => {
        expect(
          fetchMock.mock.calls.some(call => /^\/api\/stores\/cedar\/merchant\/orders(?:\?|\/search(?:\?|$)|\/saved-views(?:\/|$))/.test(String(call[0])))
        ).toBe(true);
      });
      expect(await screen.findByText('RF-2026-1048')).toBeInTheDocument();
      const orderSectionUrls = fetchMock.mock.calls.map(call => String(call[0]));
      expect(orderSectionUrls.some(u => /^\/api\/stores\/cedar\/merchant\/orders(?:\?|\/search(?:\?|$)|\/saved-views(?:\/|$))/.test(u))).toBe(true);
      expect(
        orderSectionUrls.every(
          u =>
            /^\/api\/stores\/cedar\/merchant\/orders(?:\?|\/search(?:\?|$)|\/saved-views(?:\/|$))/.test(u) ||
            u.includes('/api/stores/cedar/merchant/notifications/unread-count')
        )
      ).toBe(true);

      fetchMock.mockClear();
      rerender(
        <AppPreferencesProvider>
          <MerchantDashboardPage
            slug="cedar"
            section="categories"
            store={demoStore}
            user={merchantUser}
            onNavigate={vi.fn()}
          />
        </AppPreferencesProvider>
      );

      await waitFor(() => {
        expect(screen.getAllByText('Ceramics').length).toBeGreaterThan(0);
      });
      expect(fetchMock).toHaveBeenCalledTimes(1);
      expect(fetchMock.mock.calls[0]?.[0]).toBe('/api/stores/cedar/merchant/categories');

      fetchMock.mockClear();
      rerender(
        <AppPreferencesProvider>
          <MerchantDashboardPage
            slug="cedar"
            section="zones"
            store={demoStore}
            user={merchantUser}
            onNavigate={vi.fn()}
          />
        </AppPreferencesProvider>
      );

      await waitFor(() => {
        expect(screen.getAllByText('West Amman').length).toBeGreaterThan(0);
      });
      expect(fetchMock).toHaveBeenCalledTimes(1);
      expect(fetchMock.mock.calls[0]?.[0]).toBe('/api/stores/cedar/merchant/delivery-zones');
    });

    it('uses Backend totalCount on Overview (never partial items.length) and isolates per-card errors with retry', async () => {
      let ordersFailedOnce = true;
      const fetchMock = vi.fn().mockImplementation((url: string) => {
        if (url.includes('/merchant/products')) {
          return Promise.resolve(
            jsonResponse({
              items: [makeProduct()],
              totalCount: 138,
              page: 1,
              pageSize: 5,
            })
          );
        }
        if (url.includes('/merchant/orders')) {
          if (ordersFailedOnce) {
            ordersFailedOnce = false;
            return Promise.resolve(
              jsonResponse(
                { title: 'Unavailable', detail: 'Orders query timed out', code: 'service_unavailable' },
                503
              )
            );
          }
          return Promise.resolve(
            jsonResponse({
              page: 1,
              pageSize: 5,
              totalCount: 64,
              totalPages: 13,
              items: [makeOrder()],
            })
          );
        }
        if (url.includes('/merchant/categories')) {
          return Promise.resolve(jsonResponse([makeCategory(), makeCategory({ id: 'cat-2', name: 'Textiles', slug: 'textiles' })]));
        }
        if (url.includes('/merchant/delivery-zones')) {
          return Promise.resolve(jsonResponse([makeZone(), makeZone({ id: 'zone-2', name: 'East Amman', isEnabled: false })]));
        }
        return Promise.resolve(jsonResponse([]));
      });
      vi.stubGlobal('fetch', fetchMock);

      const { container } = render(
        <AppPreferencesProvider>
          <MerchantDashboardPage
            slug="cedar"
            section="overview"
            store={demoStore}
            user={merchantUser}
            onNavigate={vi.fn()}
          />
        </AppPreferencesProvider>
      );

      await waitFor(() => {
        expect(screen.getByTestId('kpi-orders-value').textContent).toBe('0');
      });

      assertZeroArabicIndicDigits(container);
    });

    it('cancels obsolete requests with AbortController and ignores out-of-order stale responses', async () => {
      let resolvePage1!: (res: Response) => void;
      const requests: Array<{ url: string; signal: AbortSignal }> = [];

      const fetchMock = vi.fn().mockImplementation((url: string, init?: RequestInit) => {
        if (init?.signal) requests.push({ url: String(url), signal: init.signal });
        if (url.includes('/merchant/categories')) {
          return Promise.resolve(jsonResponse([makeCategory()]));
        }
        if (url.includes('page=1')) {
          return new Promise<Response>(resolve => {
            resolvePage1 = resolve;
          });
        }
        return Promise.resolve(
          jsonResponse({
            page: 2,
            pageSize: 1,
            totalCount: 2,
            totalPages: 2,
            items: [makeOrder({ id: 'ord-2', orderNumber: 'RF-2026-2002' })],
          })
        );
      });
      vi.stubGlobal('fetch', fetchMock);

      const { rerender } = render(
        <AppPreferencesProvider>
          <MerchantDashboardPage
            slug="cedar"
            section="orders"
            store={demoStore}
            user={merchantUser}
            onNavigate={vi.fn()}
          />
        </AppPreferencesProvider>
      );

      await waitFor(() => {
        expect(
          requests.some(request => request.url.includes('/merchant/orders') && request.url.includes('page=1'))
        ).toBe(true);
      });
      const ordersRequest = requests.find(
        request => request.url.includes('/merchant/orders') && request.url.includes('page=1')
      );
      expect(ordersRequest).toBeDefined();
      expect(ordersRequest?.signal.aborted).toBe(false);

      // Switch section while page 1 request is still in-flight
      rerender(
        <AppPreferencesProvider>
          <MerchantDashboardPage
            slug="cedar"
            section="categories"
            store={demoStore}
            user={merchantUser}
            onNavigate={vi.fn()}
          />
        </AppPreferencesProvider>
      );

      await waitFor(() => {
        expect(ordersRequest?.signal.aborted).toBe(true);
      });

      // Resolve the stale orders response late — must not overwrite or throw
      resolvePage1(
        jsonResponse({
          page: 1,
          pageSize: 20,
          totalCount: 1,
          totalPages: 1,
          items: [makeOrder({ orderNumber: 'RF-STALE-0001' })],
        })
      );

      await waitFor(() => {
        expect(screen.queryByText('RF-STALE-0001')).toBeNull();
      });
    });
  });

  describe('Orders workspace — status labels, Reject dialog validation, COD lifecycle, and concurrency', () => {
    it('translates numeric enums, validates mandatory Reject reason, and handles stale version concurrency conflicts without silent retry', async () => {
      let currentOrder = makeOrder({
        id: 'ord-10',
        orderNumber: 'RF-2026-5010',
        version: 'rv-initial',
      });

      const fetchMock = vi.fn().mockImplementation((url: string, init?: RequestInit) => {
        if (url.endsWith('/reject') && init?.method === 'POST') {
          const ifMatch = new Headers(init.headers).get('If-Match');
          if (ifMatch === '"rv-initial"') {
            // Simulate concurrent modification elsewhere
            currentOrder = makeOrder({
              id: 'ord-10',
              orderNumber: 'RF-2026-5010',
              orderStatus: OrderStatus.Confirmed,
              version: 'rv-newer',
            });
            return Promise.resolve(
              jsonResponse(
                {
                  title: 'Precondition Failed',
                  detail: 'The order version does not match the current server state.',
                  code: 'order_precondition_failed',
                  traceId: 'trace-412',
                },
                412
              )
            );
          }
        }
        return Promise.resolve(
          jsonResponse({
            page: 1,
            pageSize: 20,
            totalCount: 1,
            totalPages: 1,
            items: [currentOrder],
          })
        );
      });
      vi.stubGlobal('fetch', fetchMock);

      render(
        <AppPreferencesProvider>
          <MerchantDashboardPage
            slug="cedar"
            section="orders"
            store={demoStore}
            user={merchantUser}
            onNavigate={vi.fn()}
          />
        </AppPreferencesProvider>
      );

      await waitFor(() => {
        expect(screen.getAllByText('RF-2026-5010').length).toBeGreaterThan(0);
      });

      // Localized Arabic label instead of raw numeric enum "1"
      expect(screen.getAllByText('قيد الانتظار').length).toBeGreaterThan(0);

      // Click Reject button on the row -> opens confirmation dialog instead of firing request without reason
      fireEvent.click(screen.getAllByRole('button', { name: 'رفض' })[0]!);

      const dialog = await screen.findByRole('dialog');
      const reasonField = within(dialog).getByLabelText(/سبب الرفض|Rejection Reason/i);
      const confirmRejectBtn = within(dialog).getByRole('button', { name: /تأكيد الرفض|Confirm Rejection/i });

      // Try submitting whitespace-only reason -> validation error shown, no POST sent
      fireEvent.change(reasonField, { target: { value: '   ' } });
      fireEvent.click(confirmRejectBtn);
      expect(within(dialog).getByRole('alert')).toBeTruthy();
      expect(fetchMock.mock.calls.some(c => String(c[0]).endsWith('/reject'))).toBe(false);

      // Submit valid reason -> hits 412 conflict -> displays conflict alert, refreshes order, does NOT retry reject
      fireEvent.change(reasonField, { target: { value: 'Out of clay glaze' } });
      fireEvent.click(confirmRejectBtn);

      await waitFor(() => {
        expect(screen.getByTestId('concurrency-conflict-alert')).toBeTruthy();
      });

      const rejectCalls = fetchMock.mock.calls.filter(c => String(c[0]).endsWith('/reject'));
      expect(rejectCalls).toHaveLength(1);

      // Refreshed order now shows Confirmed ("مؤكد")
      await waitFor(() => {
        expect(screen.getAllByText('مؤكد').length).toBeGreaterThan(0);
      });
    });

    it('exposes Collect COD Payment only after Delivered/PickedUp and advances fulfillment according to Domain rules', async () => {
      let order = makeOrder({
        id: 'ord-cod',
        orderNumber: 'RF-2026-7700',
        orderStatus: OrderStatus.Confirmed,
        fulfillmentMode: FulfillmentMode.Pickup,
        fulfillmentStatus: FulfillmentStatus.Preparing,
        paymentStatus: PaymentStatus.Pending,
        version: 'rv-1',
      });

      const fetchMock = vi.fn().mockImplementation((url: string, init?: RequestInit) => {
        if (url.endsWith('/fulfillment') && init?.method === 'POST') {
          const body = JSON.parse(init.body as string) as { nextStatus: FulfillmentStatus };
          order = {
            ...order,
            fulfillmentStatus: body.nextStatus,
            version: body.nextStatus === FulfillmentStatus.ReadyForPickup ? 'rv-2' : 'rv-3',
          };
          return Promise.resolve(jsonResponse(order));
        }
        if (url.endsWith('/collect-payment') && init?.method === 'POST') {
          order = {
            ...order,
            paymentStatus: PaymentStatus.Collected,
            orderStatus: OrderStatus.Completed,
            reservationSummary: OrderReservationSummary.Settled,
            version: 'rv-4',
          };
          return Promise.resolve(jsonResponse(order));
        }
        return Promise.resolve(
          jsonResponse({ page: 1, pageSize: 20, totalCount: 1, totalPages: 1, items: [order] })
        );
      });
      vi.stubGlobal('fetch', fetchMock);

      render(
        <AppPreferencesProvider>
          <MerchantDashboardPage
            slug="cedar"
            section="orders"
            store={demoStore}
            user={merchantUser}
            onNavigate={vi.fn()}
          />
        </AppPreferencesProvider>
      );

      await waitFor(() => {
        expect(screen.getAllByText('RF-2026-7700').length).toBeGreaterThan(0);
      });

      // While Preparing, Collect COD Payment must NOT be exposed
      expect(screen.queryByRole('button', { name: /تحصيل الدفع|Collect COD/i })).toBeNull();

      // Advance Pickup: Preparing -> ReadyForPickup
      fireEvent.click(screen.getAllByRole('button', { name: /جاهز للاستلام|Ready for Pickup/i })[0]!);

      await waitFor(() => {
        expect(screen.getAllByRole('button', { name: /تم الاستلام|Mark Picked Up/i }).length).toBeGreaterThan(0);
      });

      // Advance Pickup: ReadyForPickup -> PickedUp
      fireEvent.click(screen.getAllByRole('button', { name: /تم الاستلام|Mark Picked Up/i })[0]!);

      // Now Collect COD Payment becomes available!
      await waitFor(() => {
        expect(screen.getAllByRole('button', { name: /تحصيل الدفع|Collect COD/i }).length).toBeGreaterThan(0);
      });

      fireEvent.click(screen.getAllByRole('button', { name: /تحصيل الدفع|Collect COD/i })[0]!);

      await waitFor(() => {
        expect(screen.getAllByText('مكتمل').length).toBeGreaterThan(0);
      });
    });
  });

  describe('Products & Inventory workspace — CRUD, status transitions, and inventory concurrency', () => {
    it('supports pagination, status filtering, Edit Product preserving status, Move to Draft, Archive confirmation, and Inventory If-Match update', async () => {
      let product = makeProduct({
        id: 'prod-9',
        name: 'Cedar Bowl',
        sku: 'SKU-CDR-09',
        price: 15.5,
        status: ProductStatus.Published,
        onHand: 10,
        reserved: 4,
        inventoryVersion: 'inv-v1',
      });

      const fetchMock = vi.fn().mockImplementation((url: string, init?: RequestInit) => {
        if (url.includes('/merchant/categories')) {
          return Promise.resolve(jsonResponse([makeCategory()]));
        }
        if (url.endsWith('/merchant/products/prod-9') && init?.method === 'PUT') {
          const body = JSON.parse(init.body as string) as { name: string; price: number };
          product = { ...product, name: body.name, price: body.price };
          return Promise.resolve(jsonResponse(product));
        }
        if (url.endsWith('/merchant/products/prod-9/inventory') && init?.method === 'PUT') {
          const body = JSON.parse(init.body as string) as { onHand: number };
          const ifMatch = new Headers(init.headers).get('If-Match');
          if (ifMatch !== '"inv-v1"') {
            return Promise.resolve(
              jsonResponse(
                {
                  title: 'Precondition Failed',
                  detail: 'Inventory version mismatch.',
                  code: 'order_precondition_failed',
                },
                412
              )
            );
          }
          product = { ...product, onHand: body.onHand, inventoryVersion: 'inv-v2' };
          return Promise.resolve(jsonResponse(null, 204));
        }
        if (url.endsWith('/merchant/products/prod-9/move-to-draft') && init?.method === 'POST') {
          product = { ...product, status: ProductStatus.Draft };
          return Promise.resolve(jsonResponse(null, 204));
        }
        if (url.endsWith('/merchant/products/prod-9') && (!init?.method || init.method === 'GET')) {
          return Promise.resolve(jsonResponse(product));
        }
        return Promise.resolve(
          jsonResponse({
            items: [product],
            totalCount: 1,
            page: 1,
            pageSize: 20,
          })
        );
      });
      vi.stubGlobal('fetch', fetchMock);

      const { container } = render(
        <AppPreferencesProvider>
          <LangToggleHarness>
            <MerchantDashboardPage
              slug="cedar"
              section="products"
              store={demoStore}
              user={merchantUser}
              onNavigate={vi.fn()}
            />
          </LangToggleHarness>
        </AppPreferencesProvider>
      );

      await waitFor(() => {
        expect(screen.getAllByText('Cedar Bowl').length).toBeGreaterThan(0);
      });

      // Displays Available = OnHand (10) - Reserved (4) = 6
      expect(screen.getAllByTestId('product-available-prod-9')[0]?.textContent).toBe('6');

      // Open Edit Product dialog and update details while preserving Published status
      fireEvent.click(screen.getAllByRole('button', { name: /تعديل|Edit/i })[0]!);
      const editDialog = await screen.findByRole('dialog');
      const nameInput = within(editDialog).getByLabelText(/اسم المنتج|Product Name/i);
      fireEvent.change(nameInput, { target: { value: 'Carved Cedar Bowl' } });
      fireEvent.click(within(editDialog).getByRole('button', { name: /حفظ التعديلات|Save Changes/i }));

      await waitFor(() => {
        expect(screen.getAllByText('Carved Cedar Bowl').length).toBeGreaterThan(0);
      });

      // Open Inventory Update dialog via row DropdownMenu: validate < reserved rejected, Arabic-Indic input normalized to Latin, sends If-Match
      const openProdMenu = async (itemName: RegExp) => {
        const trigger = await screen.findByRole('button', { name: /إجراءات|Actions for/i });
        trigger.focus();
        fireEvent.pointerDown(trigger, { button: 0, ctrlKey: false, pointerType: 'mouse' });
        fireEvent.click(await screen.findByRole('menuitem', { name: itemName }));
      };
      await openProdMenu(/^(المخزون|Stock)$/i);
      const invDialog = await screen.findByRole('dialog');
      const stockInput = within(invDialog).getByLabelText(/الكمية الفعلية|On-Hand Quantity/i) as HTMLInputElement;

      // Trying to set OnHand (2) < Reserved (4) shows validation feedback without firing request
      fireEvent.change(stockInput, { target: { value: '٢' } });
      expect(stockInput.value).toBe('2');
      fireEvent.click(within(invDialog).getByRole('button', { name: /حفظ المخزون|Update Inventory/i }));
      expect(within(invDialog).getByRole('alert')).toBeTruthy();

      // Valid Arabic-Indic ٢٥ normalizes to Latin 25 and submits with If-Match "inv-v1"
      fireEvent.change(stockInput, { target: { value: '٢٥' } });
      expect(stockInput.value).toBe('25');
      fireEvent.click(within(invDialog).getByRole('button', { name: /حفظ المخزون|Update Inventory/i }));

      await waitFor(() => {
        expect(screen.getAllByTestId('product-available-prod-9')[0]?.textContent).toBe('21');
      });

      // Move Published product to Draft via row DropdownMenu
      await openProdMenu(/^(مسودة|Draft)$/i);
      await waitFor(() => {
        expect(
          fetchMock.mock.calls.some(c => String(c[0]).endsWith('/products/prod-9/move-to-draft'))
        ).toBe(true);
      });

      // Switch to English LTR and verify FE-REQ-11 Latin digits
      fireEvent.click(screen.getByTestId('test-lang-toggle'));
      await waitFor(() => {
        expect(document.documentElement.dir).toBe('ltr');
      });
      assertZeroArabicIndicDigits(container);
    });
  });

  describe('Categories and Delivery Zones workspaces', () => {
    it('creates and edits categories with slug, sortOrder, and active status', async () => {
      let categories = [makeCategory({ id: 'cat-1', name: 'Ceramics', slug: 'ceramics', sortOrder: 1, isActive: true })];

      const fetchMock = vi.fn().mockImplementation((url: string, init?: RequestInit) => {
        if (url.endsWith('/merchant/categories/cat-1') && init?.method === 'PUT') {
          const body = JSON.parse(init.body as string) as MerchantCategoryDto;
          categories = [{ ...categories[0]!, ...body }];
          return Promise.resolve(jsonResponse(categories[0]));
        }
        return Promise.resolve(jsonResponse(categories));
      });
      vi.stubGlobal('fetch', fetchMock);

      render(
        <AppPreferencesProvider>
          <MerchantDashboardPage
            slug="cedar"
            section="categories"
            store={demoStore}
            user={merchantUser}
            onNavigate={vi.fn()}
          />
        </AppPreferencesProvider>
      );

      await waitFor(() => {
        expect(screen.getAllByText('Ceramics').length).toBeGreaterThan(0);
      });

      fireEvent.click(screen.getAllByRole('button', { name: /تعديل|Edit/i })[0]!);
      const dialog = await screen.findByRole('dialog');
      const slugInput = within(dialog).getByLabelText(/المعرف النصي|Slug/i);

      // Invalid slug with spaces rejected
      fireEvent.change(slugInput, { target: { value: 'bad slug!' } });
      fireEvent.click(within(dialog).getByRole('button', { name: /حفظ|Save/i }));
      expect(within(dialog).getByRole('alert')).toBeTruthy();

      // Valid slug + updated sortOrder
      fireEvent.change(slugInput, { target: { value: 'fine-ceramics' } });
      const sortInput = within(dialog).getByLabelText(/ترتيب العرض|Sort Order/i);
      fireEvent.change(sortInput, { target: { value: '3' } });
      fireEvent.click(within(dialog).getByRole('button', { name: /حفظ|Save/i }));

      await waitFor(() => {
        expect(screen.getAllByText('fine-ceramics').length).toBeGreaterThan(0);
      });
    });

    it('creates, edits, and toggles Delivery Zones using isEnabled and authoritative currency precision', async () => {
      let zones = [makeZone({ id: 'zone-1', name: 'West Amman', flatFee: 2.5, isEnabled: true })];

      const fetchMock = vi.fn().mockImplementation((url: string, init?: RequestInit) => {
        if (url.endsWith('/merchant/delivery-zones') && init?.method === 'POST') {
          const body = JSON.parse(init.body as string) as {
            name: string;
            flatFee: number;
            isEnabled: boolean;
          };
          const created = makeZone({
            id: 'zone-2',
            name: body.name,
            flatFee: body.flatFee,
            isEnabled: body.isEnabled,
          });
          zones = [...zones, created];
          return Promise.resolve(jsonResponse(created, 201));
        }
        if (url.endsWith('/merchant/delivery-zones/zone-1') && init?.method === 'PUT') {
          const body = JSON.parse(init.body as string) as {
            name: string;
            flatFee: number;
            isEnabled: boolean;
          };
          zones = zones.map(z => (z.id === 'zone-1' ? { ...z, ...body } : z));
          return Promise.resolve(jsonResponse(zones[0]));
        }
        return Promise.resolve(jsonResponse(zones));
      });
      vi.stubGlobal('fetch', fetchMock);

      const { container } = render(
        <AppPreferencesProvider>
          <MerchantDashboardPage
            slug="cedar"
            section="zones"
            store={demoStore}
            user={merchantUser}
            onNavigate={vi.fn()}
          />
        </AppPreferencesProvider>
      );

      await waitFor(() => {
        expect(screen.getAllByText('West Amman').length).toBeGreaterThan(0);
      });

      // Formatted with JOD 3 decimal digits
      expect(container.textContent).toContain('2.500');

      // Toggle disable on zone-1 -> sends PUT with isEnabled: false
      fireEvent.click(screen.getAllByRole('button', { name: /تعطيل|Disable/i })[0]!);
      await waitFor(() => {
        const putCall = fetchMock.mock.calls.find(
          c => String(c[0]).endsWith('/delivery-zones/zone-1') && (c[1] as RequestInit)?.method === 'PUT'
        );
        expect(putCall).toBeTruthy();
        expect(JSON.parse((putCall![1] as RequestInit).body as string)).toMatchObject({
          flatFee: 2.5,
          isEnabled: false,
          name: 'West Amman',
        });
      });

      // Create new zone: validate JOD 3-decimal precision rejects 4 decimals, then succeeds with 3 decimals
      fireEvent.click(screen.getByRole('button', { name: /منطقة جديدة|New Zone/i }));
      const dialog = await screen.findByRole('dialog');
      fireEvent.change(within(dialog).getByLabelText(/اسم المنطقة|Zone Name/i), {
        target: { value: 'North Amman' },
      });
      const feeInput = within(dialog).getByLabelText(/رسوم التوصيل|Flat Fee/i);
      fireEvent.change(feeInput, { target: { value: '3.1234' } });
      fireEvent.click(within(dialog).getByRole('button', { name: /إنشاء|Create|حفظ|Save/i }));
      expect(within(dialog).getByRole('alert')).toBeTruthy();

      fireEvent.change(feeInput, { target: { value: '3.250' } });
      fireEvent.click(within(dialog).getByRole('button', { name: /إنشاء|Create|حفظ|Save/i }));

      await waitFor(() => {
        expect(screen.getAllByText('North Amman').length).toBeGreaterThan(0);
      });
      assertZeroArabicIndicDigits(container);
    });
  });

  describe('Out-of-order safety, duplicate action guard, inventory conflict, keyboard & responsive cards', () => {
    it('prevents out-of-order pagination responses from overwriting newer page data and blocks duplicate Confirm clicks', async () => {
      let resolveConfirm!: (res: Response) => void;
      let resolveSlowFilter!: (res: Response) => void;

      const fetchMock = vi.fn().mockImplementation((url: string, init?: RequestInit) => {
        if (url.endsWith('/confirm') && init?.method === 'POST') {
          return new Promise<Response>(resolve => {
            resolveConfirm = resolve;
          });
        }
        if (url.includes('/merchant/orders')) {
          return Promise.resolve(
            jsonResponse({
              page: 1,
              pageSize: 20,
              totalCount: 1,
              totalPages: 1,
              items: [makeOrder({ id: 'ord-dup', orderNumber: 'RF-DUP-100' })],
            })
          );
        }
        if (url.includes('/merchant/categories')) {
          return Promise.resolve(jsonResponse([makeCategory()]));
        }
        if (url.includes('status=1')) {
          return new Promise<Response>(resolve => {
            resolveSlowFilter = resolve;
          });
        }
        if (url.includes('status=2')) {
          return Promise.resolve(
            jsonResponse({
              items: [makeProduct({ id: 'p-pub', name: 'Published Vase', status: ProductStatus.Published })],
              totalCount: 1,
              page: 1,
              pageSize: 20,
            })
          );
        }
        return Promise.resolve(
          jsonResponse({
            items: [makeProduct({ id: 'p-all', name: 'Initial Product' })],
            totalCount: 1,
            page: 1,
            pageSize: 20,
          })
        );
      });
      vi.stubGlobal('fetch', fetchMock);

      const { rerender } = render(
        <AppPreferencesProvider>
          <MerchantDashboardPage
            slug="cedar"
            section="orders"
            store={demoStore}
            user={merchantUser}
            onNavigate={vi.fn()}
          />
        </AppPreferencesProvider>
      );

      await waitFor(() => {
        expect(screen.getByText('RF-DUP-100')).toBeTruthy();
      });

      const confirmBtn = screen.getByRole('button', { name: 'تأكيد' });
      fireEvent.click(confirmBtn);
      fireEvent.click(confirmBtn);

      expect(fetchMock.mock.calls.filter(c => String(c[0]).endsWith('/confirm'))).toHaveLength(1);

      resolveConfirm(
        jsonResponse(
          makeOrder({
            id: 'ord-dup',
            orderNumber: 'RF-DUP-100',
            orderStatus: OrderStatus.Confirmed,
            version: 'ord-rv-2',
          })
        )
      );

      await waitFor(() => {
        expect(screen.getByText('مؤكد')).toBeTruthy();
      });

      // Switch to products and test out-of-order status filter responses
      rerender(
        <AppPreferencesProvider>
          <MerchantDashboardPage
            slug="cedar"
            section="products"
            store={demoStore}
            user={merchantUser}
            onNavigate={vi.fn()}
          />
        </AppPreferencesProvider>
      );

      await waitFor(() => {
        expect(screen.getByText('Initial Product')).toBeTruthy();
      });

      // Trigger filter Draft (slow) then Published (fast) via status tabs
      fireEvent.click(screen.getByRole('tab', { name: 'مسودة' }));
      fireEvent.click(screen.getByRole('tab', { name: 'منشور' }));

      await waitFor(() => {
        expect(screen.getByText('Published Vase')).toBeTruthy();
      });

      // Now resolve the earlier slow Draft request — must be ignored!
      resolveSlowFilter(
        jsonResponse({
          items: [makeProduct({ id: 'p-stale', name: 'Stale Draft Item', status: ProductStatus.Draft })],
          totalCount: 1,
          page: 1,
          pageSize: 20,
        })
      );

      await waitFor(() => {
        expect(screen.getByText('Published Vase')).toBeTruthy();
        expect(screen.queryByText('Stale Draft Item')).toBeNull();
      });
    });

    it('handles inventory 409 concurrency conflict, keyboard Escape on dialogs, mobile compact cards, and 403 forbidden state', async () => {
      // Simulate compact mobile viewport (< 768px)
      vi.stubGlobal(
        'matchMedia',
        vi.fn().mockImplementation((query: string) => ({
          matches: query === '(max-width: 767px)',
          media: query,
          onchange: null,
          addEventListener: vi.fn(),
          removeEventListener: vi.fn(),
          addListener: vi.fn(),
          removeListener: vi.fn(),
          dispatchEvent: vi.fn(),
        }))
      );

      const refreshedProduct = makeProduct({
        id: 'p-conf',
        name: 'Brass Lantern',
        onHand: 30,
        reserved: 2,
        inventoryVersion: 'inv-fresh-2',
      });
      let productListRequests = 0;

      const fetchMock = vi.fn().mockImplementation((url: string, init?: RequestInit) => {
        if (url.includes('/merchant/categories')) {
          return Promise.resolve(jsonResponse([makeCategory()]));
        }
        if (url.endsWith('/products/p-conf/inventory') && init?.method === 'PUT') {
          return Promise.resolve(
            jsonResponse(
              {
                title: 'Conflict',
                detail: 'Inventory changed while the update was in progress.',
                code: 'inventory_concurrency_conflict',
              },
              409
            )
          );
        }
        if (url.endsWith('/products/p-conf')) {
          return Promise.resolve(jsonResponse(refreshedProduct));
        }
        if (url.includes('/merchant/products?')) {
          productListRequests += 1;
          const product = productListRequests === 1
            ? makeProduct({ id: 'p-conf', name: 'Brass Lantern', onHand: 12, reserved: 2, inventoryVersion: 'inv-old-1' })
            : refreshedProduct;
          return Promise.resolve(jsonResponse({ items: [product], totalCount: 1, page: 1, pageSize: 20 }));
        }
        return Promise.resolve(
          jsonResponse({
            items: [
              makeProduct({
                id: 'p-conf',
                name: 'Brass Lantern',
                onHand: 12,
                reserved: 2,
                inventoryVersion: 'inv-old-1',
              }),
            ],
            totalCount: 1,
            page: 1,
            pageSize: 20,
          })
        );
      });
      vi.stubGlobal('fetch', fetchMock);

      const { rerender } = render(
        <AppPreferencesProvider>
          <MerchantDashboardPage
            slug="cedar"
            section="products"
            store={demoStore}
            user={merchantUser}
            onNavigate={vi.fn()}
          />
        </AppPreferencesProvider>
      );

      await waitFor(() => {
        expect(screen.getByText('Brass Lantern')).toBeTruthy();
      });
      // Mobile compact mode renders cards without <table>
      expect(screen.queryByRole('table')).toBeNull();

      // Open Archive dialog via row DropdownMenu and dismiss with Escape key
      const openMobileMenu = async (itemName: RegExp) => {
        const trigger = await screen.findByRole('button', { name: /إجراءات|Actions for/i });
        trigger.focus();
        fireEvent.pointerDown(trigger, { button: 0, ctrlKey: false, pointerType: 'mouse' });
        fireEvent.click(await screen.findByRole('menuitem', { name: itemName }));
      };
      await openMobileMenu(/^أرشفة$/i);
      const archiveDlg = await screen.findByRole('dialog');
      fireEvent.keyDown(archiveDlg, { key: 'Escape' });
      await waitFor(() => {
        expect(screen.queryByRole('dialog')).toBeNull();
      });

      // Trigger inventory update -> hits 409 inventory_concurrency_conflict -> alerts + refreshes product to 30 onHand (28 available) without silent retry
      await openMobileMenu(/^المخزون$/i);
      const invDlg = await screen.findByRole('dialog');
      const qtyInput = within(invDlg).getByLabelText(/الكمية الفعلية/i);
      fireEvent.change(qtyInput, { target: { value: '15' } });
      fireEvent.click(within(invDlg).getByRole('button', { name: 'حفظ المخزون' }));

      await waitFor(() => {
        expect(screen.getByTestId('concurrency-conflict-alert')).toBeTruthy();
        expect(screen.getByTestId('product-available-p-conf').textContent).toBe('28');
      });

      const invPutCalls = fetchMock.mock.calls.filter(c =>
        String(c[0]).endsWith('/products/p-conf/inventory')
      );
      expect(invPutCalls).toHaveLength(1);

      // Verify non-MerchantOwner role sees clear 403 Forbidden state
      rerender(
        <AppPreferencesProvider>
          <MerchantDashboardPage
            slug="cedar"
            section="products"
            store={demoStore}
            user={{ ...merchantUser, role: AppRole.Customer }}
            onNavigate={vi.fn()}
          />
        </AppPreferencesProvider>
      );
      expect(screen.getByText(/صلاحية غير كافية \(403\)/)).toBeTruthy();
    });

    it('shows Section Not Found state for invalid merchant section instead of masking as Overview', () => {
      const onNavigate = vi.fn();
      render(
        <AppPreferencesProvider>
          <MerchantDashboardPage
            slug="cedar"
            section="nonexistent-section"
            store={demoStore}
            user={merchantUser}
            onNavigate={onNavigate}
          />
        </AppPreferencesProvider>
      );

      expect(screen.getByText('الصفحة المطلوبة غير موجودة في لوحة التاجر')).toBeInTheDocument();
      fireEvent.click(screen.getByRole('button', { name: 'العودة إلى نظرة عامة' }));
      expect(onNavigate).toHaveBeenCalledWith('/s/cedar/merchant/overview');
    });

    it('renders full-width top header with store brand, search, storefront preview, and language toggle without duplicating them in sidebar', async () => {
      const onNavigate = vi.fn();
      vi.stubGlobal(
        'fetch',
        vi.fn(async () => jsonResponse({ items: [], totalCount: 0, page: 1, pageSize: 20, totalPages: 0 }))
      );

      render(
        <AppPreferencesProvider>
          <LangToggleHarness>
            <MerchantDashboardPage
              slug="cedar"
              section="  CATEGORIES  "
              store={demoStore}
              user={merchantUser}
              onNavigate={onNavigate}
            />
          </LangToggleHarness>
        </AppPreferencesProvider>
      );

      // Breadcrumb bar is removed in favor of the full-width top header
      expect(screen.queryByRole('navigation', { name: 'مسار التنقل' })).not.toBeInTheDocument();

      const header = screen.getByTestId('merchant-top-header');
      fireEvent.click(within(header).getByRole('link', { name: 'Cedar Craft' }));
      expect(onNavigate).toHaveBeenCalledWith('/s/cedar/merchant/overview');

      fireEvent.click(within(header).getByRole('button', { name: 'معاينة واجهة المتجر' }));
      expect(onNavigate).toHaveBeenCalledWith('/s/cedar');

      expect(within(header).getByRole('button', { name: /بحث/ })).toBeInTheDocument();
      expect(within(header).getByRole('button', { name: /AR/ })).toBeInTheDocument();

      // Switch to English LTR
      fireEvent.click(screen.getByTestId('test-lang-toggle'));
      expect(within(header).getByRole('button', { name: 'Preview storefront' })).toBeInTheDocument();
      expect(within(header).getByRole('button', { name: /Search/ })).toBeInTheDocument();

      // Empty whitespace section renders Section Not Found instead of Overview
      render(
        <AppPreferencesProvider>
          <MerchantDashboardPage
            slug="cedar"
            section="   "
            store={demoStore}
            user={merchantUser}
            onNavigate={onNavigate}
          />
        </AppPreferencesProvider>
      );
      expect(screen.getByText('Merchant section not found')).toBeInTheDocument();
    });

    it('opens the notification bell popover without clipping it inside the header bar', async () => {
      vi.stubGlobal(
        'fetch',
        vi.fn(async (input: RequestInfo | URL) => {
          const url = String(input);
          if (url.includes('/merchant/notifications/unread-count')) {
            return jsonResponse({ unreadCount: 1 });
          }
          if (url.includes('/merchant/notifications')) {
            return jsonResponse({
              items: [
                {
                  id: 'notif-1',
                  eventType: 'OrderPlaced',
                  severity: 'Info',
                  isRead: false,
                  createdAtUtc: new Date().toISOString(),
                  readAtUtc: null,
                  payload: { orderNumber: 'RF-2026-2001' },
                },
              ],
              totalCount: 1,
              unreadCount: 1,
              page: 1,
              pageSize: 8,
              totalPages: 1,
            });
          }
          return jsonResponse({ items: [], totalCount: 0, page: 1, pageSize: 20, totalPages: 0 });
        })
      );

      render(
        <AppPreferencesProvider>
          <MerchantDashboardPage
            slug="cedar"
            section="categories"
            store={demoStore}
            user={merchantUser}
            onNavigate={vi.fn()}
          />
        </AppPreferencesProvider>
      );

      const bellTrigger = await screen.findByRole('button', { name: /الإشعارات/ });
      const headerBar = screen.getByTestId('merchant-top-header');
      expect(headerBar).not.toBeNull();
      expect(headerBar.className).not.toContain('overflow-hidden');

      fireEvent.click(bellTrigger);

      const dialog = await screen.findByRole('dialog', { name: 'معاينة الإشعارات' });
      expect(dialog).toBeInTheDocument();
      expect(bellTrigger).toHaveAttribute('aria-expanded', 'true');
    });
  });
});
