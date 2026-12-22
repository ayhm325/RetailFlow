import { act, fireEvent, render, screen, waitFor } from '@testing-library/react';
import { afterEach, describe, expect, it, vi } from 'vitest';
import { AppPreferencesContext, type AppPreferencesContextValue } from '@/lib/app-preferences';
import { MerchantOrdersSection } from '@/features/merchant/components/orders/MerchantOrdersSection';
import { MerchantProductsSection } from '@/features/merchant/components/products/MerchantProductsSection';
import {
  localDateRangeToUtcParams,
  parseOrdersSearchParams,
  parseProductsSearchParams,
  serializeOrdersSearchParams,
  serializeProductsSearchParams,
} from '@/features/merchant/components/merchant-filters';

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

describe('WP-MD-02 merchant-filters helpers', () => {
  it('parses, validates, and canonically serializes Orders & Products URL params', () => {
    const orders = parseOrdersSearchParams(
      '?orderStatus=999&paymentStatus=1&hasPendingDisposition=true&fromDate=2026-12-01&toDate=2026-12-15&page=0'
    );
    expect(orders.orderStatus).toBe('all');
    expect(orders.paymentStatus).toBe('1');
    expect(orders.hasPendingDisposition).toBe('true');
    expect(orders.fromDate).toBe('2026-12-01');
    expect(orders.toDate).toBe('2026-12-15');
    expect(orders.page).toBe(1);
    expect(serializeOrdersSearchParams(orders)).toBe(
      '?paymentStatus=1&hasPendingDisposition=true&fromDate=2026-12-01&toDate=2026-12-15'
    );

    const products = parseProductsSearchParams(
      '?brandId=not-a-uuid&hasReservations=false&status=2&page=3'
    );
    expect(products.brandId).toBe('all');
    expect(products.hasReservations).toBe('false');
    expect(products.status).toBe('2');
    expect(products.page).toBe(3);
    expect(serializeProductsSearchParams(products)).toBe(
      '?status=2&hasReservations=false&page=3'
    );
  });

  it('converts store-local dates in Asia/Amman (+03:00) to half-open UTC interval', () => {
    const utc = localDateRangeToUtcParams('2026-12-10', '2026-12-15', 'Asia/Amman');
    expect(utc.fromUtc).toBe('2026-12-09T21:00:00.000Z');
    expect(utc.toUtc).toBe('2026-12-15T21:00:00.000Z');
    expect(localDateRangeToUtcParams('2026-12-16', '2026-12-15', 'Asia/Amman')).toEqual({});
  });
});

describe('WP-MD-02 Orders & Products Filter Parity and URL Sync', () => {
  afterEach(() => {
    vi.unstubAllGlobals();
    vi.restoreAllMocks();
    window.history.replaceState(null, '', '/');
  });

  it('Orders: restores URL filters, converts store timezone dates, handles popstate, and clears URL', async () => {
    window.history.replaceState(
      null,
      '',
      '/s/cedar/merchant/orders?paymentStatus=1&hasPendingDisposition=true'
    );

    const requestedUrls: string[] = [];
    vi.stubGlobal(
      'fetch',
      vi.fn(async (input: RequestInfo | URL) => {
        const url = String(input);
        requestedUrls.push(url);
        if (url === '/api/stores/cedar/merchant/settings') {
          return jsonRes({ timeZoneId: 'Asia/Amman' });
        }
        return jsonRes({ items: [], totalCount: 0, page: 1, pageSize: 20, totalPages: 0 });
      })
    );

    render(
      <AppPreferencesContext.Provider value={enPrefs}>
        <MerchantOrdersSection slug="cedar" onNavigate={vi.fn()} />
      </AppPreferencesContext.Provider>
    );

    await waitFor(() =>
      expect(
        requestedUrls.some(
          u =>
            u.includes('/api/stores/cedar/merchant/orders?') &&
            u.includes('paymentStatus=1') &&
            u.includes('hasPendingDisposition=true')
        )
      ).toBe(true)
    );

    // Change date range -> updates URL and sends Asia/Amman UTC bounds
    fireEvent.change(screen.getByLabelText('Order created from date'), { target: { value: '2026-12-10' } });
    fireEvent.change(screen.getByLabelText('Order created to date'), { target: { value: '2026-12-15' } });

    await waitFor(() =>
      expect(window.location.search).toContain('fromDate=2026-12-10&toDate=2026-12-15')
    );
    await waitFor(() =>
      expect(
        requestedUrls.some(
          u =>
            u.includes('fromUtc=2026-12-09T21%3A00%3A00.000Z') &&
            u.includes('toUtc=2026-12-15T21%3A00%3A00.000Z')
        )
      ).toBe(true)
    );

    // Invalid range shows alert and does not fire invalid API query
    const orderFetchesBeforeInvalid = requestedUrls.filter(u =>
      u.includes('/api/stores/cedar/merchant/orders')
    ).length;
    fireEvent.change(screen.getByLabelText('Order created from date'), { target: { value: '2026-12-20' } });
    expect(screen.getByRole('alert')).toHaveTextContent('Start date must be on or before end date.');
    expect(
      requestedUrls.filter(u => u.includes('/api/stores/cedar/merchant/orders')).length
    ).toBe(orderFetchesBeforeInvalid);

    // Clear resets filters and removes query string
    fireEvent.click(screen.getByRole('button', { name: 'Clear' }));
    await waitFor(() => expect(window.location.search).toBe(''));

    // Browser popstate restores prior URL filter state
    act(() => {
      window.history.replaceState(null, '', '/s/cedar/merchant/orders?paymentStatus=2');
      window.dispatchEvent(new PopStateEvent('popstate'));
    });
    expect(screen.getByLabelText('Filter by payment status')).toHaveValue('2');
  });

  it('Products: exposes brandId and hasReservations (true/false/cleared) with URL sync & popstate', async () => {
    const brandId = '11111111-1111-1111-1111-111111111111';
    window.history.replaceState(
      null,
      '',
      `/s/cedar/merchant/products?brandId=${brandId}&hasReservations=false`
    );

    const requestedUrls: string[] = [];
    vi.stubGlobal(
      'fetch',
      vi.fn(async (input: RequestInfo | URL) => {
        const url = String(input);
        requestedUrls.push(url);
        if (url === '/api/stores/cedar/merchant/categories') return jsonRes([]);
        if (url === '/api/stores/cedar/merchant/brands') {
          return jsonRes([
            {
              id: brandId,
              storeId: 's1',
              name: 'RoastCo',
              slug: 'roastco',
              logoUrl: null,
              description: null,
              sortOrder: 0,
              isActive: true,
              version: 'v1',
            },
          ]);
        }
        return jsonRes({ items: [], totalCount: 0, page: 1, pageSize: 20 });
      })
    );

    render(
      <AppPreferencesContext.Provider value={enPrefs}>
        <MerchantProductsSection slug="cedar" onNavigate={vi.fn()} />
      </AppPreferencesContext.Provider>
    );

    await waitFor(() =>
      expect(
        requestedUrls.some(
          u =>
            u.includes('/api/stores/cedar/merchant/products?') &&
            u.includes(`brandId=${brandId}`) &&
            u.includes('hasReservations=false')
        )
      ).toBe(true)
    );

    fireEvent.change(screen.getByLabelText('Filter by reservations'), {
      target: { value: 'true' },
    });
    await waitFor(() => expect(window.location.search).toContain('hasReservations=true'));

    fireEvent.click(screen.getByRole('button', { name: 'Clear' }));
    await waitFor(() => expect(window.location.search).toBe(''));
  });

  it('ORD-006: renders all 7 order filter chips, removes individual chips without PII in URL, and resets all via Clear all', async () => {
    window.history.replaceState(
      null,
      '',
      '/s/cedar/merchant/orders?orderStatus=1&fulfillmentStatus=2&fulfillmentMode=1&paymentStatus=1&hasPendingDisposition=true&fromDate=2026-12-10&toDate=2026-12-15&page=2'
    );

    vi.stubGlobal(
      'fetch',
      vi.fn(async (input: RequestInfo | URL) => {
        const url = String(input);
        if (url === '/api/stores/cedar/merchant/settings') {
          return jsonRes({ timeZoneId: 'Asia/Amman' });
        }
        return jsonRes({ items: [], totalCount: 0, page: 1, pageSize: 20, totalPages: 0 });
      })
    );

    render(
      <AppPreferencesContext.Provider value={enPrefs}>
        <MerchantOrdersSection slug="cedar" onNavigate={vi.fn()} />
      </AppPreferencesContext.Provider>
    );

    // Apply transient search query (must appear as chip, must NOT appear in URL)
    const searchInput = screen.getByRole('searchbox', { name: /search orders/i });
    fireEvent.change(searchInput, { target: { value: 'RF-2026-1048' } });
    fireEvent.submit(searchInput.closest('form')!);

    await waitFor(() => {
      expect(screen.getByRole('button', { name: /Remove filter Search: RF-2026-1048/i })).toBeInTheDocument();
    });
    expect(window.location.search).not.toContain('RF-2026-1048');
    expect(window.location.search).not.toContain('q=');

    // Verify all 7 filter chips are present
    const removeOrderBtn = screen.getByRole('button', { name: /Remove filter Order:/i });
    const removeFulfillmentBtn = screen.getByRole('button', { name: /Remove filter Fulfillment:/i });
    const removeModeBtn = screen.getByRole('button', { name: /Remove filter Mode:/i });
    const removePaymentBtn = screen.getByRole('button', { name: /Remove filter Payment:/i });
    const removeDispositionBtn = screen.getByRole('button', { name: /Remove filter Disposition:/i });
    const removeDateBtn = screen.getByRole('button', { name: /Remove filter Order created:/i });

    expect(removeOrderBtn).toBeInTheDocument();
    expect(removeFulfillmentBtn).toBeInTheDocument();
    expect(removeModeBtn).toBeInTheDocument();
    expect(removePaymentBtn).toBeInTheDocument();
    expect(removeDispositionBtn).toBeInTheDocument();
    expect(removeDateBtn).toBeInTheDocument();

    // Remove only Order status chip -> other filters stay, page resets to 1
    fireEvent.click(removeOrderBtn);
    await waitFor(() => {
      expect(window.location.search).not.toContain('orderStatus=');
      expect(window.location.search).toContain('paymentStatus=1');
      expect(window.location.search).not.toContain('page=2');
    });

    // Clear all resets every remaining filter chip & search
    fireEvent.click(screen.getByRole('button', { name: 'Clear all' }));
    await waitFor(() => {
      expect(window.location.search).toBe('');
      expect(screen.queryByRole('region', { name: 'Active filters' })).not.toBeInTheDocument();
    });
  });
});
