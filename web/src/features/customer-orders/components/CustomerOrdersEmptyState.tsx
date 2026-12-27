import { ArrowLeft, Package } from 'lucide-react';
import { EmptyState } from '@/components/shared/EmptyState';

interface CustomerOrdersEmptyStateProps {
  isAr: boolean;
  onBackToStorefront: () => void;
}

export function CustomerOrdersEmptyState({
  isAr,
  onBackToStorefront,
}: CustomerOrdersEmptyStateProps) {
  return (
    <EmptyState
      variant="no-data"
      icon={Package}
      title={isAr ? 'لا توجد طلبات حتى الآن.' : 'No orders yet.'}
      description={
        isAr
          ? 'ستظهر طلباتك وحالاتها وتفاصيل التوصيل هنا بعد إتمام أول طلب.'
          : 'Your placed orders, fulfillment updates, and totals will appear here.'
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
