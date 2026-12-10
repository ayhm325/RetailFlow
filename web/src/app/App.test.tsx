import { fireEvent, render, screen } from '@testing-library/react';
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
    expect(parseRoute('/s/nexacore/products/product-001')).toEqual({
      kind: 'product-detail',
      slug: 'nexacore',
      productId: 'product-001',
    });
    expect(parseRoute('/s/nexacore/products/product%2F001')).toEqual({
      kind: 'product-detail',
      slug: 'nexacore',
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

    fireEvent.click(document.querySelector('#btnLang button')!);
    expect(document.documentElement.lang).toBe('en');
    expect(document.documentElement.dir).toBe('ltr');
  });
});
