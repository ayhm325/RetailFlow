import { fireEvent, render, screen, waitFor } from '@testing-library/react';
import { afterEach, describe, expect, it, vi } from 'vitest';
import { AppPreferencesContext, type AppPreferencesContextValue } from '@/lib/app-preferences';
import { MerchantCustomersSection } from '@/features/merchant/components/MerchantCustomersSection';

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

const cust1Id = '11111111-1111-1111-1111-111111111111';
const order1Id = '22222222-2222-2222-2222-222222222222';

const sampleCustomer = {
  id: cust1Id,
  displayName: 'Layla Hassan',
  email: 'layla@example.test',
  phoneNumber: '+962791112222',
  emailConfirmed: true,
  isActive: true,
  registeredAtUtc: '2026-12-01T08:00:00Z',
  totalOrders: 2,
  confirmedOrCompletedOrders: 1,
  confirmedOrderTotal: 28,
  currencyCode: 'JOD',
  firstOrderAtUtc: '2026-12-10T10:00:00Z',
  lastOrderAtUtc: '2026-12-12T10:00:00Z',
};

describe('WP-MD-04 MerchantCustomersSection', () => {
  afterEach(() => {
    vi.unstubAllGlobals();
    vi.restoreAllMocks();
    window.history.replaceState(null, '', '/');
  });

  it('loads directory, searches via POST without leaking PII in URL, opens profile & order details', async () => {
    const calls: { url: string; method: string; body?: string }[] = [];
    vi.stubGlobal(
      'fetch',
      vi.fn(async (input: RequestInfo | URL, init?: RequestInit) => {
        const url = String(input);
        const method = init?.method ?? 'GET';
        calls.push({ url, method, body: typeof init?.body === 'string' ? init.body : undefined });

        if (url.startsWith('/api/stores/cedar/merchant/customers?')) {
          return jsonRes({ items: [sampleCustomer], totalCount: 1, page: 1, pageSize: 20 });
        }
        if (url === '/api/stores/cedar/merchant/customers/search' && method === 'POST') {
          return jsonRes({ items: [sampleCustomer], totalCount: 1, page: 1, pageSize: 20 });
        }
        if (url === `/api/stores/cedar/merchant/customers/${cust1Id}`) {
          return jsonRes(sampleCustomer);
        }
        if (url.startsWith(`/api/stores/cedar/merchant/customers/${cust1Id}/orders?`)) {
          return jsonRes({
            items: [
              {
                id: order1Id,
                storeId: 's1',
                customerId: cust1Id,
                orderNumber: 'ORD-C1',
                fulfillmentMode: 1,
                orderStatus: 2,
                fulfillmentStatus: 2,
                paymentStatus: 1,
                reservationSummary: 1,
                currencyCode: 'JOD',
                subtotal: 25,
                deliveryFee: 3,
                total: 28,
                createdAtUtc: '2026-12-12T10:00:00Z',
                version: 'v1',
                items: [],
                fulfillmentAttempts: [],
              },
            ],
            totalCount: 1,
            page: 1,
            pageSize: 10,
            totalPages: 1,
          });
        }
        if (url === `/api/stores/cedar/merchant/orders/${order1Id}`) {
          return jsonRes({
            id: order1Id,
            storeId: 's1',
            customerId: cust1Id,
            orderNumber: 'ORD-C1',
            fulfillmentMode: 1,
            orderStatus: 2,
            fulfillmentStatus: 2,
            paymentStatus: 1,
            reservationSummary: 1,
            currencyCode: 'JOD',
            subtotal: 25,
            deliveryFee: 3,
            total: 28,
            createdAtUtc: '2026-12-12T10:00:00Z',
            version: 'v1',
            items: [],
            fulfillmentAttempts: [],
          });
        }
        throw new Error(`Unexpected URL: ${url}`);
      })
    );

    render(
      <AppPreferencesContext.Provider value={enPrefs}>
        <MerchantCustomersSection slug="cedar" onNavigate={vi.fn()} />
      </AppPreferencesContext.Provider>
    );

    await waitFor(() => expect(screen.getByText('Layla Hassan')).toBeInTheDocument());

    // Search via POST /customers/search — PII must NOT enter window.location.search
    const searchInput = screen.getByLabelText('Search customers');
    fireEvent.change(searchInput, { target: { value: 'layla@example.test' } });
    fireEvent.submit(searchInput.closest('form')!);

    await waitFor(() =>
      expect(
        calls.some(
          c =>
            c.url === '/api/stores/cedar/merchant/customers/search' &&
            c.method === 'POST' &&
            c.body?.includes('layla@example.test')
        )
      ).toBe(true)
    );
    expect(window.location.search).toBe('');

    // Open Customer Profile -> shows profile & order history -> open Order Details dialog
    fireEvent.click(screen.getByRole('button', { name: 'View' }));
    await waitFor(() => expect(screen.getByText('Registered Customer Details')).toBeInTheDocument());
    await waitFor(() => expect(screen.getByText('ORD-C1')).toBeInTheDocument());

    fireEvent.click(screen.getByRole('button', { name: 'Details' }));
    await waitFor(() => expect(screen.getByText('Order Details')).toBeInTheDocument());
  });

  it('handles directory load errors with Retry and renders empty state', async () => {
    let attempt = 0;
    vi.stubGlobal(
      'fetch',
      vi.fn(async () => {
        attempt += 1;
        if (attempt === 1) return jsonRes({ title: 'Server error' }, 503);
        return jsonRes({ items: [], totalCount: 0, page: 1, pageSize: 20 });
      })
    );

    render(
      <AppPreferencesContext.Provider value={enPrefs}>
        <MerchantCustomersSection slug="cedar" onNavigate={vi.fn()} />
      </AppPreferencesContext.Provider>
    );

    await waitFor(() => expect(screen.getByText('The service is temporarily unavailable. Please try again shortly.')).toBeInTheDocument());
    fireEvent.click(screen.getByRole('button', { name: 'Retry' }));
    await waitFor(() => expect(screen.getByText('No registered customers yet.')).toBeInTheDocument());
  });
});
