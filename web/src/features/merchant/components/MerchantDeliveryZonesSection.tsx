import { MapPin, Plus, RefreshCw } from 'lucide-react';
import type { PublicStoreIdentityDto } from '@/api/contracts';
import { ApiErrorBanner } from '@/components/shared/ApiErrorBanner';
import { Button } from '@/components/ui/button';
import { Card, CardContent } from '@/components/ui/card';
import { Skeleton } from '@/components/ui/skeleton';
import { useMerchantDeliveryZonesData } from '../hooks/useMerchantDeliveryZonesData';
import { MerchantDeliveryZoneDialogs } from './delivery-zones/MerchantDeliveryZoneDialogs';
import { MerchantDeliveryZonesList } from './delivery-zones/MerchantDeliveryZonesList';
import {
  ConcurrencyConflictBanner,
  OperationNoticeBanner,
  SectionErrorState,
} from './MerchantFeedbackBanners';
import { MerchantEmptyState } from './shared/MerchantEmptyState';
import { MerchantPageHeader } from './shared/MerchantPageHeader';
import { useCompactViewport } from './use-compact-viewport';

export function MerchantDeliveryZonesSection({
  slug,
  store,
  onNavigate,
}: {
  slug: string;
  store?: PublicStoreIdentityDto | null;
  onNavigate: (to: string) => void;
}) {
  const isCompactViewport = useCompactViewport();
  const data = useMerchantDeliveryZonesData(slug, store);

  return (
    <div className="space-y-4">
      <ConcurrencyConflictBanner
        error={data.conflictError}
        onDismiss={() => data.setConflictError(null)}
        onRetryRefresh={data.reloadZones}
      />
      <OperationNoticeBanner message={data.notice} onDismiss={() => data.setNotice(null)} />
      {data.mutationError && <ApiErrorBanner error={data.mutationError} />}

      <MerchantPageHeader
        eyebrow={data.isAr ? 'العمليات والتوصيل' : 'Operations & Delivery'}
        title={data.isAr ? 'مناطق التوصيل' : 'Delivery Zones'}
        description={
          data.isAr
            ? 'إدارة نطاقات التوصيل والرسوم الثابتة لكل منطقة وحالة تفعيلها في صفحة الدفع.'
            : 'Configure store delivery zones, flat fees, and enabled availability at checkout.'
        }
        actions={
          <>
            <Button size="sm" variant="outline" onClick={data.reloadZones} disabled={data.loading}>
              <RefreshCw className="size-3.5" aria-hidden="true" />
              <span>{data.isAr ? 'تحديث' : 'Refresh'}</span>
            </Button>
            <Button size="sm" effect="specular" onClick={data.openCreateModal}>
              <Plus className="size-3.5" aria-hidden="true" />
              <span>{data.isAr ? 'منطقة جديدة' : 'New Zone'}</span>
            </Button>
          </>
        }
      />

      <Card>
        <CardContent className="space-y-4 pt-6">
          {data.activeLoadError && !data.zones ? (
            <SectionErrorState
              error={data.activeLoadError}
              slug={slug}
              onRetry={data.reloadZones}
              onNavigate={onNavigate}
            />
          ) : data.loading && !data.zones ? (
            <div role="status" aria-live="polite" className="space-y-3">
              <span className="sr-only">
                {data.isAr ? 'جارٍ تحميل مناطق التوصيل...' : 'Loading delivery zones...'}
              </span>
              <Skeleton className="h-12 w-full" />
              <Skeleton className="h-12 w-full" />
              <Skeleton className="h-12 w-full" />
            </div>
          ) : !data.zones || data.zones.length === 0 ? (
            <MerchantEmptyState
              variant="no-data"
              headingLevel="h2"
              icon={MapPin}
              title={data.isAr ? 'لا توجد مناطق توصيل مضافة بعد.' : 'No delivery zones configured yet.'}
              description={
                data.isAr
                  ? 'أضف منطقة توصيل برسوم ثابتة ليتمكن العملاء من اختيار التوصيل عند إتمام الطلب.'
                  : 'Create at least one enabled delivery zone so customers can place delivery orders.'
              }
              primaryAction={{
                label: data.isAr ? 'إضافة منطقة توصيل' : 'Create Delivery Zone',
                icon: Plus,
                onClick: data.openCreateModal,
              }}
            />
          ) : (
            <>
              {data.activeLoadError && <ApiErrorBanner error={data.activeLoadError} />}

              <MerchantDeliveryZonesList
                isAr={data.isAr}
                locale={data.locale}
                currencyCode={data.currencyCode}
                isCompactViewport={isCompactViewport}
                totalZonesCount={data.zones.length}
                filteredZonesCount={data.filteredZones.length}
                pagedZones={data.pagedZones}
                searchQuery={data.searchQuery}
                statusFilter={data.statusFilter}
                safePage={data.safePage}
                totalPages={data.totalPages}
                busyZoneIds={data.busyZoneIds}
                onSearchChange={value => {
                  data.setSearchQuery(value);
                  data.setPage(1);
                }}
                onStatusFilterChange={value => {
                  data.setStatusFilter(value);
                  data.setPage(1);
                }}
                onClearSearchOnly={() => {
                  data.setSearchQuery('');
                  data.setPage(1);
                }}
                onClearStatusOnly={() => {
                  data.setStatusFilter('all');
                  data.setPage(1);
                }}
                onClearAllFilters={() => {
                  data.setSearchQuery('');
                  data.setStatusFilter('all');
                  data.setPage(1);
                }}
                onPageChange={data.setPage}
                onEdit={data.openEditModal}
                onToggleEnabled={zone => void data.handleToggleEnabled(zone)}
                onDelete={zone => {
                  data.setDeleteError(null);
                  data.setDeleteTarget(zone);
                }}
              />
            </>
          )}
        </CardContent>
      </Card>

      <MerchantDeliveryZoneDialogs
        isAr={data.isAr}
        locale={data.locale}
        currencyCode={data.currencyCode}
        modalMode={data.modalMode}
        zoneName={data.zoneName}
        zoneFlatFee={data.zoneFlatFee}
        zoneIsEnabled={data.zoneIsEnabled}
        validationError={data.validationError}
        formApiError={data.formApiError}
        submitting={data.submitting}
        onZoneNameChange={data.setZoneName}
        onZoneFlatFeeChange={data.setZoneFlatFee}
        onZoneIsEnabledChange={data.setZoneIsEnabled}
        onClearValidationError={() => data.setValidationError(null)}
        onCloseModal={data.closeModal}
        onSubmit={data.handleSubmit}
        deleteTarget={data.deleteTarget}
        deleting={data.deleting}
        deleteError={data.deleteError}
        onCloseDelete={() => {
          data.setDeleteTarget(null);
          data.setDeleteError(null);
        }}
        onConfirmDelete={() => void data.handleConfirmDelete()}
      />
    </div>
  );
}
