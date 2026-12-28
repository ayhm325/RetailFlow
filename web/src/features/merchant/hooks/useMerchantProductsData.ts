import { useCallback, useEffect, useState } from 'react';
import type { ApiError } from '@/api/client';
import {
  MerchantProductAvailabilityFilter,
  ProductStatus,
  type MerchantBrandDto,
  type MerchantCategoryDto,
  type MerchantPagedProductsDto,
} from '@/api/contracts';
import { merchantApi, type MerchantProductsFilterParams } from '@/api/endpoints';
import {
  parseProductsSearchParams,
  serializeProductsSearchParams,
  syncUrlSearchParams,
  type MerchantProductsFilterState,
} from '../components/merchant-filters';
import { isAbortError, toApiError } from '../components/merchant-labels';
import type { ActiveFilterChip } from '../components/shared/MerchantActiveFilterChips';
import { getProductStatusPresentation } from '../view-models/merchant-status.view-model';

export const PRODUCTS_PAGE_SIZE = 20;

/**
 * Deterministic Fisher-Yates shuffle keyed by a per-visit seed and page number.
 * Keeps row order stable across edits/refreshes during the same visit while
 * producing a fresh order every time the merchant opens the Products page.
 */
function shuffleWithSeed<T>(items: T[], seed: number): T[] {
  if (items.length <= 1) return items;
  const result = items.slice();
  let state = seed >>> 0;
  for (let i = result.length - 1; i > 0; i--) {
    state = (state * 1664525 + 1013904223) >>> 0;
    const j = state % (i + 1);
    const tmp = result[i];
    result[i] = result[j];
    result[j] = tmp;
  }
  return result;
}

export function useMerchantProductsData({
  slug,
  initialSearchQuery,
  isAr,
  onCatalogMetaError,
}: {
  slug: string;
  initialSearchQuery?: string;
  isAr: boolean;
  onCatalogMetaError: (err: ApiError) => void;
}) {
  const [productsPage, setProductsPage] = useState<MerchantPagedProductsDto | null>(null);
  const [categories, setCategories] = useState<MerchantCategoryDto[]>([]);
  const [brands, setBrands] = useState<MerchantBrandDto[]>([]);
  const [visitSeed] = useState(() => Math.floor(Math.random() * 0x7fffffff));

  const [filterState, setFilterState] = useState<MerchantProductsFilterState>(() =>
    parseProductsSearchParams(
      typeof window !== 'undefined' ? window.location.search : '',
      initialSearchQuery ?? ''
    )
  );
  const [searchInput, setSearchInput] = useState(() => filterState.q);

  const {
    q: appliedQuery,
    status: statusFilter,
    availabilityStatus: availabilityFilter,
    categoryId: categoryFilter,
    brandId: brandFilter,
    hasReservations: hasReservationsFilter,
    page,
  } = filterState;

  const updateFilterState = useCallback(
    (updater: (prev: MerchantProductsFilterState) => MerchantProductsFilterState) => {
      setFilterState(prev => {
        const next = updater(prev);
        syncUrlSearchParams(serializeProductsSearchParams(next));
        return next;
      });
    },
    []
  );

  useEffect(() => {
    if (typeof window === 'undefined') return;
    const onPopState = () => {
      const parsed = parseProductsSearchParams(window.location.search, initialSearchQuery ?? '');
      setFilterState(parsed);
      setSearchInput(parsed.q);
    };
    window.addEventListener('popstate', onPopState);
    return () => window.removeEventListener('popstate', onPopState);
  }, [initialSearchQuery]);

  const [settledKey, setSettledKey] = useState('');
  const [loadError, setLoadError] = useState<ApiError | null>(null);
  const [refreshFailedAfterConflict, setRefreshFailedAfterConflict] = useState(false);
  const [reloadTick, setReloadTick] = useState(0);

  const hasExtraFilters =
    availabilityFilter !== 'all' ||
    categoryFilter !== 'all' ||
    brandFilter !== 'all' ||
    hasReservationsFilter !== 'all' ||
    appliedQuery.trim().length > 0;

  const queryKey = `${slug}:${statusFilter}:${availabilityFilter}:${categoryFilter}:${brandFilter}:${hasReservationsFilter}:${appliedQuery}:${page}:${reloadTick}`;
  const loadingProducts = settledKey !== queryKey;
  const activeLoadError = settledKey === queryKey ? loadError : null;

  const reloadAll = useCallback(() => {
    setReloadTick(t => t + 1);
  }, []);

  // Load categories required for product category labels & Create/Edit forms
  useEffect(() => {
    let ignore = false;
    const controller = new AbortController();

    Promise.all([
      merchantApi.getCategories(slug, controller.signal),
      merchantApi.getBrands(slug, controller.signal),
    ])
      .then(([categoryRows, brandRows]) => {
        if (ignore || controller.signal.aborted) return;
        setCategories(Array.isArray(categoryRows) ? categoryRows : []);
        setBrands(Array.isArray(brandRows) ? brandRows : []);
      })
      .catch(err => {
        if (ignore || controller.signal.aborted || isAbortError(err)) return;
        onCatalogMetaError(toApiError(err, 'Failed to load catalog categories and brands'));
      });

    return () => {
      ignore = true;
      controller.abort();
    };
  }, [slug, reloadTick, onCatalogMetaError]);

  // Load paginated & status-filtered products
  useEffect(() => {
    let ignore = false;
    const controller = new AbortController();

    const parsedStatus =
      statusFilter === 'all' ? undefined : (Number(statusFilter) as ProductStatus);

    const extraFilters: MerchantProductsFilterParams | undefined = hasExtraFilters
      ? {
          categoryId: categoryFilter !== 'all' ? categoryFilter : undefined,
          brandId: brandFilter !== 'all' ? brandFilter : undefined,
          availabilityStatus:
            availabilityFilter !== 'all'
              ? (Number(availabilityFilter) as MerchantProductAvailabilityFilter)
              : undefined,
          hasReservations:
            hasReservationsFilter === 'all' ? undefined : hasReservationsFilter === 'true',
          q: appliedQuery.trim() || undefined,
        }
      : undefined;

    merchantApi
      .getProducts(slug, parsedStatus, page, PRODUCTS_PAGE_SIZE, controller.signal, extraFilters)
      .then(res => {
        if (ignore || controller.signal.aborted) return;
        setProductsPage({
          ...res,
          items: shuffleWithSeed(res.items, visitSeed + page),
        });
        setLoadError(null);
        setRefreshFailedAfterConflict(false);
        setSettledKey(queryKey);
      })
      .catch(err => {
        if (ignore || controller.signal.aborted || isAbortError(err)) return;
        setLoadError(toApiError(err, 'Failed to load products'));
        setSettledKey(queryKey);
      });

    return () => {
      ignore = true;
      controller.abort();
    };
  }, [slug, statusFilter, availabilityFilter, categoryFilter, brandFilter, hasReservationsFilter, appliedQuery, hasExtraFilters, page, queryKey, visitSeed]);

  const refreshSingleOrPage = useCallback(async (): Promise<boolean> => {
    try {
      const parsedStatus = statusFilter === 'all' ? undefined : (Number(statusFilter) as ProductStatus);
      const filters: MerchantProductsFilterParams = {
        categoryId: categoryFilter !== 'all' ? categoryFilter : undefined,
        brandId: brandFilter !== 'all' ? brandFilter : undefined,
        availabilityStatus:
          availabilityFilter !== 'all'
            ? (Number(availabilityFilter) as MerchantProductAvailabilityFilter)
            : undefined,
        hasReservations: hasReservationsFilter === 'all' ? undefined : hasReservationsFilter === 'true',
        q: appliedQuery.trim() || undefined,
      };
      const freshPage = await merchantApi.getProducts(slug, parsedStatus, page, PRODUCTS_PAGE_SIZE, undefined, filters);
      setProductsPage({
        ...freshPage,
        items: shuffleWithSeed(freshPage.items, visitSeed + page),
      });
      setRefreshFailedAfterConflict(false);
      return true;
    } catch {
      setRefreshFailedAfterConflict(true);
      return false;
    }
  }, [slug, statusFilter, availabilityFilter, categoryFilter, brandFilter, hasReservationsFilter, appliedQuery, page, visitSeed]);

  const resetAllProductFilters = useCallback(() => {
    setSearchInput('');
    updateFilterState(() => ({
      q: '',
      status: 'all',
      availabilityStatus: 'all',
      categoryId: 'all',
      brandId: 'all',
      hasReservations: 'all',
      page: 1,
    }));
  }, [updateFilterState]);

  const activeProductFilterChips: ActiveFilterChip[] = [];
  if (appliedQuery.trim()) {
    activeProductFilterChips.push({
      key: 'q',
      label: isAr ? 'بحث' : 'Search',
      value: appliedQuery.trim(),
      onRemove: () => {
        setSearchInput('');
        updateFilterState(prev => ({ ...prev, q: '', page: 1 }));
      },
    });
  }
  if (statusFilter !== 'all') {
    activeProductFilterChips.push({
      key: 'status',
      label: isAr ? 'الحالة' : 'Status',
      value: getProductStatusPresentation(Number(statusFilter) as ProductStatus, isAr).label,
      onRemove: () => updateFilterState(prev => ({ ...prev, status: 'all', page: 1 })),
    });
  }
  if (availabilityFilter !== 'all') {
    const availNum = Number(availabilityFilter) as MerchantProductAvailabilityFilter;
    const availLabel =
      availNum === MerchantProductAvailabilityFilter.InStock
        ? (isAr ? 'متوفر' : 'In Stock')
        : availNum === MerchantProductAvailabilityFilter.LowStock
          ? (isAr ? 'مخزون منخفض' : 'Low Stock')
          : (isAr ? 'نافد' : 'Out of Stock');
    activeProductFilterChips.push({
      key: 'availabilityStatus',
      label: isAr ? 'التوفر' : 'Availability',
      value: availLabel,
      onRemove: () => updateFilterState(prev => ({ ...prev, availabilityStatus: 'all', page: 1 })),
    });
  }
  if (categoryFilter !== 'all') {
    const catName = categories.find(c => c.id === categoryFilter)?.name ?? categoryFilter;
    activeProductFilterChips.push({
      key: 'categoryId',
      label: isAr ? 'التصنيف' : 'Category',
      value: catName,
      onRemove: () => updateFilterState(prev => ({ ...prev, categoryId: 'all', page: 1 })),
    });
  }
  if (brandFilter !== 'all') {
    const brandName = brands.find(b => b.id === brandFilter)?.name ?? brandFilter;
    activeProductFilterChips.push({
      key: 'brandId',
      label: isAr ? 'العلامة' : 'Brand',
      value: brandName,
      onRemove: () => updateFilterState(prev => ({ ...prev, brandId: 'all', page: 1 })),
    });
  }
  if (hasReservationsFilter !== 'all') {
    activeProductFilterChips.push({
      key: 'hasReservations',
      label: isAr ? 'الحجوزات' : 'Reservations',
      value: hasReservationsFilter === 'true' ? (isAr ? 'يوجد حجز' : 'Has Reservations') : (isAr ? 'بدون حجز' : 'None'),
      onRemove: () => updateFilterState(prev => ({ ...prev, hasReservations: 'all', page: 1 })),
    });
  }

  const categoryNameById = new Map(categories.map(c => [c.id, c.name]));

  return {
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
  };
}
