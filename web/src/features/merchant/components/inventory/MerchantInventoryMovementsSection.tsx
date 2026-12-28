import { History, Info, RefreshCw } from 'lucide-react';
import { ApiErrorBanner } from '@/components/shared/ApiErrorBanner';
import { Button } from '@/components/ui/button';
import { Card, CardContent } from '@/components/ui/card';
import { Skeleton } from '@/components/ui/skeleton';
import { useMerchantInventoryMovementsData } from '../../hooks/useMerchantInventoryMovementsData';
import { MerchantInventoryMovementDetailDialog } from './MerchantInventoryMovementDetailDialog';
import { MerchantInventoryMovementsFilters } from './MerchantInventoryMovementsFilters';
import { MerchantInventoryMovementsList } from './MerchantInventoryMovementsList';
import { SectionErrorState } from '../MerchantFeedbackBanners';
import { MerchantOrderDetailDialog } from '../orders/MerchantOrderDetailDialog';
import { MerchantEmptyState } from '../shared/MerchantEmptyState';
import { MerchantKpiCard } from '../shared/MerchantKpiCard';
import { MerchantPageHeader } from '../shared/MerchantPageHeader';
import { useCompactViewport } from '../use-compact-viewport';

export function MerchantInventoryMovementsSection({
  slug,
  onNavigate,
}: {
  slug: string;
  onNavigate: (to: string) => void;
}) {
  const isCompactViewport = useCompactViewport(1023);
  const data = useMerchantInventoryMovementsData(slug);

  return (
    <section className="space-y-4" aria-label={data.isAr ? 'سجل حركات المخزون' : 'Inventory Movement History'}>
      <MerchantPageHeader
        eyebrow={data.isAr ? 'تدقيق المخزون' : 'Inventory Audit'}
        title={data.isAr ? 'سجل حركات المخزون' : 'Inventory Movement History'}
        description={
          data.isAr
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
              <span>{data.isAr ? 'إدارة كميات المخزون' : 'Manage Stock Levels'}</span>
            </Button>
            <Button size="sm" variant="outline" onClick={data.reloadPage} disabled={data.loading}>
              <RefreshCw className="size-3.5" aria-hidden="true" />
              <span>{data.isAr ? 'تحديث' : 'Refresh'}</span>
            </Button>
          </>
        }
      />

      {data.orderLookupError && <ApiErrorBanner error={data.orderLookupError} />}

      {data.movementsPage && (
        <div className="grid grid-cols-1 gap-3 sm:grid-cols-3">
          <MerchantKpiCard
            label={data.isAr ? 'إجمالي الحركات المطابقة' : 'Matching Ledger Entries'}
            numericValue={data.movementsPage.totalCount}
            icon={History}
            loading={data.loading && !data.movementsPage}
          />
          <MerchantKpiCard
            label={data.isAr ? 'إضافات في الصفحة' : 'Increases (Page)'}
            numericValue={data.movementsPage.items.filter(m => m.onHandDelta > 0).length}
            icon={History}
            loading={data.loading && !data.movementsPage}
          />
          <MerchantKpiCard
            label={data.isAr ? 'خصومات في الصفحة' : 'Decreases (Page)'}
            numericValue={data.movementsPage.items.filter(m => m.onHandDelta < 0).length}
            icon={History}
            loading={data.loading && !data.movementsPage}
          />
        </div>
      )}

      <Card>
        <CardContent className="space-y-4 pt-6">
          <MerchantInventoryMovementsFilters
            isAr={data.isAr}
            searchInput={data.searchInput}
            productFilter={data.productFilter}
            operationFilter={data.operationFilter}
            fromDate={data.fromDate}
            toDate={data.toDate}
            products={data.products}
            productsHaveMore={data.productsHaveMore}
            loadingMoreProducts={data.loadingMoreProducts}
            productsLoadError={data.productsLoadError}
            hasActiveFilters={data.hasActiveFilters}
            dateRangeInvalid={data.dateRangeInvalid}
            activeFilterChips={data.activeFilterChips}
            onSearchInputChange={data.setSearchInput}
            onSearchSubmit={() =>
              data.updateFilterState(prev => ({ ...prev, q: data.searchInput, page: 1 }))
            }
            onFromDateChange={value =>
              data.updateFilterState(prev => ({ ...prev, fromDate: value, page: 1 }))
            }
            onToDateChange={value =>
              data.updateFilterState(prev => ({ ...prev, toDate: value, page: 1 }))
            }
            onProductFilterChange={value =>
              data.updateFilterState(prev => ({ ...prev, productId: value, page: 1 }))
            }
            onOperationFilterChange={value =>
              data.updateFilterState(prev => ({ ...prev, operationType: value, page: 1 }))
            }
            onLoadMoreProducts={() => void data.loadMoreProducts()}
            onApplyMobileFilters={patch =>
              data.updateFilterState(prev => ({
                ...prev,
                fromDate: patch.fromDate,
                toDate: patch.toDate,
                productId: patch.productId,
                operationType: patch.operationType,
                page: 1,
              }))
            }
            onResetAllFilters={data.resetAllFilters}
          />

          {data.activeLoadError && !data.movementsPage ? (
            <SectionErrorState
              error={data.activeLoadError}
              slug={slug}
              onRetry={data.reloadPage}
              onNavigate={onNavigate}
            />
          ) : data.loading && !data.movementsPage ? (
            <div role="status" aria-live="polite" className="space-y-3 px-4 sm:px-6">
              <span className="sr-only">
                {data.isAr ? 'جارٍ تحميل حركات المخزون...' : 'Loading inventory movements...'}
              </span>
              <Skeleton className="h-12 w-full" />
              <Skeleton className="h-12 w-full" />
              <Skeleton className="h-12 w-full" />
            </div>
          ) : !data.movementsPage ? (
            <MerchantEmptyState
              variant="no-data"
              headingLevel="h2"
              icon={History}
              title={data.isAr ? 'لا توجد حركات مخزون مسجلة بعد.' : 'No inventory movements recorded yet.'}
              description={
                data.isAr
                  ? 'ستظهر هنا حركات المخزون التأسيسية واليدوية وخصومات الطلبات والشطب عند حدوثها.'
                  : 'Initial stock, manual adjustments, COD commitments, and write-offs will appear here as they occur.'
              }
            />
          ) : (
            <MerchantInventoryMovementsList
              isAr={data.isAr}
              locale={data.locale}
              isCompactViewport={isCompactViewport}
              movementsPage={data.movementsPage}
              activeLoadError={data.activeLoadError}
              hasActiveFilters={data.hasActiveFilters}
              loading={data.loading}
              detailsOrderLoading={data.detailsOrderLoading}
              totalCount={data.totalCount}
              totalPages={data.totalPages}
              onResetAllFilters={data.resetAllFilters}
              onOpenRelatedOrder={id => void data.handleOpenRelatedOrder(id)}
              onSelectMovement={data.setSelectedMovement}
              onPageChange={nextPage =>
                data.updateFilterState(prev => ({ ...prev, page: Math.max(1, nextPage) }))
              }
            />
          )}
        </CardContent>
      </Card>

      <div className="flex items-start gap-2.5 rounded-[var(--radius-control)] border border-border/70 bg-well/40 px-4 py-3 text-xs text-muted-foreground">
        <Info className="mt-0.5 size-4 shrink-0 text-primary" aria-hidden="true" />
        <p>
          {data.isAr
            ? 'يسجل هذا الدفتر التغييرات الفعلية في المخزون (On-Hand). حجوزات الطلبات المؤقتة لا تعدل المخزون الفعلي حتى يتم التحصيل أو الشطب، ولا يمثل هذا السجل فواتير مالية أو أرباحاً.'
            : 'This ledger records physical On-Hand stock changes only. Temporary order reservations do not alter physical stock until committed on delivery/COD collection or written off.'}
        </p>
      </div>

      <MerchantInventoryMovementDetailDialog
        isAr={data.isAr}
        locale={data.locale}
        selectedMovement={data.selectedMovement}
        onClose={() => data.setSelectedMovement(null)}
      />

      <MerchantOrderDetailDialog
        slug={slug}
        isAr={data.isAr}
        locale={data.locale}
        detailsOrder={data.detailsOrder}
        detailsLoading={data.detailsOrderLoading}
        onClose={() => data.setDetailsOrder(null)}
        onOrderUpdated={data.setDetailsOrder}
        onRefreshOrder={id => void data.handleOpenRelatedOrder(id)}
      />
    </section>
  );
}
