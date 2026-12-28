import { useRef } from 'react';
import { FolderTree, Plus, RefreshCw } from 'lucide-react';
import { ApiErrorBanner } from '@/components/shared/ApiErrorBanner';
import { Button } from '@/components/ui/button';
import { Card, CardContent } from '@/components/ui/card';
import { Skeleton } from '@/components/ui/skeleton';
import { useMerchantCategoriesData } from '../../hooks/useMerchantCategoriesData';
import { MerchantCategoriesList } from './MerchantCategoriesList';
import { MerchantCategoryDialogs } from './MerchantCategoryDialogs';
import {
  ConcurrencyConflictBanner,
  OperationNoticeBanner,
  SectionErrorState,
} from '../MerchantFeedbackBanners';
import { MerchantEmptyState } from '../shared/MerchantEmptyState';
import { MerchantPageHeader } from '../shared/MerchantPageHeader';
import { useCompactViewport } from '../use-compact-viewport';

export function MerchantCategoriesSection({
  slug,
  onNavigate,
}: {
  slug: string;
  onNavigate: (to: string) => void;
}) {
  const isCompactViewport = useCompactViewport();
  const data = useMerchantCategoriesData(slug);
  const lastTriggerRef = useRef<HTMLElement | null>(null);
  const captureTrigger = () => {
    lastTriggerRef.current =
      document.activeElement instanceof HTMLElement ? document.activeElement : null;
  };

  return (
    <div className="space-y-4">
      <ConcurrencyConflictBanner
        error={data.conflictError}
        onDismiss={() => data.setConflictError(null)}
        onRetryRefresh={data.reloadCategories}
      />
      <OperationNoticeBanner message={data.notice} onDismiss={() => data.setNotice(null)} />

      <MerchantPageHeader
        eyebrow={data.isAr ? 'إدارة الكتالوج' : 'Catalog Management'}
        title={data.isAr ? 'التصنيفات' : 'Categories'}
        description={
          data.isAr
            ? 'تنظيم أقسام الكتالوج وترتيب ظهورها وتحديد حالة تفعيلها في المتجر.'
            : 'Organize catalog categories, display sort order, and active visibility.'
        }
        actions={
          <>
            <Button size="sm" variant="outline" onClick={data.reloadCategories} disabled={data.loading}>
              <RefreshCw className="size-3.5" aria-hidden="true" />
              <span>{data.isAr ? 'تحديث' : 'Refresh'}</span>
            </Button>
            <Button
              size="sm"
              onClick={() => {
                captureTrigger();
                data.openCreateModal();
              }}
            >
              <Plus className="size-3.5" aria-hidden="true" />
              <span>{data.isAr ? 'تصنيف جديد' : 'New Category'}</span>
            </Button>
          </>
        }
      />

      <Card>
        <CardContent className="space-y-4 pt-6">
          {data.activeLoadError && !data.categories ? (
            <SectionErrorState
              error={data.activeLoadError}
              slug={slug}
              onRetry={data.reloadCategories}
              onNavigate={onNavigate}
            />
          ) : data.loading && !data.categories ? (
            <div role="status" aria-live="polite" className="space-y-3">
              <span className="sr-only">
                {data.isAr ? 'جارٍ تحميل التصنيفات...' : 'Loading categories...'}
              </span>
              <Skeleton className="h-12 w-full" />
              <Skeleton className="h-12 w-full" />
              <Skeleton className="h-12 w-full" />
            </div>
          ) : !data.categories || data.categories.length === 0 ? (
            <MerchantEmptyState
              variant="no-data"
              headingLevel="h2"
              icon={FolderTree}
              title={data.isAr ? 'لم يتم إضافة أي تصنيفات بعد.' : 'No categories created yet.'}
              description={
                data.isAr
                  ? 'أنشئ تصنيفاً واحداً على الأقل لتتمكن من إضافة المنتجات إليه.'
                  : 'Create at least one category so products can be assigned to it.'
              }
              primaryAction={{
                label: data.isAr ? 'إنشاء أول تصنيف' : 'Create First Category',
                icon: Plus,
                onClick: () => {
                  captureTrigger();
                  data.openCreateModal();
                },
              }}
            />
          ) : (
            <>
              {data.activeLoadError && <ApiErrorBanner error={data.activeLoadError} />}

              <MerchantCategoriesList
                slug={slug}
                isAr={data.isAr}
                locale={data.locale}
                isCompactViewport={isCompactViewport}
                totalCategoriesCount={data.categories.length}
                categoryRows={data.categoryRows}
                pagedCategoryRows={data.pagedCategoryRows}
                searchQuery={data.searchQuery}
                statusFilter={data.statusFilter}
                safePage={data.safePage}
                totalPages={data.totalPages}
                onSearchChange={value => {
                  data.setSearchQuery(value);
                  data.setPage(1);
                }}
                onStatusFilterChange={value => {
                  data.setStatusFilter(value);
                  data.setPage(1);
                }}
                onClearFilters={() => {
                  data.setSearchQuery('');
                  data.setStatusFilter('all');
                  data.setPage(1);
                }}
                onPageChange={data.setPage}
                onNavigate={onNavigate}
                onEdit={cat => {
                  captureTrigger();
                  data.openEditModal(cat);
                }}
                onDelete={cat => {
                  captureTrigger();
                  data.setDeleteError(null);
                  data.setDeleteTarget(cat);
                }}
              />
            </>
          )}
        </CardContent>
      </Card>

      <MerchantCategoryDialogs
        isAr={data.isAr}
        returnFocusRef={lastTriggerRef}
        categories={data.categories}
        modalMode={data.modalMode}
        editingCategory={data.editingCategory}
        catName={data.catName}
        catNameAr={data.catNameAr}
        catIconKey={data.catIconKey}
        catSlug={data.catSlug}
        slugTouched={data.slugTouched}
        catSortOrder={data.catSortOrder}
        catIsActive={data.catIsActive}
        catParentId={data.catParentId}
        catDescription={data.catDescription}
        catImageUrl={data.catImageUrl}
        validationError={data.validationError}
        formApiError={data.formApiError}
        submitting={data.submitting}
        onCatNameChange={data.setCatName}
        onCatNameArChange={data.setCatNameAr}
        onCatIconKeyChange={data.setCatIconKey}
        onCatSlugChange={data.setCatSlug}
        onSlugTouchedChange={data.setSlugTouched}
        onCatSortOrderChange={data.setCatSortOrder}
        onCatIsActiveChange={data.setCatIsActive}
        onCatParentIdChange={data.setCatParentId}
        onCatDescriptionChange={data.setCatDescription}
        onCatImageUrlChange={data.setCatImageUrl}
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
