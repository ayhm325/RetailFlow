import { useCallback, useEffect, useMemo, useRef } from 'react';
import { RefreshCw, ShoppingCart } from 'lucide-react';
import { OrderStatus, PaymentStatus, type OrderDto } from '@/api/contracts';
import { merchantApi } from '@/api/endpoints';
import { ApiErrorBanner } from '@/components/shared/ApiErrorBanner';
import { Badge } from '@/components/ui/badge';
import { Button } from '@/components/ui/button';
import { Card, CardContent } from '@/components/ui/card';
import { useAppPreferences } from '@/lib/app-preferences';
import { formatNumber } from '@/lib/format';
import {
  ConcurrencyConflictBanner,
  OperationNoticeBanner,
} from './MerchantFeedbackBanners';
import { MerchantKpiCard } from './shared/MerchantKpiCard';
import { MerchantPageHeader } from './shared/MerchantPageHeader';
import { MerchantPagination } from './shared/MerchantPagination';
import { useCompactViewport } from './use-compact-viewport';
import { MerchantOrderActions } from './orders/MerchantOrderActions';
import { MerchantOrderBatchPrintDialog } from './orders/MerchantOrderBatchPrintDialog';
import { MerchantOrderDetailDialog } from './orders/MerchantOrderDetailDialog';
import { MerchantOrderMutationDialogs } from './orders/MerchantOrderMutationDialogs';
import { MerchantOrdersTableView } from './orders/MerchantOrdersTableView';
import { MerchantOrdersToolbar } from './orders/MerchantOrdersToolbar';
import { useMerchantOrderActions } from './orders/useMerchantOrderActions';
import { useMerchantOrdersData } from './orders/useMerchantOrdersData';
import { useMerchantOrderSelection } from './orders/useMerchantOrderSelection';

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
  const isCompactViewport = useCompactViewport();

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
            ? 'تأكيد أو رفض الطلبات المعلقة، متابعة مراحل التجهيز والتوصيل، وتحصيل الدفع عند الاستلام بحماية التزامن التفاؤلي.'
            : 'Confirm or reject pending orders, advance fulfillment stages, and collect COD payments with optimistic concurrency protection.'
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

      {data.ordersPage && (
        <div className="grid grid-cols-1 gap-3 sm:grid-cols-3">
          <MerchantKpiCard
            label={isAr ? 'إجمالي الطلبات المطابقة' : 'Matching Orders'}
            numericValue={data.ordersPage.totalCount}
            icon={ShoppingCart}
            loading={data.loading && !data.ordersPage}
          />
          <MerchantKpiCard
            label={isAr ? 'بانتظار التأكيد (الصفحة)' : 'Pending on Page'}
            numericValue={data.ordersPage.items.filter(o => o.orderStatus === OrderStatus.Pending).length}
            icon={ShoppingCart}
            loading={data.loading && !data.ordersPage}
          />
          <MerchantKpiCard
            label={isAr ? 'بانتظار تحصيل COD (الصفحة)' : 'Awaiting COD (Page)'}
            numericValue={data.ordersPage.items.filter(o => o.paymentStatus === PaymentStatus.Pending).length}
            icon={ShoppingCart}
            loading={data.loading && !data.ordersPage}
          />
        </div>
      )}

      <Card>
        <CardContent className="min-w-0 space-y-4 pt-6">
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

          {data.ordersPage && data.ordersPage.items.length > 0 && (
            <div className="px-4 sm:px-6">
              <MerchantPagination
                page={data.ordersPage.page}
                totalPages={data.ordersPage.totalPages}
                totalCount={data.ordersPage.totalCount}
                loading={data.loading}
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
