import { useState } from 'react';
import { Download, Package, Plus, RefreshCw, SearchX } from 'lucide-react';
import type { ApiError } from '@/api/client';
import {
  ProductStatus,
  type MerchantProductDto,
  type PublicStoreIdentityDto,
} from '@/api/contracts';
import { ApiErrorBanner } from '@/components/shared/ApiErrorBanner';
import { Button } from '@/components/ui/button';
import { Card, CardContent } from '@/components/ui/card';
import {
  Select,
  SelectContent,
  SelectItem,
  SelectTrigger,
  SelectValue,
} from '@/components/ui/select';
import { Skeleton } from '@/components/ui/skeleton';
import { useAppPreferences } from '@/lib/app-preferences';
import { useMerchantProductForm } from '../hooks/useMerchantProductForm';
import { useMerchantProductRowActions } from '../hooks/useMerchantProductRowActions';
import { PRODUCTS_PAGE_SIZE, useMerchantProductsData } from '../hooks/useMerchantProductsData';
import {
  ConcurrencyConflictBanner,
  OperationNoticeBanner,
  SectionErrorState,
} from './MerchantFeedbackBanners';
import { useCompactViewport } from './use-compact-viewport';
import { ProductMediaDialog } from './ProductMediaDialog';
import { MerchantProductActions } from './products/MerchantProductActions';
import { MerchantProductFormDialog } from './products/MerchantProductFormDialog';
import { MerchantProductInventoryAndArchiveDialogs } from './products/MerchantProductInventoryAndArchiveDialogs';
import { MerchantProductsFiltersBar } from './products/MerchantProductsFiltersBar';
import { MerchantProductsList } from './products/MerchantProductsList';
import {
  MerchantProductBulkBar,
  MerchantProductKpiGrid,
} from './products/MerchantProductSummaryAndBulk';
import { MerchantProductVariantsDialog } from './products/MerchantProductVariantsDialog';
import { MerchantEmptyState } from './shared/MerchantEmptyState';
import { MerchantPageHeader } from './shared/MerchantPageHeader';
import { MerchantPagination } from './shared/MerchantPagination';

export function MerchantProductsSection({
  slug,
  store,
  initialSearchQuery,
  onNavigate,
}: {
  slug: string;
  store?: PublicStoreIdentityDto | null;
  initialSearchQuery?: string;
  onNavigate: (to: string) => void;
}) {
  const { isAr, locale } = useAppPreferences();
  const isCompactViewport = useCompactViewport();

  const [mutationError, setMutationError] = useState<ApiError | null>(null);
  const [conflictError, setConflictError] = useState<ApiError | null>(null);
  const [notice, setNotice] = useState<string | null>(null);

  const data = useMerchantProductsData({
    slug,
    initialSearchQuery,
    isAr,
    onCatalogMetaError: setMutationError,
  });

  const {
    productsPage,
    setProductsPage,
    categories,
    brands,
    setBrands,
    filterState,
    searchInput,
    setSearchInput,
    updateFilterState,
    loadingProducts,
    activeLoadError,
    refreshFailedAfterConflict,
    hasExtraFilters,
    reloadAll,
    refreshSingleOrPage,
    resetAllProductFilters,
    activeProductFilterChips,
    categoryNameById,
  } = data;

  const form = useMerchantProductForm({
    slug,
    isAr,
    locale,
    storeCurrencyCode: store?.currencyCode,
    firstProductCurrencyCode: productsPage?.items[0]?.currencyCode,
    categories,
    brands,
    setBrands,
    setProductsPage,
    onCreated: () => {
      updateFilterState(prev => ({ ...prev, page: 1 }));
      reloadAll();
    },
    onNotice: setNotice,
    onConflict: setConflictError,
    onRefreshPage: refreshSingleOrPage,
  });

  const rowActions = useMerchantProductRowActions({
    slug,
    isAr,
    locale,
    visibleProducts: productsPage?.items ?? [],
    filterState,
    onRefreshPage: refreshSingleOrPage,
    onNotice: setNotice,
    onMutationError: setMutationError,
    onConflict: setConflictError,
  });

  const totalCount = productsPage?.totalCount ?? 0;
  const currentPageSize = productsPage?.pageSize ?? PRODUCTS_PAGE_SIZE;
  const totalPages = totalCount === 0 ? 0 : Math.ceil(totalCount / currentPageSize);

  const renderProductActions = (product: MerchantProductDto) => (
    <MerchantProductActions
      product={product}
      isAr={isAr}
      isBusy={Boolean(rowActions.busyProductIds[product.id])}
      onEdit={form.openEditModal}
      onUpdateInventory={rowActions.openInventoryModal}
      onManageVariants={rowActions.setVariantsTarget}
      onManageMedia={rowActions.setMediaTarget}
      onTransitionStatus={rowActions.handleTransitionStatus}
      onArchive={rowActions.setArchiveTarget}
    />
  );

  return (
    <div className="space-y-4">
      <ConcurrencyConflictBanner
        error={conflictError}
        refreshFailed={refreshFailedAfterConflict}
        onDismiss={() => setConflictError(null)}
        onRetryRefresh={reloadAll}
      />
      <OperationNoticeBanner message={notice} onDismiss={() => setNotice(null)} />
      {mutationError && <ApiErrorBanner error={mutationError} />}

      <MerchantPageHeader
        eyebrow={isAr ? 'إدارة الكتالوج' : 'Catalog Management'}
        title={isAr ? 'المنتجات والمخزون' : 'Products & Inventory'}
        description={
          isAr
            ? 'إدارة كتالوج المتجر، حالات النشر، وتحديث المخزون الفعلي بحماية نسخة التزامن (If-Match).'
            : 'Manage your product catalog, publication states, and on-hand stock with optimistic concurrency (If-Match).'
        }
        actions={
          <>
            <Select
              dir={isAr ? 'rtl' : 'ltr'}
              value={filterState.status}
              onValueChange={val =>
                updateFilterState(prev => ({ ...prev, status: val, page: 1 }))
              }
            >
              <SelectTrigger
                className="min-w-[155px]"
                aria-label={isAr ? 'تصفية حسب حالة المنتج' : 'Filter by product status'}
              >
                <SelectValue />
              </SelectTrigger>
              <SelectContent>
                <SelectItem value="all">{isAr ? 'كل الحالات' : 'All Statuses'}</SelectItem>
                <SelectItem value={String(ProductStatus.Draft)}>
                  {isAr ? 'مسودة' : 'Draft'}
                </SelectItem>
                <SelectItem value={String(ProductStatus.Published)}>
                  {isAr ? 'منشور' : 'Published'}
                </SelectItem>
                <SelectItem value={String(ProductStatus.Archived)}>
                  {isAr ? 'مؤرشف' : 'Archived'}
                </SelectItem>
              </SelectContent>
            </Select>

            <Button size="sm" variant="outline" onClick={reloadAll} disabled={loadingProducts}>
              <RefreshCw className="size-3.5" aria-hidden="true" />
              <span>{isAr ? 'تحديث' : 'Refresh'}</span>
            </Button>

            <Button
              size="sm"
              variant="outline"
              onClick={() => void rowActions.handleExportCsv()}
              disabled={rowActions.exportingCsv}
            >
              <Download className="size-3.5" aria-hidden="true" />
              <span>{isAr ? 'تصدير CSV' : 'Export CSV'}</span>
            </Button>

            <Button size="sm" effect="specular" onClick={form.openCreateModal}>
              <Plus className="size-3.5" aria-hidden="true" />
              <span>{isAr ? 'منتج جديد' : 'New Product'}</span>
            </Button>
          </>
        }
      />

      {productsPage && (
        <MerchantProductKpiGrid
          productsPage={productsPage}
          loadingProducts={loadingProducts}
          isAr={isAr}
        />
      )}

      <Card>
        <CardContent className="space-y-4 pt-6">
          <MerchantProductsFiltersBar
            isAr={isAr}
            filterState={filterState}
            searchInput={searchInput}
            hasExtraFilters={hasExtraFilters}
            categories={categories}
            brands={brands}
            activeFilterChips={activeProductFilterChips}
            onSearchInputChange={setSearchInput}
            onUpdateFilterState={updateFilterState}
            onClearAll={resetAllProductFilters}
          />

          {activeLoadError && !productsPage ? (
            <SectionErrorState
              error={activeLoadError}
              slug={slug}
              onRetry={reloadAll}
              onNavigate={onNavigate}
            />
          ) : loadingProducts && !productsPage ? (
            <div role="status" aria-live="polite" className="space-y-3 px-4 sm:px-6">
              <span className="sr-only">
                {isAr ? 'جارٍ تحميل المنتجات...' : 'Loading products...'}
              </span>
              <Skeleton className="h-12 w-full" />
              <Skeleton className="h-14 w-full" />
              <Skeleton className="h-14 w-full" />
            </div>
          ) : !productsPage || productsPage.items.length === 0 ? (
            filterState.status !== 'all' || hasExtraFilters ? (
              <MerchantEmptyState
                variant="no-results"
                headingLevel="h2"
                icon={SearchX}
                title={
                  isAr
                    ? 'لا توجد منتجات تطابق معايير التصفية الحالية.'
                    : 'No products match the current filters.'
                }
                primaryAction={{
                  label: isAr ? 'إعادة ضبط التصفية' : 'Reset Filter',
                  onClick: resetAllProductFilters,
                }}
              />
            ) : (
              <MerchantEmptyState
                variant="no-data"
                headingLevel="h2"
                icon={Package}
                title={
                  isAr ? 'لا توجد منتجات في الكتالوج بعد.' : 'No products in your catalog yet.'
                }
                description={
                  categories.length === 0
                    ? isAr
                      ? 'ابدأ بإنشاء تصنيف أولاً قبل إضافة أول منتج.'
                      : 'Create a category first before adding your first product.'
                    : isAr
                      ? 'أضف منتجك الأول وحدد السعر والكمية الابتدائية.'
                      : 'Create your first product with price and initial stock.'
                }
                primaryAction={
                  categories.length === 0
                    ? {
                        label: isAr ? 'الانتقال إلى التصنيفات' : 'Go to Categories',
                        onClick: () =>
                          onNavigate(`/s/${encodeURIComponent(slug)}/merchant/categories`),
                      }
                    : {
                        label: isAr ? 'منتج جديد' : 'New Product',
                        icon: Plus,
                        onClick: form.openCreateModal,
                      }
                }
              />
            )
          ) : (
            <>
              {activeLoadError && <ApiErrorBanner error={activeLoadError} />}

              <MerchantProductBulkBar
                selectedCount={rowActions.selectedProductIds.size}
                bulkBusy={rowActions.bulkBusy}
                isAr={isAr}
                onBulkState={target => void rowActions.handleBulkState(target)}
                onClearSelection={rowActions.clearSelection}
              />

              <MerchantProductsList
                productsPage={productsPage}
                currentPageSize={currentPageSize}
                categoryNameById={categoryNameById}
                isAr={isAr}
                locale={locale}
                isCompactViewport={isCompactViewport}
                selectedProductIds={rowActions.selectedProductIds}
                allVisibleSelected={rowActions.allVisibleSelected}
                someVisibleSelected={rowActions.someVisibleSelected}
                onToggleProductSelection={rowActions.toggleProductSelection}
                onToggleAllVisibleProducts={rowActions.toggleAllVisibleProducts}
                renderProductActions={renderProductActions}
              />

              <div className="px-4 sm:px-6">
                <MerchantPagination
                  page={productsPage.page}
                  totalPages={totalPages}
                  totalCount={productsPage.totalCount}
                  loading={loadingProducts}
                  onPageChange={nextPage =>
                    updateFilterState(prev => ({ ...prev, page: Math.max(1, nextPage) }))
                  }
                />
              </div>
            </>
          )}
        </CardContent>
      </Card>

      <MerchantProductFormDialog
        isAr={isAr}
        activeCurrencyCode={form.activeCurrencyCode}
        productModalMode={form.productModalMode}
        editingProduct={form.editingProduct}
        categories={categories}
        brands={brands}
        formCategoryId={form.formCategoryId}
        formName={form.formName}
        formDescription={form.formDescription}
        formSku={form.formSku}
        formPrice={form.formPrice}
        formBrandId={form.formBrandId}
        formCompareAtPrice={form.formCompareAtPrice}
        formWarranty={form.formWarranty}
        formIsFeatured={form.formIsFeatured}
        formSpecifications={form.formSpecifications}
        formInitialStock={form.formInitialStock}
        formSubmitting={form.formSubmitting}
        formApiError={form.formApiError}
        formValidationError={form.formValidationError}
        brandCreateOpen={form.brandCreateOpen}
        brandDraftName={form.brandDraftName}
        brandDraftSlug={form.brandDraftSlug}
        brandCreating={form.brandCreating}
        brandCreateError={form.brandCreateError}
        onCloseProductModal={form.closeProductModal}
        onSubmitProductForm={form.handleSubmitProductForm}
        onFormCategoryIdChange={form.setFormCategoryId}
        onFormNameChange={form.setFormName}
        onFormDescriptionChange={form.setFormDescription}
        onFormSkuChange={form.setFormSku}
        onFormPriceChange={form.setFormPrice}
        onFormBrandIdChange={form.setFormBrandId}
        onFormCompareAtPriceChange={form.setFormCompareAtPrice}
        onFormWarrantyChange={form.setFormWarranty}
        onFormIsFeaturedChange={form.setFormIsFeatured}
        onFormSpecificationsChange={form.setFormSpecifications}
        onFormInitialStockChange={form.setFormInitialStock}
        onOpenBrandCreate={() => {
          form.setBrandCreateOpen(true);
          form.setBrandCreateError(null);
        }}
        onBrandCreateOpenChange={form.setBrandCreateOpen}
        onBrandDraftNameChange={value => {
          form.setBrandDraftName(value);
          if (!form.brandDraftSlug) {
            form.setBrandDraftSlug(
              value.trim().toLowerCase().replace(/[^a-z0-9]+/g, '-').replace(/^-|-$/g, '')
            );
          }
        }}
        onBrandDraftSlugChange={form.setBrandDraftSlug}
        onSubmitCreateBrand={form.handleCreateBrand}
      />

      <MerchantProductInventoryAndArchiveDialogs
        isAr={isAr}
        locale={locale}
        inventoryTarget={rowActions.inventoryTarget}
        inventoryOnHandInput={rowActions.inventoryOnHandInput}
        inventorySubmitting={rowActions.inventorySubmitting}
        inventoryApiError={rowActions.inventoryApiError}
        inventoryValidationError={rowActions.inventoryValidationError}
        archiveTarget={rowActions.archiveTarget}
        archiveSubmitting={rowActions.archiveSubmitting}
        onCloseInventory={() => rowActions.setInventoryTarget(null)}
        onInventoryOnHandInputChange={val => {
          rowActions.setInventoryOnHandInput(val);
          if (rowActions.inventoryValidationError) rowActions.setInventoryValidationError(null);
        }}
        onSubmitInventory={rowActions.handleSubmitInventory}
        onCloseArchive={() => rowActions.setArchiveTarget(null)}
        onConfirmArchive={() => void rowActions.handleConfirmArchive()}
      />
      <ProductMediaDialog
        key={rowActions.mediaTarget?.id ?? 'product-media-dialog'}
        slug={slug}
        product={rowActions.mediaTarget}
        onClose={() => rowActions.setMediaTarget(null)}
      />
      <MerchantProductVariantsDialog
        key={rowActions.variantsTarget?.id ?? 'none'}
        slug={slug}
        product={rowActions.variantsTarget}
        isAr={isAr}
        locale={locale}
        onClose={() => rowActions.setVariantsTarget(null)}
        onSaved={updated => {
          setNotice(
            isAr
              ? `تم تحديث متغيرات المنتج «${updated.name}».`
              : `Updated variants for "${updated.name}".`
          );
          reloadAll();
        }}
        onConcurrencyConflict={err => {
          setConflictError(err);
          reloadAll();
        }}
      />
    </div>
  );
}
