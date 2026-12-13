import type { OrderDto } from '@/api/contracts';
import { Badge } from '@/components/ui/badge';
import {
  Dialog,
  DialogContent,
  DialogDescription,
  DialogHeader,
  DialogTitle,
} from '@/components/ui/dialog';
import { formatDateTime, formatMoneyAmount, formatNumber } from '@/lib/format';
import { MerchantOrderRecoveryPanel } from '../MerchantOrderRecoveryPanel';
import {
  getAttemptStatusPresentation,
  getDeliveryFailureCategoryLabel,
  getDeliveryFailureReasonLabel,
  getFulfillmentStatusPresentation,
  getItemReservationStatusLabel,
  getOrderReservationSummaryPresentation,
  getOrderStatusPresentation,
  getPaymentStatusPresentation,
} from '../merchant-labels';

interface MerchantOrderDetailDialogProps {
  slug: string;
  isAr: boolean;
  locale: string;
  detailsOrder: OrderDto | null;
  detailsLoading: boolean;
  onClose: () => void;
  onOrderUpdated: (updated: OrderDto) => void;
  onRefreshOrder: (orderId: string) => void;
}

export function MerchantOrderDetailDialog({
  slug,
  isAr,
  locale,
  detailsOrder,
  detailsLoading,
  onClose,
  onOrderUpdated,
  onRefreshOrder,
}: MerchantOrderDetailDialogProps) {
  return (
    <Dialog
      open={Boolean(detailsOrder)}
      onOpenChange={open => {
        if (!open) onClose();
      }}
    >
      <DialogContent className="sm:max-w-2xl">
        <DialogHeader>
          <DialogTitle className="flex flex-wrap items-center gap-2">
            <span>{isAr ? 'تفاصيل الطلب' : 'Order Details'}</span>
            {detailsOrder && (
              <bdi dir="ltr" className="font-mono text-base">
                {detailsOrder.orderNumber}
              </bdi>
            )}
          </DialogTitle>
          <DialogDescription>
            {detailsOrder && (
              <>
                {isAr ? 'تاريخ الإنشاء: ' : 'Created: '}
                {formatDateTime(new Date(detailsOrder.createdAtUtc), locale, {
                  dateStyle: 'medium',
                  timeStyle: 'short',
                })}
                {' • '}
                {isAr ? 'معرّف العميل: ' : 'Customer ID: '}
                <bdi dir="ltr" className="font-mono">
                  {detailsOrder.customerId}
                </bdi>
              </>
            )}
          </DialogDescription>
        </DialogHeader>

        {detailsOrder && (
          <div className="space-y-4 text-sm">
            {detailsLoading && (
              <p role="status" className="text-xs text-muted-foreground">
                {isAr ? 'جارٍ تحديث بيانات الطلب...' : 'Refreshing order details...'}
              </p>
            )}

            <div className="grid grid-cols-2 gap-2.5 rounded-[var(--radius-control)] bg-well p-3 sm:grid-cols-4">
              <div>
                <div className="text-xs text-muted-foreground">
                  {isAr ? 'حالة الطلب' : 'Order Status'}
                </div>
                <div className="mt-1">
                  <Badge
                    variant={getOrderStatusPresentation(detailsOrder.orderStatus, isAr).variant}
                  >
                    {getOrderStatusPresentation(detailsOrder.orderStatus, isAr).label}
                  </Badge>
                </div>
              </div>
              <div>
                <div className="text-xs text-muted-foreground">
                  {isAr ? 'التنفيذ' : 'Fulfillment'}
                </div>
                <div className="mt-1">
                  <Badge
                    variant={
                      getFulfillmentStatusPresentation(detailsOrder.fulfillmentStatus, isAr)
                        .variant
                    }
                  >
                    {
                      getFulfillmentStatusPresentation(detailsOrder.fulfillmentStatus, isAr)
                        .label
                    }
                  </Badge>
                </div>
              </div>
              <div>
                <div className="text-xs text-muted-foreground">
                  {isAr ? 'الدفع' : 'Payment'}
                </div>
                <div className="mt-1">
                  <Badge
                    variant={
                      getPaymentStatusPresentation(detailsOrder.paymentStatus, isAr).variant
                    }
                  >
                    {getPaymentStatusPresentation(detailsOrder.paymentStatus, isAr).label}
                  </Badge>
                </div>
              </div>
              <div>
                <div className="text-xs text-muted-foreground">
                  {isAr ? 'حالة الحجز' : 'Reservation'}
                </div>
                <div className="mt-1">
                  <Badge
                    variant={
                      getOrderReservationSummaryPresentation(
                        detailsOrder.reservationSummary,
                        isAr
                      ).variant
                    }
                  >
                    {
                      getOrderReservationSummaryPresentation(
                        detailsOrder.reservationSummary,
                        isAr
                      ).label
                    }
                  </Badge>
                </div>
              </div>
            </div>

            {(detailsOrder.customerPhone ||
              detailsOrder.deliveryAddress ||
              detailsOrder.deliveryZoneName ||
              detailsOrder.cancellationReason) && (
              <div className="space-y-1.5 rounded-[var(--radius-control)] border border-border p-3 text-xs">
                {detailsOrder.customerPhone && (
                  <div>
                    <span className="font-semibold text-foreground">
                      {isAr ? 'هاتف العميل:' : 'Customer Phone:'}
                    </span>{' '}
                    <a
                      href={`tel:${detailsOrder.customerPhone}`}
                      dir="ltr"
                      className="text-primary underline-offset-2 hover:underline"
                    >
                      {detailsOrder.customerPhone}
                    </a>
                  </div>
                )}
                {detailsOrder.deliveryZoneName && (
                  <div>
                    <span className="font-semibold text-foreground">
                      {isAr ? 'منطقة التوصيل:' : 'Delivery Zone:'}
                    </span>{' '}
                    {detailsOrder.deliveryZoneName}
                  </div>
                )}
                {detailsOrder.deliveryAddress && (
                  <div>
                    <span className="font-semibold text-foreground">
                      {isAr ? 'عنوان التوصيل:' : 'Delivery Address:'}
                    </span>{' '}
                    {detailsOrder.deliveryAddress}
                  </div>
                )}
                {detailsOrder.cancellationReason && (
                  <div className="text-destructive">
                    <span className="font-semibold">
                      {isAr ? 'سبب الإلغاء / الرفض:' : 'Rejection / Cancellation Reason:'}
                    </span>{' '}
                    {detailsOrder.cancellationReason}
                  </div>
                )}
              </div>
            )}

            <div className="space-y-2">
              <h3 className="font-semibold text-foreground">
                {isAr ? 'عناصر الطلب' : 'Order Items'} (
                {formatNumber(detailsOrder.items.length, locale)})
              </h3>
              <div className="divide-y divide-border rounded-[var(--radius-control)] border border-border">
                {detailsOrder.items.map((item, idx) => (
                  <div
                    key={item.orderItemId || `${item.productId}-${idx}`}
                    className="flex flex-wrap items-center justify-between gap-2 p-2.5 text-xs"
                  >
                    <div className="space-y-0.5">
                      <div className="font-semibold text-foreground">{item.productName}</div>
                      <div className="flex flex-wrap items-center gap-2 text-muted-foreground">
                        {item.sku && (
                          <span className="font-mono">
                            <bdi dir="ltr">{item.sku}</bdi>
                          </span>
                        )}
                        <span>
                          {formatNumber(item.quantity, locale)} ×{' '}
                          {formatMoneyAmount(item.unitPrice, locale, detailsOrder.currencyCode)}{' '}
                          <bdi dir="ltr">{detailsOrder.currencyCode}</bdi>
                        </span>
                        <Badge variant="outline">
                          {getItemReservationStatusLabel(item.reservationStatus, isAr)}
                        </Badge>
                      </div>
                    </div>
                    <div className="font-semibold text-foreground">
                      {formatMoneyAmount(item.lineTotal, locale, detailsOrder.currencyCode)}{' '}
                      <bdi dir="ltr">{detailsOrder.currencyCode}</bdi>
                    </div>
                  </div>
                ))}
              </div>
            </div>

            <div className="space-y-1 rounded-[var(--radius-control)] bg-well/60 p-3 text-xs">
              <div className="flex justify-between">
                <span className="text-muted-foreground">
                  {isAr ? 'المجموع الفرعي' : 'Subtotal'}
                </span>
                <span>
                  {formatMoneyAmount(detailsOrder.subtotal, locale, detailsOrder.currencyCode)}{' '}
                  <bdi dir="ltr">{detailsOrder.currencyCode}</bdi>
                </span>
              </div>
              <div className="flex justify-between">
                <span className="text-muted-foreground">
                  {isAr ? 'رسوم التوصيل' : 'Delivery Fee'}
                </span>
                <span>
                  {formatMoneyAmount(
                    detailsOrder.deliveryFee,
                    locale,
                    detailsOrder.currencyCode
                  )}{' '}
                  <bdi dir="ltr">{detailsOrder.currencyCode}</bdi>
                </span>
              </div>
              <div className="flex justify-between border-t border-border pt-1.5 text-sm font-bold text-foreground">
                <span>{isAr ? 'الإجمالي' : 'Total'}</span>
                <span>
                  {formatMoneyAmount(detailsOrder.total, locale, detailsOrder.currencyCode)}{' '}
                  <bdi dir="ltr">{detailsOrder.currencyCode}</bdi>
                </span>
              </div>
            </div>

            {detailsOrder.fulfillmentAttempts && detailsOrder.fulfillmentAttempts.length > 0 && (
              <div className="space-y-2">
                <h3 className="font-semibold text-foreground">
                  {isAr ? 'محاولات التوصيل والتنفيذ' : 'Fulfillment Attempts'}
                </h3>
                <div className="space-y-2">
                  {detailsOrder.fulfillmentAttempts.map((att, idx) => {
                    const attPres = getAttemptStatusPresentation(att.status, isAr);
                    const reasonLabel = getDeliveryFailureReasonLabel(
                      att.failureReasonCode,
                      isAr
                    );
                    const catLabel = getDeliveryFailureCategoryLabel(att.failureCategory, isAr);
                    return (
                      <div
                        key={att.id}
                        className="rounded-[var(--radius-control)] border border-border p-3 text-xs space-y-1"
                      >
                        <div className="flex flex-wrap items-center justify-between gap-2">
                          <span className="font-semibold text-foreground">
                            {isAr ? 'محاولة رقم' : 'Attempt #'}{' '}
                            {formatNumber(att.attemptNumber ?? idx + 1, locale)}
                          </span>
                          <div className="flex items-center gap-1.5">
                            {att.isActive && (
                              <Badge variant="secondary">
                                {isAr ? 'نشطة' : 'Active'}
                              </Badge>
                            )}
                            <Badge variant={attPres.variant}>{attPres.label}</Badge>
                          </div>
                        </div>
                        <div className="text-muted-foreground">
                          {isAr ? 'التجهيز:' : 'Prepared:'}{' '}
                          {formatDateTime(new Date(att.preparedAtUtc), locale, {
                            dateStyle: 'short',
                            timeStyle: 'short',
                          })}
                          {att.dispatchedAtUtc && (
                            <>
                              {' • '}
                              {isAr ? 'الإرسال:' : 'Dispatched:'}{' '}
                              {formatDateTime(new Date(att.dispatchedAtUtc), locale, {
                                dateStyle: 'short',
                                timeStyle: 'short',
                              })}
                            </>
                          )}
                          {att.deliveredAtUtc && (
                            <>
                              {' • '}
                              {isAr ? 'التسليم:' : 'Delivered:'}{' '}
                              {formatDateTime(new Date(att.deliveredAtUtc), locale, {
                                dateStyle: 'short',
                                timeStyle: 'short',
                              })}
                            </>
                          )}
                        </div>
                        {reasonLabel && (
                          <div className="text-destructive">
                            {reasonLabel}
                            {catLabel ? ` (${catLabel})` : ''}
                            {att.failureNote ? ` — ${att.failureNote}` : ''}
                          </div>
                        )}
                        {att.resolutionNote && (
                          <div className="text-ok-ink">
                            {isAr ? 'التصحيح:' : 'Resolution:'} {att.resolutionNote}
                          </div>
                        )}
                      </div>
                    );
                  })}
                </div>
              </div>
            )}

            <MerchantOrderRecoveryPanel
              slug={slug}
              order={detailsOrder}
              onOrderUpdated={onOrderUpdated}
              onRefreshOrder={() => onRefreshOrder(detailsOrder.id)}
            />
          </div>
        )}
      </DialogContent>
    </Dialog>
  );
}
