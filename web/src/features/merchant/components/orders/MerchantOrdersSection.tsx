import { useCallback, useEffect, useMemo, useRef } from 'react';
import { Banknote, Clock, RefreshCw, ShoppingBag } from 'lucide-react';
import { OrderStatus, PaymentStatus, type OrderDto } from '@/api/contracts';
import { merchantApi } from '@/api/endpoints';
import { ApiErrorBanner } from '@/components/shared/ApiErrorBanner';
import { Badge } from '@/components/ui/badge';
import { Button } from '@/components/ui/button';
import { Card, CardContent } from '@/components/ui/card';
import { Skeleton } from '@/components/ui/skeleton';
import { useAppPreferences } from '@/lib/app-preferences';
import { formatNumber } from '@/lib/format';
import {
  ConcurrencyConflictBanner,
  OperationNoticeBanner,
} from '../MerchantFeedbackBanners';
import { MerchantPageHeader } from '../shared/MerchantPageHeader';
import { MerchantPagination } from '../shared/MerchantPagination';
import { useCompactViewport } from '../use-compact-viewport';
import { MerchantOrderActions } from './MerchantOrderActions';
import { MerchantOrderBatchPrintDialog } from './MerchantOrderBatchPrintDialog';
import { MerchantOrderDetailDialog } from './MerchantOrderDetailDialog';
import { MerchantOrderMutationDialogs } from './MerchantOrderMutationDialogs';
import { MerchantOrdersTableView } from './MerchantOrdersTableView';
import { MerchantOrdersToolbar } from './MerchantOrdersToolbar';
import { useMerchantOrderActions } from './useMerchantOrderActions';
import { useMerchantOrdersData } from './useMerchantOrdersData';
import { useMerchantOrderSelection } from './useMerchantOrderSelection';

const MAX_REASON_LENGTH = 500;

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
  const isCompactViewport = useCompactViewport(1023);

  const syncSelectedRef = useRef<(items: OrderDto[]) => void>(() => {});
  const setDetailsOrderRef = useRef<(updater: (prev: OrderDto | null) => OrderDto | null) => void>(
    () => {}
  );

  const handleOrdersLoaded = useCallback((items: OrderDto[]) => {
    syncSelectedRef.current(items);
  }, []);

  const data = useMerchantOrdersData({
    slug,
    initialSearchQuery,
    isAr,
    onOrdersLoaded: handleOrdersLoaded,
  });

  const visibleOrders = useMemo(() => data.ordersPage?.items ?? [], [data.ordersPage]);

  const selection = useMerchantOrderSelection({
    visibleOrders,
    selectionScopeKey: data.selectionScopeKey,
  });

  useEffect(() => {
    syncSelectedRef.current = selection.syncSelectedOrderItems;
  }, [selection.syncSelectedOrderItems]);

  const { setOrdersPage } = data;
  const { updateSelectedOrder } = selection;

  const applyUpdatedOrder = useCallback(
    (updated: OrderDto) => {
      setOrdersPage(prev =>
        prev
          ? {
              ...prev,
              items: prev.items.map(item => (item.id === updated.id ? updated : item)),
            }
          : prev
      );
      setDetailsOrderRef.current(prev => (prev && prev.id === updated.id ? updated : prev));
      updateSelectedOrder(updated);
    },
    [setOrdersPage, updateSelectedOrder]
  );

  const actions = useMerchantOrderActions({
    slug,
    isAr,
    locale,
    maxReasonLength: MAX_REASON_LENGTH,
    applyUpdatedOrder,
    refreshOrdersAfterConflict: data.refreshOrdersAfterConflict,
    setConflictError: data.setConflictError,
  });

  useEffect(() => {
    setDetailsOrderRef.current = actions.setDetailsOrder;
  }, [actions.setDetailsOrder]);

  const renderOrderActions = (order: OrderDto) => (
    <MerchantOrderActions
      order={order}
      isAr={isAr}
      isBusy={Boolean(actions.busyOrderIds[order.id])}
      onConfirm={actions.handleConfirmOrder}
      onReject={actions.openRejectDialog}
      onAdvanceFulfillment={actions.handleAdvanceFulfillment}
      onMarkDeliveryFailed={actions.openFailDeliveryDialog}
      onCollectPayment={actions.handleCollectPayment}
      onOpenDetails={actions.handleOpenDetails}
    />
  );

  return (
    <div className="space-y-4">
      <ConcurrencyConflictBanner
        error={data.conflictError}
        refreshFailed={data.refreshFailedAfterConflict}
        onDismiss={() => data.setConflictError(null)}
        onRetryRefresh={() => void data.refreshOrdersAfterConflict()}
      />
      <OperationNoticeBanner message={actions.notice} onDismiss={() => actions.setNotice(null)} />
      {actions.mutationError && <ApiErrorBanner error={actions.mutationError} />}

      <MerchantPageHeader
        eyebrow={isAr ? 'المبيعات والعمليات' : 'Sales & Operations'}
        title={isAr ? 'إدارة الطلبات' : 'Order Management'}
        description={
          isAr
            ? 'تأكيد أو رفض الطلبات المعلقة، متابعة مراحل التجهيز والتوصيل، وتحصيل الدفع عند الاستلام.'
            : 'Confirm or reject pending orders, advance fulfillment stages, and collect COD payments.'
        }
        actions={
          <>
            {data.ordersPage && (
              <Badge variant="secondary">
                {formatNumber(data.ordersPage.totalCount, locale)}{' '}
                {isAr ? 'إجمالي الطلبات' : 'total orders'}
              </Badge>
            )}
            <Button size="sm" variant="outline" onClick={data.reloadPage} disabled={data.loading}>
              <RefreshCw className="size-3.5" aria-hidden="true" />
              <span>{isAr ? 'تحديث' : 'Refresh'}</span>
            </Button>
          </>
        }
      />

      {data.loading && !data.ordersPage ? (
        <div
          aria-hidden="true"
          className="grid grid-cols-1 gap-4 sm:grid-cols-3"
        >
          <div className="rf-card-default min-h-[5.5rem] space-y-2 px-5 py-4">
            <Skeleton className="h-3.5 w-28" />
            <Skeleton className="h-7 w-16" />
          </div>
          <div className="rf-card-default min-h-[5.5rem] space-y-2 px-5 py-4">
            <Skeleton className="h-3.5 w-28" />
            <Skeleton className="h-7 w-16" />
          </div>
          <div className="rf-card-default min-h-[5.5rem] space-y-2 px-5 py-4">
            <Skeleton className="h-3.5 w-28" />
            <Skeleton className="h-7 w-16" />
          </div>
        </div>
      ) : data.ordersPage ? (
        <div
          aria-label={isAr ? 'مؤشرات الطلبات' : 'Orders summary metrics'}
          className="grid grid-cols-1 gap-4 sm:grid-cols-3"
        >
          <div className="rf-card-default flex min-h-[5.5rem] items-center justify-between gap-4 px-5 py-4 text-start">
            <div className="min-w-0">
              <p className="truncate text-[13px] font-medium text-muted-foreground">
                {isAr ? 'إجمالي الطلبات المطابقة' : 'Matching Orders'}
              </p>
              <p className="mt-1 text-2xl font-bold tracking-tight text-foreground tabular-nums">
                {formatNumber(data.ordersPage.totalCount, locale)}
              </p>
            </div>
            <span className="inline-flex size-10 shrink-0 items-center justify-center rounded-xl bg-[var(--merchant-primary-soft)] text-[var(--merchant-primary)]">
              <ShoppingBag className="size-4.5" aria-hidden="true" />
            </span>
          </div>
          <div className="rf-card-default flex min-h-[5.5rem] items-center justify-between gap-4 px-5 py-4 text-start">
            <div className="min-w-0">
              <p className="truncate text-[13px] font-medium text-muted-foreground">
                {isAr ? 'بانتظار التأكيد (الصفحة)' : 'Pending on Page'}
              </p>
              <p className="mt-1 text-2xl font-bold tracking-tight text-[var(--merchant-warning)] tabular-nums">
                {formatNumber(
                  data.ordersPage.items.filter(o => o.orderStatus === OrderStatus.Pending).length,
                  locale
                )}
              </p>
            </div>
            <span className="inline-flex size-10 shrink-0 items-center justify-center rounded-xl bg-[var(--merchant-warning-soft)] text-[var(--merchant-warning)]">
              <Clock className="size-4.5" aria-hidden="true" />
            </span>
          </div>
          <div className="rf-card-default flex min-h-[5.5rem] items-center justify-between gap-4 px-5 py-4 text-start">
            <div className="min-w-0">
              <p className="truncate text-[13px] font-medium text-muted-foreground">
                {isAr ? 'بانتظار تحصيل COD (الصفحة)' : 'Awaiting COD (Page)'}
              </p>
              <p className="mt-1 text-2xl font-bold tracking-tight text-[var(--merchant-info)] tabular-nums">
                {formatNumber(
                  data.ordersPage.items.filter(o => o.paymentStatus === PaymentStatus.Pending).length,
                  locale
                )}
              </p>
            </div>
            <span className="inline-flex size-10 shrink-0 items-center justify-center rounded-xl bg-[var(--merchant-info-soft)] text-[var(--merchant-info)]">
              <Banknote className="size-4.5" aria-hidden="true" />
            </span>
          </div>
        </div>
      ) : null}

      <Card className="overflow-hidden py-0">
        <CardContent className="min-w-0 divide-y divide-border p-0">
          <div className="bg-[var(--merchant-surface-secondary)]/35 px-4 py-3.5 sm:px-5">
            <MerchantOrdersToolbar
              slug={slug}
              isAr={isAr}
              filterState={data.filterState}
              searchInput={data.searchInput}
              hasActiveFilters={data.hasActiveFilters}
              hasExplicitUrlParams={data.hasExplicitUrlParams}
              activeFilterChips={data.activeFilterChips}
              onSearchInputChange={data.setSearchInput}
              onUpdateFilterState={data.updateFilterState}
              onApplySavedViewDefinition={data.applySavedViewDefinition}
              onResetAllFilters={data.resetAllFilters}
              onConflictError={err => data.setConflictError(err)}
            />
          </div>

          <div className="min-w-0">
            <MerchantOrdersTableView
              slug={slug}
              isAr={isAr}
              locale={locale}
              isCompactViewport={isCompactViewport}
              ordersPage={data.ordersPage}
              loading={data.loading}
              dateRangeInvalid={data.dateRangeInvalid}
              activeLoadError={data.activeLoadError}
              hasActiveFilters={data.hasActiveFilters}
              selectedOrderMap={selection.selectedOrderMap}
              selectedCount={selection.selectedOrders.length}
              allVisibleSelected={selection.allVisibleSelected}
              someVisibleSelected={selection.someVisibleSelected}
              onToggleOrderSelection={selection.toggleOrderSelection}
              onToggleSelectAllVisible={selection.toggleSelectAllVisible}
              onOpenBatchPrint={() => selection.setBatchPrintOpen(true)}
              onClearSelection={selection.clearSelection}
              onReloadPage={data.reloadPage}
              onResetAllFilters={data.resetAllFilters}
              onNavigate={onNavigate}
              renderOrderActions={renderOrderActions}
            />
          </div>

          {data.ordersPage && data.ordersPage.items.length > 0 && (
            <div className="px-4 py-3 sm:px-5">
              <MerchantPagination
                page={data.ordersPage.page}
                totalPages={data.ordersPage.totalPages}
                totalCount={data.ordersPage.totalCount}
                loading={data.loading}
                compactBreakpoint="lg"
                onPageChange={nextPage =>
                  data.updateFilterState(prev => ({ ...prev, page: Math.max(1, nextPage) }))
                }
              />
            </div>
          )}
        </CardContent>
      </Card>

      <MerchantOrderMutationDialogs
        isAr={isAr}
        locale={locale}
        maxReasonLength={MAX_REASON_LENGTH}
        rejectTarget={actions.rejectTarget}
        rejectReason={actions.rejectReason}
        rejectSubmitting={actions.rejectSubmitting}
        rejectDialogApiError={actions.rejectDialogApiError}
        rejectValidationError={actions.rejectValidationError}
        failTarget={actions.failTarget}
        failReasonCode={actions.failReasonCode}
        failNote={actions.failNote}
        failSubmitting={actions.failSubmitting}
        failDialogApiError={actions.failDialogApiError}
        failValidationError={actions.failValidationError}
        onCloseReject={() => actions.setRejectTarget(null)}
        onRejectReasonChange={value => {
          actions.setRejectReason(value);
          if (actions.rejectValidationError) actions.setRejectValidationError(null);
        }}
        onSubmitReject={actions.handleSubmitReject}
        onCloseFail={() => actions.setFailTarget(null)}
        onFailReasonCodeChange={actions.setFailReasonCode}
        onFailNoteChange={actions.setFailNote}
        onSubmitDeliveryFailure={actions.handleSubmitDeliveryFailure}
      />

      <MerchantOrderDetailDialog
        slug={slug}
        isAr={isAr}
        locale={locale}
        detailsOrder={actions.detailsOrder}
        detailsLoading={actions.detailsLoading}
        onClose={() => actions.setDetailsOrder(null)}
        onOrderUpdated={updated => {
          actions.setDetailsOrder(updated);
          data.setOrdersPage(prev =>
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
              actions.setDetailsOrder(fresh);
              data.setOrdersPage(prev =>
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
        orders={selection.selectedOrders}
        open={selection.batchPrintOpen}
        isAr={isAr}
        locale={locale}
        onClose={() => selection.setBatchPrintOpen(false)}
      />
    </div>
  );
}
