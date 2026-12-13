import { describe, expect, it } from 'vitest';
import type { CatalogProductSummaryDto } from '@/api/contracts';
import { isCatalogProductSummary } from './validation';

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

describe('catalog storage validation', () => {
  it('validates persisted catalog product summaries at the storage boundary', () => {
    expect(isCatalogProductSummary(validProduct)).toBe(true);
    expect(isCatalogProductSummary(null)).toBe(false);
    expect(isCatalogProductSummary({ ...validProduct, price: '99' })).toBe(false);
    expect(isCatalogProductSummary({ id: 'incomplete' })).toBe(false);
  });
});
