import { useCallback, useEffect, useMemo, useRef, useState } from 'react';
import type { ApiError } from '@/api/client';
import {
  FulfillmentMode,
  FulfillmentStatus,
  OrderStatus,
  PaymentStatus,
  type PagedOrdersResponse,
} from '@/api/contracts';
import { merchantApi, type MerchantOrdersFilterParams } from '@/api/endpoints';
import {
  getFulfillmentModeLabel,
  getFulfillmentStatusPresentation,
  getOrderStatusPresentation,
  getPaymentStatusPresentation,
  isAbortError,
  toApiError,
} from '../merchant-labels';
import {
  localDateRangeToUtcParams,
  parseOrdersSearchParams,
  serializeOrdersSearchParams,
  syncUrlSearchParams,
  type MerchantOrdersFilterState,
} from '../merchant-filters';
import type { ActiveFilterChip } from '../shared/MerchantActiveFilterChips';

const ORDERS_PAGE_SIZE = 20;

export function useMerchantOrdersData({
  slug,
  initialSearchQuery,
  isAr,
  onOrdersLoaded,
}: {
  slug: string;
  initialSearchQuery?: string;
  isAr: boolean;
  onOrdersLoaded: (items: PagedOrdersResponse['items']) => void;
}) {
  const onOrdersLoadedRef = useRef(onOrdersLoaded);
  useEffect(() => {
    onOrdersLoadedRef.current = onOrdersLoaded;
  }, [onOrdersLoaded]);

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
  const [conflictError, setConflictError] = useState<ApiError | null>(null);
  const [refreshFailedAfterConflict, setRefreshFailedAfterConflict] = useState(false);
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
  const selectionScopeKey = `${slug}:${page}:${appliedQuery}:${orderStatusFilter}:${fulfillmentStatusFilter}:${fulfillmentModeFilter}:${paymentStatusFilter}:${pendingDispositionFilter}:${fromDate}:${toDate}:${sortBy}:${sortDir}`;
  const loading = !dateRangeInvalid && settledKey !== queryKey;
  const activeLoadError = settledKey === queryKey ? loadError : null;

  const reloadPage = useCallback(() => {
    setReloadTick(t => t + 1);
  }, []);

  const buildFilters = useCallback(
    (includeSort: boolean): MerchantOrdersFilterParams | undefined => {
      if (!includeSort && !hasActiveFilters) return undefined;
      if (includeSort && !hasActiveFilters && !hasCustomSort) return undefined;
      const { fromUtc, toUtc } = localDateRangeToUtcParams(fromDate, toDate, storeTimeZoneId);
      return {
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
          paymentStatusFilter !== 'all' ? (Number(paymentStatusFilter) as PaymentStatus) : undefined,
        hasPendingDisposition:
          pendingDispositionFilter === 'all' ? undefined : pendingDispositionFilter === 'true',
        fromUtc,
        toUtc,
        q: appliedQuery.trim() || undefined,
        sortBy: hasCustomSort ? sortBy : undefined,
        sortDir: hasCustomSort ? sortDir : undefined,
      };
    },
    [
      hasActiveFilters,
      hasCustomSort,
      fromDate,
      toDate,
      storeTimeZoneId,
      orderStatusFilter,
      fulfillmentStatusFilter,
      fulfillmentModeFilter,
      paymentStatusFilter,
      pendingDispositionFilter,
      appliedQuery,
      sortBy,
      sortDir,
    ]
  );

  useEffect(() => {
    if (dateRangeInvalid) return;
    let ignore = false;
    const controller = new AbortController();
    const filters = buildFilters(false);

    const requestPromise =
      filters?.q && typeof merchantApi.searchOrders === 'function'
        ? merchantApi.searchOrders(
            slug,
            { ...filters, page, pageSize: ORDERS_PAGE_SIZE },
            controller.signal
          )
        : merchantApi.getOrders(slug, page, ORDERS_PAGE_SIZE, controller.signal, filters);

    requestPromise
      .then(res => {
        if (ignore || controller.signal.aborted) return;
        setOrdersPage(res);
        onOrdersLoadedRef.current(res.items);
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
  }, [slug, page, queryKey, dateRangeInvalid, buildFilters]);

  const refreshOrdersAfterConflict = useCallback(async () => {
    try {
      const filters = buildFilters(true);
      const fresh =
        filters?.q && typeof merchantApi.searchOrders === 'function'
          ? await merchantApi.searchOrders(slug, { ...filters, page, pageSize: ORDERS_PAGE_SIZE })
          : await merchantApi.getOrders(slug, page, ORDERS_PAGE_SIZE, undefined, filters);
      setOrdersPage(fresh);
      setRefreshFailedAfterConflict(false);
    } catch {
      setRefreshFailedAfterConflict(true);
    }
  }, [slug, page, buildFilters]);

  const applySavedViewDefinition = useCallback(
    (patch: Omit<MerchantOrdersFilterState, 'q' | 'page'>) => {
      updateFilterState(prev => ({ ...prev, ...patch, page: 1 }));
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
      value: getFulfillmentStatusPresentation(
        Number(fulfillmentStatusFilter) as FulfillmentStatus,
        isAr
      ).label,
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
      value:
        pendingDispositionFilter === 'true'
          ? isAr
            ? 'معلقة'
            : 'Pending'
          : isAr
            ? 'لا توجد'
            : 'None',
      onRemove: () =>
        updateFilterState(prev => ({ ...prev, hasPendingDisposition: 'all', page: 1 })),
    });
  }
  if (fromDate || toDate) {
    activeFilterChips.push({
      key: 'dateRange',
      label: isAr ? 'تاريخ إنشاء الطلب' : 'Order created',
      value: `${fromDate || '…'} → ${toDate || '…'}`,
      onRemove: () =>
        updateFilterState(prev => ({ ...prev, fromDate: '', toDate: '', page: 1 })),
    });
  }

  return {
    ordersPage,
    setOrdersPage,
    filterState,
    updateFilterState,
    searchInput,
    setSearchInput,
    dateRangeInvalid,
    hasActiveFilters,
    selectionScopeKey,
    loading,
    activeLoadError,
    conflictError,
    setConflictError,
    refreshFailedAfterConflict,
    reloadPage,
    refreshOrdersAfterConflict,
    applySavedViewDefinition,
    hasExplicitUrlParams,
    resetAllFilters,
    activeFilterChips,
  };
}
