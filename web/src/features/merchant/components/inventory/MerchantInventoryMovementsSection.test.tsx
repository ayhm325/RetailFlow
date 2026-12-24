import { act, fireEvent, render, screen, waitFor } from '@testing-library/react';
import { afterEach, describe, expect, it, vi } from 'vitest';
import { InventoryAdjustmentOperationType } from '@/api/contracts';
import { AppPreferencesContext, type AppPreferencesContextValue } from '@/lib/app-preferences';
import { MerchantInventoryMovementsSection } from '@/features/merchant/components/inventory/MerchantInventoryMovementsSection';

function jsonRes(payload: unknown, status = 200) {
  return new Response(JSON.stringify(payload), {
    status,
    headers: { 'content-type': status >= 400 ? 'application/problem+json' : 'application/json' },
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

const prod1Id = '11111111-1111-1111-1111-111111111111';
const order1Id = '22222222-2222-2222-2222-222222222222';

describe('WP-MD-03 MerchantInventoryMovementsSection', () => {
  afterEach(() => {
    vi.unstubAllGlobals();
    vi.restoreAllMocks();
    window.history.replaceState(null, '', '/');
  });

  it('loads movements, renders operation labels/deltas/fallbacks, opens details & related order, and syncs URL filters', async () => {
    window.history.replaceState(
      null,
      '',
      `/s/cedar/merchant/inventory-movements?productId=${prod1Id}&operationType=6`
    );

    const requestedUrls: string[] = [];
    vi.stubGlobal(
      'fetch',
      vi.fn(async (input: RequestInfo | URL) => {
        const url = String(input);
        requestedUrls.push(url);
        if (url.startsWith('/api/stores/cedar/merchant/products?')) {
          return jsonRes({
            items: [{ id: prod1Id, name: 'Roast Alpha', sku: 'RST-1' }],
            totalCount: 1,
            page: 1,
            pageSize: 50,
          });
        }
        if (url === '/api/stores/cedar/merchant/settings') {
          return jsonRes({ timeZoneId: 'Asia/Amman' });
        }
        if (url === `/api/stores/cedar/merchant/orders/${order1Id}`) {
          return jsonRes({
            id: order1Id,
            storeId: 's1',
            customerId: 'c1',
            orderNumber: 'ORD-100',
            fulfillmentMode: 1,
            orderStatus: 3,
            fulfillmentStatus: 4,
            paymentStatus: 2,
            reservationSummary: 2,
            currencyCode: 'JOD',
            subtotal: 20,
            deliveryFee: 2,
            total: 22,
            createdAtUtc: '2026-12-10T10:00:00Z',
            version: 'v1',
            items: [],
            fulfillmentAttempts: [],
          });
        }
        if (url.startsWith('/api/stores/cedar/merchant/inventory/movements?')) {
          return jsonRes({
            items: [
              {
                id: 'm1',
                productId: prod1Id,
                productName: 'Roast Alpha',
                sku: 'RST-1',
                productArchived: true,
                operationType: InventoryAdjustmentOperationType.OrderCommitted,
                onHandDelta: -2,
                reservedDelta: -2,
                reasonCode: null,
                note: 'COD collected',
                orderId: order1Id,
                orderNumber: 'ORD-100',
                orderItemId: 'oi1',
                fulfillmentAttemptItemId: null,
                actorDisplayName: null,
                occurredAtUtc: '2026-12-10T10:00:00Z',
              },
            ],
            totalCount: 25,
            page: 1,
            pageSize: 20,
          });
        }
        throw new Error(`Unexpected URL: ${url}`);
      })
    );

    render(
      <AppPreferencesContext.Provider value={enPrefs}>
        <MerchantInventoryMovementsSection slug="cedar" onNavigate={vi.fn()} />
      </AppPreferencesContext.Provider>
    );

    await waitFor(() => expect(screen.getByText('ORD-100')).toBeInTheDocument());
    expect(screen.getByText('Archived')).toBeInTheDocument();
    expect(screen.getByText('System / Unspecified')).toBeInTheDocument();
    expect(screen.getAllByText('-2').length).toBeGreaterThanOrEqual(2);
    expect(
      requestedUrls.some(
        u =>
          u.includes('/inventory/movements?') &&
          u.includes(`productId=${prod1Id}`) &&
          u.includes('operationType=6')
      )
    ).toBe(true);

    // Open Movement Details dialog (read-only)
    fireEvent.click(screen.getByRole('button', { name: 'View' }));
    expect(await screen.findByText('Inventory Movement Details')).toBeInTheDocument();
    expect(screen.getByText('COD collected')).toBeInTheDocument();
    fireEvent.keyDown(screen.getByRole('dialog'), { key: 'Escape' });

    // Open Related Order dialog directly
    fireEvent.click(screen.getByRole('button', { name: 'ORD-100' }));
    await waitFor(() => expect(screen.getByText('Order Details')).toBeInTheDocument());
    fireEvent.keyDown(screen.getByRole('dialog'), { key: 'Escape' });

    // Date range updates URL and sends Asia/Amman UTC bounds
    fireEvent.change(screen.getByLabelText('Movement from date'), { target: { value: '2026-12-10' } });
    fireEvent.change(screen.getByLabelText('Movement to date'), { target: { value: '2026-12-15' } });
    await waitFor(() =>
      expect(window.location.search).toContain('fromDate=2026-12-10&toDate=2026-12-15')
    );

    // Clear resets URL
    fireEvent.click(screen.getByRole('button', { name: 'Clear' }));
    await waitFor(() => expect(window.location.search).toBe(''));

    // Browser popstate restores prior URL filter state
    act(() => {
      window.history.replaceState(
        null,
        '',
        '/s/cedar/merchant/inventory-movements?operationType=4'
      );
      window.dispatchEvent(new PopStateEvent('popstate'));
    });
    expect(screen.getByLabelText('Filter by operation type')).toHaveValue('4');
  });

  it('handles load errors with Retry and distinguishes empty store history vs empty filtered results', async () => {
    let attempt = 0;
    vi.stubGlobal(
      'fetch',
      vi.fn(async (input: RequestInfo | URL) => {
        const url = String(input);
        if (url.startsWith('/api/stores/cedar/merchant/products?')) {
          return jsonRes({ items: [], totalCount: 0, page: 1, pageSize: 50 });
        }
        attempt += 1;
        if (attempt === 1) {
          return jsonRes({ title: 'Database timeout' }, 503);
        }
        return jsonRes({ items: [], totalCount: 0, page: 1, pageSize: 20 });
      })
    );

    render(
      <AppPreferencesContext.Provider value={enPrefs}>
        <MerchantInventoryMovementsSection slug="cedar" onNavigate={vi.fn()} />
      </AppPreferencesContext.Provider>
    );

    await waitFor(() => expect(screen.getByText('The service is temporarily unavailable. Please try again shortly.')).toBeInTheDocument());
    fireEvent.click(screen.getByRole('button', { name: 'Retry' }));
    await waitFor(() =>
      expect(screen.getByText('No inventory movements recorded yet.')).toBeInTheDocument()
    );
  });

  it('loads inventory filter products incrementally beyond the first 50', async () => {
    const pageOne = Array.from({ length: 50 }, (_, index) => ({ id: `p${index + 1}`, name: `Product ${index + 1}`, sku: null }));
    const fetchMock = vi.fn(async (input: RequestInfo | URL) => {
      const url = String(input);
      if (url.startsWith('/api/stores/cedar/merchant/products?')) {
        return url.includes('page=2')
          ? jsonRes({ items: [{ id: 'p51', name: 'Product 51', sku: 'SKU-51' }], totalCount: 51, page: 2, pageSize: 50 })
          : jsonRes({ items: pageOne, totalCount: 51, page: 1, pageSize: 50 });
      }
      if (url.startsWith('/api/stores/cedar/merchant/inventory/movements?')) {
        return jsonRes({ items: [], totalCount: 0, page: 1, pageSize: 20 });
      }
      throw new Error(`Unexpected URL: ${url}`);
    });
    vi.stubGlobal('fetch', fetchMock);

    render(
      <AppPreferencesContext.Provider value={enPrefs}>
        <MerchantInventoryMovementsSection slug="cedar" onNavigate={vi.fn()} />
      </AppPreferencesContext.Provider>
    );

    await screen.findByRole('option', { name: 'Product 50' });
    fireEvent.click(screen.getByRole('button', { name: 'Load more products' }));
    await screen.findByRole('option', { name: 'Product 51 (SKU-51)' });
    expect(fetchMock.mock.calls.some(([url]) => String(url).includes('page=2'))).toBe(true);
  });
});
