import { useState } from 'react';
import { Clock, Printer } from 'lucide-react';
import {
  FulfillmentMode,
  FulfillmentStatus,
  OrderStatus,
  PaymentStatus,
  type OrderDto,
  type OrderStatusHistoryDto,
} from '@/api/contracts';
import Stepper, { Step } from '@/components/effects/Stepper';
import { Badge } from '@/components/ui/badge';
import { Button } from '@/components/ui/button';
import {
  Dialog,
  DialogContent,
  DialogDescription,
  DialogHeader,
  DialogTitle,
} from '@/components/ui/dialog';
import { formatDateTime, formatMoneyAmount, formatNumber } from '@/lib/format';
import { MerchantOrderRecoveryPanel } from './MerchantOrderRecoveryPanel';
import {
  getAttemptStatusPresentation,
  getDeliveryFailureCategoryLabel,
  getDeliveryFailureReasonLabel,
  getFulfillmentStatusPresentation,
  getItemReservationStatusLabel,
  getOrderStatusPresentation,
} from '../merchant-labels';
import { MerchantStatusBadge } from '../shared/MerchantStatusBadge';
import { MERCHANT_THEME_COLORS } from '../shared/merchant-theme-colors';
import { MerchantOrderPackingSlip } from './MerchantOrderPackingSlip';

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

function getHistoryEventTitle(entry: OrderStatusHistoryDto, isAr: boolean): string {
  if (entry.fromOrderStatus === null) {
    return isAr ? 'تم إنشاء الطلب' : 'Order Placed';
  }
  if (entry.fromOrderStatus !== entry.toOrderStatus) {
    if (entry.toOrderStatus === OrderStatus.Confirmed) return isAr ? 'تم تأكيد الطلب' : 'Order Confirmed';
    if (entry.toOrderStatus === OrderStatus.Rejected) return isAr ? 'تم رفض الطلب' : 'Order Rejected';
    if (entry.toOrderStatus === OrderStatus.Cancelled) return isAr ? 'تم إلغاء الطلب' : 'Order Cancelled';
    if (entry.toOrderStatus === OrderStatus.Completed) {
      return isAr ? 'اكتمل الطلب وتحصيل الدفع' : 'Order Completed & COD Collected';
    }
    return getOrderStatusPresentation(entry.toOrderStatus, isAr).label;
  }
  if (entry.fromFulfillmentStatus !== entry.toFulfillmentStatus) {
    if (entry.toFulfillmentStatus === FulfillmentStatus.Failed) {
      return isAr ? 'تعذر التوصيل' : 'Delivery Attempt Failed';
    }
    return isAr
      ? `تحديث التنفيذ: ${getFulfillmentStatusPresentation(entry.toFulfillmentStatus, true).label}`
      : `Fulfillment: ${getFulfillmentStatusPresentation(entry.toFulfillmentStatus, false).label}`;
  }
  return entry.note?.trim() || (isAr ? 'تحديث تشغيلي للطلب' : 'Order Operational Update');
}

function getActorRoleLabel(actorRole: string, isAr: boolean): string {
  switch (actorRole.toLowerCase()) {
    case 'customer':
      return isAr ? 'العميل' : 'Customer';
    case 'merchantowner':
    case 'merchant':
      return isAr ? 'صاحب المتجر' : 'Merchant';
    case 'system':
      return isAr ? 'النظام' : 'System';
    default:
      return actorRole;
  }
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
  const [showPackingSlip, setShowPackingSlip] = useState(false);

  return (
    <Dialog
      open={Boolean(detailsOrder)}
      onOpenChange={open => {
        if (!open) {
          setShowPackingSlip(false);
          onClose();
        }
      }}
    >
      <DialogContent className="rf-merchant-portal flex max-h-[88vh] flex-col gap-0 overflow-hidden p-0 sm:max-w-3xl">
        <DialogHeader className="shrink-0 px-4 pe-12 pt-5 pb-4 sm:px-6 sm:pt-6 print:hidden">
          <div className="flex flex-wrap items-start justify-between gap-3">
            <div className="flex flex-col gap-1">
              <DialogTitle className="flex flex-wrap items-center gap-2">
                <span>{isAr ? 'تفاصيل الطلب' : 'Order Details'}</span>
                {detailsOrder && (
                  <bdi dir="ltr" className="rounded-md border border-border bg-background px-2 py-0.5 font-mono text-sm text-primary">
                    {detailsOrder.orderNumber}
                  </bdi>
                )}
                {detailsOrder && (
                  <Badge variant="outline">
                    {detailsOrder.fulfillmentMode === FulfillmentMode.Delivery
                      ? isAr
                        ? 'توصيل'
                        : 'Delivery'
                      : isAr
                        ? 'استلام'
                        : 'Pickup'}
                  </Badge>
                )}
                {detailsOrder && (
                  <Badge variant="secondary">
                    {isAr ? 'الدفع عند الاستلام (COD)' : 'Cash on Delivery (COD)'}
                  </Badge>
                )}
              </DialogTitle>
              <DialogDescription>
                {detailsOrder && (
                  <>
                    {isAr ? 'تاريخ الإنشاء: ' : 'Created: '}
                    <span className="tabular-nums">
                      {formatDateTime(new Date(detailsOrder.createdAtUtc), locale, {
                        dateStyle: 'medium',
                        timeStyle: 'short',
                      })}
                    </span>
                    {' • '}
                    {detailsOrder.customerDisplayName ? (
                      <>
                        {isAr ? 'العميل: ' : 'Customer: '}
                        <span className="font-medium text-foreground">{detailsOrder.customerDisplayName}</span>
                      </>
                    ) : (
                      <>
                        {isAr ? 'العميل: ' : 'Customer: '}
                        <bdi dir="ltr" className="font-mono">
                          {detailsOrder.customerId.slice(0, 8)}…
                        </bdi>
                      </>
                    )}
                  </>
                )}
              </DialogDescription>
            </div>
            {detailsOrder && (
              <Button
                type="button"
                size="sm"
                variant="outline"
                onClick={() => setShowPackingSlip(prev => !prev)}
              >
                <Printer className="size-3.5" aria-hidden="true" />
                <span>
                  {showPackingSlip
                    ? isAr
                      ? 'العودة للتفاصيل'
                      : 'Back to Details'
                    : isAr
                      ? 'بوليصة التجهيز'
                      : 'Packing Slip'}
                </span>
              </Button>
            )}
          </div>
        </DialogHeader>

        {detailsOrder && showPackingSlip && (
          <div className="flex-1 overflow-y-auto px-6 py-4">
            <MerchantOrderPackingSlip
              slug={slug}
              order={detailsOrder}
              isAr={isAr}
              locale={locale}
              onClose={() => setShowPackingSlip(false)}
            />
          </div>
        )}

        {detailsOrder && !showPackingSlip && (
          <div className="flex flex-1 flex-col gap-5 overflow-y-auto px-4 py-4 text-sm sm:px-6">
            {detailsLoading && (
              <p role="status" className="text-xs text-muted-foreground">
                {isAr ? 'جارٍ تحديث بيانات الطلب...' : 'Refreshing order details...'}
              </p>
            )}

            {(() => {
              const isTerminalNegative =
                detailsOrder.orderStatus === OrderStatus.Rejected ||
                detailsOrder.orderStatus === OrderStatus.Cancelled ||
                detailsOrder.fulfillmentStatus === FulfillmentStatus.Failed;

              if (isTerminalNegative) {
                return (
                  <div className="rounded-xl border border-[var(--merchant-danger)]/40 bg-[var(--merchant-danger-soft)] px-3.5 py-2.5 text-xs text-[var(--merchant-danger)]">
                    {detailsOrder.orderStatus === OrderStatus.Rejected
                      ? (isAr ? 'تم رفض هذا الطلب من قبل التاجر.' : 'This order was rejected by the merchant.')
                      : detailsOrder.orderStatus === OrderStatus.Cancelled
                        ? (isAr ? 'تم إلغاء هذا الطلب.' : 'This order was cancelled.')
                        : (isAr ? 'تعثرت محاولة التوصيل — راجع لوحة الاسترداد أدناه.' : 'Delivery attempt failed — see recovery panel below.')}
                  </div>
                );
              }

              const step =
                detailsOrder.orderStatus === OrderStatus.Completed
                  ? 6
                  : detailsOrder.fulfillmentStatus === FulfillmentStatus.Delivered ||
                      detailsOrder.fulfillmentStatus === FulfillmentStatus.PickedUp
                    ? 4
                    : detailsOrder.fulfillmentStatus === FulfillmentStatus.Preparing ||
                        detailsOrder.fulfillmentStatus === FulfillmentStatus.OutForDelivery ||
                        detailsOrder.fulfillmentStatus === FulfillmentStatus.ReadyForPickup
                      ? 3
                      : detailsOrder.orderStatus === OrderStatus.Confirmed
                        ? 2
                        : 1;

              return (
                <div className="rounded-xl border border-border bg-background/60 p-3">
                  <Stepper
                    step={step}
                    indicator="numbers"
                    orientation="horizontal"
                    transition="fade"
                    linear={true}
                    disableStepIndicators={true}
                    showFooter={false}
                    theme="light"
                    accentColor={MERCHANT_THEME_COLORS.primary}
                    frame={false}
                    radius={10}
                    width="100%"
                  >
                    <Step title={isAr ? 'جديد' : 'Placed'} />
                    <Step title={isAr ? 'مؤكد' : 'Confirmed'} />
                    <Step title={isAr ? 'تجهيز' : 'Fulfilling'} />
                    <Step title={isAr ? 'مسلّم' : 'Delivered'} />
                    <Step title={isAr ? 'مكتمل' : 'Completed'} />
                  </Stepper>
                </div>
              );
            })()}

            <div className="grid grid-cols-2 gap-3 sm:grid-cols-4">
              <div className="rounded-[var(--radius-control)] border border-border bg-background p-3">
                <div className="text-[11px] font-medium text-muted-foreground">
                  {isAr ? 'حالة الطلب' : 'Order Status'}
                </div>
                <div className="mt-1.5">
                  <MerchantStatusBadge domain="order" state={detailsOrder.orderStatus} />
                </div>
              </div>
              <div className="rounded-[var(--radius-control)] border border-border bg-background p-3">
                <div className="text-[11px] font-medium text-muted-foreground">
                  {isAr ? 'التنفيذ' : 'Fulfillment'}
                </div>
                <div className="mt-1.5">
                  <MerchantStatusBadge domain="fulfillment" state={detailsOrder.fulfillmentStatus} />
                </div>
              </div>
              <div className="rounded-[var(--radius-control)] border border-border bg-background p-3">
                <div className="text-[11px] font-medium text-muted-foreground">
                  {isAr ? 'الدفع' : 'Payment'}
                </div>
                <div className="mt-1.5">
                  <MerchantStatusBadge domain="payment" state={detailsOrder.paymentStatus} />
                </div>
              </div>
              <div className="rounded-[var(--radius-control)] border border-border bg-background p-3">
                <div className="text-[11px] font-medium text-muted-foreground">
                  {isAr ? 'حالة الحجز' : 'Reservation'}
                </div>
                <div className="mt-1.5">
                  <MerchantStatusBadge domain="reservation" state={detailsOrder.reservationSummary} />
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

            <div className="flex flex-col gap-2">
              <h3 className="font-semibold text-foreground tabular-nums">
                {isAr ? 'عناصر الطلب' : 'Order Items'} (
                {formatNumber(detailsOrder.items.length, locale)})
              </h3>
              <div className="divide-y divide-border rounded-[var(--radius-control)] border border-border">
                {detailsOrder.items.map((item, idx) => (
                  <div
                    key={item.orderItemId || `${item.productId}-${idx}`}
                    className="flex flex-wrap items-center justify-between gap-2 p-2.5 text-xs"
                  >
                    <div className="flex min-w-0 flex-col gap-0.5">
                      <div className="font-semibold text-foreground">{item.productName}</div>
                      {item.variantSummary && (
                        <div className="text-[11px] font-medium text-muted-foreground">{item.variantSummary}</div>
                      )}
                      <div className="flex flex-wrap items-center gap-2 text-muted-foreground">
                        {item.sku && (
                          <span className="font-mono">
                            <bdi dir="ltr">{item.sku}</bdi>
                          </span>
                        )}
                        <span className="tabular-nums">
                          {formatNumber(item.quantity, locale)} ×{' '}
                          {formatMoneyAmount(item.unitPrice, locale, detailsOrder.currencyCode)}{' '}
                          <bdi dir="ltr">{detailsOrder.currencyCode}</bdi>
                        </span>
                        <Badge variant="outline">
                          {getItemReservationStatusLabel(item.reservationStatus, isAr)}
                        </Badge>
                      </div>
                    </div>
                    <div className="font-semibold text-foreground tabular-nums">
                      {formatMoneyAmount(item.lineTotal, locale, detailsOrder.currencyCode)}{' '}
                      <bdi dir="ltr">{detailsOrder.currencyCode}</bdi>
                    </div>
                  </div>
                ))}
              </div>
            </div>

            <div className="flex flex-col gap-1 rounded-[var(--radius-control)] bg-well/60 p-3 text-xs">
              <div className="flex justify-between gap-2">
                <span className="text-muted-foreground">
                  {isAr ? 'المجموع الفرعي' : 'Subtotal'}
                </span>
                <span className="tabular-nums">
                  {formatMoneyAmount(detailsOrder.subtotal, locale, detailsOrder.currencyCode)}{' '}
                  <bdi dir="ltr">{detailsOrder.currencyCode}</bdi>
                </span>
              </div>
              <div className="flex justify-between gap-2">
                <span className="text-muted-foreground">
                  {isAr ? 'رسوم التوصيل' : 'Delivery Fee'}
                </span>
                <span className="tabular-nums">
                  {formatMoneyAmount(
                    detailsOrder.deliveryFee,
                    locale,
                    detailsOrder.currencyCode
                  )}{' '}
                  <bdi dir="ltr">{detailsOrder.currencyCode}</bdi>
                </span>
              </div>
              <div className="flex justify-between gap-2 border-t border-border pt-1.5 text-sm font-bold text-foreground">
                <span>{isAr ? 'الإجمالي' : 'Total'}</span>
                <span className="tabular-nums">
                  {formatMoneyAmount(detailsOrder.total, locale, detailsOrder.currencyCode)}{' '}
                  <bdi dir="ltr">{detailsOrder.currencyCode}</bdi>
                </span>
              </div>
              <div className="flex justify-between text-[11px] text-muted-foreground pt-1">
                <span>
                  {detailsOrder.paymentStatus === PaymentStatus.Pending
                    ? isAr
                      ? 'المبلغ المطلوب تحصيله (COD)'
                      : 'COD Amount Due'
                    : detailsOrder.paymentStatus === PaymentStatus.Collected
                      ? isAr
                        ? 'حالة الدفع (COD)'
                        : 'COD Payment Status'
                      : isAr
                        ? 'حالة الدفع'
                        : 'Payment Status'}
                </span>
                <span className="font-medium text-foreground">
                  {detailsOrder.paymentStatus === PaymentStatus.Pending
                    ? `${formatMoneyAmount(detailsOrder.total, locale, detailsOrder.currencyCode)} ${detailsOrder.currencyCode}`
                    : detailsOrder.paymentStatus === PaymentStatus.Collected
                      ? isAr
                        ? 'تم التحصيل'
                        : 'Collected'
                      : isAr
                        ? 'ملغى'
                        : 'Voided'}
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
                        <div className="text-muted-foreground tabular-nums">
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

            <div className="flex flex-col gap-2">
              <h3 className="flex items-center gap-1.5 font-semibold text-foreground">
                <Clock className="size-4 text-muted-foreground" aria-hidden="true" />
                <span>{isAr ? 'السجل الزمني لحالة الطلب' : 'Order History Timeline'}</span>
              </h3>
              {!detailsOrder.history || detailsOrder.history.length === 0 ? (
                <p className="rounded-[var(--radius-control)] border border-border p-3 text-xs text-muted-foreground">
                  {isAr
                    ? 'لا توجد أحداث تاريخية مسجلة لهذا الطلب.'
                    : 'No historical status events recorded for this order.'}
                </p>
              ) : (
                <ol className="flex flex-col gap-2 rounded-[var(--radius-control)] border border-border p-3 text-xs">
                  {detailsOrder.history.map(entry => (
                    <li
                      key={entry.id}
                      className="flex flex-wrap items-start justify-between gap-2 border-b border-border/60 pb-2 last:border-b-0 last:pb-0"
                    >
                      <div className="flex flex-col gap-0.5">
                        <div className="font-semibold text-foreground">
                          {getHistoryEventTitle(entry, isAr)}
                        </div>
                        <div className="text-muted-foreground">
                          <span>{getActorRoleLabel(entry.actorRole, isAr)}</span>
                          {entry.actorDisplayName ? ` · ${entry.actorDisplayName}` : ''}
                        </div>
                        {entry.note && (
                          <div className="text-foreground/90">{entry.note}</div>
                        )}
                      </div>
                      <time
                        dateTime={entry.occurredAtUtc}
                        className="shrink-0 font-mono text-[11px] text-muted-foreground tabular-nums"
                      >
                        {formatDateTime(new Date(entry.occurredAtUtc), locale, {
                          dateStyle: 'short',
                          timeStyle: 'short',
                        })}
                      </time>
                    </li>
                  ))}
                </ol>
              )}
            </div>
          </div>
        )}
      </DialogContent>
    </Dialog>
  );
}
