import { ArrowLeft, ShoppingBag } from 'lucide-react';
import { EmptyState } from '@/components/shared/EmptyState';

interface CartEmptyStateProps {
  isAr: boolean;
  onBackToStorefront: () => void;
}

export function CartEmptyState({ isAr, onBackToStorefront }: CartEmptyStateProps) {
  return (
    <EmptyState
      variant="no-data"
      icon={ShoppingBag}
      title={isAr ? 'السلة فارغة حالياً.' : 'Your cart is currently empty.'}
      description={
        isAr
          ? 'استعرض منتجات المتجر وأضف ما يناسبك لبدء الطلب.'
          : 'Explore the store catalog and add products to begin your order.'
      }
      primaryAction={{
        label: isAr ? 'العودة إلى المتجر' : 'Back to Storefront',
        icon: ArrowLeft,
        onClick: onBackToStorefront,
      }}
      className="bg-card py-14 [&_button_svg]:rtl:rotate-180"
    />
  );
}
