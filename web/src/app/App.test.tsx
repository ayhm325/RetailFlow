import { fireEvent, render, screen, within } from '@testing-library/react';
import { afterEach, describe, expect, it, vi } from 'vitest';
import { App } from './App';
import { parseRoute } from './router';

describe('App routing & Portal', () => {
  afterEach(() => {
    window.history.pushState(null, '', '/');
    vi.restoreAllMocks();
  });

  it('parses storefront, auth, cart, orders, merchant, platform, and 404 routes', () => {
    expect(parseRoute('/')).toEqual({ kind: 'portal' });
    expect(parseRoute('/platform')).toEqual({ kind: 'platform' });
    expect(parseRoute('/platform/confirm-email')).toEqual({ kind: 'platform-confirm-email' });
    expect(parseRoute('/platform/reset-password')).toEqual({ kind: 'platform-reset-password' });
    expect(parseRoute('/s/dar-al-hiraf')).toEqual({ kind: 'storefront', slug: 'dar-al-hiraf' });
    expect(parseRoute('/s/Storefront/products/product-001')).toEqual({
      kind: 'product-detail',
      slug: 'Storefront',
      productId: 'product-001',
    });
    expect(parseRoute('/s/Storefront/products/product%2F001')).toEqual({
      kind: 'product-detail',
      slug: 'Storefront',
      productId: 'product/001',
    });
    expect(parseRoute('/s/dar-al-hiraf/auth')).toEqual({ kind: 'store-auth', slug: 'dar-al-hiraf' });
    expect(parseRoute('/s/dar-al-hiraf/confirm-email')).toEqual({
      kind: 'store-confirm-email',
      slug: 'dar-al-hiraf',
    });
    expect(parseRoute('/s/dar-al-hiraf/reset-password')).toEqual({
      kind: 'store-reset-password',
      slug: 'dar-al-hiraf',
    });
    expect(parseRoute('/s/dar-al-hiraf/cart')).toEqual({ kind: 'cart', slug: 'dar-al-hiraf' });
    expect(parseRoute('/s/dar-al-hiraf/orders')).toEqual({ kind: 'orders', slug: 'dar-al-hiraf' });
    expect(parseRoute('/s/dar-al-hiraf/merchant/products')).toEqual({
      kind: 'merchant',
      slug: 'dar-al-hiraf',
      section: 'products',
    });
    expect(parseRoute('/unknown/route')).toEqual({ kind: 'not-found', path: '/unknown/route' });
    expect(parseRoute('/s/%E0%A4%A')).toEqual({ kind: 'not-found', path: '/s/%E0%A4%A' });
    expect(parseRoute('/s/demo/products/%E0%A4%A')).toEqual({
      kind: 'not-found',
      path: '/s/demo/products/%E0%A4%A',
    });
  });

  it('renders Portal in Arabic RTL, validates store slug, and toggles language', () => {
    render(<App />);

    expect(document.documentElement.lang).toBe('ar');
    expect(document.documentElement.dir).toBe('rtl');

    const slugInput = document.getElementById('portalStoreSlug') as HTMLInputElement;
    fireEvent.change(slugInput, { target: { value: 'invalid slug!' } });
    fireEvent.click(screen.getByRole('button', { name: 'فتح المتجر' }));
    expect(screen.getByText(/أدخل معرف متجر صالحاً/)).toBeTruthy();

    fireEvent.click(document.querySelector('#btnLang')!);
    expect(document.documentElement.lang).toBe('en');
    expect(document.documentElement.dir).toBe('ltr');
  });

  it('never duplicates AppHeader when navigating between catalog and merchant dashboard', async () => {
    window.history.pushState(null, '', '/s/Storefront');
    vi.spyOn(globalThis, 'fetch').mockImplementation(async (input) => {
      const url = typeof input === 'string' ? input : input.toString();
      if (url.endsWith('/auth/me')) {
        return new Response(JSON.stringify({
          userId: '11111111-1111-1111-1111-111111111111',
          storeId: '22222222-2222-2222-2222-222222222222',
          email: 'merchant@Storefront.test',
          displayName: 'Storefront Owner',
          role: 'MerchantOwner',
        }), { status: 200, headers: { 'content-type': 'application/json' } });
      }
      if (url.endsWith('/api/stores/Storefront')) {
        return new Response(JSON.stringify({
          storeName: 'Storefront',
          storeSlug: 'Storefront',
          storeType: 1,
          currencyCode: 'JOD',
          logoUrl: null,
          primaryColor: null,
          contactEmail: null,
          contactPhone: null,
          deliveryEnabled: true,
          pickupEnabled: false,
          publicAddress: null,
        }), { status: 200, headers: { 'content-type': 'application/json' } });
      }
      return new Response(JSON.stringify({ items: [], totalCount: 0, categories: [], brands: [] }), {
        status: 200,
        headers: { 'content-type': 'application/json' },
      });
    });

    render(<App />);
    const backToDashboard = await screen.findByRole('link', { name: 'العودة للوحة التاجر' });
    expect(document.querySelectorAll('header.rf-store-header').length).toBe(1);
    expect(document.querySelectorAll('header.rf-app-header--merchant').length).toBe(0);
    expect(await screen.findByTestId('storefront-atmosphere')).toHaveAttribute('aria-hidden', 'true');

    fireEvent.click(backToDashboard);
    expect(await screen.findByRole('navigation', { name: 'تنقل لوحة التاجر' })).toBeInTheDocument();
    expect(document.querySelectorAll('header.rf-store-header').length).toBe(0);
    expect(document.querySelectorAll('header.rf-app-header--merchant').length).toBe(0);
    expect(screen.queryByTestId('storefront-atmosphere')).toBeNull();

    // Navigate back to storefront catalog via top header preview button
    fireEvent.click(within(screen.getByTestId('merchant-top-header')).getByRole('button', { name: 'معاينة المتجر' }));
    expect(await screen.findByRole('link', { name: 'العودة للوحة التاجر' })).toBeInTheDocument();
    expect(document.querySelectorAll('header.rf-store-header').length).toBe(1);
    expect(document.querySelectorAll('header.rf-app-header--merchant').length).toBe(0);
    expect(await screen.findByTestId('storefront-atmosphere')).toHaveAttribute('aria-hidden', 'true');
  });
});
