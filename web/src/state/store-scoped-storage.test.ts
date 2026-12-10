import { beforeEach, describe, expect, it, vi } from 'vitest';
import type { CatalogProductSummaryDto } from '@/api/contracts';
import {
  isCatalogProductSummary,
  subscribeToStoreScopedUpdates,
} from './store-scoped-storage';

const validProduct: CatalogProductSummaryDto = {
  id: 'product-1',
  categoryId: 'category-1',
  categoryName: 'Graphics Cards',
  categorySlug: 'graphics-cards',
  name: 'Product 1',
  price: 99,
  currencyCode: 'JOD',
  primaryImageUrl: null,
  isAvailable: true,
};

describe('store-scoped storage helpers', () => {
  beforeEach(() => window.localStorage.clear());

  it('validates persisted catalog product summaries at the storage boundary', () => {
    expect(isCatalogProductSummary(validProduct)).toBe(true);
    expect(isCatalogProductSummary(null)).toBe(false);
    expect(isCatalogProductSummary({ ...validProduct, price: '99' })).toBe(false);
    expect(isCatalogProductSummary({ id: 'incomplete' })).toBe(false);
  });

  it('filters same-tab updates by store and cross-tab updates by exact storage key', () => {
    const onUpdate = vi.fn();
    const unsubscribe = subscribeToStoreScopedUpdates({
      slug: 'store-a',
      storageKey: 'retailflow.saved-products.v1:store-a',
      updatedEventName: 'retailflow:saved-products-updated:test',
      onUpdate,
    });

    window.dispatchEvent(new CustomEvent('retailflow:saved-products-updated:test', {
      detail: { slug: 'store-b' },
    }));
    expect(onUpdate).not.toHaveBeenCalled();

    window.dispatchEvent(new CustomEvent('retailflow:saved-products-updated:test', {
      detail: { slug: 'store-a' },
    }));
    expect(onUpdate).toHaveBeenCalledTimes(1);

    window.dispatchEvent(new StorageEvent('storage', {
      key: 'retailflow.saved-products.v1:store-b',
    }));
    expect(onUpdate).toHaveBeenCalledTimes(1);

    window.dispatchEvent(new StorageEvent('storage', {
      key: 'retailflow.saved-products.v1:store-a',
    }));
    expect(onUpdate).toHaveBeenCalledTimes(2);

    unsubscribe();
    window.dispatchEvent(new CustomEvent('retailflow:saved-products-updated:test', {
      detail: { slug: 'store-a' },
    }));
    expect(onUpdate).toHaveBeenCalledTimes(2);
  });
});
