import { ArrowLeft, Package } from 'lucide-react';
import { Button } from '@/components/ui/button';
import { Card, CardContent } from '@/components/ui/card';

interface CustomerOrdersEmptyStateProps {
  isAr: boolean;
  onBackToStorefront: () => void;
}

export function CustomerOrdersEmptyState({
  isAr,
  onBackToStorefront,
}: CustomerOrdersEmptyStateProps) {
  return (
    <Card className="border-border bg-card">
      <CardContent className="flex flex-col items-center gap-4 py-14 text-center">
        <div className="flex size-16 items-center justify-center rounded-full border border-border bg-well text-accent shadow-xs">
          <Package className="size-7" aria-hidden="true" />
        </div>
        <div className="max-w-md space-y-1.5">
          <h2 className="text-lg font-bold text-foreground">
            {isAr ? 'لا توجد طلبات حتى الآن.' : 'No orders yet.'}
          </h2>
          <p className="text-sm text-muted-foreground">
            {isAr
              ? 'ستظهر طلباتك وحالاتها وتفاصيل التوصيل هنا بعد إتمام أول طلب.'
              : 'Your placed orders, fulfillment updates, and totals will appear here.'}
          </p>
        </div>
        <Button type="button" onClick={onBackToStorefront} className="gap-2">
          <ArrowLeft className="size-4 rtl:rotate-180" aria-hidden="true" />
          <span>{isAr ? 'العودة إلى المتجر' : 'Back to Storefront'}</span>
        </Button>
      </CardContent>
    </Card>
  );
}
