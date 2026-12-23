import { useEffect, useRef, useState } from 'react';
import {
  AlertTriangle,
  CheckCircle2,
  MapPin,
  RotateCcw,
  ShieldAlert,
  XCircle,
} from 'lucide-react';
import { ApiError } from '@/api/client';
import {
  DeliveryFailureCategory,
  FulfillmentAttemptStatus,
  FulfillmentMode,
  FulfillmentStatus,
  InventoryReservationStatus,
  OrderStatus,
  ReturnDisposition,
  type MerchantDeliveryZoneDto,
  type OrderDto,
} from '@/api/contracts';
import { merchantApi } from '@/api/endpoints';
import { ApiErrorBanner } from '@/components/shared/ApiErrorBanner';
import { Badge } from '@/components/ui/badge';
import { Button } from '@/components/ui/button';
import {
  Dialog,
  DialogContent,
  DialogDescription,
  DialogFooter,
  DialogHeader,
  DialogTitle,
} from '@/components/ui/dialog';
import { Input } from '@/components/ui/input';
import { Label } from '@/components/ui/label';
import {
  Select,
  SelectContent,
  SelectItem,
  SelectTrigger,
  SelectValue,
} from '@/components/ui/select';
import { Textarea } from '@/components/ui/textarea';
import { useAppPreferences } from '@/lib/app-preferences';
import { formatNumber } from '@/lib/format';
import {
  getDeliveryFailureReasonLabel,
  isConcurrencyConflictError,
  toApiError,
} from '../merchant-labels';

interface MerchantOrderRecoveryPanelProps {
  slug: string;
  order: OrderDto;
  onOrderUpdated: (updated: OrderDto) => void;
  onRefreshOrder?: () => void;
}

function getDispositionLabel(disp: ReturnDisposition, isAr: boolean): string {
  switch (disp) {
    case ReturnDisposition.Restockable:
      return isAr ? 'صالح لإعادة التخزين' : 'Restockable';
    case ReturnDisposition.Damaged:
      return isAr ? 'تالف' : 'Damaged';
    case ReturnDisposition.Lost:
      return isAr ? 'مفقود' : 'Lost';
    case ReturnDisposition.Pending:
      return isAr ? 'بانتظار التسوية' : 'Pending';
    default:
      return isAr ? 'غير مطلوب' : 'Not Required';
  }
}

export function MerchantOrderRecoveryPanel({
  slug,
  order,
  onOrderUpdated,
  onRefreshOrder,
}: MerchantOrderRecoveryPanelProps) {
  const { isAr, locale } = useAppPreferences();
  const [zones, setZones] = useState<MerchantDeliveryZoneDto[]>([]);
  const [zoneId, setZoneId] = useState(order.deliveryZoneId ?? '');
  const [address, setAddress] = useState(order.deliveryAddress ?? '');
  const [correctionNote, setCorrectionNote] = useState('');
  const [retryNote, setRetryNote] = useState('');
  const [retryConfirmOpen, setRetryConfirmOpen] = useState(false);
  const [cancelReason, setCancelReason] = useState('');
  const [cancelConfirmOpen, setCancelConfirmOpen] = useState(false);
  const [dispositions, setDispositions] = useState<Record<string, ReturnDisposition>>({});
  const [dispositionNotes, setDispositionNotes] = useState<Record<string, string>>({});
  const [busyAction, setBusyAction] = useState<string | null>(null);
  const busyActionRef = useRef(false);
  const pendingRetryRef = useRef<{ scopeKey: string; idempotencyKey: string; note: string | null } | null>(null);
  const [validationError, setValidationError] = useState<string | null>(null);
  const [error, setError] = useState<ApiError | null>(null);
  const [feedback, setFeedback] = useState<string | null>(null);

  const attempts = order.fulfillmentAttempts ?? [];
  const latestFailedAttempt = [...attempts]
    .filter(a => a.status === FulfillmentAttemptStatus.Failed)
    .sort((a, b) => (b.attemptNumber ?? 0) - (a.attemptNumber ?? 0))[0];

  // Order.UpdateDeliveryDestination: OrderStatus == Confirmed && FulfillmentMode == Delivery && FulfillmentStatus == Failed
  const canUpdateDestination =
    order.orderStatus === OrderStatus.Confirmed &&
    order.fulfillmentMode === FulfillmentMode.Delivery &&
    order.fulfillmentStatus === FulfillmentStatus.Failed;

  // Order.ResolveDeliveryCorrection: OrderStatus == Confirmed && FulfillmentStatus == Failed && latestFailed RequiresCorrection && !resolvedAtUtc
  const canResolveCorrection =
    order.orderStatus === OrderStatus.Confirmed &&
    order.fulfillmentStatus === FulfillmentStatus.Failed &&
    Boolean(
      latestFailedAttempt &&
        latestFailedAttempt.failureCategory === DeliveryFailureCategory.RequiresCorrection &&
        !latestFailedAttempt.resolvedAtUtc
    );

  // Order.RetryDelivery preconditions
  const physicalAttemptCount = attempts.filter(a => a.attemptNumber !== null).length;
  const hasActiveAttempt = attempts.some(a => a.isActive);
  const allReservationsActive = order.items.every(
    i => i.reservationStatus === InventoryReservationStatus.Active
  );

  let retryBlockedReason: string | null = null;
  if (
    order.orderStatus === OrderStatus.Confirmed &&
    order.fulfillmentMode === FulfillmentMode.Delivery &&
    order.fulfillmentStatus === FulfillmentStatus.Failed &&
    latestFailedAttempt
  ) {
    if (latestFailedAttempt.failureCategory === DeliveryFailureCategory.NonRecoverable) {
      retryBlockedReason = isAr
        ? 'لا يمكن إعادة التوصيل لأن سبب الفشل غير قابل للاسترداد (NonRecoverable).'
        : 'Delivery retry is blocked because the failure is NonRecoverable.';
    } else if (
      latestFailedAttempt.failureCategory === DeliveryFailureCategory.RequiresCorrection &&
      !latestFailedAttempt.resolvedAtUtc
    ) {
      retryBlockedReason = isAr
        ? 'يجب اعتماد تصحيح التوصيل أولاً قبل بدء محاولة إعادة توصيل جديدة.'
        : 'Resolve the delivery correction before initiating a delivery retry.';
    } else if (physicalAttemptCount >= 3) {
      retryBlockedReason = isAr
        ? 'تم الوصول للحد الأقصى لمحاولات التوصيل (3 محاولات).'
        : 'Maximum physical delivery attempts (3) reached.';
    } else if (!allReservationsActive) {
      retryBlockedReason = isAr
        ? 'لا يمكن إعادة التوصيل حتى تكون جميع حجوزات المخزون نشطة.'
        : 'Cannot retry delivery until all order items have Active inventory reservations.';
    } else if (hasActiveAttempt) {
      retryBlockedReason = isAr
        ? 'توجد محاولة توصيل نشطة بالفعل.'
        : 'An active delivery attempt already exists.';
    }
  }

  const canRetryDelivery =
    order.orderStatus === OrderStatus.Confirmed &&
    order.fulfillmentMode === FulfillmentMode.Delivery &&
    order.fulfillmentStatus === FulfillmentStatus.Failed &&
    Boolean(latestFailedAttempt) &&
    retryBlockedReason === null;

  // Order.CancelByMerchantOrTimeout: (Pending || Confirmed) && !(Delivered || PickedUp)
  const canCancelByMerchant =
    (order.orderStatus === OrderStatus.Pending || order.orderStatus === OrderStatus.Confirmed) &&
    order.fulfillmentStatus !== FulfillmentStatus.Delivered &&
    order.fulfillmentStatus !== FulfillmentStatus.PickedUp;

  // Order.ResolveInventoryDisposition: attempt in (Failed || Cancelled) with Pending items
  const dispositionAttempts = attempts.filter(
    a =>
      (a.status === FulfillmentAttemptStatus.Failed ||
        a.status === FulfillmentAttemptStatus.Cancelled) &&
      a.items.length > 0
  );

  useEffect(() => {
    if (!canUpdateDestination) return;
    const controller = new AbortController();
    merchantApi
      .getDeliveryZones(slug, controller.signal)
      .then(res => {
        if (!controller.signal.aborted) {
          setZones(res.filter(z => z.isEnabled));
        }
      })
      .catch(() => {});
    return () => controller.abort();
  }, [slug, canUpdateDestination]);

  if (
    !canUpdateDestination &&
    !canResolveCorrection &&
    !canRetryDelivery &&
    !retryBlockedReason &&
    dispositionAttempts.length === 0 &&
    !canCancelByMerchant
  ) {
    return null;
  }

  const runAction = async (
    actionKey: string,
    successMessage: string,
    fn: () => Promise<OrderDto>
  ): Promise<boolean> => {
    if (busyActionRef.current || busyAction !== null) return false;
    busyActionRef.current = true;
    setBusyAction(actionKey);
    setValidationError(null);
    setError(null);
    setFeedback(null);
    try {
      const updated = await fn();
      onOrderUpdated(updated);
      setFeedback(successMessage);
      return true;
    } catch (err) {
      const apiErr = toApiError(err, isAr ? 'تعذر تنفيذ الإجراء.' : 'Recovery action failed.');
      setError(apiErr);
      if (isConcurrencyConflictError(apiErr) || apiErr.status === 409) {
        onRefreshOrder?.();
      }
      return false;
    } finally {
      busyActionRef.current = false;
      setBusyAction(null);
    }
  };

  return (
    <div className="flex flex-col gap-4 border-t border-border pt-4">
      <h3 className="flex items-center gap-2 text-sm font-bold text-foreground">
        <ShieldAlert className="size-4 text-primary" aria-hidden="true" />
        <span>{isAr ? 'عمليات الاسترداد ومعالجة الاستثناءات' : 'Exception & Recovery Operations'}</span>
      </h3>

      <ApiErrorBanner error={error} />
      {validationError && (
        <p role="alert" className="text-xs font-medium text-destructive">
          {validationError}
        </p>
      )}
      {feedback && (
        <div
          role="status"
          className="flex items-center gap-2 rounded-[var(--radius-control)] border border-ok-ink/25 bg-ok-bg px-3 py-2 text-xs font-semibold text-ok-ink"
        >
          <CheckCircle2 className="size-4 shrink-0" aria-hidden="true" />
          <span>{feedback}</span>
        </div>
      )}

      {canUpdateDestination && (
        <div className="flex flex-col gap-2 rounded-[var(--radius-control)] border border-border/70 p-3 text-xs">
          <div className="flex flex-wrap items-center justify-between gap-2">
            <p className="flex items-center gap-1.5 font-semibold text-foreground">
              <MapPin className="size-3.5 text-primary" aria-hidden="true" />
              <span>{isAr ? 'تحديث وجهة توصيل الطلب' : 'Update Order Delivery Destination'}</span>
            </p>
            <span className="text-muted-foreground">
              {isAr ? 'يؤثر على هذا الطلب فقط' : 'Applies to this order only'}
            </span>
          </div>
          <div className="grid grid-cols-1 gap-2 sm:grid-cols-2">
            <div className="space-y-1">
              <Label>{isAr ? 'منطقة التوصيل' : 'Delivery Zone'}</Label>
              <Select value={zoneId} onValueChange={setZoneId}>
                <SelectTrigger aria-label={isAr ? 'منطقة التوصيل' : 'Delivery Zone'}>
                  <SelectValue placeholder={isAr ? 'اختر المنطقة' : 'Select zone'} />
                </SelectTrigger>
                <SelectContent>
                  {zones.map(z => (
                    <SelectItem key={z.id} value={z.id}>
                      {z.name} ({formatNumber(z.flatFee, locale)})
                    </SelectItem>
                  ))}
                </SelectContent>
              </Select>
            </div>
            <div className="space-y-1">
              <Label htmlFor="recDestAddr">{isAr ? 'عنوان التوصيل' : 'Delivery Address'}</Label>
              <Input
                id="recDestAddr"
                value={address}
                onChange={e => setAddress(e.target.value)}
              />
            </div>
          </div>
          <div className="flex flex-wrap gap-2">
            <Button
              size="sm"
              variant="outline"
              disabled={busyAction !== null}
              onClick={() => {
                if (!zoneId || !address.trim()) {
                  setValidationError(
                    isAr
                      ? 'منطقة التوصيل والعنوان مطلوبان.'
                      : 'Delivery zone and address are required.'
                  );
                  return;
                }
                void runAction(
                  'dest',
                  isAr ? 'تم تحديث وجهة توصيل الطلب.' : 'Order delivery destination updated.',
                  () =>
                    merchantApi.updateDeliveryDestination(
                      slug,
                      order.id,
                      { deliveryZoneId: zoneId, deliveryAddress: address.trim() },
                      order.version
                    )
                );
              }}
            >
              {busyAction === 'dest'
                ? isAr
                  ? 'جارٍ الحفظ...'
                  : 'Saving...'
                : isAr
                  ? 'حفظ الوجهة'
                  : 'Save Destination'}
            </Button>
            {(zoneId !== (order.deliveryZoneId ?? '') || address !== (order.deliveryAddress ?? '')) && (
              <Button
                size="sm"
                variant="ghost"
                disabled={busyAction !== null}
                onClick={() => {
                  setZoneId(order.deliveryZoneId ?? '');
                  setAddress(order.deliveryAddress ?? '');
                  setValidationError(null);
                }}
              >
                {isAr ? 'تراجع' : 'Reset'}
              </Button>
            )}
          </div>
        </div>
      )}

      {canResolveCorrection && latestFailedAttempt && (
        <div className="flex flex-col gap-2 rounded-[var(--radius-control)] border border-warn-ink/30 bg-warn-bg/30 p-3 text-xs">
          <p className="font-semibold text-foreground">
            {isAr ? 'اعتماد تصحيح بيانات التوصيل' : 'Resolve Delivery Correction'}
          </p>
          <p className="text-muted-foreground">
            {getDeliveryFailureReasonLabel(latestFailedAttempt.failureReasonCode, isAr)}
            {latestFailedAttempt.failureNote ? ` — ${latestFailedAttempt.failureNote}` : ''}
          </p>
          <Label htmlFor="recCorrectionNote">{isAr ? 'ملاحظة التصحيح' : 'Resolution Note'}</Label>
          <Textarea
            id="recCorrectionNote"
            value={correctionNote}
            onChange={e => setCorrectionNote(e.target.value)}
          />
          <Button
            size="sm"
            disabled={busyAction !== null}
            onClick={() => {
              if (!correctionNote.trim()) {
                setValidationError(
                  isAr ? 'ملاحظة التصحيح مطلوبة.' : 'Resolution note is required.'
                );
                return;
              }
              void runAction(
                'correction',
                isAr ? 'تم تسجيل تصحيح التوصيل.' : 'Delivery correction resolved.',
                () =>
                  merchantApi.resolveDeliveryCorrection(
                    slug,
                    order.id,
                    correctionNote.trim(),
                    order.version
                  )
              );
            }}
          >
            {busyAction === 'correction'
              ? isAr
                ? 'جارٍ الاعتماد...'
                : 'Resolving...'
              : isAr
                ? 'اعتماد التصحيح'
                : 'Resolve Correction'}
          </Button>
        </div>
      )}

      {retryBlockedReason && (
        <div
          role="status"
          className="flex items-center gap-2 rounded-[var(--radius-control)] border border-warn-ink/30 bg-warn-bg px-3 py-2 text-xs text-warn-ink"
        >
          <AlertTriangle className="size-4 shrink-0" aria-hidden="true" />
          <span>{retryBlockedReason}</span>
        </div>
      )}

      {canRetryDelivery && latestFailedAttempt && (
        <div className="flex flex-col gap-2 rounded-[var(--radius-control)] border border-border/70 p-3 text-xs">
          <p className="flex items-center gap-1.5 font-semibold text-foreground">
            <RotateCcw className="size-3.5 text-primary" aria-hidden="true" />
            <span>{isAr ? 'إعادة محاولة التوصيل' : 'Retry Delivery'}</span>
          </p>
          <p className="text-muted-foreground">
            {isAr
              ? `آخر محاولة فاشلة: #${formatNumber(latestFailedAttempt.attemptNumber ?? 1, locale)} (${getDeliveryFailureReasonLabel(latestFailedAttempt.failureReasonCode, isAr) ?? ''}).`
              : `Latest failed attempt: #${formatNumber(latestFailedAttempt.attemptNumber ?? 1, locale)} (${getDeliveryFailureReasonLabel(latestFailedAttempt.failureReasonCode, isAr) ?? ''}).`}
          </p>
          <Label htmlFor="recRetryNote">{isAr ? 'ملاحظة (اختياري)' : 'Retry Note (optional)'}</Label>
          <Input
            id="recRetryNote"
            value={retryNote}
            onChange={e => setRetryNote(e.target.value)}
          />
          <Button
            size="sm"
            disabled={busyAction !== null}
            onClick={() => setRetryConfirmOpen(true)}
          >
            {isAr ? 'بدء إعادة التوصيل' : 'Initiate Delivery Retry'}
          </Button>
        </div>
      )}

      {dispositionAttempts.map(att => {
        const pendingItems = att.items.filter(i => i.returnDisposition === ReturnDisposition.Pending);
        const resolvedItems = att.items.filter(i => i.returnDisposition !== ReturnDisposition.Pending);
        return (
          <div
            key={`disp-${att.id}`}
            className="space-y-2 rounded-[var(--radius-control)] border border-border/70 p-3 text-xs"
          >
            <div className="flex flex-wrap items-center justify-between gap-2">
              <p className="font-semibold text-foreground">
                {isAr
                  ? `تسوية تصرف المخزون — محاولة #${formatNumber(att.attemptNumber ?? 1, locale)}`
                  : `Inventory Disposition — Attempt #${formatNumber(att.attemptNumber ?? 1, locale)}`}
              </p>
              <Badge variant={pendingItems.length > 0 ? 'warning' : 'success'}>
                {pendingItems.length > 0
                  ? isAr
                    ? `${formatNumber(pendingItems.length, locale)} بانتظار التسوية`
                    : `${formatNumber(pendingItems.length, locale)} pending`
                  : isAr
                    ? 'مكتمل'
                    : 'Resolved'}
              </Badge>
            </div>

            {resolvedItems.map(item => {
              const orderItem = order.items.find(oi => oi.orderItemId === item.orderItemId);
              return (
                <div
                  key={item.id}
                  className="flex flex-wrap items-center justify-between gap-2 rounded border border-border/50 bg-muted/20 p-2"
                >
                  <span>
                    {orderItem?.productName ?? item.productId} (×{formatNumber(item.quantity, locale)})
                  </span>
                  <Badge variant="outline">
                    {getDispositionLabel(item.returnDisposition, isAr)}
                    {item.resolutionNote ? ` — ${item.resolutionNote}` : ''}
                  </Badge>
                </div>
              );
            })}

            {pendingItems.length > 0 && (
              <>
                <div className="space-y-2">
                  {pendingItems.map(attItem => {
                    const orderItem = order.items.find(oi => oi.orderItemId === attItem.orderItemId);
                    const selectedDisp =
                      dispositions[attItem.orderItemId] ?? ReturnDisposition.Restockable;
                    return (
                      <div
                        key={attItem.id}
                        className="grid grid-cols-1 gap-2 rounded border border-border/60 p-2 sm:grid-cols-3"
                      >
                        <div>
                          <p className="font-medium">{orderItem?.productName ?? attItem.productId}</p>
                          <p className="text-muted-foreground">
                            {isAr ? 'الكمية:' : 'Qty:'} {formatNumber(attItem.quantity, locale)}
                          </p>
                        </div>
                        <Select
                          value={String(selectedDisp)}
                          onValueChange={v =>
                            setDispositions(prev => ({
                              ...prev,
                              [attItem.orderItemId]: Number(v) as ReturnDisposition,
                            }))
                          }
                        >
                          <SelectTrigger aria-label={isAr ? 'تصرف المخزون' : 'Disposition'}>
                            <SelectValue />
                          </SelectTrigger>
                          <SelectContent>
                            <SelectItem value={String(ReturnDisposition.Restockable)}>
                              {isAr ? 'صالح لإعادة التخزين' : 'Restockable'}
                            </SelectItem>
                            <SelectItem value={String(ReturnDisposition.Damaged)}>
                              {isAr ? 'تالف' : 'Damaged'}
                            </SelectItem>
                            <SelectItem value={String(ReturnDisposition.Lost)}>
                              {isAr ? 'مفقود' : 'Lost'}
                            </SelectItem>
                          </SelectContent>
                        </Select>
                        <Input
                          placeholder={isAr ? 'ملاحظة (اختياري)' : 'Note (optional)'}
                          value={dispositionNotes[attItem.orderItemId] ?? ''}
                          onChange={e =>
                            setDispositionNotes(prev => ({
                              ...prev,
                              [attItem.orderItemId]: e.target.value,
                            }))
                          }
                        />
                      </div>
                    );
                  })}
                </div>
                <Button
                  size="sm"
                  disabled={busyAction !== null}
                  onClick={() =>
                    void runAction(
                      `disposition-${att.id}`,
                      isAr ? 'تمت تسوية تصرف المخزون.' : 'Inventory disposition resolved.',
                      () =>
                        merchantApi.resolveInventoryDisposition(
                          slug,
                          order.id,
                          {
                            fulfillmentAttemptId: att.id,
                            items: pendingItems.map(i => ({
                              orderItemId: i.orderItemId,
                              disposition:
                                dispositions[i.orderItemId] ?? ReturnDisposition.Restockable,
                              note: dispositionNotes[i.orderItemId]?.trim() || null,
                            })),
                          },
                          order.version
                        )
                    )
                  }
                >
                  {busyAction === `disposition-${att.id}`
                    ? isAr
                      ? 'جارٍ التسوية...'
                      : 'Resolving...'
                    : isAr
                      ? 'اعتماد تسوية المخزون'
                      : 'Submit Disposition'}
                </Button>
              </>
            )}
          </div>
        );
      })}

      {canCancelByMerchant && (
        <div className="flex flex-col gap-2 rounded-[var(--radius-control)] border border-destructive/30 p-3 text-xs">
          <p className="flex items-center gap-1.5 font-semibold text-destructive">
            <XCircle className="size-3.5" aria-hidden="true" />
            <span>{isAr ? 'إلغاء الطلب من قِبل التاجر' : 'Cancel Order (Merchant)'}</span>
          </p>
          <Label htmlFor="recCancelReason">{isAr ? 'سبب الإلغاء' : 'Cancellation Reason'}</Label>
          <Textarea
            id="recCancelReason"
            value={cancelReason}
            onChange={e => setCancelReason(e.target.value)}
          />
          <Button
            size="sm"
            variant="destructive"
            disabled={busyAction !== null}
            onClick={() => {
              if (!cancelReason.trim()) {
                setValidationError(
                  isAr ? 'سبب الإلغاء مطلوب.' : 'Cancellation reason is required.'
                );
                return;
              }
              setCancelConfirmOpen(true);
            }}
          >
            {isAr ? 'إلغاء الطلب' : 'Cancel Order'}
          </Button>
        </div>
      )}

      <Dialog open={retryConfirmOpen} onOpenChange={open => !open && busyAction === null && setRetryConfirmOpen(false)}>
        <DialogContent className="rf-merchant-portal">
          <DialogHeader>
            <DialogTitle>{isAr ? 'تأكيد إعادة محاولة التوصيل' : 'Confirm Delivery Retry'}</DialogTitle>
            <DialogDescription>
              {isAr
                ? 'سيتم إنشاء محاولة تنفيذ/توصيل جديدة لهذا الطلب وإعادته إلى حالة قيد التجهيز.'
                : 'This will create a new fulfillment attempt and move the order back to Preparing.'}
            </DialogDescription>
          </DialogHeader>
          <DialogFooter>
            <Button variant="outline" disabled={busyAction !== null} onClick={() => setRetryConfirmOpen(false)}>
              {isAr ? 'تراجع' : 'Cancel'}
            </Button>
            <Button
              disabled={busyAction !== null}
              onClick={async () => {
                const retryScopeKey = `${slug}:${order.id}:${latestFailedAttempt?.id ?? 'none'}`;
                const retryStorageKey = `retailflow.delivery-retry-operation.v1:${retryScopeKey}`;
                let caughtError: unknown = null;
                let hadError = false;
                const ok = await runAction(
                  'retry',
                  isAr ? 'تم بدء محاولة توصيل جديدة.' : 'Delivery retry initiated.',
                  async () => {
                    let op = pendingRetryRef.current?.scopeKey === retryScopeKey ? pendingRetryRef.current : null;
                    if (!op) {
                      try {
                        const raw = sessionStorage.getItem(retryStorageKey);
                        if (raw) {
                          const parsed = JSON.parse(raw) as { scopeKey: string; idempotencyKey: string; note: string | null };
                          if (parsed?.scopeKey === retryScopeKey && parsed.idempotencyKey) {
                            op = parsed;
                          }
                        }
                      } catch {
                        /* sessionStorage may be restricted */
                      }
                    }
                    if (!op) {
                      op = {
                        scopeKey: retryScopeKey,
                        idempotencyKey: crypto.randomUUID(),
                        note: retryNote.trim() || null,
                      };
                      pendingRetryRef.current = op;
                      try {
                        sessionStorage.setItem(retryStorageKey, JSON.stringify(op));
                      } catch {
                        /* sessionStorage may be restricted */
                      }
                    } else {
                      pendingRetryRef.current = op;
                    }

                    try {
                      return await merchantApi.retryDelivery(
                        slug,
                        order.id,
                        op.note,
                        op.idempotencyKey,
                        order.version
                      );
                    } catch (err) {
                      hadError = true;
                      caughtError = err;
                      throw err;
                    }
                  }
                );
                if (ok) {
                  pendingRetryRef.current = null;
                  try {
                    sessionStorage.removeItem(retryStorageKey);
                  } catch {
                    /* sessionStorage may be restricted */
                  }
                  setRetryConfirmOpen(false);
                } else if (
                  hadError &&
                  caughtError instanceof ApiError &&
                  caughtError.code !== 'order_concurrency_conflict' &&
                  caughtError.status > 0 &&
                  caughtError.status < 500 &&
                  caughtError.status !== 408 &&
                  caughtError.status !== 429
                ) {
                  pendingRetryRef.current = null;
                  try {
                    sessionStorage.removeItem(retryStorageKey);
                  } catch {
                    /* sessionStorage may be restricted */
                  }
                }
              }}
            >
              {busyAction === 'retry'
                ? isAr
                  ? 'جارٍ البدء...'
                  : 'Retrying...'
                : isAr
                  ? 'تأكيد إعادة التوصيل'
                  : 'Confirm Retry'}
            </Button>
          </DialogFooter>
        </DialogContent>
      </Dialog>

      <Dialog open={cancelConfirmOpen} onOpenChange={open => !open && busyAction === null && setCancelConfirmOpen(false)}>
        <DialogContent className="rf-merchant-portal">
          <DialogHeader>
            <DialogTitle>{isAr ? 'تأكيد إلغاء الطلب (التاجر)' : 'Confirm Merchant Order Cancellation'}</DialogTitle>
            <DialogDescription>
              {isAr
                ? 'سيتم إلغاء الطلب نهائياً وإبطال الدفع عند الاستلام.'
                : 'This will cancel the order and void pending COD collection.'}
            </DialogDescription>
          </DialogHeader>
          <DialogFooter>
            <Button variant="outline" disabled={busyAction !== null} onClick={() => setCancelConfirmOpen(false)}>
              {isAr ? 'تراجع' : 'Keep Order'}
            </Button>
            <Button
              variant="destructive"
              disabled={busyAction !== null}
              onClick={async () => {
                const ok = await runAction(
                  'cancel',
                  isAr ? 'تم إلغاء الطلب.' : 'Order cancelled by merchant.',
                  () =>
                    merchantApi.cancelOrderByMerchant(
                      slug,
                      order.id,
                      cancelReason.trim(),
                      order.version
                    )
                );
                if (ok) setCancelConfirmOpen(false);
              }}
            >
              {busyAction === 'cancel'
                ? isAr
                  ? 'جارٍ الإلغاء...'
                  : 'Cancelling...'
                : isAr
                  ? 'تأكيد الإلغاء النهائي'
                  : 'Confirm Cancel'}
            </Button>
          </DialogFooter>
        </DialogContent>
      </Dialog>
    </div>
  );
}
