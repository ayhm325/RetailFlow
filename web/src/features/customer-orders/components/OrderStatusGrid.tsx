import { Banknote, PackageCheck, Truck } from 'lucide-react';
import type { OrderDto } from '@/api/contracts';
import { Badge } from '@/components/ui/badge';
import {
  getFulfillmentStatusLabel,
  getFulfillmentStatusVariant,
  getOrderStatusLabel,
  getOrderStatusVariant,
  getPaymentStatusLabel,
  getPaymentStatusVariant,
} from '@/lib/order-labels';

interface OrderStatusGridProps {
  order: Pick<OrderDto, 'orderStatus' | 'fulfillmentStatus' | 'paymentStatus'>;
  isAr: boolean;
}

export function OrderStatusGrid({ order, isAr }: OrderStatusGridProps) {
  return (
    <div className="grid grid-cols-1 gap-3 sm:grid-cols-3">
      <div className="rounded-[var(--radius-control)] border border-border bg-well/45 p-3.5">
        <p className="flex items-center gap-1.5 text-[11px] font-semibold tracking-wider text-muted-foreground uppercase">
          <PackageCheck className="size-3.5 text-accent" aria-hidden="true" />
          <span>{isAr ? 'حالة الطلب' : 'Order State'}</span>
        </p>
        <div className="mt-2">
          <Badge variant={getOrderStatusVariant(order.orderStatus)}>
            {getOrderStatusLabel(order.orderStatus, isAr)}
          </Badge>
        </div>
      </div>

      <div className="rounded-[var(--radius-control)] border border-border bg-well/45 p-3.5">
        <p className="flex items-center gap-1.5 text-[11px] font-semibold tracking-wider text-muted-foreground uppercase">
          <Truck className="size-3.5 text-accent" aria-hidden="true" />
          <span>{isAr ? 'حالة التنفيذ' : 'Fulfillment State'}</span>
        </p>
        <div className="mt-2">
          <Badge variant={getFulfillmentStatusVariant(order.fulfillmentStatus)}>
            {getFulfillmentStatusLabel(order.fulfillmentStatus, isAr)}
          </Badge>
        </div>
      </div>

      <div className="rounded-[var(--radius-control)] border border-border bg-well/45 p-3.5">
        <p className="flex items-center gap-1.5 text-[11px] font-semibold tracking-wider text-muted-foreground uppercase">
          <Banknote className="size-3.5 text-accent" aria-hidden="true" />
          <span>{isAr ? 'حالة الدفع' : 'Payment State'}</span>
        </p>
        <div className="mt-2">
          <Badge variant={getPaymentStatusVariant(order.paymentStatus)} className="gap-1">
            <Banknote className="size-3" aria-hidden="true" />
            {getPaymentStatusLabel(order.paymentStatus, isAr)}
          </Badge>
        </div>
      </div>
    </div>
  );
}
