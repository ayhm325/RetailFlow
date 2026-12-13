import { useCallback, useEffect, useState, type FormEvent } from 'react';
import { RefreshCw } from 'lucide-react';
import type { ApiError } from '@/api/client';
import {
  DeliveryFailureReasonCode,
  FulfillmentStatus,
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
import { useAppPreferences } from '@/lib/app-preferences';
import { formatDateTime, formatMoneyAmount, formatNumber } from '@/lib/format';
import {
  ConcurrencyConflictBanner,
  OperationNoticeBanner,
  SectionErrorState,
} from './MerchantFeedbackBanners';
import {
  getFulfillmentModeLabel,
  getFulfillmentStatusPresentation,
  getOrderReservationSummaryPresentation,
  getOrderStatusPresentation,
  getPaymentStatusPresentation,
  isAbortError,
  isConcurrencyConflictError,
  toApiError,
} from './merchant-labels';
import { useCompactViewport } from './use-compact-viewport';
import { MerchantOrderActions } from './orders/MerchantOrderActions';
import { MerchantOrderDetailDialog } from './orders/MerchantOrderDetailDialog';
import { MerchantOrderMutationDialogs } from './orders/MerchantOrderMutationDialogs';

const ORDERS_PAGE_SIZE = 20;
const MAX_REASON_LENGTH = 500;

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

  const renderOrderActions = (order: OrderDto) => (
    <MerchantOrderActions
      order={order}
      isAr={isAr}
      isBusy={Boolean(busyOrderIds[order.id])}
      onConfirm={handleConfirmOrder}
      onReject={openRejectDialog}
      onAdvanceFulfillment={handleAdvanceFulfillment}
      onMarkDeliveryFailed={openFailDeliveryDialog}
      onCollectPayment={handleCollectPayment}
      onOpenDetails={handleOpenDetails}
    />
  );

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

      <MerchantOrderMutationDialogs
        isAr={isAr}
        locale={locale}
        maxReasonLength={MAX_REASON_LENGTH}
        rejectTarget={rejectTarget}
        rejectReason={rejectReason}
        rejectSubmitting={rejectSubmitting}
        rejectDialogApiError={rejectDialogApiError}
        rejectValidationError={rejectValidationError}
        failTarget={failTarget}
        failReasonCode={failReasonCode}
        failNote={failNote}
        failSubmitting={failSubmitting}
        failDialogApiError={failDialogApiError}
        failValidationError={failValidationError}
        onCloseReject={() => setRejectTarget(null)}
        onRejectReasonChange={value => {
          setRejectReason(value);
          if (rejectValidationError) setRejectValidationError(null);
        }}
        onSubmitReject={handleSubmitReject}
        onCloseFail={() => setFailTarget(null)}
        onFailReasonCodeChange={setFailReasonCode}
        onFailNoteChange={setFailNote}
        onSubmitDeliveryFailure={handleSubmitDeliveryFailure}
      />

      <MerchantOrderDetailDialog
        slug={slug}
        isAr={isAr}
        locale={locale}
        detailsOrder={detailsOrder}
        detailsLoading={detailsLoading}
        onClose={() => setDetailsOrder(null)}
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
        onRefreshOrder={orderId => {
          void merchantApi
            .getOrderById(slug, orderId)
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
  );
}
