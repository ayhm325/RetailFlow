import { beforeEach, describe, expect, it } from 'vitest';
import { readProductImageCache, rememberProductImage } from './product-image-cache';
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

describe('product image cache', () => {
  beforeEach(() => window.localStorage.clear());

  it('keeps cached images isolated by store', () => {
    rememberProductImage('nexacore', product('gpu-1'));

    expect(readProductImageCache('nexacore')['gpu-1']).toBe('https://cdn.example.test/gpu-1.webp');
    expect(readProductImageCache('another-store')).toEqual({});
  });

  it('updates an existing product and skips entries without an image', () => {
    rememberProductImage('nexacore', product('gpu-1'));
    rememberProductImage('nexacore', product('gpu-1', 'https://cdn.example.test/gpu-1-new.webp'));
    rememberProductImage('nexacore', product('gpu-2', null));

    expect(readProductImageCache('nexacore')).toEqual({
      'gpu-1': 'https://cdn.example.test/gpu-1-new.webp',
    });
  });


  it('falls back to products saved before the image cache existed', () => {
    window.localStorage.setItem('retailflow.saved-products.v1:nexacore', JSON.stringify([product('saved-gpu')]));
    window.localStorage.setItem('retailflow.recent-products.v1:nexacore', JSON.stringify([product('recent-gpu')]));

    expect(readProductImageCache('nexacore')).toEqual({
      'saved-gpu': 'https://cdn.example.test/saved-gpu.webp',
      'recent-gpu': 'https://cdn.example.test/recent-gpu.webp',
    });
  });

  it('removes a stale image when the current catalog entry has no image', () => {
    window.localStorage.setItem('retailflow.saved-products.v1:nexacore', JSON.stringify([product('gpu-1')]));
    rememberProductImage('nexacore', product('gpu-1', null));

    expect(readProductImageCache('nexacore')).toEqual({});
  });

  it('limits retained image summaries to the latest 100 products', () => {
    for (let index = 0; index < 105; index += 1) {
      rememberProductImage('nexacore', product(`product-${index}`));
    }

    const cache = readProductImageCache('nexacore');
    expect(Object.keys(cache)).toHaveLength(100);
    expect(cache['product-104']).toBe('https://cdn.example.test/product-104.webp');
    expect(cache['product-0']).toBeUndefined();
  });
});
