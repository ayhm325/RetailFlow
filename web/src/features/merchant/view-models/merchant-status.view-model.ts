import { Archive, FileEdit, Globe, HelpCircle, type LucideIcon } from 'lucide-react';
import { ProductStatus } from '@/api/contracts';
import type { BadgeTone } from '../components/merchant-labels';

export interface MerchantStatusPresentation {
  label: string;
  variant: BadgeTone;
  icon: LucideIcon;
}

export function getProductStatusPresentation(status: ProductStatus, isArabic: boolean): MerchantStatusPresentation {
  switch (status) {
    case ProductStatus.Draft:
      return { label: isArabic ? 'مسودة' : 'Draft', variant: 'neutral', icon: FileEdit };
    case ProductStatus.Published:
      return { label: isArabic ? 'منشور' : 'Published', variant: 'success', icon: Globe };
    case ProductStatus.Archived:
      return { label: isArabic ? 'مؤرشف' : 'Archived', variant: 'neutral', icon: Archive };
    default:
      return { label: isArabic ? 'غير معروف' : 'Unknown', variant: 'neutral', icon: HelpCircle };
  }
}
