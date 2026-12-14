import { ArrowRight, CheckCircle2, ShoppingBag } from 'lucide-react';
import { PaymentStatus, type OrderDto } from '@/api/contracts';
import { Button } from '@/components/ui/button';
import { Card, CardContent } from '@/components/ui/card';
import { formatDateTime } from '@/lib/format';
import { getFulfillmentModeLabel, getPaymentStatusLabel } from '@/lib/order-labels';

interface OrderConfirmationHeaderProps {
  order: OrderDto;
  isAr: boolean;
  locale: string;
  onViewOrders: () => void;
  onContinueShopping: () => void;
}

export function OrderConfirmationHeader({
  order,
  isAr,
  locale,
  onViewOrders,
  onContinueShopping,
}: OrderConfirmationHeaderProps) {
  const paymentNote =
    order.paymentStatus === PaymentStatus.Collected
      ? isAr
        ? 'تم تحصيل مبلغ الطلب.'
        : 'Payment has been collected.'
      : isAr
        ? 'الدفع نقداً عند الاستلام (COD). لم يتم تحصيل أي مبلغ إلكترونياً بعد.'
        : 'Cash on Delivery (COD) — payment is due upon delivery or pickup, not collected yet.';

  return (
    <Card
      role="status"
      aria-live="polite"
      className="overflow-hidden border-primary/25 bg-card shadow-[var(--shadow-ambient)]"
    >
      <div className="h-1.5 w-full bg-primary" aria-hidden="true" />
      <CardContent className="flex flex-col gap-5 p-5 sm:p-7 lg:flex-row lg:items-center lg:justify-between">
        <div className="flex items-start gap-4">
          <div className="flex size-12 shrink-0 items-center justify-center rounded-full border border-ok-ink/25 bg-ok-bg text-ok-ink">
            <CheckCircle2 className="size-6" aria-hidden="true" />
          </div>

          <div className="space-y-1.5">
            <p className="text-[11px] font-semibold tracking-wider text-[#8f5936] uppercase">
              {isAr ? 'تأكيد استلام الطلب' : 'Order Confirmation'}
            </p>
            <h1 className="text-xl font-bold tracking-tight text-foreground sm:text-2xl">
              {isAr ? (
                <>
                  تم إنشاء طلبك (
                  <bdi dir="ltr" className="font-mono whitespace-nowrap">
                    {order.orderNumber}
                  </bdi>
                  ) بنجاح.
                </>
              ) : (
                `Order ${order.orderNumber} placed successfully.`
              )}
            </h1>
            <p className="text-sm text-muted-foreground">{paymentNote}</p>
            <div className="flex flex-wrap items-center gap-x-4 gap-y-1 pt-1 text-xs text-muted-foreground">
              <span>
                {isAr ? 'التاريخ:' : 'Placed:'}{' '}
                <span className="font-medium text-foreground">
                  {formatDateTime(new Date(order.createdAtUtc), locale)}
                </span>
              </span>
              <span>
                {isAr ? 'الاستلام:' : 'Fulfillment:'}{' '}
                <span className="font-medium text-foreground">
                  {getFulfillmentModeLabel(order.fulfillmentMode, isAr)}
                </span>
              </span>
              <span>
                {isAr ? 'الدفع:' : 'Payment:'}{' '}
                <span className="font-medium text-foreground">
                  {getPaymentStatusLabel(order.paymentStatus, isAr)}
                </span>
              </span>
            </div>
          </div>
        </div>

        <div className="flex flex-wrap items-center gap-2.5 lg:shrink-0">
          <Button type="button" variant="outline" onClick={onViewOrders} className="gap-1.5 bg-card">
            <span>{isAr ? 'عرض طلباتي' : 'View My Orders'}</span>
            <ArrowRight className="size-4 rtl:rotate-180" aria-hidden="true" />
          </Button>
          <Button type="button" onClick={onContinueShopping} className="gap-1.5">
            <ShoppingBag className="size-4" aria-hidden="true" />
            <span>{isAr ? 'متابعة التسوق' : 'Continue Shopping'}</span>
          </Button>
        </div>
      </CardContent>
    </Card>
  );
}
