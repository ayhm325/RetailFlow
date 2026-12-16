import { useCallback, useEffect, useState } from 'react';
import { Eye, History, Info, RefreshCw, Search, SearchX, X } from 'lucide-react';
import type { ApiError } from '@/api/client';
import {
  InventoryAdjustmentOperationType,
  type MerchantInventoryMovementDto,
  type MerchantPagedInventoryMovementsDto,
  type MerchantProductDto,
  type OrderDto,
} from '@/api/contracts';
import { type MerchantInventoryMovementsFilterParams } from '@/api/endpoints/merchant.api';
import { merchantApi } from '@/api/endpoints';
import { ApiErrorBanner } from '@/components/shared/ApiErrorBanner';
import { Badge } from '@/components/ui/badge';
import { Button } from '@/components/ui/button';
import { Card, CardContent } from '@/components/ui/card';
import {
  Dialog,
  DialogContent,
  DialogDescription,
  DialogHeader,
  DialogTitle,
} from '@/components/ui/dialog';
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
import { formatDateTime, formatNumber } from '@/lib/format';
import {
  getDeliveryFailureReasonLabel,
  isAbortError,
  toApiError,
} from './merchant-labels';
import {
  localDateRangeToUtcParams,
  parseInventoryMovementsSearchParams,
  serializeInventoryMovementsSearchParams,
  syncUrlSearchParams,
  type MerchantInventoryMovementsFilterState,
} from './merchant-filters';
import { SectionErrorState } from './MerchantFeedbackBanners';
import { MerchantOrderDetailDialog } from './orders/MerchantOrderDetailDialog';
import { MerchantActiveFilterChips, type ActiveFilterChip } from './shared/MerchantActiveFilterChips';
import { MerchantEmptyState } from './shared/MerchantEmptyState';
import { MerchantKpiCard } from './shared/MerchantKpiCard';
import { MerchantPageHeader } from './shared/MerchantPageHeader';
import { MerchantPagination } from './shared/MerchantPagination';
import { useCompactViewport } from './use-compact-viewport';

const MOVEMENTS_PAGE_SIZE = 20;

function getOperationPresentation(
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

function formatSignedDelta(value: number, locale: string): string {
  const formatted = formatNumber(Math.abs(value), locale);
  if (value > 0) return `+${formatted}`;
  if (value < 0) return `-${formatted}`;
  return formatted;
}

export function MerchantInventoryMovementsSection({
  slug,
  onNavigate,
}: {
  slug: string;
  onNavigate: (to: string) => void;
}) {
  const { isAr, locale } = useAppPreferences();
  const isCompactViewport = useCompactViewport();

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

  return (
    <section className="space-y-4" aria-label={isAr ? 'سجل حركات المخزون' : 'Inventory Movement History'}>
      <MerchantPageHeader
        eyebrow={isAr ? 'تدقيق المخزون' : 'Inventory Audit'}
        title={isAr ? 'سجل حركات المخزون' : 'Inventory Movement History'}
        description={
          isAr
            ? 'سجل تاريخي للقراءة فقط لجميع التغييرات الفعلية في الكمية المتوفرة (On-Hand) وعمليات الشطب والتسليم.'
            : 'Read-only historical ledger of physical On-Hand stock changes, manual adjustments, order commitments, and write-offs.'
        }
        leading={
          <span className="inline-flex size-9 items-center justify-center rounded-[var(--radius-control)] border border-border bg-card text-primary shadow-xs">
            <History className="size-4" aria-hidden="true" />
          </span>
        }
        actions={
          <>
            <Button
              size="sm"
              variant="outline"
              onClick={() => onNavigate(`/s/${encodeURIComponent(slug)}/merchant/products`)}
            >
              <span>{isAr ? 'إدارة كميات المخزون' : 'Manage Stock Levels'}</span>
            </Button>
            <Button size="sm" variant="outline" onClick={reloadPage} disabled={loading}>
              <RefreshCw className="size-3.5" aria-hidden="true" />
              <span>{isAr ? 'تحديث' : 'Refresh'}</span>
            </Button>
          </>
        }
      />

      {orderLookupError && <ApiErrorBanner error={orderLookupError} />}

      {movementsPage && (
        <div className="grid grid-cols-1 gap-3 sm:grid-cols-3">
          <MerchantKpiCard
            label={isAr ? 'إجمالي الحركات المطابقة' : 'Matching Ledger Entries'}
            numericValue={movementsPage.totalCount}
            icon={History}
            loading={loading && !movementsPage}
          />
          <MerchantKpiCard
            label={isAr ? 'إضافات في الصفحة' : 'Increases (Page)'}
            numericValue={movementsPage.items.filter(m => m.onHandDelta > 0).length}
            icon={History}
            loading={loading && !movementsPage}
          />
          <MerchantKpiCard
            label={isAr ? 'خصومات في الصفحة' : 'Decreases (Page)'}
            numericValue={movementsPage.items.filter(m => m.onHandDelta < 0).length}
            icon={History}
            loading={loading && !movementsPage}
          />
        </div>
      )}

      <Card>
        <CardContent className="space-y-4 pt-6">
          <div className="space-y-2.5 px-4 sm:px-6">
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
                      ? 'بحث باسم المنتج أو SKU أو رقم الطلب...'
                      : 'Search by product name, SKU, or order #...'
                  }
                  aria-label={isAr ? 'بحث في حركات المخزون' : 'Search inventory movements'}
                  className="h-9 w-full rounded-[var(--radius-control)] border border-input bg-well/60 ps-9 pe-3 text-xs text-foreground placeholder:text-muted-foreground"
                />
              </form>

              <div className="flex flex-wrap items-center gap-1.5">
                <span className="text-[11px] font-medium text-muted-foreground">
                  {isAr ? 'تاريخ الحركة:' : 'Movement date:'}
                </span>
                <input
                  type="date"
                  aria-label={isAr ? 'تاريخ الحركة من' : 'Movement from date'}
                  value={fromDate}
                  onChange={e =>
                    updateFilterState(prev => ({ ...prev, fromDate: e.target.value, page: 1 }))
                  }
                  className="h-9 rounded-[var(--radius-control)] border border-input bg-background px-2 text-xs"
                />
                <span className="text-xs text-muted-foreground">–</span>
                <input
                  type="date"
                  aria-label={isAr ? 'تاريخ الحركة إلى' : 'Movement to date'}
                  value={toDate}
                  onChange={e =>
                    updateFilterState(prev => ({ ...prev, toDate: e.target.value, page: 1 }))
                  }
                  className="h-9 rounded-[var(--radius-control)] border border-input bg-background px-2 text-xs"
                />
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
            </div>

            <div className="grid grid-cols-1 gap-2 sm:grid-cols-2">
              <div className="flex flex-wrap items-center gap-2">
                <select
                  aria-label={isAr ? 'تصفية حسب المنتج' : 'Filter by product'}
                  value={productFilter}
                  onChange={e =>
                    updateFilterState(prev => ({ ...prev, productId: e.target.value, page: 1 }))
                  }
                  className="h-9 min-w-0 flex-1 rounded-[var(--radius-control)] border border-input px-2.5 text-xs"
                >
                  <option value="all">{isAr ? 'كل المنتجات' : 'All Products'}</option>
                  {products.map(prod => (
                    <option key={prod.id} value={prod.id}>
                      {prod.name}
                      {prod.sku ? ` (${prod.sku})` : ''}
                    </option>
                  ))}
                  {productFilter !== 'all' && !products.some(p => p.id === productFilter) && (
                    <option value={productFilter}>
                      {isAr ? 'منتج محدد' : 'Selected product'}
                    </option>
                  )}
                </select>
                {productsHaveMore && (
                  <Button type="button" size="sm" variant="outline" disabled={loadingMoreProducts} onClick={() => void loadMoreProducts()}>
                    {loadingMoreProducts ? (isAr ? 'جارٍ التحميل...' : 'Loading...') : (isAr ? 'تحميل منتجات إضافية' : 'Load more products')}
                  </Button>
                )}
                {productsLoadError && <span role="status" className="text-xs text-muted-foreground">{isAr ? 'تعذر تحميل المنتجات الإضافية؛ سجل الحركات ما زال متاحًا.' : 'Could not load products; inventory movements remain available.'}</span>}
              </div>

              <select
                aria-label={isAr ? 'تصفية حسب نوع العملية' : 'Filter by operation type'}
                value={operationFilter}
                onChange={e =>
                  updateFilterState(prev => ({ ...prev, operationType: e.target.value, page: 1 }))
                }
                className="h-9 w-full rounded-[var(--radius-control)] border border-input px-2.5 text-xs"
              >
                <option value="all">{isAr ? 'كل العمليات' : 'All Operations'}</option>
                <option value={String(InventoryAdjustmentOperationType.InitialStock)}>
                  {isAr ? 'مخزون ابتدائي' : 'Initial Stock'}
                </option>
                <option value={String(InventoryAdjustmentOperationType.ManualIncrease)}>
                  {isAr ? 'زيادة يدوية' : 'Manual Increase'}
                </option>
                <option value={String(InventoryAdjustmentOperationType.ManualDecrease)}>
                  {isAr ? 'تخفيض يدوي' : 'Manual Decrease'}
                </option>
                <option value={String(InventoryAdjustmentOperationType.OrderCommitted)}>
                  {isAr ? 'خصم تحصيل طلب' : 'Order Committed (COD)'}
                </option>
                <option value={String(InventoryAdjustmentOperationType.WriteOffDamaged)}>
                  {isAr ? 'شطب تالف' : 'Damaged Write-Off'}
                </option>
                <option value={String(InventoryAdjustmentOperationType.WriteOffLost)}>
                  {isAr ? 'شطب مفقود' : 'Lost Write-Off'}
                </option>
              </select>
            </div>

            <MerchantActiveFilterChips
              chips={activeFilterChips}
              onClearAll={resetAllFilters}
            />
          </div>

          {dateRangeInvalid && (
            <p role="alert" className="px-4 text-xs text-destructive sm:px-6">
              {isAr
                ? 'تاريخ البداية يجب أن يكون أقدم من أو مساوياً لتاريخ النهاية.'
                : 'Start date must be on or before end date.'}
            </p>
          )}

          {activeLoadError && !movementsPage ? (
            <SectionErrorState
              error={activeLoadError}
              slug={slug}
              onRetry={reloadPage}
              onNavigate={onNavigate}
            />
          ) : loading && !movementsPage ? (
            <div role="status" aria-live="polite" className="space-y-3 px-4 sm:px-6">
              <span className="sr-only">
                {isAr ? 'جارٍ تحميل حركات المخزون...' : 'Loading inventory movements...'}
              </span>
              <Skeleton className="h-12 w-full" />
              <Skeleton className="h-12 w-full" />
              <Skeleton className="h-12 w-full" />
            </div>
          ) : !movementsPage || movementsPage.items.length === 0 ? (
            hasActiveFilters ? (
              <MerchantEmptyState
                variant="no-results"
                headingLevel="h2"
                icon={SearchX}
                title={isAr ? 'لا توجد حركات تطابق التصفية المحددة.' : 'No movements match your filters.'}
                description={
                  isAr
                    ? 'جرّب تعديل النطاق الزمني أو نوع العملية أو مسح الفلاتر.'
                    : 'Try adjusting the date range, operation type, or clearing active filters.'
                }
                primaryAction={{
                  label: isAr ? 'مسح التصفية' : 'Clear filters',
                  onClick: () => {
                    setSearchInput('');
                    updateFilterState(() => ({
                      q: '',
                      productId: 'all',
                      operationType: 'all',
                      fromDate: '',
                      toDate: '',
                      page: 1,
                    }));
                  },
                }}
              />
            ) : (
              <MerchantEmptyState
                variant="no-data"
                headingLevel="h2"
                icon={History}
                title={isAr ? 'لا توجد حركات مخزون مسجلة بعد.' : 'No inventory movements recorded yet.'}
                description={
                  isAr
                    ? 'ستظهر هنا حركات المخزون التأسيسية واليدوية وخصومات الطلبات والشطب عند حدوثها.'
                    : 'Initial stock, manual adjustments, COD commitments, and write-offs will appear here as they occur.'
                }
              />
            )
          ) : (
            <>
              {activeLoadError && <ApiErrorBanner error={activeLoadError} />}

              {!isCompactViewport ? (
                <div className="overflow-x-auto px-4 sm:px-6">
                  <Table>
                    <TableCaption className="sr-only">
                      {isAr ? 'سجل حركات المخزون الفعلي' : 'Physical inventory movement history'}
                    </TableCaption>
                    <TableHeader>
                      <TableRow>
                        <TableHead>{isAr ? 'التاريخ والوقت' : 'Date & Time'}</TableHead>
                        <TableHead>{isAr ? 'المنتج' : 'Product'}</TableHead>
                        <TableHead>{isAr ? 'العملية' : 'Operation'}</TableHead>
                        <TableHead>{isAr ? 'تغير المخزون' : 'On-Hand Delta'}</TableHead>
                        <TableHead>{isAr ? 'الطلب المرتبط' : 'Related Order'}</TableHead>
                        <TableHead>{isAr ? 'المسؤول' : 'Actor'}</TableHead>
                        <TableHead className="text-end">{isAr ? 'التفاصيل' : 'Details'}</TableHead>
                      </TableRow>
                    </TableHeader>
                    <TableBody>
                      {movementsPage.items.map(m => {
                        const op = getOperationPresentation(m.operationType, isAr);
                        return (
                          <TableRow key={m.id}>
                            <TableCell className="whitespace-nowrap text-xs text-muted-foreground">
                              {formatDateTime(new Date(m.occurredAtUtc), locale, {
                                dateStyle: 'short',
                                timeStyle: 'short',
                              })}
                            </TableCell>
                            <TableCell>
                              <div className="font-medium text-foreground">{m.productName}</div>
                              {m.variantSummary && (
                                <div className="text-xs text-muted-foreground">{m.variantSummary}</div>
                              )}
                              <div className="flex flex-wrap items-center gap-1.5 text-xs text-muted-foreground">
                                {(m.variantSku ?? m.sku) && <bdi dir="ltr" className="font-mono">{m.variantSku ?? m.sku}</bdi>}
                                {m.productArchived && (
                                  <Badge variant="neutral">
                                    {isAr ? 'مؤرشف' : 'Archived'}
                                  </Badge>
                                )}
                              </div>
                            </TableCell>
                            <TableCell>
                              <Badge variant={op.variant}>{op.label}</Badge>
                            </TableCell>
                            <TableCell>
                              <span
                                className={`font-mono text-xs font-bold tabular-nums ${
                                  m.onHandDelta > 0
                                    ? 'text-ok-ink'
                                    : m.onHandDelta < 0
                                      ? 'text-destructive'
                                      : 'text-muted-foreground'
                                }`}
                              >
                                <bdi dir="ltr">{formatSignedDelta(m.onHandDelta, locale)}</bdi>
                              </span>
                              {m.reservedDelta !== 0 && (
                                <div className="text-[11px] text-muted-foreground tabular-nums">
                                  {isAr ? 'المحجوز:' : 'Reserved:'}{' '}
                                  <bdi dir="ltr">{formatSignedDelta(m.reservedDelta, locale)}</bdi>
                                </div>
                              )}
                            </TableCell>
                            <TableCell>
                              {m.orderId && m.orderNumber ? (
                                <Button
                                  type="button"
                                  size="sm"
                                  variant="link"
                                  className="h-auto p-0 font-mono text-xs"
                                  disabled={detailsOrderLoading}
                                  onClick={() => void handleOpenRelatedOrder(m.orderId!)}
                                >
                                  <bdi dir="ltr">{m.orderNumber}</bdi>
                                </Button>
                              ) : (
                                <span className="text-xs text-muted-foreground">—</span>
                              )}
                            </TableCell>
                            <TableCell className="text-xs text-muted-foreground">
                              {m.actorDisplayName ?? (isAr ? 'النظام / غير محدد' : 'System / Unspecified')}
                            </TableCell>
                            <TableCell className="text-end">
                              <Button
                                type="button"
                                size="sm"
                                variant="ghost"
                                onClick={() => setSelectedMovement(m)}
                              >
                                <Eye className="size-3.5" aria-hidden="true" />
                                <span>{isAr ? 'عرض' : 'View'}</span>
                              </Button>
                            </TableCell>
                          </TableRow>
                        );
                      })}
                    </TableBody>
                  </Table>
                </div>
              ) : (
                <div className="space-y-3 px-4">
                  {movementsPage.items.map(m => {
                    const op = getOperationPresentation(m.operationType, isAr);
                    return (
                      <div
                        key={m.id}
                        className="space-y-2 rounded-[var(--radius-card)] border border-border bg-well/40 p-4 text-xs"
                      >
                        <div className="flex flex-wrap items-start justify-between gap-2">
                          <div>
                            <div className="font-semibold text-foreground">{m.productName}</div>
                            {m.variantSummary && (
                              <div className="text-xs text-muted-foreground">{m.variantSummary}</div>
                            )}
                            <div className="text-muted-foreground">
                              {formatDateTime(new Date(m.occurredAtUtc), locale, {
                                dateStyle: 'short',
                                timeStyle: 'short',
                              })}
                            </div>
                          </div>
                          <span
                            className={`font-mono text-sm font-bold tabular-nums ${
                              m.onHandDelta > 0 ? 'text-ok-ink' : 'text-destructive'
                            }`}
                          >
                            <bdi dir="ltr">{formatSignedDelta(m.onHandDelta, locale)}</bdi>
                          </span>
                        </div>
                        <div className="flex flex-wrap items-center gap-2">
                          <Badge variant={op.variant}>{op.label}</Badge>
                          {m.orderId && m.orderNumber && (
                            <Button
                              type="button"
                              size="sm"
                              variant="link"
                              className="h-auto p-0 font-mono text-xs"
                              onClick={() => void handleOpenRelatedOrder(m.orderId!)}
                            >
                              <bdi dir="ltr">{m.orderNumber}</bdi>
                            </Button>
                          )}
                        </div>
                        <div className="flex justify-end">
                          <Button
                            type="button"
                            size="sm"
                            variant="outline"
                            onClick={() => setSelectedMovement(m)}
                          >
                            <Eye className="size-3.5" aria-hidden="true" />
                            <span>{isAr ? 'التفاصيل' : 'Details'}</span>
                          </Button>
                        </div>
                      </div>
                    );
                  })}
                </div>
              )}

              <div className="px-4 sm:px-6">
                <MerchantPagination
                  page={movementsPage.page}
                  totalPages={totalPages}
                  totalCount={totalCount}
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

      <div className="flex items-start gap-2.5 rounded-[var(--radius-control)] border border-border/70 bg-well/40 px-4 py-3 text-xs text-muted-foreground">
        <Info className="mt-0.5 size-4 shrink-0 text-primary" aria-hidden="true" />
        <p>
          {isAr
            ? 'يسجل هذا الدفتر التغييرات الفعلية في المخزون (On-Hand). حجوزات الطلبات المؤقتة لا تعدل المخزون الفعلي حتى يتم التحصيل أو الشطب، ولا يمثل هذا السجل فواتير مالية أو أرباحاً.'
            : 'This ledger records physical On-Hand stock changes only. Temporary order reservations do not alter physical stock until committed on delivery/COD collection or written off.'}
        </p>
      </div>

      <Dialog
        open={Boolean(selectedMovement)}
        onOpenChange={open => {
          if (!open) setSelectedMovement(null);
        }}
      >
        <DialogContent className="rf-merchant-portal sm:max-w-lg">
          <DialogHeader>
            <DialogTitle>{isAr ? 'تفاصيل حركة المخزون' : 'Inventory Movement Details'}</DialogTitle>
            <DialogDescription>
              {isAr
                ? 'سجل تاريخي غير قابل للتعديل من دفتر المخزون الفعلي.'
                : 'Immutable operational ledger entry.'}
            </DialogDescription>
          </DialogHeader>
          {selectedMovement && (
            <dl className="grid grid-cols-2 gap-3 text-xs">
              <div>
                <dt className="text-muted-foreground">{isAr ? 'المنتج' : 'Product'}</dt>
                <dd className="mt-0.5 font-semibold text-foreground">
                  {selectedMovement.productName}
                  {selectedMovement.variantSummary && (
                    <span className="block text-xs font-normal text-muted-foreground">
                      {selectedMovement.variantSummary}
                    </span>
                  )}
                </dd>
              </div>
              <div>
                <dt className="text-muted-foreground">SKU</dt>
                <dd className="mt-0.5 font-mono text-foreground">{selectedMovement.variantSku ?? selectedMovement.sku ?? '—'}</dd>
              </div>
              <div>
                <dt className="text-muted-foreground">{isAr ? 'العملية' : 'Operation'}</dt>
                <dd className="mt-0.5 font-semibold text-foreground">
                  {getOperationPresentation(selectedMovement.operationType, isAr).label}
                </dd>
              </div>
              <div>
                <dt className="text-muted-foreground">{isAr ? 'التاريخ' : 'Occurred At'}</dt>
                <dd className="mt-0.5 text-foreground">
                  {formatDateTime(new Date(selectedMovement.occurredAtUtc), locale, {
                    dateStyle: 'medium',
                    timeStyle: 'short',
                  })}
                </dd>
              </div>
              <div>
                <dt className="text-muted-foreground">{isAr ? 'تغير الفعلي (On-Hand)' : 'On-Hand Delta'}</dt>
                <dd className="mt-0.5 font-mono font-bold text-foreground">
                  <bdi dir="ltr">{formatSignedDelta(selectedMovement.onHandDelta, locale)}</bdi>
                </dd>
              </div>
              <div>
                <dt className="text-muted-foreground">{isAr ? 'تغير المحجوز (Reserved)' : 'Reserved Delta'}</dt>
                <dd className="mt-0.5 font-mono text-foreground">
                  <bdi dir="ltr">{formatSignedDelta(selectedMovement.reservedDelta, locale)}</bdi>
                </dd>
              </div>
              <div>
                <dt className="text-muted-foreground">{isAr ? 'الطلب المرتبط' : 'Related Order'}</dt>
                <dd className="mt-0.5 font-mono text-foreground">
                  {selectedMovement.orderNumber ?? '—'}
                </dd>
              </div>
              <div>
                <dt className="text-muted-foreground">{isAr ? 'المسؤول' : 'Actor'}</dt>
                <dd className="mt-0.5 text-foreground">
                  {selectedMovement.actorDisplayName ?? (isAr ? 'النظام / غير محدد' : 'System / Unspecified')}
                </dd>
              </div>
              {selectedMovement.reasonCode && (
                <div className="col-span-2">
                  <dt className="text-muted-foreground">{isAr ? 'السبب' : 'Reason'}</dt>
                  <dd className="mt-0.5 text-foreground">
                    {getDeliveryFailureReasonLabel(selectedMovement.reasonCode, isAr) ?? '—'}
                  </dd>
                </div>
              )}
              {selectedMovement.note && (
                <div className="col-span-2">
                  <dt className="text-muted-foreground">{isAr ? 'ملاحظة' : 'Note'}</dt>
                  <dd className="mt-0.5 rounded bg-well/60 p-2 text-foreground">{selectedMovement.note}</dd>
                </div>
              )}
            </dl>
          )}
        </DialogContent>
      </Dialog>

      <MerchantOrderDetailDialog
        slug={slug}
        isAr={isAr}
        locale={locale}
        detailsOrder={detailsOrder}
        detailsLoading={detailsOrderLoading}
        onClose={() => setDetailsOrder(null)}
        onOrderUpdated={setDetailsOrder}
        onRefreshOrder={id => void handleOpenRelatedOrder(id)}
      />
    </section>
  );
}
