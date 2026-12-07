import { useEffect, useState } from 'react';
import { CheckCircle2, MapPin, RotateCcw, ShieldAlert, XCircle } from 'lucide-react';
import type { ApiError } from '@/api/client';
import {
  DeliveryFailureCategory,
  FulfillmentMode,
  FulfillmentStatus,
  OrderStatus,
  ReturnDisposition,
  type MerchantDeliveryZoneDto,
  type OrderDto,
} from '@/api/contracts';
import { merchantApi } from '@/api/endpoints';
import { ApiErrorBanner } from '@/components/shared/ApiErrorBanner';
import { Button } from '@/components/ui/button';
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
import { toApiError } from './merchant-labels';

interface MerchantOrderRecoveryPanelProps {
  slug: string;
  order: OrderDto;
  onOrderUpdated: (updated: OrderDto) => void;
}

export function MerchantOrderRecoveryPanel({
  slug,
  order,
  onOrderUpdated,
}: MerchantOrderRecoveryPanelProps) {
  const { isAr, locale } = useAppPreferences();
  const [zones, setZones] = useState<MerchantDeliveryZoneDto[]>([]);
  const [zoneId, setZoneId] = useState(order.deliveryZoneId ?? '');
  const [address, setAddress] = useState(order.deliveryAddress ?? '');
  const [correctionNote, setCorrectionNote] = useState('');
  const [retryNote, setRetryNote] = useState('');
  const [cancelReason, setCancelReason] = useState('');
  const [cancelConfirm, setCancelConfirm] = useState(false);
  const [dispositions, setDispositions] = useState<Record<string, ReturnDisposition>>({});
  const [dispositionNotes, setDispositionNotes] = useState<Record<string, string>>({});
  const [busyAction, setBusyAction] = useState<string | null>(null);
  const [error, setError] = useState<ApiError | null>(null);
  const [feedback, setFeedback] = useState<string | null>(null);

  const canUpdateDestination =
    order.fulfillmentMode === FulfillmentMode.Delivery &&
    order.orderStatus === OrderStatus.Confirmed &&
    order.fulfillmentStatus !== FulfillmentStatus.Delivered &&
    order.fulfillmentStatus !== FulfillmentStatus.Cancelled;

  const canCancelByMerchant =
    order.orderStatus === OrderStatus.Confirmed &&
    order.fulfillmentStatus !== FulfillmentStatus.Delivered &&
    order.fulfillmentStatus !== FulfillmentStatus.PickedUp;

  const attemptRequiringCorrection = (order.fulfillmentAttempts ?? []).find(
    a => a.failureCategory === DeliveryFailureCategory.RequiresCorrection && !a.resolvedAtUtc
  );

  const canRetryDelivery = order.fulfillmentStatus === FulfillmentStatus.Failed;

  const attemptWithPendingDisposition = (order.fulfillmentAttempts ?? []).find(a =>
    a.items.some(i => i.returnDisposition === ReturnDisposition.Pending)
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
    !attemptRequiringCorrection &&
    !canRetryDelivery &&
    !attemptWithPendingDisposition &&
    !canCancelByMerchant
  ) {
    return null;
  }

  const runAction = async (
    actionKey: string,
    successMessage: string,
    fn: () => Promise<OrderDto>
  ) => {
    setBusyAction(actionKey);
    setError(null);
    setFeedback(null);
    try {
      const updated = await fn();
      onOrderUpdated(updated);
      setFeedback(successMessage);
    } catch (err) {
      setError(toApiError(err, isAr ? 'تعذر تنفيذ الإجراء.' : 'Failed to run recovery action.'));
    } finally {
      setBusyAction(null);
    }
  };

  return (
    <div className="space-y-4 border-t border-border pt-4">
      <h3 className="flex items-center gap-2 text-sm font-bold text-foreground">
        <ShieldAlert className="size-4 text-primary" aria-hidden="true" />
        <span>{isAr ? 'إجراءات الاسترداد والاستثناءات' : 'Exception & Recovery Actions'}</span>
      </h3>

      <ApiErrorBanner error={error} />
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
        <div className="space-y-2 rounded-[var(--radius-control)] border border-border/70 p-3 text-xs">
          <p className="flex items-center gap-1.5 font-semibold text-foreground">
            <MapPin className="size-3.5 text-primary" aria-hidden="true" />
            <span>{isAr ? 'تحديث وجهة التوصيل' : 'Update Delivery Destination'}</span>
          </p>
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
              <Label htmlFor="recDestAddr">{isAr ? 'العنوان' : 'Address'}</Label>
              <Input
                id="recDestAddr"
                value={address}
                onChange={e => setAddress(e.target.value)}
              />
            </div>
          </div>
          <Button
            size="sm"
            variant="outline"
            disabled={busyAction !== null || !zoneId || !address.trim()}
            onClick={() =>
              void runAction(
                'dest',
                isAr ? 'تم تحديث وجهة التوصيل.' : 'Delivery destination updated.',
                () =>
                  merchantApi.updateDeliveryDestination(
                    slug,
                    order.id,
                    { deliveryZoneId: zoneId, deliveryAddress: address.trim() },
                    order.version
                  )
              )
            }
          >
            {busyAction === 'dest'
              ? isAr
                ? 'جارٍ التحديث...'
                : 'Updating...'
              : isAr
                ? 'حفظ الوجهة'
                : 'Save Destination'}
          </Button>
        </div>
      )}

      {attemptRequiringCorrection && (
        <div className="space-y-2 rounded-[var(--radius-control)] border border-warn-ink/30 bg-warn-bg/30 p-3 text-xs">
          <p className="font-semibold text-foreground">
            {isAr ? 'تصحيح بيانات التوصيل' : 'Resolve Delivery Correction'}
          </p>
          <Label htmlFor="recCorrectionNote">{isAr ? 'ملاحظة التصحيح' : 'Resolution Note'}</Label>
          <Textarea
            id="recCorrectionNote"
            value={correctionNote}
            onChange={e => setCorrectionNote(e.target.value)}
          />
          <Button
            size="sm"
            disabled={busyAction !== null || !correctionNote.trim()}
            onClick={() =>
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
              )
            }
          >
            {busyAction === 'correction'
              ? isAr
                ? 'جارٍ الحفظ...'
                : 'Saving...'
              : isAr
                ? 'اعتماد التصحيح'
                : 'Resolve Correction'}
          </Button>
        </div>
      )}

      {canRetryDelivery && (
        <div className="space-y-2 rounded-[var(--radius-control)] border border-border/70 p-3 text-xs">
          <p className="flex items-center gap-1.5 font-semibold text-foreground">
            <RotateCcw className="size-3.5 text-primary" aria-hidden="true" />
            <span>{isAr ? 'إعادة محاولة التوصيل' : 'Retry Delivery'}</span>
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
            onClick={() =>
              void runAction(
                'retry',
                isAr ? 'تم بدء محاولة توصيل جديدة.' : 'Delivery retry initiated.',
                () =>
                  merchantApi.retryDelivery(
                    slug,
                    order.id,
                    retryNote.trim() || null,
                    crypto.randomUUID(),
                    order.version
                  )
              )
            }
          >
            {busyAction === 'retry'
              ? isAr
                ? 'جارٍ البدء...'
                : 'Retrying...'
              : isAr
                ? 'بدء إعادة التوصيل'
                : 'Initiate Delivery Retry'}
          </Button>
        </div>
      )}

      {attemptWithPendingDisposition && (
        <div className="space-y-2 rounded-[var(--radius-control)] border border-border/70 p-3 text-xs">
          <p className="font-semibold text-foreground">
            {isAr ? 'تسوية تصرف المخزون للمحاولة الفاشلة' : 'Resolve Failed Attempt Inventory Disposition'}
          </p>
          <div className="space-y-2">
            {attemptWithPendingDisposition.items
              .filter(i => i.returnDisposition === ReturnDisposition.Pending)
              .map(attItem => {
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
                'disposition',
                isAr ? 'تمت تسوية تصرف المخزون.' : 'Inventory disposition resolved.',
                () =>
                  merchantApi.resolveInventoryDisposition(
                    slug,
                    order.id,
                    {
                      fulfillmentAttemptId: attemptWithPendingDisposition.id,
                      items: attemptWithPendingDisposition.items
                        .filter(i => i.returnDisposition === ReturnDisposition.Pending)
                        .map(i => ({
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
            {busyAction === 'disposition'
              ? isAr
                ? 'جارٍ التسوية...'
                : 'Resolving...'
              : isAr
                ? 'اعتماد تسوية المخزون'
                : 'Submit Disposition'}
          </Button>
        </div>
      )}

      {canCancelByMerchant && (
        <div className="space-y-2 rounded-[var(--radius-control)] border border-destructive/30 p-3 text-xs">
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
          {!cancelConfirm ? (
            <Button
              size="sm"
              variant="destructive"
              disabled={busyAction !== null || !cancelReason.trim()}
              onClick={() => setCancelConfirm(true)}
            >
              {isAr ? 'إلغاء الطلب' : 'Cancel Order'}
            </Button>
          ) : (
            <div className="flex flex-wrap gap-2">
              <Button
                size="sm"
                variant="destructive"
                disabled={busyAction !== null}
                onClick={() =>
                  void runAction(
                    'cancel',
                    isAr ? 'تم إلغاء الطلب.' : 'Order cancelled by merchant.',
                    () =>
                      merchantApi.cancelOrderByMerchant(
                        slug,
                        order.id,
                        cancelReason.trim(),
                        order.version
                      )
                  )
                }
              >
                {busyAction === 'cancel'
                  ? isAr
                    ? 'جارٍ الإلغاء...'
                    : 'Cancelling...'
                  : isAr
                    ? 'تأكيد الإلغاء النهائي'
                    : 'Confirm Cancel'}
              </Button>
              <Button
                size="sm"
                variant="outline"
                onClick={() => setCancelConfirm(false)}
              >
                {isAr ? 'تراجع' : 'Keep'}
              </Button>
            </div>
          )}
        </div>
      )}
    </div>
  );
}
