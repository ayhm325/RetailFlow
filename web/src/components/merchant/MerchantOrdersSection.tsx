import { useCallback, useEffect, useState, type FormEvent } from 'react';
import { Eye, RefreshCw } from 'lucide-react';
import type { ApiError } from '@/api/client';
import {
  DeliveryFailureReasonCode,
  FulfillmentMode,
  FulfillmentStatus,
  OrderStatus,
  PaymentStatus,
  type OrderDto,
  type PagedOrdersResponse,
} from '@/api/contracts';
import { merchantApi } from '@/api/endpoints';
import { ApiErrorBanner } from '@/components/shared/ApiErrorBanner';
import { Badge } from '@/components/ui/badge';
import { Button } from '@/components/ui/button';
import {
  Card,
  CardContent,
  CardDescription,
  CardHeader,
} from '@/components/ui/card';
import {
  Dialog,
  DialogContent,
  DialogDescription,
  DialogFooter,
  DialogHeader,
  DialogTitle,
} from '@/components/ui/dialog';
import { Label } from '@/components/ui/label';
import {
  Select,
  SelectContent,
  SelectItem,
  SelectTrigger,
  SelectValue,
} from '@/components/ui/select';
import { Skeleton } from '@/components/ui/skeleton';
import {
  Table,
  TableBody,
  TableCaption,
  TableCell,
  TableHead,
  TableHeader,
  TableRow,
} from '@/components/ui/table';
import { Textarea } from '@/components/ui/textarea';
import { useAppPreferences } from '@/lib/app-preferences';
import { formatDateTime, formatMoneyAmount, formatNumber } from '@/lib/format';
import {
  ConcurrencyConflictBanner,
  OperationNoticeBanner,
  SectionErrorState,
} from './MerchantFeedbackBanners';
import {
  DELIVERY_FAILURE_REASON_OPTIONS,
  getAttemptStatusPresentation,
  getDeliveryFailureCategoryLabel,
  getDeliveryFailureReasonLabel,
  getFulfillmentModeLabel,
  getFulfillmentStatusPresentation,
  getItemReservationStatusLabel,
  getOrderReservationSummaryPresentation,
  getOrderStatusPresentation,
  getPaymentStatusPresentation,
  isAbortError,
  isConcurrencyConflictError,
  toApiError,
} from './merchant-labels';
import { useCompactViewport } from './use-compact-viewport';
import { MerchantOrderRecoveryPanel } from './MerchantOrderRecoveryPanel';

const ORDERS_PAGE_SIZE = 20;
const MAX_REASON_LENGTH = 500;

function canCollectCodPayment(order: OrderDto): boolean {
  return (
    order.orderStatus === OrderStatus.Confirmed &&
    order.paymentStatus === PaymentStatus.Pending &&
    (order.fulfillmentStatus === FulfillmentStatus.Delivered ||
      order.fulfillmentStatus === FulfillmentStatus.PickedUp)
  );
}

function getNextPrimaryFulfillmentStep(
  order: OrderDto,
  isAr: boolean
): { nextStatus: FulfillmentStatus; label: string } | null {
  if (order.orderStatus !== OrderStatus.Confirmed) return null;

  if (order.fulfillmentStatus === FulfillmentStatus.Unfulfilled) {
    return {
      nextStatus: FulfillmentStatus.Preparing,
      label: isAr ? 'بدء التجهيز' : 'Start Preparing',
    };
  }

  if (order.fulfillmentMode === FulfillmentMode.Delivery) {
    if (order.fulfillmentStatus === FulfillmentStatus.Preparing) {
      const attemptCount = (order.fulfillmentAttempts ?? []).filter(
        a => a.attemptNumber !== null
      ).length;
      if (attemptCount >= 3) return null;
      return {
        nextStatus: FulfillmentStatus.OutForDelivery,
        label: isAr ? 'إرسال للتوصيل' : 'Dispatch Delivery',
      };
    }
    if (order.fulfillmentStatus === FulfillmentStatus.OutForDelivery) {
      return {
        nextStatus: FulfillmentStatus.Delivered,
        label: isAr ? 'تم التوصيل' : 'Mark Delivered',
      };
    }
  } else if (order.fulfillmentMode === FulfillmentMode.Pickup) {
    if (order.fulfillmentStatus === FulfillmentStatus.Preparing) {
      return {
        nextStatus: FulfillmentStatus.ReadyForPickup,
        label: isAr ? 'جاهز للاستلام' : 'Ready for Pickup',
      };
    }
    if (order.fulfillmentStatus === FulfillmentStatus.ReadyForPickup) {
      return {
        nextStatus: FulfillmentStatus.PickedUp,
        label: isAr ? 'تم الاستلام' : 'Mark Picked Up',
      };
    }
  }

  return null;
}

export function MerchantOrdersSection({
  slug,
  onNavigate,
}: {
  slug: string;
  onNavigate: (to: string) => void;
}) {
  const { isAr, locale } = useAppPreferences();
  const isCompactViewport = useCompactViewport();

  const [ordersPage, setOrdersPage] = useState<PagedOrdersResponse | null>(null);
  const [page, setPage] = useState(1);
  const [settledKey, setSettledKey] = useState('');
  const [loadError, setLoadError] = useState<ApiError | null>(null);
  const [mutationError, setMutationError] = useState<ApiError | null>(null);
  const [conflictError, setConflictError] = useState<ApiError | null>(null);
  const [refreshFailedAfterConflict, setRefreshFailedAfterConflict] = useState(false);
  const [notice, setNotice] = useState<string | null>(null);
  const [reloadTick, setReloadTick] = useState(0);

  const queryKey = `${slug}:${page}:${reloadTick}`;
  const loading = settledKey !== queryKey;
  const activeLoadError = settledKey === queryKey ? loadError : null;

  // Track in-flight order IDs to prevent duplicate submissions
  const [busyOrderIds, setBusyOrderIds] = useState<Record<string, boolean>>({});

  // Reject Order Dialog State
  const [rejectTarget, setRejectTarget] = useState<OrderDto | null>(null);
  const [rejectReason, setRejectReason] = useState('');
  const [rejectValidationError, setRejectValidationError] = useState<string | null>(null);
  const [rejectDialogApiError, setRejectDialogApiError] = useState<ApiError | null>(null);
  const [rejectSubmitting, setRejectSubmitting] = useState(false);

  // Mark Delivery Failed Dialog State
  const [failTarget, setFailTarget] = useState<OrderDto | null>(null);
  const [failReasonCode, setFailReasonCode] = useState<string>(
    String(DeliveryFailureReasonCode.CustomerUnavailable)
  );
  const [failNote, setFailNote] = useState('');
  const [failValidationError, setFailValidationError] = useState<string | null>(null);
  const [failDialogApiError, setFailDialogApiError] = useState<ApiError | null>(null);
  const [failSubmitting, setFailSubmitting] = useState(false);

  // Order Details Dialog State
  const [detailsOrder, setDetailsOrder] = useState<OrderDto | null>(null);
  const [detailsLoading, setDetailsLoading] = useState(false);

  const reloadPage = useCallback(() => {
    setReloadTick(t => t + 1);
  }, []);

  useEffect(() => {
    let ignore = false;
    const controller = new AbortController();

    merchantApi
      .getOrders(slug, page, ORDERS_PAGE_SIZE, controller.signal)
      .then(res => {
        if (ignore || controller.signal.aborted) return;
        setOrdersPage(res);
        setLoadError(null);
        setRefreshFailedAfterConflict(false);
        setSettledKey(queryKey);
      })
      .catch(err => {
        if (ignore || controller.signal.aborted || isAbortError(err)) return;
        setLoadError(toApiError(err, 'Failed to load merchant orders'));
        setSettledKey(queryKey);
      });

    return () => {
      ignore = true;
      controller.abort();
    };
  }, [slug, page, queryKey]);

  const applyUpdatedOrder = useCallback((updated: OrderDto) => {
    setOrdersPage(prev =>
      prev
        ? {
            ...prev,
            items: prev.items.map(item => (item.id === updated.id ? updated : item)),
          }
        : prev
    );
    setDetailsOrder(prev => (prev && prev.id === updated.id ? updated : prev));
  }, []);

  const refreshOrdersAfterConflict = useCallback(async () => {
    try {
      const fresh = await merchantApi.getOrders(slug, page, ORDERS_PAGE_SIZE);
      setOrdersPage(fresh);
      setRefreshFailedAfterConflict(false);
    } catch {
      setRefreshFailedAfterConflict(true);
    }
  }, [slug, page]);

  const setOrderBusy = (orderId: string, busy: boolean) => {
    setBusyOrderIds(prev => {
      if (busy) return { ...prev, [orderId]: true };
      const next = { ...prev };
      delete next[orderId];
      return next;
    });
  };

  const handleConfirmOrder = async (order: OrderDto) => {
    if (busyOrderIds[order.id]) return;
    setOrderBusy(order.id, true);
    setMutationError(null);
    setConflictError(null);
    setNotice(null);

    try {
      const updated = await merchantApi.confirmOrder(slug, order.id, order.version);
      applyUpdatedOrder(updated);
      setNotice(
        isAr
          ? `تم تأكيد الطلب ${order.orderNumber} بنجاح.`
          : `Order ${order.orderNumber} confirmed.`
      );
    } catch (err) {
      const apiErr = toApiError(err, 'Failed to confirm order');
      if (isConcurrencyConflictError(apiErr) || apiErr.code === 'order_state_conflict') {
        setConflictError(apiErr);
        await refreshOrdersAfterConflict();
      } else {
        setMutationError(apiErr);
      }
    } finally {
      setOrderBusy(order.id, false);
    }
  };

  const handleAdvanceFulfillment = async (
    order: OrderDto,
    nextStatus: FulfillmentStatus
  ) => {
    if (busyOrderIds[order.id]) return;
    setOrderBusy(order.id, true);
    setMutationError(null);
    setConflictError(null);
    setNotice(null);

    try {
      const updated = await merchantApi.advanceFulfillment(
        slug,
        order.id,
        { nextStatus },
        order.version
      );
      applyUpdatedOrder(updated);
      const nextPres = getFulfillmentStatusPresentation(updated.fulfillmentStatus, isAr);
      setNotice(
        isAr
          ? `تم تحديث تنفيذ الطلب ${order.orderNumber} إلى «${nextPres.label}».`
          : `Order ${order.orderNumber} fulfillment updated to "${nextPres.label}".`
      );
    } catch (err) {
      const apiErr = toApiError(err, 'Failed to update fulfillment');
      if (isConcurrencyConflictError(apiErr) || apiErr.code === 'order_state_conflict') {
        setConflictError(apiErr);
        await refreshOrdersAfterConflict();
      } else {
        setMutationError(apiErr);
      }
    } finally {
      setOrderBusy(order.id, false);
    }
  };

  const handleCollectPayment = async (order: OrderDto) => {
    if (busyOrderIds[order.id]) return;
    setOrderBusy(order.id, true);
    setMutationError(null);
    setConflictError(null);
    setNotice(null);

    try {
      const updated = await merchantApi.collectPayment(slug, order.id, order.version);
      applyUpdatedOrder(updated);
      setNotice(
        isAr
          ? `تم تسجيل تحصيل الدفع عند الاستلام وإكمال الطلب ${order.orderNumber}.`
          : `COD payment collected and order ${order.orderNumber} completed.`
      );
    } catch (err) {
      const apiErr = toApiError(err, 'Failed to collect COD payment');
      if (isConcurrencyConflictError(apiErr) || apiErr.code === 'order_state_conflict') {
        setConflictError(apiErr);
        await refreshOrdersAfterConflict();
      } else {
        setMutationError(apiErr);
      }
    } finally {
      setOrderBusy(order.id, false);
    }
  };

  const openRejectDialog = (order: OrderDto) => {
    setRejectTarget(order);
    setRejectReason('');
    setRejectValidationError(null);
    setRejectDialogApiError(null);
  };

  const handleSubmitReject = async (e: FormEvent) => {
    e.preventDefault();
    if (!rejectTarget || rejectSubmitting) return;

    const trimmed = rejectReason.trim();
    if (!trimmed) {
      setRejectValidationError(
        isAr
          ? 'سبب الرفض مطلوب ولا يمكن أن يكون فارغاً.'
          : 'Rejection reason is required and cannot be blank.'
      );
      return;
    }
    if (trimmed.length > MAX_REASON_LENGTH) {
      setRejectValidationError(
        isAr
          ? `يجب ألا يتجاوز سبب الرفض ${formatNumber(MAX_REASON_LENGTH, locale)} حرف.`
          : `Rejection reason must not exceed ${formatNumber(MAX_REASON_LENGTH, locale)} characters.`
      );
      return;
    }

    setRejectValidationError(null);
    setRejectDialogApiError(null);
    setRejectSubmitting(true);
    setOrderBusy(rejectTarget.id, true);
    setConflictError(null);
    setMutationError(null);

    try {
      const updated = await merchantApi.rejectOrder(
        slug,
        rejectTarget.id,
        trimmed,
        rejectTarget.version
      );
      applyUpdatedOrder(updated);
      setNotice(
        isAr
          ? `تم رفض الطلب ${rejectTarget.orderNumber} وتحرير المخزون المحجوز.`
          : `Order ${rejectTarget.orderNumber} rejected and reserved stock released.`
      );
      setRejectTarget(null);
      setRejectReason('');
    } catch (err) {
      const apiErr = toApiError(err, 'Failed to reject order');
      if (isConcurrencyConflictError(apiErr) || apiErr.code === 'order_state_conflict') {
        setRejectTarget(null);
        setConflictError(apiErr);
        await refreshOrdersAfterConflict();
      } else {
        setRejectDialogApiError(apiErr);
      }
    } finally {
      setRejectSubmitting(false);
      setOrderBusy(rejectTarget.id, false);
    }
  };

  const openFailDeliveryDialog = (order: OrderDto) => {
    setFailTarget(order);
    setFailReasonCode(String(DeliveryFailureReasonCode.CustomerUnavailable));
    setFailNote('');
    setFailValidationError(null);
    setFailDialogApiError(null);
  };

  const handleSubmitDeliveryFailure = async (e: FormEvent) => {
    e.preventDefault();
    if (!failTarget || failSubmitting) return;

    const parsedReason = Number(failReasonCode) as DeliveryFailureReasonCode;
    if (!parsedReason) {
      setFailValidationError(
        isAr ? 'يرجى اختيار سبب فشل التوصيل.' : 'Please select a valid delivery failure reason.'
      );
      return;
    }
    const trimmedNote = failNote.trim();
    if (trimmedNote.length > MAX_REASON_LENGTH) {
      setFailValidationError(
        isAr
          ? `يجب ألا تتجاوز الملاحظة ${formatNumber(MAX_REASON_LENGTH, locale)} حرف.`
          : `Note must not exceed ${formatNumber(MAX_REASON_LENGTH, locale)} characters.`
      );
      return;
    }

    setFailValidationError(null);
    setFailDialogApiError(null);
    setFailSubmitting(true);
    setOrderBusy(failTarget.id, true);
    setConflictError(null);

    try {
      const updated = await merchantApi.advanceFulfillment(
        slug,
        failTarget.id,
        {
          nextStatus: FulfillmentStatus.Failed,
          failureReasonCode: parsedReason,
          failureNote: trimmedNote || null,
        },
        failTarget.version
      );
      applyUpdatedOrder(updated);
      setNotice(
        isAr
          ? `تم تسجيل فشل توصيل الطلب ${failTarget.orderNumber}.`
          : `Delivery failure recorded for order ${failTarget.orderNumber}.`
      );
      setFailTarget(null);
    } catch (err) {
      const apiErr = toApiError(err, 'Failed to record delivery failure');
      if (isConcurrencyConflictError(apiErr) || apiErr.code === 'order_state_conflict') {
        setFailTarget(null);
        setConflictError(apiErr);
        await refreshOrdersAfterConflict();
      } else {
        setFailDialogApiError(apiErr);
      }
    } finally {
      setFailSubmitting(false);
      setOrderBusy(failTarget.id, false);
    }
  };

  const handleOpenDetails = async (order: OrderDto) => {
    setDetailsOrder(order);
    setDetailsLoading(true);
    try {
      const detailed = await merchantApi.getOrderById(slug, order.id);
      applyUpdatedOrder(detailed);
    } catch {
      // Keep list-level order snapshot visible if detail refresh fails
    } finally {
      setDetailsLoading(false);
    }
  };

  const renderOrderActions = (order: OrderDto) => {
    const isBusy = Boolean(busyOrderIds[order.id]);
    const nextFulfillment = getNextPrimaryFulfillmentStep(order, isAr);
    const canFailDelivery =
      order.orderStatus === OrderStatus.Confirmed &&
      order.fulfillmentMode === FulfillmentMode.Delivery &&
      order.fulfillmentStatus === FulfillmentStatus.OutForDelivery;

    return (
      <div className="flex flex-wrap items-center gap-1.5">
        {order.orderStatus === OrderStatus.Pending && (
          <>
            <Button
              size="sm"
              disabled={isBusy}
              onClick={() => void handleConfirmOrder(order)}
            >
              {isAr ? 'تأكيد' : 'Confirm'}
            </Button>
            <Button
              size="sm"
              variant="destructive"
              disabled={isBusy}
              onClick={() => openRejectDialog(order)}
            >
              {isAr ? 'رفض' : 'Reject'}
            </Button>
          </>
        )}

        {nextFulfillment && (
          <Button
            size="sm"
            variant="secondary"
            disabled={isBusy}
            onClick={() => void handleAdvanceFulfillment(order, nextFulfillment.nextStatus)}
          >
            {nextFulfillment.label}
          </Button>
        )}

        {canFailDelivery && (
          <Button
            size="sm"
            variant="outline"
            disabled={isBusy}
            onClick={() => openFailDeliveryDialog(order)}
          >
            {isAr ? 'تعذر التوصيل' : 'Mark Failed'}
          </Button>
        )}

        {canCollectCodPayment(order) && (
          <Button
            size="sm"
            effect="specular"
            disabled={isBusy}
            onClick={() => void handleCollectPayment(order)}
          >
            {isAr ? 'تحصيل الدفع' : 'Collect COD'}
          </Button>
        )}

        <Button
          size="sm"
          variant="ghost"
          onClick={() => void handleOpenDetails(order)}
          aria-label={
            isAr
              ? `تفاصيل الطلب ${order.orderNumber}`
              : `Order details for ${order.orderNumber}`
          }
        >
          <Eye className="size-3.5" aria-hidden="true" />
          <span>{isAr ? 'التفاصيل' : 'Details'}</span>
        </Button>
      </div>
    );
  };

  return (
    <div className="space-y-4">
      <ConcurrencyConflictBanner
        error={conflictError}
        refreshFailed={refreshFailedAfterConflict}
        onDismiss={() => setConflictError(null)}
        onRetryRefresh={() => void refreshOrdersAfterConflict()}
      />
      <OperationNoticeBanner message={notice} onDismiss={() => setNotice(null)} />
      {mutationError && <ApiErrorBanner error={mutationError} />}

      <Card>
        <CardHeader className="flex flex-col gap-3 sm:flex-row sm:items-center sm:justify-between">
          <div>
            <h1 className="text-xl font-bold tracking-tight text-foreground">
              {isAr ? 'إدارة الطلبات' : 'Order Management'}
            </h1>
            <CardDescription>
              {isAr
                ? 'تأكيد أو رفض الطلبات المعلقة، متابعة مراحل التجهيز والتوصيل، وتحصيل الدفع عند الاستلام بحماية التزامن التفاؤلي.'
                : 'Confirm or reject pending orders, advance fulfillment stages, and collect COD payments with optimistic concurrency protection.'}
            </CardDescription>
          </div>
          <div className="flex flex-wrap items-center gap-2">
            {ordersPage && (
              <Badge variant="secondary">
                {formatNumber(ordersPage.totalCount, locale)}{' '}
                {isAr ? 'إجمالي الطلبات' : 'total orders'}
              </Badge>
            )}
            <Button size="sm" variant="outline" onClick={reloadPage} disabled={loading}>
              <RefreshCw className="size-3.5" aria-hidden="true" />
              <span>{isAr ? 'تحديث' : 'Refresh'}</span>
            </Button>
          </div>
        </CardHeader>

        <CardContent className="space-y-4">
          {activeLoadError && !ordersPage ? (
            <SectionErrorState
              error={activeLoadError}
              slug={slug}
              onRetry={reloadPage}
              onNavigate={onNavigate}
            />
          ) : loading && !ordersPage ? (
            <div role="status" aria-live="polite" className="space-y-3">
              <span className="sr-only">
                {isAr ? 'جارٍ تحميل الطلبات...' : 'Loading orders...'}
              </span>
              <Skeleton className="h-12 w-full" />
              <Skeleton className="h-14 w-full" />
              <Skeleton className="h-14 w-full" />
              <Skeleton className="h-14 w-full" />
            </div>
          ) : !ordersPage || ordersPage.items.length === 0 ? (
            <div className="rounded-[var(--radius-control)] border border-dashed border-border bg-well/45 px-4 py-10 text-center">
              <p className="text-base font-semibold text-foreground">
                {isAr ? 'لا توجد طلبات حتى الآن.' : 'No orders yet.'}
              </p>
              <p className="mt-1 text-sm text-muted-foreground">
                {isAr
                  ? 'ستظهر طلبات العملاء هنا فور إتمام الشراء من واجهة المتجر.'
                  : 'Customer orders will appear here as soon as checkouts complete on your storefront.'}
              </p>
            </div>
          ) : (
            <>
              {activeLoadError && <ApiErrorBanner error={activeLoadError} />}

              {!isCompactViewport ? (
                <div>
                  <Table>
                  <TableCaption className="sr-only">
                    {isAr ? 'جدول طلبات المتجر' : 'Store orders table'}
                  </TableCaption>
                  <TableHeader>
                    <TableRow>
                      <TableHead className="px-2.5">{isAr ? 'رقم الطلب' : 'Order #'}</TableHead>
                      <TableHead className="px-2.5">{isAr ? 'التاريخ والعميل' : 'Date & Customer'}</TableHead>
                      <TableHead className="px-2.5">{isAr ? 'التسليم' : 'Fulfillment Mode'}</TableHead>
                      <TableHead className="px-2.5">{isAr ? 'حالة الطلب' : 'Order Status'}</TableHead>
                      <TableHead className="px-2.5">{isAr ? 'التنفيذ والدفع' : 'Fulfillment & Payment'}</TableHead>
                      <TableHead className="px-2.5">{isAr ? 'الإجمالي' : 'Total'}</TableHead>
                      <TableHead className="px-2.5">{isAr ? 'الإجراءات' : 'Actions'}</TableHead>
                    </TableRow>
                  </TableHeader>
                  <TableBody>
                    {ordersPage.items.map(order => {
                      const ordSt = getOrderStatusPresentation(order.orderStatus, isAr);
                      const fulSt = getFulfillmentStatusPresentation(order.fulfillmentStatus, isAr);
                      const paySt = getPaymentStatusPresentation(order.paymentStatus, isAr);
                      const resSt = getOrderReservationSummaryPresentation(
                        order.reservationSummary,
                        isAr
                      );
                      const shortCustomer = order.customerId.slice(0, 8);

                      return (
                        <TableRow key={order.id}>
                          <TableCell className="px-2.5 font-mono text-xs font-semibold">
                            <bdi dir="ltr">{order.orderNumber}</bdi>
                          </TableCell>
                          <TableCell className="px-2.5">
                            <div className="space-y-0.5">
                              <div className="text-xs font-medium text-foreground">
                                {formatDateTime(new Date(order.createdAtUtc), locale, {
                                  dateStyle: 'short',
                                  timeStyle: 'short',
                                })}
                              </div>
                              <div className="text-xs text-muted-foreground">
                                {isAr ? 'العميل:' : 'Customer:'}{' '}
                                <bdi dir="ltr" className="font-mono">
                                  {shortCustomer}
                                </bdi>
                              </div>
                            </div>
                          </TableCell>
                          <TableCell className="px-2.5">
                            <div className="space-y-0.5">
                              <div className="text-xs font-medium">
                                {getFulfillmentModeLabel(order.fulfillmentMode, isAr)}
                              </div>
                              {order.deliveryZoneName && (
                                <div className="text-xs text-muted-foreground">
                                  {order.deliveryZoneName}
                                </div>
                              )}
                            </div>
                          </TableCell>
                          <TableCell className="px-2.5">
                            <div className="flex flex-col items-start gap-1">
                              <Badge variant={ordSt.variant}>{ordSt.label}</Badge>
                              <span className="text-[11px] text-muted-foreground">
                                {resSt.label}
                              </span>
                            </div>
                          </TableCell>
                          <TableCell className="px-2.5">
                            <div className="flex flex-col items-start gap-1">
                              <Badge variant={fulSt.variant}>{fulSt.label}</Badge>
                              <Badge variant={paySt.variant}>{paySt.label}</Badge>
                            </div>
                          </TableCell>
                          <TableCell className="px-2.5 font-semibold">
                            {formatMoneyAmount(order.total, locale, order.currencyCode)}{' '}
                            <bdi dir="ltr">{order.currencyCode}</bdi>
                          </TableCell>
                          <TableCell className="px-2.5 whitespace-normal">
                            {renderOrderActions(order)}
                          </TableCell>
                        </TableRow>
                      );
                    })}
                  </TableBody>
                </Table>
              </div>
              ) : (
              <div className="space-y-3">
                {ordersPage.items.map(order => {
                  const ordSt = getOrderStatusPresentation(order.orderStatus, isAr);
                  const fulSt = getFulfillmentStatusPresentation(order.fulfillmentStatus, isAr);
                  const paySt = getPaymentStatusPresentation(order.paymentStatus, isAr);

                  return (
                    <div
                      key={order.id}
                      className="rounded-[var(--radius-card)] border border-border bg-well/40 p-4 space-y-3"
                    >
                      <div className="flex flex-wrap items-start justify-between gap-2">
                        <div>
                          <div className="font-mono text-sm font-bold text-foreground">
                            <bdi dir="ltr">{order.orderNumber}</bdi>
                          </div>
                          <div className="text-xs text-muted-foreground">
                            {formatDateTime(new Date(order.createdAtUtc), locale, {
                              dateStyle: 'short',
                              timeStyle: 'short',
                            })}
                          </div>
                        </div>
                        <div className="text-end font-semibold text-foreground">
                          {formatMoneyAmount(order.total, locale, order.currencyCode)}{' '}
                          <bdi dir="ltr">{order.currencyCode}</bdi>
                        </div>
                      </div>

                      <div className="flex flex-wrap gap-1.5">
                        <Badge variant={ordSt.variant}>{ordSt.label}</Badge>
                        <Badge variant={fulSt.variant}>{fulSt.label}</Badge>
                        <Badge variant={paySt.variant}>{paySt.label}</Badge>
                        <Badge variant="outline">
                          {getFulfillmentModeLabel(order.fulfillmentMode, isAr)}
                        </Badge>
                      </div>

                      <div className="text-xs text-muted-foreground">
                        {isAr ? 'مرجع العميل:' : 'Customer Ref:'}{' '}
                        <bdi dir="ltr" className="font-mono">
                          {order.customerId.slice(0, 8)}
                        </bdi>
                      </div>

                      {renderOrderActions(order)}
                    </div>
                  );
                })}
              </div>
              )}

              {/* Server Pagination Controls */}
              {ordersPage.totalPages > 1 && (
                <div className="flex flex-wrap items-center justify-between gap-3 border-t border-border pt-3">
                  <span className="text-xs text-muted-foreground">
                    {isAr ? 'صفحة' : 'Page'}{' '}
                    <span className="font-semibold text-foreground">
                      {formatNumber(ordersPage.page, locale)}
                    </span>{' '}
                    {isAr ? 'من' : 'of'}{' '}
                    <span className="font-semibold text-foreground">
                      {formatNumber(ordersPage.totalPages, locale)}
                    </span>{' '}
                    ({formatNumber(ordersPage.totalCount, locale)} {isAr ? 'طلب' : 'orders'})
                  </span>
                  <div className="flex items-center gap-2">
                    <Button
                      size="sm"
                      variant="outline"
                      disabled={page <= 1 || loading}
                      onClick={() => setPage(p => Math.max(1, p - 1))}
                    >
                      {isAr ? 'السابق' : 'Previous'}
                    </Button>
                    <Button
                      size="sm"
                      variant="outline"
                      disabled={page >= ordersPage.totalPages || loading}
                      onClick={() => setPage(p => p + 1)}
                    >
                      {isAr ? 'التالي' : 'Next'}
                    </Button>
                  </div>
                </div>
              )}
            </>
          )}
        </CardContent>
      </Card>

      {/* Mandatory Rejection Reason Dialog (Contract Correction 4.2) */}
      <Dialog
        open={Boolean(rejectTarget)}
        onOpenChange={open => {
          if (!open && !rejectSubmitting) setRejectTarget(null);
        }}
      >
        <DialogContent>
          <DialogHeader>
            <DialogTitle>
              {isAr ? 'رفض الطلب المعلق' : 'Reject Pending Order'}
            </DialogTitle>
            <DialogDescription>
              {rejectTarget && (
                <>
                  {isAr ? 'سيتم رفض الطلب ' : 'Rejecting order '}
                  <bdi dir="ltr" className="font-mono font-semibold text-foreground">
                    {rejectTarget.orderNumber}
                  </bdi>
                  {isAr
                    ? ' وتحرير المخزون المحجوز فوراً. يجب توضيح سبب الرفض.'
                    : ' will release its reserved stock immediately. A rejection reason is required.'}
                </>
              )}
            </DialogDescription>
          </DialogHeader>

          <form onSubmit={handleSubmitReject} className="space-y-4" noValidate>
            {rejectDialogApiError && <ApiErrorBanner error={rejectDialogApiError} />}

            <div className="space-y-1.5">
              <div className="flex items-center justify-between gap-2">
                <Label htmlFor="rejectOrderReason">
                  {isAr ? 'سبب الرفض' : 'Rejection Reason'}
                </Label>
                <span className="text-xs text-muted-foreground">
                  {formatNumber(rejectReason.trim().length, locale)} /{' '}
                  {formatNumber(MAX_REASON_LENGTH, locale)}
                </span>
              </div>
              <Textarea
                id="rejectOrderReason"
                value={rejectReason}
                onChange={e => {
                  setRejectReason(e.target.value);
                  if (rejectValidationError) setRejectValidationError(null);
                }}
                maxLength={MAX_REASON_LENGTH + 20}
                disabled={rejectSubmitting}
                aria-invalid={Boolean(rejectValidationError)}
                aria-describedby={rejectValidationError ? 'rejectOrderReasonError' : undefined}
                placeholder={
                  isAr
                    ? 'مثال: نفاد الكمية المطلوبة أو تعذر التوصيل للعنوان المذكور...'
                    : 'e.g. Requested item damaged during inspection or address outside service boundary...'
                }
                required
              />
              {rejectValidationError && (
                <p
                  id="rejectOrderReasonError"
                  role="alert"
                  className="text-xs font-medium text-destructive"
                >
                  {rejectValidationError}
                </p>
              )}
            </div>

            <DialogFooter>
              <Button
                type="button"
                variant="outline"
                disabled={rejectSubmitting}
                onClick={() => setRejectTarget(null)}
              >
                {isAr ? 'تراجع' : 'Cancel'}
              </Button>
              <Button type="submit" variant="destructive" disabled={rejectSubmitting}>
                {rejectSubmitting
                  ? isAr
                    ? 'جارٍ الرفض...'
                    : 'Rejecting...'
                  : isAr
                    ? 'تأكيد الرفض'
                    : 'Confirm Rejection'}
              </Button>
            </DialogFooter>
          </form>
        </DialogContent>
      </Dialog>

      {/* Mark Delivery Failed Dialog (Domain-safe FailureReasonCode required) */}
      <Dialog
        open={Boolean(failTarget)}
        onOpenChange={open => {
          if (!open && !failSubmitting) setFailTarget(null);
        }}
      >
        <DialogContent>
          <DialogHeader>
            <DialogTitle>
              {isAr ? 'تسجيل تعذر التوصيل' : 'Record Delivery Failure'}
            </DialogTitle>
            <DialogDescription>
              {failTarget && (
                <>
                  {isAr ? 'حدد رمز السبب المعتمد لتعذر توصيل الطلب ' : 'Select an authoritative failure reason for order '}
                  <bdi dir="ltr" className="font-mono font-semibold text-foreground">
                    {failTarget.orderNumber}
                  </bdi>
                  .
                </>
              )}
            </DialogDescription>
          </DialogHeader>

          <form onSubmit={handleSubmitDeliveryFailure} className="space-y-4" noValidate>
            {failDialogApiError && <ApiErrorBanner error={failDialogApiError} />}

            <div className="space-y-1.5">
              <Label htmlFor="failReasonSelect">
                {isAr ? 'سبب تعذر التوصيل' : 'Failure Reason'}
              </Label>
              <Select
                dir={isAr ? 'rtl' : 'ltr'}
                value={failReasonCode}
                onValueChange={setFailReasonCode}
                disabled={failSubmitting}
              >
                <SelectTrigger id="failReasonSelect" className="w-full">
                  <SelectValue />
                </SelectTrigger>
                <SelectContent>
                  {DELIVERY_FAILURE_REASON_OPTIONS.map(opt => (
                    <SelectItem key={opt.code} value={String(opt.code)}>
                      {isAr ? opt.labelAr : opt.labelEn}
                    </SelectItem>
                  ))}
                </SelectContent>
              </Select>
            </div>

            <div className="space-y-1.5">
              <div className="flex items-center justify-between gap-2">
                <Label htmlFor="failDeliveryNote">
                  {isAr ? 'ملاحظة التوصيل (اختياري)' : 'Delivery Note (Optional)'}
                </Label>
                <span className="text-xs text-muted-foreground">
                  {formatNumber(failNote.trim().length, locale)} /{' '}
                  {formatNumber(MAX_REASON_LENGTH, locale)}
                </span>
              </div>
              <Textarea
                id="failDeliveryNote"
                value={failNote}
                onChange={e => setFailNote(e.target.value)}
                disabled={failSubmitting}
                aria-invalid={Boolean(failValidationError)}
              />
              {failValidationError && (
                <p role="alert" className="text-xs font-medium text-destructive">
                  {failValidationError}
                </p>
              )}
            </div>

            <DialogFooter>
              <Button
                type="button"
                variant="outline"
                disabled={failSubmitting}
                onClick={() => setFailTarget(null)}
              >
                {isAr ? 'إلغاء' : 'Cancel'}
              </Button>
              <Button type="submit" variant="destructive" disabled={failSubmitting}>
                {failSubmitting
                  ? isAr
                    ? 'جارٍ الحفظ...'
                    : 'Saving...'
                  : isAr
                    ? 'تسجيل تعذر التوصيل'
                    : 'Record Failure'}
              </Button>
            </DialogFooter>
          </form>
        </DialogContent>
      </Dialog>

      {/* Order Details & Fulfillment Attempts Dialog */}
      <Dialog
        open={Boolean(detailsOrder)}
        onOpenChange={open => {
          if (!open) setDetailsOrder(null);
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

              {/* Status Summary Grid */}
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

              {/* Delivery / Rejection metadata */}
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
                      <a href={`tel:${detailsOrder.customerPhone}`} dir="ltr" className="text-primary underline-offset-2 hover:underline">{detailsOrder.customerPhone}</a>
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

              {/* Order Line Items */}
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

              {/* Financial Summary */}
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

              {/* Fulfillment Attempts History */}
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
                onOrderUpdated={updated => {
                  setDetailsOrder(updated);
                  setOrdersPage(prev =>
                    prev
                      ? {
                          ...prev,
                          items: prev.items.map(o => (o.id === updated.id ? updated : o)),
                        }
                      : prev
                  );
                }}
                onRefreshOrder={() => {
                  void merchantApi
                    .getOrderById(slug, detailsOrder.id)
                    .then(fresh => {
                      setDetailsOrder(fresh);
                      setOrdersPage(prev =>
                        prev
                          ? {
                              ...prev,
                              items: prev.items.map(o => (o.id === fresh.id ? fresh : o)),
                            }
                          : prev
                      );
                    })
                    .catch(() => {});
                }}
              />
            </div>
          )}
        </DialogContent>
      </Dialog>
    </div>
  );
}
