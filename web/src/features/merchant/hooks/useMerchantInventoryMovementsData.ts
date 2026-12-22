import { useCallback, useEffect, useState } from 'react';
import type { ApiError } from '@/api/client';
import {
  InventoryAdjustmentOperationType,
  type MerchantInventoryMovementDto,
  type MerchantPagedInventoryMovementsDto,
  type MerchantProductDto,
  type OrderDto,
} from '@/api/contracts';
import type { MerchantInventoryMovementsFilterParams } from '@/api/endpoints/merchant.api';
import { merchantApi } from '@/api/endpoints';
import { useAppPreferences } from '@/lib/app-preferences';
import { formatNumber } from '@/lib/format';
import {
  localDateRangeToUtcParams,
  parseInventoryMovementsSearchParams,
  serializeInventoryMovementsSearchParams,
  syncUrlSearchParams,
  type MerchantInventoryMovementsFilterState,
} from '../components/merchant-filters';
import { isAbortError, toApiError } from '../components/merchant-labels';
import type { ActiveFilterChip } from '../components/shared/MerchantActiveFilterChips';

export const MOVEMENTS_PAGE_SIZE = 20;

export function getOperationPresentation(
  operationType: InventoryAdjustmentOperationType,
  isAr: boolean
): { label: string; variant: 'success' | 'warning' | 'destructive' | 'neutral' | 'secondary' } {
  switch (operationType) {
    case InventoryAdjustmentOperationType.InitialStock:
      return { label: isAr ? 'مخزون ابتدائي' : 'Initial Stock', variant: 'success' };
    case InventoryAdjustmentOperationType.ManualIncrease:
      return { label: isAr ? 'زيادة يدوية' : 'Manual Increase', variant: 'success' };
    case InventoryAdjustmentOperationType.ManualDecrease:
      return { label: isAr ? 'تخفيض يدوي' : 'Manual Decrease', variant: 'warning' };
    case InventoryAdjustmentOperationType.OrderCommitted:
      return { label: isAr ? 'خصم تحصيل طلب' : 'Order Committed (COD)', variant: 'secondary' };
    case InventoryAdjustmentOperationType.WriteOffDamaged:
      return { label: isAr ? 'شطب تالف' : 'Damaged Write-Off', variant: 'destructive' };
    case InventoryAdjustmentOperationType.WriteOffLost:
      return { label: isAr ? 'شطب مفقود' : 'Lost Write-Off', variant: 'destructive' };
    default:
      return { label: isAr ? 'تعديل مخزون' : 'Stock Adjustment', variant: 'neutral' };
  }
}

export function formatSignedDelta(value: number, locale: string): string {
  const formatted = formatNumber(Math.abs(value), locale);
  if (value > 0) return `+${formatted}`;
  if (value < 0) return `-${formatted}`;
  return formatted;
}

export function useMerchantInventoryMovementsData(slug: string) {
  const { isAr, locale } = useAppPreferences();

  const [movementsPage, setMovementsPage] = useState<MerchantPagedInventoryMovementsDto | null>(null);
  const [products, setProducts] = useState<MerchantProductDto[]>([]);
  const [productsPage, setProductsPage] = useState(1);
  const [productsHaveMore, setProductsHaveMore] = useState(false);
  const [loadingMoreProducts, setLoadingMoreProducts] = useState(false);
  const [productsLoadError, setProductsLoadError] = useState(false);
  const [storeTimeZoneId, setStoreTimeZoneId] = useState<string>('UTC');

  const [filterState, setFilterState] = useState<MerchantInventoryMovementsFilterState>(() =>
    parseInventoryMovementsSearchParams(
      typeof window !== 'undefined' ? window.location.search : ''
    )
  );
  const [searchInput, setSearchInput] = useState(() => filterState.q);

  const { q: appliedQuery, productId: productFilter, operationType: operationFilter, fromDate, toDate, page } = filterState;
  const dateRangeInvalid = Boolean(fromDate && toDate && fromDate > toDate);

  const [settledKey, setSettledKey] = useState('');
  const [loadError, setLoadError] = useState<ApiError | null>(null);
  const [orderLookupError, setOrderLookupError] = useState<ApiError | null>(null);
  const [reloadTick, setReloadTick] = useState(0);

  const [selectedMovement, setSelectedMovement] = useState<MerchantInventoryMovementDto | null>(null);
  const [detailsOrder, setDetailsOrder] = useState<OrderDto | null>(null);
  const [detailsOrderLoading, setDetailsOrderLoading] = useState(false);

  const updateFilterState = useCallback(
    (updater: (prev: MerchantInventoryMovementsFilterState) => MerchantInventoryMovementsFilterState) => {
      setFilterState(prev => {
        const next = updater(prev);
        syncUrlSearchParams(serializeInventoryMovementsSearchParams(next));
        return next;
      });
    },
    []
  );

  useEffect(() => {
    if (typeof window === 'undefined') return;
    const onPopState = () => {
      const parsed = parseInventoryMovementsSearchParams(window.location.search);
      setFilterState(parsed);
      setSearchInput(parsed.q);
    };
    window.addEventListener('popstate', onPopState);
    return () => window.removeEventListener('popstate', onPopState);
  }, []);

  useEffect(() => {
    const controller = new AbortController();
    merchantApi
      .getProducts(slug, undefined, 1, 50, controller.signal)
      .then(res => {
        if (!controller.signal.aborted) {
          setProducts(res.items ?? []);
          setProductsPage(1);
          setProductsHaveMore(res.page * res.pageSize < res.totalCount);
          setProductsLoadError(false);
        }
      })
      .catch(() => {
        if (!controller.signal.aborted) setProductsLoadError(true);
      });
    return () => controller.abort();
  }, [slug]);

  const loadMoreProducts = async () => {
    if (loadingMoreProducts || !productsHaveMore) return;
    setLoadingMoreProducts(true);
    try {
      const nextPage = productsPage + 1;
      const result = await merchantApi.getProducts(slug, undefined, nextPage, 50);
      setProducts(current => [...current, ...(result.items ?? [])]);
      setProductsPage(nextPage);
      setProductsHaveMore(nextPage * result.pageSize < result.totalCount);
      setProductsLoadError(false);
    } catch {
      setProductsLoadError(true);
    } finally {
      setLoadingMoreProducts(false);
    }
  };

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
        // Fallback to UTC
      });
    return () => controller.abort();
  }, [slug, fromDate, toDate]);

  const hasActiveFilters =
    appliedQuery.trim().length > 0 ||
    productFilter !== 'all' ||
    operationFilter !== 'all' ||
    fromDate.length > 0 ||
    toDate.length > 0;

  const resetAllFilters = useCallback(() => {
    setSearchInput('');
    updateFilterState(() => ({
      q: '',
      productId: 'all',
      operationType: 'all',
      fromDate: '',
      toDate: '',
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
  if (productFilter !== 'all') {
    const matchedProduct = products.find(p => p.id === productFilter);
    activeFilterChips.push({
      key: 'productId',
      label: isAr ? 'المنتج' : 'Product',
      value: matchedProduct ? matchedProduct.name : (isAr ? 'منتج محدد' : 'Selected product'),
      onRemove: () => updateFilterState(prev => ({ ...prev, productId: 'all', page: 1 })),
    });
  }
  if (operationFilter !== 'all') {
    activeFilterChips.push({
      key: 'operationType',
      label: isAr ? 'العملية' : 'Operation',
      value: getOperationPresentation(Number(operationFilter) as InventoryAdjustmentOperationType, isAr).label,
      onRemove: () => updateFilterState(prev => ({ ...prev, operationType: 'all', page: 1 })),
    });
  }
  if (fromDate || toDate) {
    activeFilterChips.push({
      key: 'dateRange',
      label: isAr ? 'تاريخ الحركة' : 'Movement date',
      value: `${fromDate || '…'} → ${toDate || '…'}`,
      onRemove: () => updateFilterState(prev => ({ ...prev, fromDate: '', toDate: '', page: 1 })),
    });
  }

  const queryKey = `${slug}:${page}:${appliedQuery}:${productFilter}:${operationFilter}:${fromDate}:${toDate}:${storeTimeZoneId}:${reloadTick}`;
  const loading = !dateRangeInvalid && settledKey !== queryKey;
  const activeLoadError = settledKey === queryKey ? loadError : null;

  const reloadPage = useCallback(() => setReloadTick(t => t + 1), []);

  useEffect(() => {
    if (dateRangeInvalid) return;
    let ignore = false;
    const controller = new AbortController();

    const { fromUtc, toUtc } = localDateRangeToUtcParams(fromDate, toDate, storeTimeZoneId);
    const filters: MerchantInventoryMovementsFilterParams | undefined = hasActiveFilters
      ? {
          productId: productFilter !== 'all' ? productFilter : undefined,
          operationType:
            operationFilter !== 'all'
              ? (Number(operationFilter) as InventoryAdjustmentOperationType)
              : undefined,
          fromUtc,
          toUtc,
          q: appliedQuery.trim() || undefined,
        }
      : undefined;

    merchantApi
      .getInventoryMovements(slug, page, MOVEMENTS_PAGE_SIZE, controller.signal, filters)
      .then(res => {
        if (ignore || controller.signal.aborted) return;
        setMovementsPage(res);
        setLoadError(null);
        setSettledKey(queryKey);
      })
      .catch(err => {
        if (ignore || controller.signal.aborted || isAbortError(err)) return;
        setLoadError(
          toApiError(
            err,
            isAr ? 'تعذر تحميل سجل حركات المخزون.' : 'Failed to load inventory movement history.'
          )
        );
        setSettledKey(queryKey);
      });

    return () => {
      ignore = true;
      controller.abort();
    };
  }, [
    slug,
    page,
    appliedQuery,
    productFilter,
    operationFilter,
    fromDate,
    toDate,
    storeTimeZoneId,
    dateRangeInvalid,
    hasActiveFilters,
    queryKey,
    isAr,
  ]);

  const handleOpenRelatedOrder = async (orderId: string) => {
    setOrderLookupError(null);
    setDetailsOrderLoading(true);
    try {
      const order = await merchantApi.getOrderById(slug, orderId);
      setDetailsOrder(order);
    } catch (err) {
      setOrderLookupError(
        toApiError(err, isAr ? 'تعذر تحميل تفاصيل الطلب المرتبط.' : 'Failed to load related order details.')
      );
    } finally {
      setDetailsOrderLoading(false);
    }
  };

  const totalCount = movementsPage?.totalCount ?? 0;
  const totalPages = totalCount === 0 ? 0 : Math.ceil(totalCount / (movementsPage?.pageSize ?? MOVEMENTS_PAGE_SIZE));

  return {
    isAr,
    locale,
    movementsPage,
    products,
    productsHaveMore,
    loadingMoreProducts,
    productsLoadError,
    loadMoreProducts,
    searchInput,
    setSearchInput,
    productFilter,
    operationFilter,
    fromDate,
    toDate,
    dateRangeInvalid,
    hasActiveFilters,
    activeFilterChips,
    updateFilterState,
    resetAllFilters,
    loading,
    activeLoadError,
    orderLookupError,
    reloadPage,
    selectedMovement,
    setSelectedMovement,
    detailsOrder,
    setDetailsOrder,
    detailsOrderLoading,
    handleOpenRelatedOrder,
    totalCount,
    totalPages,
  };
}
