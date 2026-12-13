import { ArrowLeft, ShoppingBag } from 'lucide-react';
import { Button } from '@/components/ui/button';
import { Card, CardContent } from '@/components/ui/card';

interface CartEmptyStateProps {
  isAr: boolean;
  onBackToStorefront: () => void;
}

export function CartEmptyState({ isAr, onBackToStorefront }: CartEmptyStateProps) {
  return (
    <Card className="border-border bg-card">
      <CardContent className="flex flex-col items-center gap-4 py-14 text-center">
        <div className="flex size-16 items-center justify-center rounded-full border border-border bg-well text-accent shadow-xs">
          <ShoppingBag className="size-7" aria-hidden="true" />
        </div>
        <div className="max-w-md space-y-1.5">
          <h2 className="text-lg font-bold text-foreground">
            {isAr ? 'السلة فارغة حالياً.' : 'Your cart is currently empty.'}
          </h2>
          <p className="text-sm text-muted-foreground">
            {isAr
              ? 'استعرض منتجات المتجر وأضف ما يناسبك لبدء الطلب.'
              : 'Explore the store catalog and add products to begin your order.'}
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
