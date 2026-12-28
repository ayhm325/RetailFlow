import { useState, type FormEvent } from 'react';
import type { ApiError } from '@/api/client';
import {
  BulkCatalogStateTarget,
  MerchantProductAvailabilityFilter,
  ProductStatus,
  type MerchantProductDto,
} from '@/api/contracts';
import { merchantApi } from '@/api/endpoints';
import { formatNumber } from '@/lib/format';
import type { MerchantProductsFilterState } from '../components/merchant-filters';
import { isConcurrencyConflictError, toApiError } from '../components/merchant-labels';

export function useMerchantProductRowActions({
  slug,
  isAr,
  locale,
  visibleProducts,
  filterState,
  onRefreshPage,
  onNotice,
  onMutationError,
  onConflict,
}: {
  slug: string;
  isAr: boolean;
  locale: string;
  visibleProducts: MerchantProductDto[];
  filterState: MerchantProductsFilterState;
  onRefreshPage: () => Promise<boolean>;
  onNotice: (message: string | null) => void;
  onMutationError: (error: ApiError | null) => void;
  onConflict: (error: ApiError | null) => void;
}) {
  const [busyProductIds, setBusyProductIds] = useState<Record<string, boolean>>({});
  const [selectedProductIds, setSelectedProductIds] = useState<Set<string>>(() => new Set());
  const selectionScopeKey = `${slug}:${filterState.page}:${filterState.q}:${filterState.status}:${filterState.availabilityStatus}:${filterState.categoryId}:${filterState.brandId}:${filterState.hasReservations}`;
  const [prevSelectionScopeKey, setPrevSelectionScopeKey] = useState(selectionScopeKey);
  if (selectionScopeKey !== prevSelectionScopeKey) {
    setPrevSelectionScopeKey(selectionScopeKey);
    setSelectedProductIds(new Set());
  }
  const [bulkBusy, setBulkBusy] = useState(false);
  const [exportingCsv, setExportingCsv] = useState(false);

  const [variantsTarget, setVariantsTarget] = useState<MerchantProductDto | null>(null);
  const [archiveTarget, setArchiveTarget] = useState<MerchantProductDto | null>(null);
  const [archiveSubmitting, setArchiveSubmitting] = useState(false);
  const [inventoryTarget, setInventoryTarget] = useState<MerchantProductDto | null>(null);
  const [mediaTarget, setMediaTarget] = useState<MerchantProductDto | null>(null);
  const [inventoryOnHandInput, setInventoryOnHandInput] = useState('');
  const [inventoryValidationError, setInventoryValidationError] = useState<string | null>(null);
  const [inventoryApiError, setInventoryApiError] = useState<ApiError | null>(null);
  const [inventorySubmitting, setInventorySubmitting] = useState(false);

  const setProductBusy = (productId: string, busy: boolean) => {
    setBusyProductIds(prev => {
      if (busy) return { ...prev, [productId]: true };
      const next = { ...prev };
      delete next[productId];
      return next;
    });
  };

  const allVisibleSelected =
    visibleProducts.length > 0 && visibleProducts.every(p => selectedProductIds.has(p.id));
  const someVisibleSelected =
    visibleProducts.some(p => selectedProductIds.has(p.id)) && !allVisibleSelected;

  const toggleProductSelection = (productId: string) => {
    setSelectedProductIds(prev => {
      const next = new Set(prev);
      if (next.has(productId)) next.delete(productId);
      else next.add(productId);
      return next;
    });
  };

  const toggleAllVisibleProducts = () => {
    if (allVisibleSelected) {
      setSelectedProductIds(new Set());
    } else {
      setSelectedProductIds(new Set(visibleProducts.map(p => p.id)));
    }
  };

  const clearSelection = () => setSelectedProductIds(new Set());

  const handleBulkState = async (targetState: BulkCatalogStateTarget) => {
    const selected = visibleProducts.filter(p => selectedProductIds.has(p.id));
    if (selected.length === 0 || bulkBusy) return;
    setBulkBusy(true);
    onMutationError(null);
    onConflict(null);
    onNotice(null);
    try {
      const res = await merchantApi.bulkUpdateProductState(slug, {
        targetState,
        items: selected.map(p => ({ productId: p.id, expectedVersion: p.productVersion })),
      });
      setSelectedProductIds(new Set());
      await onRefreshPage();
      onNotice(
        isAr
          ? `تم تحديث ${res.succeededCount} منتج(ات)${res.failedCount > 0 ? `، وتعذر تحديث ${res.failedCount} بسبب تعارض أو انتقال غير صالح.` : '.'}`
          : `Updated ${res.succeededCount} product(s)${res.failedCount > 0 ? `; ${res.failedCount} failed due to concurrency or invalid transition.` : '.'}`
      );
    } catch (err) {
      onMutationError(toApiError(err, 'Bulk product update failed'));
    } finally {
      setBulkBusy(false);
    }
  };

  const handleExportCsv = async () => {
    if (exportingCsv) return;
    setExportingCsv(true);
    onMutationError(null);
    try {
      const blob = await merchantApi.exportProductsCsv(slug, {
        status: filterState.status !== 'all' ? (Number(filterState.status) as ProductStatus) : undefined,
        categoryId: filterState.categoryId !== 'all' ? filterState.categoryId : undefined,
        brandId: filterState.brandId !== 'all' ? filterState.brandId : undefined,
        availabilityStatus:
          filterState.availabilityStatus !== 'all'
            ? (Number(filterState.availabilityStatus) as MerchantProductAvailabilityFilter)
            : undefined,
        hasReservations:
          filterState.hasReservations === 'all' ? undefined : filterState.hasReservations === 'true',
        q: filterState.q.trim() || undefined,
      });
      const url = URL.createObjectURL(blob);
      const a = document.createElement('a');
      a.href = url;
      a.download = 'products-export.csv';
      document.body.appendChild(a);
      a.click();
      a.remove();
      URL.revokeObjectURL(url);
    } catch (err) {
      onMutationError(toApiError(err, 'Failed to export products CSV'));
    } finally {
      setExportingCsv(false);
    }
  };

  const handleTransitionStatus = async (
    product: MerchantProductDto,
    action: 'publish' | 'draft'
  ) => {
    if (busyProductIds[product.id]) return;
    setProductBusy(product.id, true);
    onMutationError(null);
    onConflict(null);
    onNotice(null);

    try {
      if (action === 'publish') {
        await merchantApi.publishProduct(slug, product.id, product.productVersion);
      } else {
        await merchantApi.moveProductToDraft(slug, product.id, product.productVersion);
      }
      await onRefreshPage();
      onNotice(
        action === 'publish'
          ? isAr
            ? `تم نشر المنتج «${product.name}» في المتجر.`
            : `Published "${product.name}".`
          : isAr
            ? `تم تحويل «${product.name}» إلى مسودة.`
            : `Moved "${product.name}" to Draft.`
      );
    } catch (err) {
      const apiErr = toApiError(err, 'Failed to update product status');
      if (isConcurrencyConflictError(apiErr)) {
        onConflict(apiErr);
        await onRefreshPage();
      } else {
        onMutationError(apiErr);
      }
    } finally {
      setProductBusy(product.id, false);
    }
  };

  const handleConfirmArchive = async () => {
    if (!archiveTarget || archiveSubmitting) return;
    setArchiveSubmitting(true);
    setProductBusy(archiveTarget.id, true);
    onMutationError(null);
    onNotice(null);

    try {
      await merchantApi.archiveProduct(slug, archiveTarget.id, archiveTarget.productVersion);
      await onRefreshPage();
      onNotice(
        isAr
          ? `تمت أرشفة المنتج «${archiveTarget.name}».`
          : `Archived "${archiveTarget.name}".`
      );
      setArchiveTarget(null);
    } catch (err) {
      const apiErr = toApiError(err, 'Failed to archive product');
      setArchiveTarget(null);
      if (isConcurrencyConflictError(apiErr)) {
        onConflict(apiErr);
        await onRefreshPage();
      } else {
        onMutationError(apiErr);
      }
    } finally {
      setArchiveSubmitting(false);
      setProductBusy(archiveTarget.id, false);
    }
  };

  const openInventoryModal = (product: MerchantProductDto) => {
    setInventoryTarget(product);
    setInventoryOnHandInput(String(product.onHand));
    setInventoryValidationError(null);
    setInventoryApiError(null);
  };

  const handleSubmitInventory = async (e: FormEvent) => {
    e.preventDefault();
    if (!inventoryTarget || inventorySubmitting) return;

    const trimmed = inventoryOnHandInput.trim();
    if (!/^\d+$/.test(trimmed)) {
      setInventoryValidationError(
        isAr
          ? 'الكمية الفعلية يجب أن تكون عدداً صحيحاً غير سالب (0 أو أكثر).'
          : 'On-hand quantity must be a non-negative integer (0 or greater).'
      );
      return;
    }

    const nextOnHand = Number.parseInt(trimmed, 10);
    if (!Number.isSafeInteger(nextOnHand) || nextOnHand < 0) {
      setInventoryValidationError(
        isAr ? 'الكمية الفعلية لا يمكن أن تكون سالبة.' : 'On-hand quantity cannot be negative.'
      );
      return;
    }

    if (nextOnHand < inventoryTarget.reserved) {
      setInventoryValidationError(
        isAr
          ? `لا يمكن أن تقل الكمية الفعلية (${formatNumber(nextOnHand, locale)}) عن الكمية المحجوزة حالياً (${formatNumber(inventoryTarget.reserved, locale)}).`
          : `On-hand quantity (${formatNumber(nextOnHand, locale)}) cannot be lower than currently reserved quantity (${formatNumber(inventoryTarget.reserved, locale)}).`
      );
      return;
    }

    setInventoryValidationError(null);
    setInventoryApiError(null);
    setInventorySubmitting(true);
    setProductBusy(inventoryTarget.id, true);
    onConflict(null);
    onMutationError(null);

    try {
      await merchantApi.setInventory(
        slug,
        inventoryTarget.id,
        nextOnHand,
        inventoryTarget.inventoryVersion
      );
      await onRefreshPage();
      onNotice(
        isAr
          ? `تم تحديث مخزون «${inventoryTarget.name}» إلى ${formatNumber(nextOnHand, locale)}.`
          : `Updated on-hand stock for "${inventoryTarget.name}" to ${formatNumber(nextOnHand, locale)}.`
      );
      setInventoryTarget(null);
    } catch (err) {
      const apiErr = toApiError(err, 'Failed to update inventory');
      if (isConcurrencyConflictError(apiErr)) {
        setInventoryTarget(null);
        onConflict(apiErr);
        await onRefreshPage();
      } else if (apiErr.code === 'inventory_reservation_conflict') {
        setInventoryApiError(apiErr);
        await onRefreshPage();
      } else {
        setInventoryApiError(apiErr);
      }
    } finally {
      setInventorySubmitting(false);
      setProductBusy(inventoryTarget.id, false);
    }
  };

  return {
    busyProductIds,
    selectedProductIds,
    allVisibleSelected,
    someVisibleSelected,
    bulkBusy,
    exportingCsv,
    variantsTarget,
    setVariantsTarget,
    archiveTarget,
    setArchiveTarget,
    archiveSubmitting,
    inventoryTarget,
    setInventoryTarget,
    mediaTarget,
    setMediaTarget,
    inventoryOnHandInput,
    setInventoryOnHandInput,
    inventoryValidationError,
    setInventoryValidationError,
    inventoryApiError,
    inventorySubmitting,
    toggleProductSelection,
    toggleAllVisibleProducts,
    clearSelection,
    handleBulkState,
    handleExportCsv,
    handleTransitionStatus,
    handleConfirmArchive,
    openInventoryModal,
    handleSubmitInventory,
  };
}
