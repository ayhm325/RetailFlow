import { ArrowRight, Calendar, MapPin, Truck } from 'lucide-react';
import { FulfillmentMode, OrderStatus, type OrderDto } from '@/api/contracts';
import { Badge } from '@/components/ui/badge';
import { Button } from '@/components/ui/button';
import { Card, CardContent } from '@/components/ui/card';
import { formatDateTime, formatMoneyAmount, formatNumber } from '@/lib/format';
import {
  getFulfillmentModeLabel,
  getFulfillmentStatusLabel,
  getFulfillmentStatusVariant,
  getOrderStatusLabel,
  getOrderStatusVariant,
  getPaymentStatusLabel,
  getPaymentStatusVariant,
} from '@/lib/order-labels';

interface CustomerOrderCardProps {
  order: OrderDto;
  isAr: boolean;
  locale: string;
  cancelling: boolean;
  onViewDetails: (orderId: string) => void;
  onRequestCancel: (order: OrderDto) => void;
}

export function CustomerOrderCard({
  order,
  isAr,
  locale,
  cancelling,
  onViewDetails,
  onRequestCancel,
}: CustomerOrderCardProps) {
  const itemUnits = order.items.reduce((sum, i) => sum + i.quantity, 0);

  return (
    <Card interactive className="border-border bg-card">
      <CardContent className="space-y-4 p-4 sm:p-5">
        <div className="flex flex-wrap items-start justify-between gap-3 border-b border-border/60 pb-3.5">
          <div className="space-y-1">
            <div className="flex flex-wrap items-center gap-2">
              <span className="text-xs font-semibold tracking-wider text-[#8f5936] uppercase">
                {isAr ? 'طلب' : 'Order'}
              </span>
              <bdi dir="ltr" className="font-mono text-base font-bold text-foreground">
                {order.orderNumber}
              </bdi>
            </div>
            <div className="flex flex-wrap items-center gap-x-4 gap-y-1 text-xs text-muted-foreground">
              <span className="inline-flex items-center gap-1">
                <Calendar className="size-3.5" aria-hidden="true" />
                <span>{formatDateTime(new Date(order.createdAtUtc), locale)}</span>
              </span>
              <span className="inline-flex items-center gap-1">
                {order.fulfillmentMode === FulfillmentMode.Delivery ? (
                  <Truck className="size-3.5" aria-hidden="true" />
                ) : (
                  <MapPin className="size-3.5" aria-hidden="true" />
                )}
                <span>{getFulfillmentModeLabel(order.fulfillmentMode, isAr)}</span>
              </span>
              {order.items.length > 0 && (
                <span className="tabular-nums">
                  {isAr
                    ? `${formatNumber(itemUnits, locale)} قطعة`
                    : `${formatNumber(itemUnits, locale)} items`}
                </span>
              )}
            </div>
          </div>

          <div className="text-end">
            <p className="text-[11px] font-medium text-muted-foreground">
              {isAr ? 'الإجمالي' : 'Order Total'}
            </p>
            <p className="text-lg font-bold text-primary tabular-nums">
              {formatMoneyAmount(order.total, locale, order.currencyCode)}{' '}
              <bdi dir="ltr" className="text-xs font-semibold text-muted-foreground">
                {order.currencyCode}
              </bdi>
            </p>
          </div>
        </div>

        <div className="flex flex-col gap-3 sm:flex-row sm:items-center sm:justify-between">
          <div className="flex flex-wrap items-center gap-2">
            <Badge variant={getOrderStatusVariant(order.orderStatus)}>
              {getOrderStatusLabel(order.orderStatus, isAr)}
            </Badge>
            <Badge variant={getFulfillmentStatusVariant(order.fulfillmentStatus)}>
              {getFulfillmentStatusLabel(order.fulfillmentStatus, isAr)}
            </Badge>
            <Badge variant={getPaymentStatusVariant(order.paymentStatus)}>
              {getPaymentStatusLabel(order.paymentStatus, isAr)}
            </Badge>
          </div>

          <div className="flex flex-wrap items-center gap-2">
            {order.orderStatus === OrderStatus.Pending && (
              <Button
                type="button"
                size="sm"
                variant="destructive"
                disabled={cancelling}
                onClick={() => onRequestCancel(order)}
              >
                {isAr ? 'إلغاء' : 'Cancel'}
              </Button>
            )}
            <Button
              type="button"
              size="sm"
              variant="outline"
              onClick={() => onViewDetails(order.id)}
              className="gap-1.5 bg-card"
            >
              <span>{isAr ? 'التفاصيل' : 'Details'}</span>
              <ArrowRight className="size-3.5 rtl:rotate-180" aria-hidden="true" />
            </Button>
          </div>
        </div>
      </CardContent>
    </Card>
  );
}
