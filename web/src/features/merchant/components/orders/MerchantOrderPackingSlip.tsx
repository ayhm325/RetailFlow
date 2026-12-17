import { Printer, X } from 'lucide-react';
import { FulfillmentMode, PaymentStatus, type OrderDto } from '@/api/contracts';
import { Button } from '@/components/ui/button';
import { formatDateTime, formatMoneyAmount, formatNumber } from '@/lib/format';
import { getFulfillmentStatusPresentation, getOrderStatusPresentation } from '../merchant-labels';

interface MerchantOrderPackingSlipProps {
  slug: string;
  order: OrderDto;
  isAr: boolean;
  locale: string;
  onClose?: () => void;
  embedded?: boolean;
}

export function MerchantOrderPackingSlip({
  slug,
  order,
  isAr,
  locale,
  onClose,
  embedded = false,
}: MerchantOrderPackingSlipProps) {
  const isDelivery = order.fulfillmentMode === FulfillmentMode.Delivery;
  const totalUnits = order.items.reduce((sum, item) => sum + item.quantity, 0);

  return (
    <div
      className="rf-packing-slip-sheet space-y-4 rounded-[var(--radius-card)] border border-border bg-card p-5 text-foreground"
      dir={isAr ? 'rtl' : 'ltr'}
      data-testid="packing-slip-sheet"
    >
      {!embedded && (
        <div className="flex flex-wrap items-center justify-between gap-2 border-b border-border pb-3 print:hidden">
          <div>
            <h3 className="text-sm font-semibold">
              {isAr ? 'معاينة بوليصة التجهيز' : 'Packing Slip Preview'}
            </h3>
            <p className="text-xs text-muted-foreground">
              {isAr
                ? 'مستند تجهيز تشغيلي مستند إلى بيانات الطلب التاريخية.'
                : 'Operational fulfillment slip rendered from persisted order snapshots.'}
            </p>
          </div>
          <div className="flex items-center gap-2">
            <Button
              type="button"
              size="sm"
              variant="default"
              onClick={() => window.print()}
            >
              <Printer className="size-3.5" aria-hidden="true" />
              <span>{isAr ? 'طباعة' : 'Print'}</span>
            </Button>
            {onClose && (
              <Button
                type="button"
                size="sm"
                variant="outline"
                onClick={onClose}
              >
                <X className="size-3.5" aria-hidden="true" />
                <span>{isAr ? 'رجوع للتفاصيل' : 'Back to Details'}</span>
              </Button>
            )}
          </div>
        </div>
      )}

      {/* Printable Header */}
      <div className="flex flex-wrap items-start justify-between gap-4 border-b border-border pb-4">
        <div className="space-y-1">
          <div className="text-xs uppercase tracking-wider text-muted-foreground">
            {isAr ? 'بوليصة تجهيز الطلب' : 'PACKING SLIP'}
          </div>
          <div className="text-lg font-bold">
            <bdi dir="ltr">{slug}</bdi>
          </div>
          <div className="text-xs text-muted-foreground">
            {isAr ? 'طريقة التنفيذ:' : 'Fulfillment Mode:'}{' '}
            <strong className="text-foreground">
              {isDelivery ? (isAr ? 'توصيل' : 'Delivery') : isAr ? 'استلام من المتجر' : 'Pickup'}
            </strong>
          </div>
        </div>

        <div className="space-y-1 text-end">
          <div className="font-mono text-base font-bold">
            <bdi dir="ltr">{order.orderNumber}</bdi>
          </div>
          <div className="text-xs text-muted-foreground">
            {formatDateTime(new Date(order.createdAtUtc), locale, {
              dateStyle: 'medium',
              timeStyle: 'short',
            })}
          </div>
          <div className="text-xs text-muted-foreground">
            {getOrderStatusPresentation(order.orderStatus, isAr).label} ·{' '}
            {getFulfillmentStatusPresentation(order.fulfillmentStatus, isAr).label}
          </div>
        </div>
      </div>

      {/* Recipient / Fulfillment Destination */}
      <div className="grid gap-3 rounded-[var(--radius-control)] border border-border p-3 text-xs sm:grid-cols-2">
        <div className="space-y-1">
          <div className="font-semibold text-muted-foreground">
            {isAr ? 'بيانات العميل' : 'Recipient'}
          </div>
          {order.customerDisplayName && (
            <div className="font-semibold text-foreground">{order.customerDisplayName}</div>
          )}
          {order.customerPhone && (
            <div className="font-mono">
              <bdi dir="ltr">{order.customerPhone}</bdi>
            </div>
          )}
        </div>
        <div className="space-y-1">
          <div className="font-semibold text-muted-foreground">
            {isDelivery
              ? isAr
                ? 'عنوان التوصيل'
                : 'Delivery Destination'
              : isAr
                ? 'تفاصيل الاستلام'
                : 'Pickup Details'}
          </div>
          {isDelivery ? (
            <>
              {order.deliveryZoneName && (
                <div className="font-medium text-foreground">{order.deliveryZoneName}</div>
              )}
              <div className="text-foreground">
                {order.deliveryAddress || (isAr ? 'غير محدد' : 'Not specified')}
              </div>
            </>
          ) : (
            <div className="text-foreground">
              {isAr ? 'استلام العميل من موقع المتجر' : 'Customer pickup at store location'}
            </div>
          )}
        </div>
      </div>

      {/* Items Table */}
      <div className="overflow-x-auto">
        <table className="w-full border-collapse text-xs">
          <thead className="border-b border-border text-muted-foreground [display:table-header-group]">
            <tr>
              <th className="py-2 text-start font-medium">#</th>
              <th className="py-2 text-start font-medium">{isAr ? 'المنتج' : 'Item'}</th>
              <th className="py-2 text-start font-medium">SKU</th>
              <th className="py-2 text-end font-medium">{isAr ? 'الكمية' : 'Qty'}</th>
            </tr>
          </thead>
          <tbody className="divide-y divide-border">
            {order.items.map((item, idx) => (
              <tr key={item.orderItemId || `${item.productId}-${idx}`} className="break-inside-avoid">
                <td className="py-2 pe-2 font-mono text-muted-foreground tabular-nums">
                  {formatNumber(idx + 1, locale)}
                </td>
                <td className="py-2 pe-3 font-medium text-foreground">
                  <div>{item.productName}</div>
                  {item.variantSummary && (
                    <div className="text-[11px] font-normal text-muted-foreground">{item.variantSummary}</div>
                  )}
                </td>
                <td className="py-2 pe-3 font-mono text-muted-foreground">
                  {item.sku ? <bdi dir="ltr">{item.sku}</bdi> : '—'}
                </td>
                <td className="py-2 text-end font-semibold tabular-nums">
                  {formatNumber(item.quantity, locale)}
                </td>
              </tr>
            ))}
          </tbody>
        </table>
      </div>

      {/* Footer & COD Collection Notice */}
      <div className="flex flex-wrap items-center justify-between gap-3 border-t border-border pt-3 text-xs">
        <div className="text-muted-foreground">
          {isAr
            ? `إجمالي الوحدات: ${formatNumber(totalUnits, locale)}`
            : `Total units: ${formatNumber(totalUnits, locale)}`}
        </div>
        <div className="font-semibold">
          {order.paymentStatus === PaymentStatus.Pending ? (
            <span>
              {isAr ? 'المبلغ المطلوب تحصيله عند التسليم (COD): ' : 'COD Amount Due upon Delivery: '}
              {formatMoneyAmount(order.total, locale, order.currencyCode)}{' '}
              <bdi dir="ltr">{order.currencyCode}</bdi>
            </span>
          ) : order.paymentStatus === PaymentStatus.Collected ? (
            <span>
              {isAr ? 'حالة الدفع: تم التحصيل (COD)' : 'Payment Status: Collected (COD)'}
            </span>
          ) : (
            <span>
              {isAr ? 'حالة الدفع: ملغى' : 'Payment Status: Voided'}
            </span>
          )}
        </div>
      </div>
    </div>
  );
}
