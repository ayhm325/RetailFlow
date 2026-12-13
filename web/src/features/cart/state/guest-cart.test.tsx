import { act, renderHook } from '@testing-library/react';
import { beforeEach, describe, expect, it } from 'vitest';
import type { CatalogProductSummaryDto } from '@/api/contracts';
import { readGuestCart, useGuestCart } from './guest-cart';

const product = (id: string, currencyCode = 'JOD'): CatalogProductSummaryDto => ({
  id,
  categoryId: 'category-1',
  categoryName: 'Graphics Cards',
  categorySlug: 'graphics-cards',
  name: `Product ${id}`,
  price: 99,
  currencyCode,
  primaryImageUrl: null,
  isAvailable: true,
});

describe('useGuestCart tenant scope', () => {
  beforeEach(() => window.localStorage.clear());

  it('treats browser cart data as untrusted and normalizes invalid entries', () => {
    window.localStorage.setItem('retailflow.guest-cart.v1:store-a', JSON.stringify({
      currencyCode: 'javascript',
      items: [
        { productId: 'valid', productName: 'Valid item', unitPrice: 10, quantity: 2, isAvailable: true },
        { productId: 'bad-price', productName: 'Bad price', unitPrice: -1, quantity: 1, isAvailable: true },
        { productId: 'bad-quantity', productName: 'Bad quantity', unitPrice: 10, quantity: 100, isAvailable: true },
        { productId: '', productName: 'Missing id', unitPrice: 10, quantity: 1, isAvailable: true },
      ],
    }));

    const cart = readGuestCart('store-a');
    expect(cart.currencyCode).toBe('JOD');
    expect(cart.items.map(item => item.productId)).toEqual(['valid']);
    expect(cart.items[0].lineTotal).toBe(20);
    expect(cart.subtotal).toBe(20);
  });

  it('keeps guest carts isolated when switching stores and restores the original store cart', () => {
    const { result, rerender } = renderHook(({ slug }) => useGuestCart(slug), {
      initialProps: { slug: 'store-a' },
    });

    act(() => result.current.add(product('gpu-a'), 2));
    expect(result.current.cart.items).toHaveLength(1);
    expect(result.current.cart.items[0].quantity).toBe(2);

    rerender({ slug: 'store-b' });
    expect(result.current.cart.items).toEqual([]);

    act(() => result.current.add(product('gpu-b')));
    expect(result.current.cart.items.map(item => item.productId)).toEqual(['gpu-b']);

    rerender({ slug: 'store-a' });
    expect(result.current.cart.items.map(item => item.productId)).toEqual(['gpu-a']);
    expect(result.current.cart.items[0].quantity).toBe(2);
    expect(readGuestCart('store-b').items.map(item => item.productId)).toEqual(['gpu-b']);
  });
});
