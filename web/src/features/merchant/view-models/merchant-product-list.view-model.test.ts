import { describe, expect, it } from 'vitest';
import { ProductStatus, type MerchantProductDto } from '@/api/contracts';
import { buildMerchantProductListItemViewModel } from './merchant-product-list.view-model';

function makeProduct(overrides: Partial<MerchantProductDto> = {}): MerchantProductDto {
  return {
    id: 'product-1',
    name: 'Gaming Mouse',
    status: ProductStatus.Published,
    onHand: 10,
    reserved: 3,
    price: 20,
    currencyCode: 'JOD',
    ...overrides,
  } as MerchantProductDto;
}

describe('merchant product list view model', () => {
  it('derives available stock and uses the supplied category label', () => {
    const result = buildMerchantProductListItemViewModel(makeProduct(), 'Accessories', false);
    expect(result.availableStock).toBe(7);
    expect(result.categoryLabel).toBe('Accessories');
    expect(result.status.label).toBeTruthy();
  });

  it('does not expose negative available stock', () => {
    const result = buildMerchantProductListItemViewModel(makeProduct({ onHand: 2, reserved: 5 }), undefined, true);
    expect(result.availableStock).toBe(0);
    expect(result.categoryLabel).toBe('غير مصنف');
  });
});
