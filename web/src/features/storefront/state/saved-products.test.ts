import { act, renderHook } from '@testing-library/react';
import { beforeEach, describe, expect, it } from 'vitest';
import { readSavedProducts, useRecentProducts, useSavedProducts } from './saved-products';
import type { CatalogProductSummaryDto } from '@/api/contracts';

const product = (id: string, image: string | null = `https://cdn.example.test/${id}.webp`): CatalogProductSummaryDto => ({
  id,
  categoryId: 'category-1',
  categoryName: 'Graphics Cards',
  categorySlug: 'graphics-cards',
  name: `Product ${id}`,
  price: 99,
  currencyCode: 'JOD',
  primaryImageUrl: image,
  isAvailable: true,
});

describe('store-scoped saved and recent product hooks', () => {
  beforeEach(() => window.localStorage.clear());

  it('keeps saved products isolated when the active store changes', () => {
    const { result, rerender } = renderHook(({ slug }) => useSavedProducts(slug), {
      initialProps: { slug: 'store-a' },
    });

    act(() => result.current.toggle(product('saved-a')));
    expect(result.current.products.map(item => item.id)).toEqual(['saved-a']);

    rerender({ slug: 'store-b' });
    expect(result.current.products).toEqual([]);
    act(() => result.current.toggle(product('saved-b')));
    expect(result.current.products.map(item => item.id)).toEqual(['saved-b']);

    rerender({ slug: 'store-a' });
    expect(result.current.products.map(item => item.id)).toEqual(['saved-a']);
    expect(readSavedProducts('store-a').map(item => item.id)).toEqual(['saved-a']);
    expect(readSavedProducts('store-b').map(item => item.id)).toEqual(['saved-b']);
  });

  it('does not carry recent products into another store when the active store changes', () => {
    const { result, rerender } = renderHook(({ slug }) => useRecentProducts(slug), {
      initialProps: { slug: 'store-a' },
    });

    act(() => result.current.add(product('recent-a')));
    expect(result.current.products.map(item => item.id)).toEqual(['recent-a']);

    rerender({ slug: 'store-b' });
    expect(result.current.products).toEqual([]);
    expect(window.localStorage.getItem('retailflow.recent-products.v1:store-b')).toBe('[]');

    act(() => result.current.add(product('recent-b')));
    expect(result.current.products.map(item => item.id)).toEqual(['recent-b']);

    rerender({ slug: 'store-a' });
    expect(result.current.products.map(item => item.id)).toEqual(['recent-a']);
    expect(JSON.parse(window.localStorage.getItem('retailflow.recent-products.v1:store-a') ?? '[]').map((item: CatalogProductSummaryDto) => item.id)).toEqual(['recent-a']);
    expect(JSON.parse(window.localStorage.getItem('retailflow.recent-products.v1:store-b') ?? '[]').map((item: CatalogProductSummaryDto) => item.id)).toEqual(['recent-b']);
  });
});
