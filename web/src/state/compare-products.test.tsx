import { act, renderHook } from '@testing-library/react';
import { beforeEach, describe, expect, it } from 'vitest';
import type { CatalogProductSummaryDto } from '@/api/contracts';
import { readComparedProducts, useCompareProducts } from './compare-products';

const product = (id: string): CatalogProductSummaryDto => ({
  id,
  categoryId: 'category-1',
  categoryName: 'Graphics Cards',
  categorySlug: 'graphics-cards',
  name: `Product ${id}`,
  price: 99,
  currencyCode: 'JOD',
  primaryImageUrl: null,
  isAvailable: true,
});

describe('useCompareProducts tenant scope', () => {
  beforeEach(() => window.localStorage.clear());

  it('keeps compared products isolated when switching stores and restores the original store state', () => {
    const { result, rerender } = renderHook(({ slug }) => useCompareProducts(slug), {
      initialProps: { slug: 'store-a' },
    });

    act(() => result.current.toggle(product('gpu-a')));
    expect(result.current.count).toBe(1);
    expect(result.current.isCompared('gpu-a')).toBe(true);

    rerender({ slug: 'store-b' });
    expect(result.current.products).toEqual([]);
    expect(result.current.count).toBe(0);

    act(() => result.current.toggle(product('gpu-b')));
    expect(result.current.products.map(item => item.id)).toEqual(['gpu-b']);

    rerender({ slug: 'store-a' });
    expect(result.current.products.map(item => item.id)).toEqual(['gpu-a']);
    expect(readComparedProducts('store-a').map(item => item.id)).toEqual(['gpu-a']);
    expect(readComparedProducts('store-b').map(item => item.id)).toEqual(['gpu-b']);
  });
});
