import { useCallback, useEffect, useMemo, useState, type ButtonHTMLAttributes, type FormEvent } from 'react';
import { Printer, RefreshCw, Search, ShoppingCart, X } from 'lucide-react';
import PillNav from '@/components/PillNav';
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
import {
  merchantApi,
  type MerchantOrderSortDirection,
  type MerchantOrderSortField,
  type MerchantOrdersFilterParams,
} from '@/api/endpoints';
import { ApiErrorBanner } from '@/components/shared/ApiErrorBanner';
import { Badge } from '@/components/ui/badge';
import { Button } from '@/components/ui/button';
import {
  Card,
  CardContent,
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
import { MerchantActiveFilterChips, type ActiveFilterChip } from './shared/MerchantActiveFilterChips';
import { MerchantEmptyState } from './shared/MerchantEmptyState';
import { MerchantKpiCard } from './shared/MerchantKpiCard';
import { MerchantPageHeader } from './shared/MerchantPageHeader';
import { MerchantPagination } from './shared/MerchantPagination';
import { MerchantStatusBadge } from './shared/MerchantStatusBadge';
import { useCompactViewport } from './use-compact-viewport';
import { MerchantOrderActions } from './orders/MerchantOrderActions';
import { MerchantOrderBatchPrintDialog } from './orders/MerchantOrderBatchPrintDialog';
import { MerchantOrderDetailDialog } from './orders/MerchantOrderDetailDialog';
import { MerchantOrderMutationDialogs } from './orders/MerchantOrderMutationDialogs';
import { MerchantSavedOrderViewsBar } from './orders/MerchantSavedOrderViewsBar';
import {
  localDateRangeToUtcParams,
  parseOrdersSearchParams,
  serializeOrdersSearchParams,
  syncUrlSearchParams,
  type MerchantOrdersFilterState,
  type TriStateFilter,
} from './merchant-filters';

const ORDERS_PAGE_SIZE = 20;
const MAX_REASON_LENGTH = 500;

function PillNavOrderButton({
  href: _href,
  ...props
}: ButtonHTMLAttributes<HTMLButtonElement> & { href?: string }) {
  void _href;
  return <button type="button" {...props} />;
}

export function MerchantOrdersSection({
  slug,
  initialSearchQuery,
  onNavigate,
}: {
  slug: string;
  initialSearchQuery?: string;
  onNavigate: (to: string) => void;
}) {
  const { isAr, locale } = useAppPreferences();
  const isCompactViewport = useCompactViewport();

  const [ordersPage, setOrdersPage] = useState<PagedOrdersResponse | null>(null);
  const [storeTimeZoneId, setStoreTimeZoneId] = useState<string>('UTC');
  const [filterState, setFilterState] = useState<MerchantOrdersFilterState>(() =>
    parseOrdersSearchParams(
      typeof window !== 'undefined' ? window.location.search : '',
      initialSearchQuery ?? ''
    )
  );
  const [searchInput, setSearchInput] = useState(() => filterState.q);

  const {
    q: appliedQuery,
    orderStatus: orderStatusFilter,
    fulfillmentStatus: fulfillmentStatusFilter,
    fulfillmentMode: fulfillmentModeFilter,
    paymentStatus: paymentStatusFilter,
    hasPendingDisposition: pendingDispositionFilter,
    fromDate,
    toDate,
    sortBy,
    sortDir,
    page,
  } = filterState;

  const dateRangeInvalid = Boolean(fromDate && toDate && fromDate > toDate);

  const updateFilterState = useCallback(
    (updater: (prev: MerchantOrdersFilterState) => MerchantOrdersFilterState) => {
      setFilterState(prev => {
        const next = updater(prev);
        syncUrlSearchParams(serializeOrdersSearchParams(next));
        return next;
      });
    },
    []
  );

  useEffect(() => {
    if (typeof window === 'undefined') return;
    // Sanitize legacy `?q=` query parameters immediately via replaceState (DEC-007 / ORD-003).
    const params = new URLSearchParams(window.location.search);
    if (params.has('q')) {
      syncUrlSearchParams(serializeOrdersSearchParams(filterState), true);
    }
    const onPopState = () => {
      const popParams = new URLSearchParams(window.location.search);
      const parsed = parseOrdersSearchParams(window.location.search, initialSearchQuery ?? '');
      if (popParams.has('q')) {
        syncUrlSearchParams(serializeOrdersSearchParams(parsed), true);
      }
      setFilterState(parsed);
      setSearchInput(parsed.q);
    };
    window.addEventListener('popstate', onPopState);
    return () => window.removeEventListener('popstate', onPopState);
  }, [initialSearchQuery]); // eslint-disable-line react-hooks/exhaustive-deps

  useEffect(() => {
    if (!fromDate && !toDate) return;
    if (typeof merchantApi.getSettings !== 'function') return;
    const controller = new AbortController();
    merchantApi
      .getSettings(slug, controller.signal)
      .then(s => {
        if (!controller.signal.aborted && s?.timeZoneId) {
          setStoreTimeZoneId(s.timeZoneId);
        }
      })
      .catch(() => {
        // Fallback to UTC when settings endpoint is unavailable
      });
    return () => controller.abort();
  }, [slug, fromDate, toDate]);

  const [settledKey, setSettledKey] = useState('');
  const [loadError, setLoadError] = useState<ApiError | null>(null);
  const [mutationError, setMutationError] = useState<ApiError | null>(null);
  const [conflictError, setConflictError] = useState<ApiError | null>(null);
  const [refreshFailedAfterConflict, setRefreshFailedAfterConflict] = useState(false);
  const [notice, setNotice] = useState<string | null>(null);
  const [reloadTick, setReloadTick] = useState(0);

  const hasCustomSort = sortBy !== 'createdAt' || sortDir !== 'desc';

  const hasActiveFilters =
    appliedQuery.trim().length > 0 ||
    orderStatusFilter !== 'all' ||
    fulfillmentStatusFilter !== 'all' ||
    fulfillmentModeFilter !== 'all' ||
    paymentStatusFilter !== 'all' ||
    pendingDispositionFilter !== 'all' ||
    fromDate.length > 0 ||
    toDate.length > 0 ||
    hasCustomSort;

  const queryKey = `${slug}:${page}:${appliedQuery}:${orderStatusFilter}:${fulfillmentStatusFilter}:${fulfillmentModeFilter}:${paymentStatusFilter}:${pendingDispositionFilter}:${fromDate}:${toDate}:${sortBy}:${sortDir}:${storeTimeZoneId}:${reloadTick}`;
  const loading = !dateRangeInvalid && settledKey !== queryKey;
  const activeLoadError = settledKey === queryKey ? loadError : null;

  // Non-mutating bulk order selection (ORD-016 / DEC-012 Option A)
  const [selectedOrderMap, setSelectedOrderMap] = useState<Record<string, OrderDto>>({});
  const [batchPrintOpen, setBatchPrintOpen] = useState(false);

  const selectionScopeKey = `${slug}:${appliedQuery}:${orderStatusFilter}:${fulfillmentStatusFilter}:${fulfillmentModeFilter}:${paymentStatusFilter}:${pendingDispositionFilter}:${fromDate}:${toDate}:${sortBy}:${sortDir}`;
  const [prevSelectionScopeKey, setPrevSelectionScopeKey] = useState(selectionScopeKey);
  if (selectionScopeKey !== prevSelectionScopeKey) {
    setPrevSelectionScopeKey(selectionScopeKey);
    setSelectedOrderMap({});
    setBatchPrintOpen(false);
  }

  const visibleOrders = useMemo(() => ordersPage?.items ?? [], [ordersPage]);
  const selectedOrders = Object.values(selectedOrderMap);
  const allVisibleSelected =
    visibleOrders.length > 0 && visibleOrders.every(o => Boolean(selectedOrderMap[o.id]));
  const someVisibleSelected =
    visibleOrders.some(o => Boolean(selectedOrderMap[o.id])) && !allVisibleSelected;

  const toggleOrderSelection = useCallback((order: OrderDto) => {
    setSelectedOrderMap(prev => {
      if (prev[order.id]) {
        const next = { ...prev };
        delete next[order.id];
        return next;
      }
      return { ...prev, [order.id]: order };
    });
  }, []);

  const toggleSelectAllVisible = useCallback(() => {
    setSelectedOrderMap(prev => {
      if (visibleOrders.length === 0) return prev;
      const allSelected = visibleOrders.every(o => Boolean(prev[o.id]));
      const next = { ...prev };
      if (allSelected) {
        for (const order of visibleOrders) {
          delete next[order.id];
        }
      } else {
        for (const order of visibleOrders) {
          next[order.id] = order;
        }
      }
      return next;
    });
  }, [visibleOrders]);

  const clearSelection = useCallback(() => {
    setSelectedOrderMap({});
    setBatchPrintOpen(false);
  }, []);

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
    if (dateRangeInvalid) return;
    let ignore = false;
    const controller = new AbortController();

    const { fromUtc, toUtc } = localDateRangeToUtcParams(fromDate, toDate, storeTimeZoneId);

    const filters: MerchantOrdersFilterParams | undefined = hasActiveFilters
      ? {
          orderStatus:
            orderStatusFilter !== 'all' ? (Number(orderStatusFilter) as OrderStatus) : undefined,
          fulfillmentStatus:
            fulfillmentStatusFilter !== 'all'
              ? (Number(fulfillmentStatusFilter) as FulfillmentStatus)
              : undefined,
          fulfillmentMode:
            fulfillmentModeFilter !== 'all'
              ? (Number(fulfillmentModeFilter) as FulfillmentMode)
              : undefined,
          paymentStatus:
            paymentStatusFilter !== 'all'
              ? (Number(paymentStatusFilter) as PaymentStatus)
              : undefined,
          hasPendingDisposition:
            pendingDispositionFilter === 'all' ? undefined : pendingDispositionFilter === 'true',
          fromUtc,
          toUtc,
          q: appliedQuery.trim() || undefined,
          sortBy: hasCustomSort ? sortBy : undefined,
          sortDir: hasCustomSort ? sortDir : undefined,
        }
      : undefined;

    const requestPromise =
      filters?.q && typeof merchantApi.searchOrders === 'function'
        ? merchantApi.searchOrders(slug, { ...filters, page, pageSize: ORDERS_PAGE_SIZE }, controller.signal)
        : merchantApi.getOrders(slug, page, ORDERS_PAGE_SIZE, controller.signal, filters);

    requestPromise
      .then(res => {
        if (ignore || controller.signal.aborted) return;
        setOrdersPage(res);
        setSelectedOrderMap(prev => {
          const keys = Object.keys(prev);
          if (keys.length === 0) return prev;
          let changed = false;
          const next = { ...prev };
          for (const item of res.items) {
            if (next[item.id] && next[item.id] !== item) {
              next[item.id] = item;
              changed = true;
            }
          }
          return changed ? next : prev;
        });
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
  }, [
    slug,
    page,
    queryKey,
    hasActiveFilters,
    orderStatusFilter,
    fulfillmentStatusFilter,
    fulfillmentModeFilter,
    paymentStatusFilter,
    pendingDispositionFilter,
    fromDate,
    toDate,
    sortBy,
    sortDir,
    hasCustomSort,
    storeTimeZoneId,
    dateRangeInvalid,
    appliedQuery,
  ]);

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
    setSelectedOrderMap(prev => (prev[updated.id] ? { ...prev, [updated.id]: updated } : prev));
  }, []);

  const refreshOrdersAfterConflict = useCallback(async () => {
    try {
      const { fromUtc, toUtc } = localDateRangeToUtcParams(fromDate, toDate, storeTimeZoneId);
      const filters: MerchantOrdersFilterParams | undefined = (hasActiveFilters || hasCustomSort)
        ? {
            orderStatus: orderStatusFilter !== 'all' ? (Number(orderStatusFilter) as OrderStatus) : undefined,
            fulfillmentStatus: fulfillmentStatusFilter !== 'all' ? (Number(fulfillmentStatusFilter) as FulfillmentStatus) : undefined,
            fulfillmentMode: fulfillmentModeFilter !== 'all' ? (Number(fulfillmentModeFilter) as FulfillmentMode) : undefined,
            paymentStatus: paymentStatusFilter !== 'all' ? (Number(paymentStatusFilter) as PaymentStatus) : undefined,
            hasPendingDisposition: pendingDispositionFilter === 'all' ? undefined : pendingDispositionFilter === 'true',
            fromUtc,
            toUtc,
            q: appliedQuery.trim() || undefined,
            sortBy: hasCustomSort ? sortBy : undefined,
            sortDir: hasCustomSort ? sortDir : undefined,
          }
        : undefined;
      const fresh = filters?.q && typeof merchantApi.searchOrders === 'function'
        ? await merchantApi.searchOrders(slug, { ...filters, page, pageSize: ORDERS_PAGE_SIZE })
        : await merchantApi.getOrders(slug, page, ORDERS_PAGE_SIZE, undefined, filters);
      setOrdersPage(fresh);
      setRefreshFailedAfterConflict(false);
    } catch {
      setRefreshFailedAfterConflict(true);
    }
  }, [slug, page, hasActiveFilters, hasCustomSort, sortBy, sortDir, appliedQuery, orderStatusFilter, fulfillmentStatusFilter, fulfillmentModeFilter, paymentStatusFilter, pendingDispositionFilter, fromDate, toDate, storeTimeZoneId]);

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

  const applySavedViewDefinition = useCallback(
    (patch: Omit<MerchantOrdersFilterState, 'q' | 'page'>) => {
      updateFilterState(prev => ({
        ...prev,
        ...patch,
        page: 1,
      }));
    },
    [updateFilterState]
  );

  const hasExplicitUrlParams = useMemo(() => {
    if (typeof window === 'undefined') return false;
    const params = new URLSearchParams(window.location.search);
    params.delete('q');
    return Array.from(params.keys()).length > 0;
  }, []);

  const resetAllFilters = useCallback(() => {
    setSearchInput('');
    updateFilterState(() => ({
      q: '',
      orderStatus: 'all',
      fulfillmentStatus: 'all',
      fulfillmentMode: 'all',
      paymentStatus: 'all',
      hasPendingDisposition: 'all',
      fromDate: '',
      toDate: '',
      sortBy: 'createdAt',
      sortDir: 'desc',
      page: 1,
    }));
  }, [updateFilterState]);

  const activeFilterChips: ActiveFilterChip[] = [];
  if (appliedQuery.trim()) {
    activeFilterChips.push({
      key: 'q',
      label: isAr ? 'بحث' : 'Search',
      value: appliedQuery.trim(),
      onRemove: () => {
        setSearchInput('');
        updateFilterState(prev => ({ ...prev, q: '', page: 1 }));
      },
    });
  }
  if (orderStatusFilter !== 'all') {
    activeFilterChips.push({
      key: 'orderStatus',
      label: isAr ? 'حالة الطلب' : 'Order',
      value: getOrderStatusPresentation(Number(orderStatusFilter) as OrderStatus, isAr).label,
      onRemove: () => updateFilterState(prev => ({ ...prev, orderStatus: 'all', page: 1 })),
    });
  }
  if (fulfillmentStatusFilter !== 'all') {
    activeFilterChips.push({
      key: 'fulfillmentStatus',
      label: isAr ? 'التجهيز' : 'Fulfillment',
      value: getFulfillmentStatusPresentation(Number(fulfillmentStatusFilter) as FulfillmentStatus, isAr).label,
      onRemove: () => updateFilterState(prev => ({ ...prev, fulfillmentStatus: 'all', page: 1 })),
    });
  }
  if (fulfillmentModeFilter !== 'all') {
    activeFilterChips.push({
      key: 'fulfillmentMode',
      label: isAr ? 'الاستلام' : 'Mode',
      value: getFulfillmentModeLabel(Number(fulfillmentModeFilter) as FulfillmentMode, isAr),
      onRemove: () => updateFilterState(prev => ({ ...prev, fulfillmentMode: 'all', page: 1 })),
    });
  }
  if (paymentStatusFilter !== 'all') {
    activeFilterChips.push({
      key: 'paymentStatus',
      label: isAr ? 'الدفع' : 'Payment',
      value: getPaymentStatusPresentation(Number(paymentStatusFilter) as PaymentStatus, isAr).label,
      onRemove: () => updateFilterState(prev => ({ ...prev, paymentStatus: 'all', page: 1 })),
    });
  }
  if (pendingDispositionFilter !== 'all') {
    activeFilterChips.push({
      key: 'hasPendingDisposition',
      label: isAr ? 'تسوية المخزون' : 'Disposition',
      value: pendingDispositionFilter === 'true'
        ? (isAr ? 'معلقة' : 'Pending')
        : (isAr ? 'لا توجد' : 'None'),
      onRemove: () => updateFilterState(prev => ({ ...prev, hasPendingDisposition: 'all', page: 1 })),
    });
  }
  if (fromDate || toDate) {
    activeFilterChips.push({
      key: 'dateRange',
      label: isAr ? 'تاريخ إنشاء الطلب' : 'Order created',
      value: `${fromDate || '…'} → ${toDate || '…'}`,
      onRemove: () => updateFilterState(prev => ({ ...prev, fromDate: '', toDate: '', page: 1 })),
    });
  }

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

      <MerchantPageHeader
        eyebrow={isAr ? 'المبيعات والعمليات' : 'Sales & Operations'}
        title={isAr ? 'إدارة الطلبات' : 'Order Management'}
        description={
          isAr
            ? 'تأكيد أو رفض الطلبات المعلقة، متابعة مراحل التجهيز والتوصيل، وتحصيل الدفع عند الاستلام بحماية التزامن التفاؤلي.'
            : 'Confirm or reject pending orders, advance fulfillment stages, and collect COD payments with optimistic concurrency protection.'
        }
        actions={
          <>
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
          </>
        }
      />

      {ordersPage && (
        <div className="grid grid-cols-1 gap-3 sm:grid-cols-3">
          <MerchantKpiCard
            label={isAr ? 'إجمالي الطلبات المطابقة' : 'Matching Orders'}
            numericValue={ordersPage.totalCount}
            icon={ShoppingCart}
            loading={loading && !ordersPage}
          />
          <MerchantKpiCard
            label={isAr ? 'بانتظار التأكيد (الصفحة)' : 'Pending on Page'}
            numericValue={ordersPage.items.filter(o => o.orderStatus === OrderStatus.Pending).length}
            icon={ShoppingCart}
            loading={loading && !ordersPage}
          />
          <MerchantKpiCard
            label={isAr ? 'بانتظار تحصيل COD (الصفحة)' : 'Awaiting COD (Page)'}
            numericValue={ordersPage.items.filter(o => o.paymentStatus === PaymentStatus.Pending).length}
            icon={ShoppingCart}
            loading={loading && !ordersPage}
          />
        </div>
      )}

      <Card>
        <CardContent className="min-w-0 space-y-4 pt-6">
          {/* Quick Triage Filter Bar + Server-Side Search & Filter Grid */}
          <div className="min-w-0 space-y-3 px-4 sm:px-6">
            <MerchantSavedOrderViewsBar
              slug={slug}
              isAr={isAr}
              filterState={filterState}
              hasExplicitUrlParams={hasExplicitUrlParams}
              onApplyDefinition={applySavedViewDefinition}
              onResetToAllOrders={resetAllFilters}
              onConflictError={err => setConflictError(err)}
            />
            <div className="flex min-w-0 flex-wrap items-center justify-between gap-2">
              {(() => {
                const quickTabs = [
                  {
                    id: 'all',
                    label: isAr ? 'جميع الطلبات' : 'All Orders',
                    active:
                      orderStatusFilter === 'all' &&
                      paymentStatusFilter === 'all' &&
                      fulfillmentStatusFilter === 'all',
                    onSelect: () =>
                      updateFilterState(prev => ({
                        ...prev,
                        orderStatus: 'all',
                        fulfillmentStatus: 'all',
                        paymentStatus: 'all',
                        page: 1,
                      })),
                  },
                  {
                    id: 'pending',
                    label: isAr ? 'بانتظار التأكيد' : 'Pending',
                    active: orderStatusFilter === String(OrderStatus.Pending),
                    onSelect: () =>
                      updateFilterState(prev => ({
                        ...prev,
                        orderStatus: String(OrderStatus.Pending),
                        fulfillmentStatus: 'all',
                        paymentStatus: 'all',
                        page: 1,
                      })),
                  },
                  {
                    id: 'confirmed',
                    label: isAr ? 'الطلبات المؤكدة' : 'Confirmed Orders',
                    active:
                      orderStatusFilter === String(OrderStatus.Confirmed) &&
                      fulfillmentStatusFilter === 'all' &&
                      paymentStatusFilter === 'all',
                    onSelect: () =>
                      updateFilterState(prev => ({
                        ...prev,
                        orderStatus: String(OrderStatus.Confirmed),
                        fulfillmentStatus: 'all',
                        paymentStatus: 'all',
                        page: 1,
                      })),
                  },
                  {
                    id: 'cod-pending',
                    label: isAr ? 'بانتظار تحصيل COD' : 'Awaiting COD',
                    active: paymentStatusFilter === String(PaymentStatus.Pending),
                    onSelect: () =>
                      updateFilterState(prev => ({
                        ...prev,
                        orderStatus: 'all',
                        fulfillmentStatus: 'all',
                        paymentStatus: String(PaymentStatus.Pending),
                        page: 1,
                      })),
                  },
                  {
                    id: 'failed',
                    label: isAr ? 'فشل التوصيل' : 'Failed Delivery',
                    active: fulfillmentStatusFilter === String(FulfillmentStatus.Failed),
                    onSelect: () =>
                      updateFilterState(prev => ({
                        ...prev,
                        orderStatus: 'all',
                        fulfillmentStatus: String(FulfillmentStatus.Failed),
                        paymentStatus: 'all',
                        page: 1,
                      })),
                  },
                ];
                const activeTab = quickTabs.find(t => t.active);
                return (
                  <div
                    role="region"
                    tabIndex={0}
                    aria-label={isAr ? 'تصفية سريعة للطلبات' : 'Quick order filters'}
                    className="w-full min-w-0 max-w-full overflow-x-auto pb-1"
                  >
                    <PillNav
                      items={quickTabs.map(t => ({ label: t.label, href: `#${t.id}` }))}
                      activeHref={activeTab ? `#${activeTab.id}` : undefined}
                      linkComponent={PillNavOrderButton}
                      onItemClick={item => {
                        const targetId = (item.href ?? '').replace('#', '');
                        quickTabs.find(t => t.id === targetId)?.onSelect();
                      }}
                      theme="dark"
                      size="sm"
                      surface="solid"
                      highlightColor="#35B985"
                      highlightTextColor="#0B120E"
                      barColor="#101512"
                      textColor="#A5B2A8"
                      collapse="never"
                      intro={false}
                      ariaLabel={isAr ? 'تصفية سريعة للطلبات' : 'Quick order filters'}
                    />
                  </div>
                );
              })()}

              {hasActiveFilters && (
                <Button
                  type="button"
                  size="sm"
                  variant="ghost"
                  onClick={resetAllFilters}
                >
                  <X className="size-3.5" aria-hidden="true" />
                  <span>{isAr ? 'مسح' : 'Clear'}</span>
                </Button>
              )}
            </div>

            <div className="flex flex-col gap-2.5 lg:flex-row lg:items-center">
              <form
                onSubmit={e => {
                  e.preventDefault();
                  updateFilterState(prev => ({ ...prev, q: searchInput, page: 1 }));
                }}
                className="relative min-w-0 flex-1"
              >
                <Search
                  className="pointer-events-none absolute top-1/2 size-4 -translate-y-1/2 text-muted-foreground start-3"
                  aria-hidden="true"
                />
                <input
                  type="search"
                  data-slot="input"
                  value={searchInput}
                  onChange={e => setSearchInput(e.target.value)}
                  placeholder={
                    isAr
                      ? 'بحث برقم الطلب أو رقم هاتف العميل...'
                      : 'Search by order # or customer phone...'
                  }
                  aria-label={isAr ? 'بحث في الطلبات' : 'Search orders'}
                  className="h-9 w-full rounded-[var(--radius-control)] border border-input bg-well/60 ps-9 pe-3 text-xs text-foreground placeholder:text-muted-foreground"
                />
              </form>

              <div className="flex flex-wrap items-center gap-1.5">
                <span className="text-[11px] font-medium text-muted-foreground">
                  {isAr ? 'تاريخ الإنشاء:' : 'Created:'}
                </span>
                <label className="sr-only" htmlFor="ordersFromDate">
                  {isAr ? 'تاريخ إنشاء الطلب من' : 'Order created from date'}
                </label>
                <input
                  id="ordersFromDate"
                  type="date"
                  aria-label={isAr ? 'تاريخ إنشاء الطلب من' : 'Order created from date'}
                  value={fromDate}
                  onChange={e =>
                    updateFilterState(prev => ({ ...prev, fromDate: e.target.value, page: 1 }))
                  }
                  className="h-9 rounded-[var(--radius-control)] border border-input bg-background px-2 text-xs"
                />
                <span className="text-xs text-muted-foreground">–</span>
                <label className="sr-only" htmlFor="ordersToDate">
                  {isAr ? 'تاريخ إنشاء الطلب إلى' : 'Order created to date'}
                </label>
                <input
                  id="ordersToDate"
                  type="date"
                  aria-label={isAr ? 'تاريخ إنشاء الطلب إلى' : 'Order created to date'}
                  value={toDate}
                  onChange={e =>
                    updateFilterState(prev => ({ ...prev, toDate: e.target.value, page: 1 }))
                  }
                  className="h-9 rounded-[var(--radius-control)] border border-input bg-background px-2 text-xs"
                />
              </div>
            </div>

            <div className="grid grid-cols-1 gap-2 sm:grid-cols-2 lg:grid-cols-5">
              <select
                aria-label={isAr ? 'تصفية حسب حالة الطلب' : 'Filter by order status'}
                value={orderStatusFilter}
                onChange={e =>
                  updateFilterState(prev => ({ ...prev, orderStatus: e.target.value, page: 1 }))
                }
                className="h-9 w-full rounded-[var(--radius-control)] border border-input px-2.5 text-xs"
              >
                <option value="all">{isAr ? 'كل الحالات' : 'All Order Statuses'}</option>
                <option value={String(OrderStatus.Pending)}>{isAr ? 'معلق' : 'Pending'}</option>
                <option value={String(OrderStatus.Confirmed)}>{isAr ? 'مؤكد' : 'Confirmed'}</option>
                <option value={String(OrderStatus.Completed)}>{isAr ? 'مكتمل' : 'Completed'}</option>
                <option value={String(OrderStatus.Cancelled)}>{isAr ? 'ملغي' : 'Cancelled'}</option>
                <option value={String(OrderStatus.Rejected)}>{isAr ? 'مرفوض' : 'Rejected'}</option>
              </select>

              <select
                aria-label={isAr ? 'تصفية حسب حالة التجهيز' : 'Filter by fulfillment status'}
                value={fulfillmentStatusFilter}
                onChange={e =>
                  updateFilterState(prev => ({ ...prev, fulfillmentStatus: e.target.value, page: 1 }))
                }
                className="h-9 w-full rounded-[var(--radius-control)] border border-input px-2.5 text-xs"
              >
                <option value="all">{isAr ? 'كل مراحل التجهيز' : 'All Fulfillment'}</option>
                <option value={String(FulfillmentStatus.Unfulfilled)}>{isAr ? 'غير مجهز' : 'Unfulfilled'}</option>
                <option value={String(FulfillmentStatus.Preparing)}>{isAr ? 'قيد التجهيز' : 'Preparing'}</option>
                <option value={String(FulfillmentStatus.OutForDelivery)}>{isAr ? 'قيد التوصيل' : 'Out for Delivery'}</option>
                <option value={String(FulfillmentStatus.ReadyForPickup)}>{isAr ? 'جاهز للاستلام' : 'Ready for Pickup'}</option>
                <option value={String(FulfillmentStatus.Delivered)}>{isAr ? 'تم التوصيل' : 'Delivered'}</option>
                <option value={String(FulfillmentStatus.PickedUp)}>{isAr ? 'تم الاستلام' : 'Picked Up'}</option>
                <option value={String(FulfillmentStatus.Failed)}>{isAr ? 'فشل التوصيل' : 'Failed'}</option>
                <option value={String(FulfillmentStatus.Cancelled)}>{isAr ? 'تنفيذ ملغي' : 'Cancelled'}</option>
              </select>

              <select
                aria-label={isAr ? 'تصفية حسب طريقة الاستلام' : 'Filter by fulfillment mode'}
                value={fulfillmentModeFilter}
                onChange={e =>
                  updateFilterState(prev => ({ ...prev, fulfillmentMode: e.target.value, page: 1 }))
                }
                className="h-9 w-full rounded-[var(--radius-control)] border border-input px-2.5 text-xs"
              >
                <option value="all">{isAr ? 'كل الطرق' : 'All Modes'}</option>
                <option value={String(FulfillmentMode.Delivery)}>{isAr ? 'توصيل' : 'Delivery'}</option>
                <option value={String(FulfillmentMode.Pickup)}>{isAr ? 'استلام من المتجر' : 'Pickup'}</option>
              </select>

              <select
                aria-label={isAr ? 'تصفية حسب حالة الدفع' : 'Filter by payment status'}
                value={paymentStatusFilter}
                onChange={e =>
                  updateFilterState(prev => ({ ...prev, paymentStatus: e.target.value, page: 1 }))
                }
                className="h-9 w-full rounded-[var(--radius-control)] border border-input px-2.5 text-xs"
              >
                <option value="all">{isAr ? 'كل حالات الدفع' : 'All Payments'}</option>
                <option value={String(PaymentStatus.Pending)}>{isAr ? 'COD معلق' : 'COD Pending'}</option>
                <option value={String(PaymentStatus.Collected)}>{isAr ? 'تم التحصيل' : 'Collected'}</option>
                <option value={String(PaymentStatus.Voided)}>{isAr ? 'ملغي الدفع' : 'Voided'}</option>
              </select>

              <select
                aria-label={isAr ? 'تصفية حسب تسوية المخزون المعلقة' : 'Filter by pending disposition'}
                value={pendingDispositionFilter}
                onChange={e =>
                  updateFilterState(prev => ({
                    ...prev,
                    hasPendingDisposition: e.target.value as TriStateFilter,
                    page: 1,
                  }))
                }
                className="h-9 w-full rounded-[var(--radius-control)] border border-input px-2.5 text-xs"
              >
                <option value="all">{isAr ? 'كل حالات التسوية' : 'All Dispositions'}</option>
                <option value="true">{isAr ? 'بانتظار تسوية المخزون' : 'Pending Disposition'}</option>
                <option value="false">{isAr ? 'بدون تسوية معلقة' : 'No Pending Disposition'}</option>
              </select>

              <select
                aria-label={isAr ? 'ترتيب الطلبات حسب' : 'Sort orders by'}
                value={sortBy}
                onChange={e =>
                  updateFilterState(prev => ({
                    ...prev,
                    sortBy: e.target.value as MerchantOrderSortField,
                    page: 1,
                  }))
                }
                className="h-9 w-full rounded-[var(--radius-control)] border border-input px-2.5 text-xs"
              >
                <option value="createdAt">{isAr ? 'تاريخ الإنشاء' : 'Sort: Created Date'}</option>
                <option value="orderNumber">{isAr ? 'رقم الطلب' : 'Sort: Order Number'}</option>
                <option value="total">{isAr ? 'إجمالي الطلب' : 'Sort: Order Total'}</option>
                <option value="orderStatus">{isAr ? 'حالة الطلب' : 'Sort: Order Status'}</option>
                <option value="fulfillmentStatus">{isAr ? 'حالة التجهيز' : 'Sort: Fulfillment Status'}</option>
                <option value="paymentStatus">{isAr ? 'حالة الدفع' : 'Sort: Payment Status'}</option>
              </select>

              <select
                aria-label={isAr ? 'اتجاه الترتيب' : 'Sort direction'}
                value={sortDir}
                onChange={e =>
                  updateFilterState(prev => ({
                    ...prev,
                    sortDir: e.target.value as MerchantOrderSortDirection,
                    page: 1,
                  }))
                }
                className="h-9 w-full rounded-[var(--radius-control)] border border-input px-2.5 text-xs"
              >
                <option value="desc">{isAr ? 'تنازلي' : 'Descending'}</option>
                <option value="asc">{isAr ? 'تصاعدي' : 'Ascending'}</option>
              </select>
            </div>

            <MerchantActiveFilterChips
              chips={activeFilterChips}
              onClearAll={resetAllFilters}
            />

            {selectedOrders.length > 0 && (
              <div
                role="region"
                aria-label={isAr ? 'الطلبات المحددة' : 'Selected orders'}
                className="flex flex-wrap items-center justify-between gap-2 rounded-[var(--radius-control)] border border-primary/30 bg-primary/10 px-3 py-2 text-xs"
              >
                <span className="font-semibold text-foreground">
                  {isAr
                    ? `تم تحديد ${formatNumber(selectedOrders.length, locale)} طلب`
                    : `${formatNumber(selectedOrders.length, locale)} selected`}
                </span>
                <div className="flex flex-wrap items-center gap-2">
                  <Button
                    type="button"
                    size="sm"
                    variant="outline"
                    onClick={() => setBatchPrintOpen(true)}
                  >
                    <Printer className="size-3.5" aria-hidden="true" />
                    <span>{isAr ? 'طباعة بوالص التجهيز' : 'Print Packing Slips'}</span>
                  </Button>
                  <Button
                    type="button"
                    size="sm"
                    variant="ghost"
                    onClick={clearSelection}
                  >
                    <X className="size-3.5" aria-hidden="true" />
                    <span>{isAr ? 'إلغاء التحديد' : 'Clear selection'}</span>
                  </Button>
                </div>
              </div>
            )}
          </div>

          {dateRangeInvalid && (
            <p role="alert" className="px-4 text-xs text-destructive sm:px-6">
              {isAr
                ? 'تاريخ البداية يجب أن يكون أقدم من أو مساوياً لتاريخ النهاية.'
                : 'Start date must be on or before end date.'}
            </p>
          )}

          {activeLoadError && !ordersPage ? (
            <SectionErrorState
              error={activeLoadError}
              slug={slug}
              onRetry={reloadPage}
              onNavigate={onNavigate}
            />
          ) : loading && !ordersPage ? (
            <div role="status" aria-live="polite" className="space-y-3 px-4 sm:px-6">
              <span className="sr-only">
                {isAr ? 'جارٍ تحميل الطلبات...' : 'Loading orders...'}
              </span>
              <Skeleton className="h-12 w-full" />
              <Skeleton className="h-14 w-full" />
              <Skeleton className="h-14 w-full" />
              <Skeleton className="h-14 w-full" />
            </div>
          ) : !ordersPage || ordersPage.items.length === 0 ? (
            hasActiveFilters ? (
              <MerchantEmptyState
                variant="no-results"
                headingLevel="h2"
                icon={Search}
                title={isAr ? 'لا توجد طلبات تطابق الفلاتر الحالية.' : 'No orders match the current filters.'}
                description={
                  isAr
                    ? 'جرّب تعديل معايير البحث أو مسح الفلاتر لعرض جميع الطلبات.'
                    : 'Try adjusting your search or clear active filters to view all orders.'
                }
                primaryAction={{
                  label: isAr ? 'مسح الفلاتر' : 'Clear filters',
                  onClick: resetAllFilters,
                }}
              />
            ) : (
              <MerchantEmptyState
                variant="no-data"
                headingLevel="h2"
                icon={ShoppingCart}
                title={isAr ? 'لا توجد طلبات حتى الآن.' : 'No orders yet.'}
                description={
                  isAr
                    ? 'ستظهر طلبات العملاء هنا فور إتمام الشراء من واجهة المتجر.'
                    : 'Customer orders will appear here as soon as checkouts complete on your storefront.'
                }
              />
            )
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
                      <TableHead className="w-10 px-2.5">
                        <input
                          type="checkbox"
                          aria-label={isAr ? 'تحديد جميع طلبات الصفحة' : 'Select all orders on page'}
                          checked={allVisibleSelected}
                          ref={el => {
                            if (el) el.indeterminate = someVisibleSelected;
                          }}
                          onChange={toggleSelectAllVisible}
                          className="size-4 cursor-pointer rounded border-input accent-primary"
                        />
                      </TableHead>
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
                      const resSt = getOrderReservationSummaryPresentation(
                        order.reservationSummary,
                        isAr
                      );
                      const shortCustomer = order.customerId.slice(0, 8);

                      return (
                        <TableRow key={order.id}>
                          <TableCell className="w-10 px-2.5">
                            <input
                              type="checkbox"
                              aria-label={
                                isAr
                                  ? `تحديد الطلب ${order.orderNumber}`
                                  : `Select order ${order.orderNumber}`
                              }
                              checked={Boolean(selectedOrderMap[order.id])}
                              onChange={() => toggleOrderSelection(order)}
                              className="size-4 cursor-pointer rounded border-input accent-primary"
                            />
                          </TableCell>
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
                              <MerchantStatusBadge domain="order" state={order.orderStatus} />
                              <span className="text-[11px] text-muted-foreground">
                                {resSt.label}
                              </span>
                            </div>
                          </TableCell>
                          <TableCell className="px-2.5">
                            <div className="flex flex-col items-start gap-1">
                              <MerchantStatusBadge domain="fulfillment" state={order.fulfillmentStatus} />
                              <MerchantStatusBadge domain="payment" state={order.paymentStatus} />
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
              <div className="space-y-3 px-4 sm:px-6">
                {ordersPage.items.map(order => (
                    <div
                      key={order.id}
                      className="rounded-[var(--radius-card)] border border-border bg-well/40 p-4 space-y-3"
                    >
                      <div className="flex flex-wrap items-start justify-between gap-2">
                        <div className="flex items-center gap-2">
                          <input
                            type="checkbox"
                            aria-label={
                              isAr
                                ? `تحديد الطلب ${order.orderNumber}`
                                : `Select order ${order.orderNumber}`
                            }
                            checked={Boolean(selectedOrderMap[order.id])}
                            onChange={() => toggleOrderSelection(order)}
                            className="size-4 cursor-pointer rounded border-input accent-primary"
                          />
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
                        <MerchantStatusBadge domain="order" state={order.orderStatus} />
                        <MerchantStatusBadge domain="fulfillment" state={order.fulfillmentStatus} />
                        <MerchantStatusBadge domain="payment" state={order.paymentStatus} />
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
                ))}
              </div>
              )}

              {/* Server Pagination Controls */}
              <div className="px-4 sm:px-6">
                <MerchantPagination
                  page={ordersPage.page}
                  totalPages={ordersPage.totalPages}
                  totalCount={ordersPage.totalCount}
                  loading={loading}
                  onPageChange={nextPage =>
                    updateFilterState(prev => ({ ...prev, page: Math.max(1, nextPage) }))
                  }
                />
              </div>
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
      <MerchantOrderBatchPrintDialog
        slug={slug}
        orders={selectedOrders}
        open={batchPrintOpen}
        isAr={isAr}
        locale={locale}
        onClose={() => setBatchPrintOpen(false)}
      />
    </div>
  );
}
