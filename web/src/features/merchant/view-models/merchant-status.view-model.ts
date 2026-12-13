import { ProductStatus } from '@/api/contracts';

export interface MerchantStatusPresentation {
  label: string;
  variant: 'default' | 'secondary' | 'destructive' | 'outline' | 'success' | 'warning';
}

export function getProductStatusPresentation(status: ProductStatus, isArabic: boolean): MerchantStatusPresentation {
  switch (status) {
    case ProductStatus.Draft:
      return { label: isArabic ? 'مسودة' : 'Draft', variant: 'warning' };
    case ProductStatus.Published:
      return { label: isArabic ? 'منشور' : 'Published', variant: 'success' };
    case ProductStatus.Archived:
      return { label: isArabic ? 'مؤرشف' : 'Archived', variant: 'outline' };
    default:
      return { label: isArabic ? 'غير معروف' : 'Unknown', variant: 'outline' };
  }
}
