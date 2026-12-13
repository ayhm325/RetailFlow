import type { MerchantProductDto } from '@/api/contracts';
import { getProductStatusPresentation } from './merchant-status.view-model';

export function buildMerchantProductListItemViewModel(
  product: MerchantProductDto,
  categoryName: string | undefined,
  isArabic: boolean,
) {
  return {
    status: getProductStatusPresentation(product.status, isArabic),
    availableStock: Math.max(0, product.onHand - product.reserved),
    categoryLabel: categoryName ?? (isArabic ? 'غير مصنف' : 'Uncategorized'),
  };
}
