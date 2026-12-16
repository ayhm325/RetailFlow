import { useCallback, useEffect, useState, type FormEvent } from 'react';
import { Download, Package, Plus, RefreshCw, Search, SearchX, X } from 'lucide-react';
import { ApiError } from '@/api/client';
import {
  BulkCatalogStateTarget,
  MerchantProductAvailabilityFilter,
  ProductStatus,
  type MerchantCategoryDto,
  type MerchantBrandDto,
  type MerchantPagedProductsDto,
  type MerchantProductDto,
  type PublicStoreIdentityDto,
} from '@/api/contracts';
import { merchantApi, type MerchantProductsFilterParams } from '@/api/endpoints';
import { ApiErrorBanner } from '@/components/shared/ApiErrorBanner';
import { Button } from '@/components/ui/button';
import {
  Card,
  CardContent,
} from '@/components/ui/card';
import {
  Select,
  SelectContent,
  SelectItem,
  SelectTrigger,
  SelectValue,
} from '@/components/ui/select';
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
import {
  formatMoneyAmount,
  formatNumber,
  getCurrencyMinorUnit,
  hasValidCurrencyPrecision,
} from '@/lib/format';
import {
  ConcurrencyConflictBanner,
  OperationNoticeBanner,
  SectionErrorState,
} from './MerchantFeedbackBanners';
import {
  isAbortError,
  isConcurrencyConflictError,
  toApiError,
} from './merchant-labels';
import { useCompactViewport } from './use-compact-viewport';
import { ProductMediaDialog } from './ProductMediaDialog';
import { MerchantProductActions } from './products/MerchantProductActions';
import { MerchantProductFormDialog } from './products/MerchantProductFormDialog';
import { MerchantProductInventoryAndArchiveDialogs } from './products/MerchantProductInventoryAndArchiveDialogs';
import { MerchantProductVariantsDialog } from './products/MerchantProductVariantsDialog';
import { formatProductSpecifications, isValidBrandSlug, parseProductSpecifications } from './products/merchant-product-form.utils';
import { buildMerchantProductListItemViewModel } from '../view-models/merchant-product-list.view-model';
import { getProductStatusPresentation } from '../view-models/merchant-status.view-model';
import { MerchantActiveFilterChips, type ActiveFilterChip } from './shared/MerchantActiveFilterChips';
import { MerchantEmptyState } from './shared/MerchantEmptyState';
import { MerchantKpiCard } from './shared/MerchantKpiCard';
import { MerchantPageHeader } from './shared/MerchantPageHeader';
import { MerchantPagination } from './shared/MerchantPagination';
import { MerchantStatusBadge } from './shared/MerchantStatusBadge';
import {
  parseProductsSearchParams,
  serializeProductsSearchParams,
  syncUrlSearchParams,
  type MerchantProductsFilterState,
  type TriStateFilter,
} from './merchant-filters';

const PRODUCTS_PAGE_SIZE = 20;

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

  const [productsPage, setProductsPage] = useState<MerchantPagedProductsDto | null>(null);
  const [categories, setCategories] = useState<MerchantCategoryDto[]>([]);
  const [brands, setBrands] = useState<MerchantBrandDto[]>([]);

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
  const [mutationError, setMutationError] = useState<ApiError | null>(null);
  const [conflictError, setConflictError] = useState<ApiError | null>(null);
  const [refreshFailedAfterConflict, setRefreshFailedAfterConflict] = useState(false);
  const [notice, setNotice] = useState<string | null>(null);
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

  const [busyProductIds, setBusyProductIds] = useState<Record<string, boolean>>({});
  const [selectedProductIds, setSelectedProductIds] = useState<Set<string>>(() => new Set());
  const [bulkBusy, setBulkBusy] = useState(false);
  const [exportingCsv, setExportingCsv] = useState(false);

  const visibleProducts = productsPage?.items ?? [];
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

  const handleBulkState = async (targetState: BulkCatalogStateTarget) => {
    const selected = visibleProducts.filter(p => selectedProductIds.has(p.id));
    if (selected.length === 0 || bulkBusy) return;
    setBulkBusy(true);
    setMutationError(null);
    setConflictError(null);
    setNotice(null);
    try {
      const res = await merchantApi.bulkUpdateProductState(slug, {
        targetState,
        items: selected.map(p => ({ productId: p.id, expectedVersion: p.productVersion })),
      });
      setSelectedProductIds(new Set());
      await refreshSingleOrPage();
      setNotice(
        isAr
          ? `تم تحديث ${res.succeededCount} منتج(ات)${res.failedCount > 0 ? `، وتعذر تحديث ${res.failedCount} بسبب تعارض أو انتقال غير صالح.` : '.'}`
          : `Updated ${res.succeededCount} product(s)${res.failedCount > 0 ? `; ${res.failedCount} failed due to concurrency or invalid transition.` : '.'}`
      );
    } catch (err) {
      setMutationError(toApiError(err, 'Bulk product update failed'));
    } finally {
      setBulkBusy(false);
    }
  };

  const handleExportCsv = async () => {
    if (exportingCsv) return;
    setExportingCsv(true);
    setMutationError(null);
    try {
      const blob = await merchantApi.exportProductsCsv(slug, {
        status: statusFilter !== 'all' ? (Number(statusFilter) as ProductStatus) : undefined,
        categoryId: categoryFilter !== 'all' ? categoryFilter : undefined,
        brandId: brandFilter !== 'all' ? brandFilter : undefined,
        availabilityStatus:
          availabilityFilter !== 'all'
            ? (Number(availabilityFilter) as MerchantProductAvailabilityFilter)
            : undefined,
        hasReservations:
          hasReservationsFilter === 'all' ? undefined : hasReservationsFilter === 'true',
        q: appliedQuery.trim() || undefined,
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
      setMutationError(toApiError(err, 'Failed to export products CSV'));
    } finally {
      setExportingCsv(false);
    }
  };
  const [variantsTarget, setVariantsTarget] = useState<MerchantProductDto | null>(null);

  // Create / Edit Product Dialog State
  const [productModalMode, setProductModalMode] = useState<'create' | 'edit' | null>(null);
  const [editingProduct, setEditingProduct] = useState<MerchantProductDto | null>(null);
  const [formCategoryId, setFormCategoryId] = useState('');
  const [formName, setFormName] = useState('');
  const [formDescription, setFormDescription] = useState('');
  const [formSku, setFormSku] = useState('');
  const [formPrice, setFormPrice] = useState('');
  const [formCompareAtPrice, setFormCompareAtPrice] = useState('');
  const [formBrandId, setFormBrandId] = useState('');
  const [formWarranty, setFormWarranty] = useState('');
  const [formIsFeatured, setFormIsFeatured] = useState(false);
  const [formSpecifications, setFormSpecifications] = useState('');
  const [formInitialStock, setFormInitialStock] = useState('0');
  const [formValidationError, setFormValidationError] = useState<string | null>(null);
  const [formApiError, setFormApiError] = useState<ApiError | null>(null);
  const [formSubmitting, setFormSubmitting] = useState(false);
  const [brandCreateOpen, setBrandCreateOpen] = useState(false);
  const [brandDraftName, setBrandDraftName] = useState('');
  const [brandDraftSlug, setBrandDraftSlug] = useState('');
  const [brandCreateError, setBrandCreateError] = useState<ApiError | null>(null);
  const [brandCreating, setBrandCreating] = useState(false);

  // Archive Confirmation Dialog State
  const [archiveTarget, setArchiveTarget] = useState<MerchantProductDto | null>(null);
  const [archiveSubmitting, setArchiveSubmitting] = useState(false);

  // Inventory Update Dialog State
  const [inventoryTarget, setInventoryTarget] = useState<MerchantProductDto | null>(null);
  const [mediaTarget, setMediaTarget] = useState<MerchantProductDto | null>(null);
  const [inventoryOnHandInput, setInventoryOnHandInput] = useState('');
  const [inventoryValidationError, setInventoryValidationError] = useState<string | null>(null);
  const [inventoryApiError, setInventoryApiError] = useState<ApiError | null>(null);
  const [inventorySubmitting, setInventorySubmitting] = useState(false);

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
        setMutationError(toApiError(err, 'Failed to load catalog categories and brands'));
      });

    return () => {
      ignore = true;
      controller.abort();
    };
  }, [slug, reloadTick]);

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
        setProductsPage(res);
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
  }, [slug, statusFilter, availabilityFilter, categoryFilter, brandFilter, hasReservationsFilter, appliedQuery, hasExtraFilters, page, queryKey]);

  const setProductBusy = (productId: string, busy: boolean) => {
    setBusyProductIds(prev => {
      if (busy) return { ...prev, [productId]: true };
      const next = { ...prev };
      delete next[productId];
      return next;
    });
  };

  const categoryNameById = new Map(categories.map(c => [c.id, c.name]));

  const activeCurrencyCode =
    store?.currencyCode ??
    editingProduct?.currencyCode ??
    productsPage?.items[0]?.currencyCode ??
    null;

  const refreshSingleOrPage = useCallback(
    async (): Promise<boolean> => {
      try {
        const parsedStatus = statusFilter === 'all' ? undefined : (Number(statusFilter) as ProductStatus);
        const filters: MerchantProductsFilterParams = {
          categoryId: categoryFilter !== 'all' ? categoryFilter : undefined,
          brandId: brandFilter !== 'all' ? brandFilter : undefined,
          availabilityStatus: availabilityFilter !== 'all'
            ? (Number(availabilityFilter) as MerchantProductAvailabilityFilter)
            : undefined,
          hasReservations: hasReservationsFilter === 'all' ? undefined : hasReservationsFilter === 'true',
          q: appliedQuery.trim() || undefined,
        };
        const freshPage = await merchantApi.getProducts(slug, parsedStatus, page, PRODUCTS_PAGE_SIZE, undefined, filters);
        setProductsPage(freshPage);
        setRefreshFailedAfterConflict(false);
        return true;
      } catch {
        setRefreshFailedAfterConflict(true);
        return false;
      }
    },
    [slug, statusFilter, availabilityFilter, categoryFilter, brandFilter, hasReservationsFilter, appliedQuery, page]
  );

  const openCreateModal = () => {
    setProductModalMode('create');
    setEditingProduct(null);
    setFormCategoryId(categories[0]?.id ?? '');
    setFormName('');
    setFormDescription('');
    setFormSku('');
    setFormPrice('');
    setFormCompareAtPrice('');
    setFormBrandId('');
    setFormWarranty('');
    setFormIsFeatured(false);
    setFormSpecifications('');
    setFormInitialStock('0');
    setFormValidationError(null);
    setFormApiError(null);
  };

  const openEditModal = (product: MerchantProductDto) => {
    setProductModalMode('edit');
    setEditingProduct(product);
    setFormCategoryId(product.categoryId);
    setFormName(product.name);
    setFormDescription(product.description ?? '');
    setFormSku(product.sku ?? '');
    setFormPrice(String(product.price));
    setFormCompareAtPrice(product.compareAtPrice == null ? '' : String(product.compareAtPrice));
    setFormBrandId(product.brandId ?? '');
    setFormWarranty(product.warranty ?? '');
    setFormIsFeatured(Boolean(product.isFeatured));
    setFormSpecifications(formatProductSpecifications(product.specifications));
    setFormInitialStock(String(product.onHand));
    setFormValidationError(null);
    setFormApiError(null);
  };

  const handleCreateBrand = async (event: FormEvent) => {
    event.preventDefault();
    if (brandCreating) return;
    const name = brandDraftName.trim();
    const brandSlug = brandDraftSlug.trim().toLowerCase();
    if (!name || !brandSlug || !isValidBrandSlug(brandSlug)) {
      setBrandCreateError(new ApiError(400, { title: isAr ? 'أدخل اسم العلامة ومعرّفًا إنجليزيًا صالحًا.' : 'Enter a brand name and a valid lowercase URL slug.' }));
      return;
    }
    setBrandCreating(true);
    setBrandCreateError(null);
    try {
      const created = await merchantApi.createBrand(slug, { name, slug: brandSlug, isActive: true, sortOrder: brands.length });
      setBrands(current => [...current, created].sort((a, b) => a.sortOrder - b.sortOrder || a.name.localeCompare(b.name)));
      setFormBrandId(created.id);
      setBrandCreateOpen(false);
      setBrandDraftName('');
      setBrandDraftSlug('');
    } catch (error) {
      setBrandCreateError(toApiError(error, 'Failed to create brand'));
    } finally {
      setBrandCreating(false);
    }
  };

  const closeProductModal = () => {
    if (formSubmitting) return;
    setProductModalMode(null);
    setEditingProduct(null);
  };

  const handleSubmitProductForm = async (e: FormEvent) => {
    e.preventDefault();
    if (formSubmitting || !productModalMode) return;

    const trimmedName = formName.trim();
    const trimmedDesc = formDescription.trim();
    const trimmedSku = formSku.trim();
    const trimmedPrice = formPrice.trim();

    if (!formCategoryId) {
      setFormValidationError(
        isAr
          ? 'يرجى اختيار تصنيف للمنتج. أنشئ تصنيفاً أولاً إذا لم يكن متوفراً.'
          : 'Please select a category. Create a category first if none exists.'
      );
      return;
    }
    if (!trimmedName || trimmedName.length > 200) {
      setFormValidationError(
        isAr
          ? `اسم المنتج مطلوب وبحد أقصى ${formatNumber(200, locale)} حرف.`
          : `Product name is required and must be at most ${formatNumber(200, locale)} characters.`
      );
      return;
    }
    if (trimmedDesc.length > 2000) {
      setFormValidationError(
        isAr
          ? `الوصف يجب ألا يتجاوز ${formatNumber(2000, locale)} حرف.`
          : `Description must not exceed ${formatNumber(2000, locale)} characters.`
      );
      return;
    }
    if (trimmedSku.length > 64) {
      setFormValidationError(
        isAr
          ? `رمز SKU يجب ألا يتجاوز ${formatNumber(64, locale)} حرف.`
          : `SKU must not exceed ${formatNumber(64, locale)} characters.`
      );
      return;
    }
    if (!hasValidCurrencyPrecision(trimmedPrice, activeCurrencyCode)) {
      const minor = getCurrencyMinorUnit(activeCurrencyCode);
      setFormValidationError(
        minor !== null
          ? isAr
            ? `أدخل سعراً صالحاً غير سالب بدقة لا تتجاوز ${formatNumber(minor, locale)} خانات عشرية.`
            : `Enter a valid non-negative price with at most ${formatNumber(minor, locale)} decimal places.`
          : isAr
            ? 'أدخل سعراً رقمياً صالحاً غير سالب.'
            : 'Enter a valid non-negative numeric price.'
      );
      return;
    }

    const numericPrice = Number(trimmedPrice);
    if (!Number.isFinite(numericPrice) || numericPrice < 0) {
      setFormValidationError(
        isAr ? 'لا يمكن أن يكون السعر سالباً.' : 'Price cannot be negative.'
      );
      return;
    }

    const trimmedCompareAt = formCompareAtPrice.trim();
    let compareAtPrice: number | null = null;
    if (trimmedCompareAt) {
      if (!hasValidCurrencyPrecision(trimmedCompareAt, activeCurrencyCode)) {
        setFormValidationError(isAr ? 'أدخل السعر السابق بدقة العملة الصحيحة.' : 'Enter a valid compare-at price.');
        return;
      }
      compareAtPrice = Number(trimmedCompareAt);
      if (!Number.isFinite(compareAtPrice) || compareAtPrice <= numericPrice) {
        setFormValidationError(isAr ? 'السعر السابق يجب أن يكون أكبر من سعر البيع.' : 'Compare-at price must exceed the selling price.');
        return;
      }
    }
    if (formWarranty.trim().length > 200) {
      setFormValidationError(isAr ? 'الضمان يجب ألا يتجاوز 200 حرف.' : 'Warranty must be 200 characters or fewer.');
      return;
    }

    const parsedSpecifications = parseProductSpecifications(formSpecifications);
    if (!parsedSpecifications.ok) {
      setFormValidationError(
        parsedSpecifications.reason === 'too-many'
          ? isAr
            ? 'الحد الأقصى 100 مواصفة لكل منتج.'
            : 'A product can have at most 100 specifications.'
          : isAr
            ? `صيغة المواصفة في السطر ${formatNumber(parsedSpecifications.line, locale)} غير صحيحة. استخدم: المجموعة | الخاصية | القيمة.`
            : `Invalid specification on line ${formatNumber(parsedSpecifications.line, locale)}. Use: Group | Name | Value.`,
      );
      return;
    }
    const specifications = parsedSpecifications.value;

    let initialOnHand = 0;
    if (productModalMode === 'create') {
      const trimmedStock = formInitialStock.trim() || '0';
      if (!/^\d+$/.test(trimmedStock)) {
        setFormValidationError(
          isAr
            ? 'الكمية الابتدائية يجب أن تكون عدداً صحيحاً غير سالب.'
            : 'Initial on-hand quantity must be a non-negative integer.'
        );
        return;
      }
      initialOnHand = Number.parseInt(trimmedStock, 10);
    }

    setFormValidationError(null);
    setFormApiError(null);
    setFormSubmitting(true);
    setNotice(null);

    try {
      if (productModalMode === 'create') {
        const created = await merchantApi.createProduct(slug, {
          categoryId: formCategoryId,
          name: trimmedName,
          description: trimmedDesc || null,
          sku: trimmedSku || null,
          price: numericPrice,
          initialStatus: ProductStatus.Draft,
          initialOnHand,
          brandId: formBrandId || null,
          compareAtPrice,
          isFeatured: formIsFeatured,
          warranty: formWarranty.trim() || null,
          specifications,
        });
        setNotice(
          isAr
            ? `تم إنشاء المنتج «${created.name}» كمسودة.`
            : `Product "${created.name}" created as Draft.`
        );
        setProductModalMode(null);
        updateFilterState(prev => ({ ...prev, page: 1 }));
        reloadAll();
      } else if (editingProduct) {
        const updated = await merchantApi.updateProduct(
          slug,
          editingProduct.id,
          {
            categoryId: formCategoryId,
            name: trimmedName,
            description: trimmedDesc || null,
            sku: trimmedSku || null,
            price: numericPrice,
            brandId: formBrandId || null,
            compareAtPrice,
            isFeatured: formIsFeatured,
            warranty: formWarranty.trim() || null,
            specifications,
          },
          editingProduct.productVersion
        );
        setProductsPage(prev =>
          prev
            ? {
                ...prev,
                items: prev.items.map(p => (p.id === updated.id ? updated : p)),
              }
            : prev
        );
        setNotice(
          isAr
            ? `تم حفظ تعديلات المنتج «${updated.name}».`
            : `Saved changes to "${updated.name}".`
        );
        setProductModalMode(null);
        setEditingProduct(null);
      }
    } catch (err) {
      const apiErr = toApiError(err, 'Failed to save product');
      if (isConcurrencyConflictError(apiErr) && editingProduct) {
        setProductModalMode(null);
        setEditingProduct(null);
        setConflictError(apiErr);
        await refreshSingleOrPage();
      } else {
        setFormApiError(apiErr);
      }
    } finally {
      setFormSubmitting(false);
    }
  };

  const handleTransitionStatus = async (
    product: MerchantProductDto,
    action: 'publish' | 'draft'
  ) => {
    if (busyProductIds[product.id]) return;
    setProductBusy(product.id, true);
    setMutationError(null);
    setConflictError(null);
    setNotice(null);

    try {
      if (action === 'publish') {
        await merchantApi.publishProduct(slug, product.id, product.productVersion);
      } else {
        await merchantApi.moveProductToDraft(slug, product.id, product.productVersion);
      }
      await refreshSingleOrPage();
      setNotice(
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
        setConflictError(apiErr);
        await refreshSingleOrPage();
      } else {
        setMutationError(apiErr);
      }
    } finally {
      setProductBusy(product.id, false);
    }
  };

  const handleConfirmArchive = async () => {
    if (!archiveTarget || archiveSubmitting) return;
    setArchiveSubmitting(true);
    setProductBusy(archiveTarget.id, true);
    setMutationError(null);
    setNotice(null);

    try {
      await merchantApi.archiveProduct(slug, archiveTarget.id, archiveTarget.productVersion);
      await refreshSingleOrPage();
      setNotice(
        isAr
          ? `تمت أرشفة المنتج «${archiveTarget.name}».`
          : `Archived "${archiveTarget.name}".`
      );
      setArchiveTarget(null);
    } catch (err) {
      const apiErr = toApiError(err, 'Failed to archive product');
      setArchiveTarget(null);
      if (isConcurrencyConflictError(apiErr)) {
        setConflictError(apiErr);
        await refreshSingleOrPage();
      } else {
        setMutationError(apiErr);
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
        isAr
          ? 'الكمية الفعلية لا يمكن أن تكون سالبة.'
          : 'On-hand quantity cannot be negative.'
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
    setConflictError(null);
    setMutationError(null);

    try {
      await merchantApi.setInventory(
        slug,
        inventoryTarget.id,
        nextOnHand,
        inventoryTarget.inventoryVersion
      );
      await refreshSingleOrPage();
      setNotice(
        isAr
          ? `تم تحديث مخزون «${inventoryTarget.name}» إلى ${formatNumber(nextOnHand, locale)}.`
          : `Updated on-hand stock for "${inventoryTarget.name}" to ${formatNumber(nextOnHand, locale)}.`
      );
      setInventoryTarget(null);
    } catch (err) {
      const apiErr = toApiError(err, 'Failed to update inventory');
      if (isConcurrencyConflictError(apiErr)) {
        setInventoryTarget(null);
        setConflictError(apiErr);
        await refreshSingleOrPage();
      } else if (apiErr.code === 'inventory_reservation_conflict') {
        setInventoryApiError(apiErr);
        await refreshSingleOrPage();
      } else {
        setInventoryApiError(apiErr);
      }
    } finally {
      setInventorySubmitting(false);
      setProductBusy(inventoryTarget.id, false);
    }
  };

  const totalCount = productsPage?.totalCount ?? 0;
  const currentPageSize = productsPage?.pageSize ?? PRODUCTS_PAGE_SIZE;
  const totalPages = totalCount === 0 ? 0 : Math.ceil(totalCount / currentPageSize);

  const renderProductActions = (product: MerchantProductDto) => (
    <MerchantProductActions
      product={product}
      isAr={isAr}
      isBusy={Boolean(busyProductIds[product.id])}
      onEdit={openEditModal}
      onUpdateInventory={openInventoryModal}
      onManageVariants={setVariantsTarget}
      onManageMedia={setMediaTarget}
      onTransitionStatus={handleTransitionStatus}
      onArchive={setArchiveTarget}
    />
  );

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
              value={statusFilter}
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

            <Button
              size="sm"
              variant="outline"
              onClick={reloadAll}
              disabled={loadingProducts}
            >
              <RefreshCw className="size-3.5" aria-hidden="true" />
              <span>{isAr ? 'تحديث' : 'Refresh'}</span>
            </Button>

            <Button
              size="sm"
              variant="outline"
              onClick={() => void handleExportCsv()}
              disabled={exportingCsv}
            >
              <Download className="size-3.5" aria-hidden="true" />
              <span>{isAr ? 'تصدير CSV' : 'Export CSV'}</span>
            </Button>

            <Button size="sm" effect="specular" onClick={openCreateModal}>
              <Plus className="size-3.5" aria-hidden="true" />
              <span>{isAr ? 'منتج جديد' : 'New Product'}</span>
            </Button>
          </>
        }
      />

      {productsPage && (
        <div className="grid grid-cols-1 gap-3 sm:grid-cols-3">
          <MerchantKpiCard
            label={isAr ? 'إجمالي المنتجات المطابقة' : 'Matching Products'}
            numericValue={productsPage.totalCount}
            icon={Package}
            loading={loadingProducts && !productsPage}
          />
          <MerchantKpiCard
            label={isAr ? 'منشور في هذه الصفحة' : 'Published on Page'}
            numericValue={productsPage.items.filter(p => p.status === ProductStatus.Published).length}
            icon={Package}
            loading={loadingProducts && !productsPage}
          />
          <MerchantKpiCard
            label={isAr ? 'إجمالي الوحدات المتاحة (الصفحة)' : 'On-Hand Units (Page)'}
            numericValue={productsPage.items.reduce((sum, p) => sum + (p.onHand ?? 0), 0)}
            icon={Package}
            loading={loadingProducts && !productsPage}
          />
        </div>
      )}

      <Card>
        <CardContent className="space-y-4 pt-6">
          {/* Server-Side Search & Inventory Filters */}
          <div className="space-y-2.5 px-4 sm:px-6">
            <div className="flex flex-wrap items-center gap-2.5">
              <form
                onSubmit={e => {
                  e.preventDefault();
                  updateFilterState(prev => ({ ...prev, q: searchInput, page: 1 }));
                }}
                className="relative min-w-[200px] flex-1"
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
                  placeholder={isAr ? 'بحث باسم المنتج أو SKU...' : 'Search by product name or SKU...'}
                  aria-label={isAr ? 'بحث في المنتجات' : 'Search products'}
                  className="h-9 w-full rounded-[var(--radius-control)] border border-input bg-well/60 ps-9 pe-3 text-xs text-foreground placeholder:text-muted-foreground"
                />
              </form>

              {(statusFilter !== 'all' || hasExtraFilters) && (
                <Button
                  type="button"
                  size="sm"
                  variant="ghost"
                  onClick={() => {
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
                  }}
                >
                  <X className="size-3.5" aria-hidden="true" />
                  <span>{isAr ? 'مسح' : 'Clear'}</span>
                </Button>
              )}
            </div>

            <div className="grid grid-cols-1 gap-2 sm:grid-cols-2 lg:grid-cols-4">
              <select
                aria-label={isAr ? 'تصفية حسب توفر المخزون' : 'Filter by stock availability'}
                value={availabilityFilter}
                onChange={e =>
                  updateFilterState(prev => ({ ...prev, availabilityStatus: e.target.value, page: 1 }))
                }
                className="h-9 w-full rounded-[var(--radius-control)] border border-input px-2.5 text-xs"
              >
                <option value="all">{isAr ? 'كل حالات المخزون' : 'All Stock Levels'}</option>
                <option value={String(MerchantProductAvailabilityFilter.InStock)}>
                  {isAr ? 'متوفر' : 'In Stock'}
                </option>
                <option value={String(MerchantProductAvailabilityFilter.LowStock)}>
                  {isAr ? 'مخزون منخفض (<= 5)' : 'Low Stock (<= 5)'}
                </option>
                <option value={String(MerchantProductAvailabilityFilter.OutOfStock)}>
                  {isAr ? 'نافد من المخزون' : 'Out of Stock'}
                </option>
              </select>

              <select
                aria-label={isAr ? 'تصفية حسب التصنيف' : 'Filter by category'}
                value={categoryFilter}
                onChange={e =>
                  updateFilterState(prev => ({ ...prev, categoryId: e.target.value, page: 1 }))
                }
                className="h-9 w-full rounded-[var(--radius-control)] border border-input px-2.5 text-xs"
              >
                <option value="all">{isAr ? 'كل التصنيفات' : 'All Categories'}</option>
                {categories.map(cat => (
                  <option key={cat.id} value={cat.id}>
                    {cat.name}
                  </option>
                ))}
              </select>

              <select
                aria-label={isAr ? 'تصفية حسب العلامة التجارية' : 'Filter by brand'}
                value={brandFilter}
                onChange={e =>
                  updateFilterState(prev => ({ ...prev, brandId: e.target.value, page: 1 }))
                }
                className="h-9 w-full rounded-[var(--radius-control)] border border-input px-2.5 text-xs"
              >
                <option value="all">{isAr ? 'كل العلامات' : 'All Brands'}</option>
                {brands.map(brand => (
                  <option key={brand.id} value={brand.id}>
                    {brand.name}
                  </option>
                ))}
                {brandFilter !== 'all' && !brands.some(b => b.id === brandFilter) && (
                  <option value={brandFilter}>{isAr ? 'علامة غير معروفة' : 'Unknown brand'}</option>
                )}
              </select>

              <select
                aria-label={isAr ? 'تصفية حسب الحجوزات' : 'Filter by reservations'}
                value={hasReservationsFilter}
                onChange={e =>
                  updateFilterState(prev => ({
                    ...prev,
                    hasReservations: e.target.value as TriStateFilter,
                    page: 1,
                  }))
                }
                className="h-9 w-full rounded-[var(--radius-control)] border border-input px-2.5 text-xs"
              >
                <option value="all">{isAr ? 'كل الحجوزات' : 'All Reservations'}</option>
                <option value="true">{isAr ? 'يوجد مخزون محجوز' : 'Has Reservations'}</option>
                <option value="false">{isAr ? 'بدون مخزون محجوز' : 'No Reservations'}</option>
              </select>
            </div>

            <MerchantActiveFilterChips
              chips={activeProductFilterChips}
              onClearAll={resetAllProductFilters}
            />
          </div>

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
            statusFilter !== 'all' || hasExtraFilters ? (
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
                        onClick: openCreateModal,
                      }
                }
              />
            )
          ) : (
            <>
              {activeLoadError && <ApiErrorBanner error={activeLoadError} />}

              {selectedProductIds.size > 0 && (
                <div
                  role="region"
                  aria-label={isAr ? 'إجراءات جماعية للمنتجات' : 'Bulk product actions'}
                  className="mx-4 mb-3 flex flex-wrap items-center justify-between gap-2 rounded-[var(--radius-control)] border border-primary/30 bg-primary/5 px-3 py-2 sm:mx-6"
                >
                  <span className="text-xs font-semibold text-foreground">
                    {isAr ? `${selectedProductIds.size} محدد` : `${selectedProductIds.size} selected`}
                  </span>
                  <div className="flex flex-wrap items-center gap-1.5">
                    <Button
                      size="sm"
                      variant="outline"
                      disabled={bulkBusy}
                      onClick={() => void handleBulkState(BulkCatalogStateTarget.Publish)}
                    >
                      {isAr ? 'نشر المحدد' : 'Bulk Publish'}
                    </Button>
                    <Button
                      size="sm"
                      variant="outline"
                      disabled={bulkBusy}
                      onClick={() => void handleBulkState(BulkCatalogStateTarget.Draft)}
                    >
                      {isAr ? 'تحويل لمسودة' : 'Bulk Draft'}
                    </Button>
                    <Button
                      size="sm"
                      variant="outline"
                      disabled={bulkBusy}
                      onClick={() => void handleBulkState(BulkCatalogStateTarget.Archive)}
                    >
                      {isAr ? 'أرشفة المحدد' : 'Bulk Archive'}
                    </Button>
                    <Button
                      size="sm"
                      variant="ghost"
                      disabled={bulkBusy}
                      onClick={() => setSelectedProductIds(new Set())}
                    >
                      {isAr ? 'إلغاء التحديد' : 'Clear'}
                    </Button>
                  </div>
                </div>
              )}

              {!isCompactViewport ? (
                <div className="w-full min-w-0 overflow-x-auto">
                  <Table>
                  <TableCaption className="sr-only">
                    {isAr ? 'جدول المنتجات والمخزون' : 'Products and inventory table'}
                  </TableCaption>
                  <TableHeader>
                    <TableRow>
                      <TableHead className="w-10">
                        <input
                          type="checkbox"
                          aria-label={isAr ? 'تحديد جميع المنتجات في الصفحة' : 'Select all products on page'}
                          checked={allVisibleSelected}
                          ref={el => {
                            if (el) el.indeterminate = someVisibleSelected;
                          }}
                          onChange={toggleAllVisibleProducts}
                        />
                      </TableHead>
                      <TableHead className="w-12">#</TableHead>
                      <TableHead>{isAr ? 'المنتج' : 'Product'}</TableHead>
                      <TableHead>SKU</TableHead>
                      <TableHead>{isAr ? 'التصنيف' : 'Category'}</TableHead>
                      <TableHead>{isAr ? 'السعر' : 'Price'}</TableHead>
                      <TableHead>{isAr ? 'الفعلي' : 'On Hand'}</TableHead>
                      <TableHead>{isAr ? 'المحجوز' : 'Reserved'}</TableHead>
                      <TableHead>{isAr ? 'المتاح' : 'Available'}</TableHead>
                      <TableHead>{isAr ? 'الحالة' : 'Status'}</TableHead>
                      <TableHead>{isAr ? 'الإجراءات' : 'Actions'}</TableHead>
                    </TableRow>
                  </TableHeader>
                  <TableBody>
                    {productsPage.items.map((product, index) => {
                      const rowNumber = (productsPage.page - 1) * currentPageSize + index + 1;
                      const { availableStock: available, categoryLabel: catLabel } =
                        buildMerchantProductListItemViewModel(product, categoryNameById.get(product.categoryId), isAr);

                      return (
                        <TableRow key={product.id}>
                          <TableCell>
                            <input
                              type="checkbox"
                              aria-label={isAr ? `تحديد المنتج ${product.name}` : `Select product ${product.name}`}
                              checked={selectedProductIds.has(product.id)}
                              onChange={() => toggleProductSelection(product.id)}
                            />
                          </TableCell>
                          <TableCell className="text-xs font-medium text-muted-foreground tabular-nums">
                            {formatNumber(rowNumber, locale)}
                          </TableCell>
                          <TableCell className="max-w-[220px] whitespace-normal">
                            <div className="font-semibold text-foreground">{product.name}</div>
                            {product.description && (
                              <div className="line-clamp-1 text-xs text-muted-foreground">
                                {product.description}
                              </div>
                            )}
                          </TableCell>
                          <TableCell className="font-mono text-xs">
                            {product.sku ? (
                              <bdi dir="ltr">{product.sku}</bdi>
                            ) : (
                              <span className="text-muted-foreground">—</span>
                            )}
                          </TableCell>
                          <TableCell>{catLabel}</TableCell>
                          <TableCell className="font-medium">
                            {formatMoneyAmount(product.price, locale, product.currencyCode)}{' '}
                            <bdi dir="ltr">{product.currencyCode}</bdi>
                          </TableCell>
                          <TableCell>{formatNumber(product.onHand, locale)}</TableCell>
                          <TableCell>{formatNumber(product.reserved, locale)}</TableCell>
                          <TableCell
                            data-testid={`product-available-${product.id}`}
                            className="font-semibold"
                          >
                            {formatNumber(available, locale)}
                          </TableCell>
                          <TableCell>
                            <MerchantStatusBadge domain="product" state={product.status} />
                          </TableCell>
                          <TableCell>{renderProductActions(product)}</TableCell>
                        </TableRow>
                      );
                    })}
                  </TableBody>
                </Table>
              </div>
              ) : (
              <div className="space-y-3 px-4 sm:px-6">
                {productsPage.items.map((product, index) => {
                  const rowNumber = (productsPage.page - 1) * currentPageSize + index + 1;
                  const { availableStock: available, categoryLabel: catLabel } =
                    buildMerchantProductListItemViewModel(product, categoryNameById.get(product.categoryId), isAr);

                  return (
                    <div
                      key={product.id}
                      className="rounded-[var(--radius-card)] border border-border bg-well/40 p-4 space-y-3"
                    >
                      <div className="flex items-start justify-between gap-2">
                        <div className="flex min-w-0 items-start gap-2">
                          <input
                            type="checkbox"
                            className="mt-1"
                            aria-label={isAr ? `تحديد المنتج ${product.name}` : `Select product ${product.name}`}
                            checked={selectedProductIds.has(product.id)}
                            onChange={() => toggleProductSelection(product.id)}
                          />
                          <div className="min-w-0">
                          <div className="font-semibold text-foreground">
                            <span className="me-1.5 text-xs font-medium text-muted-foreground tabular-nums">
                              #{formatNumber(rowNumber, locale)}
                            </span>
                            {product.name}
                          </div>
                          <div className="flex flex-wrap items-center gap-2 text-xs text-muted-foreground">
                            <span>{catLabel}</span>
                            {product.sku && (
                              <span className="font-mono">
                                <bdi dir="ltr">{product.sku}</bdi>
                              </span>
                            )}
                          </div>
                        </div>
                        </div>
                        <MerchantStatusBadge domain="product" state={product.status} />
                      </div>

                      <div className="grid grid-cols-2 gap-2 rounded-[var(--radius-control)] bg-card p-2.5 text-center text-xs sm:grid-cols-4">
                        <div>
                          <div className="text-muted-foreground">{isAr ? 'السعر' : 'Price'}</div>
                          <div className="mt-0.5 font-semibold">
                            {formatMoneyAmount(product.price, locale, product.currencyCode)}{' '}
                            <bdi dir="ltr">{product.currencyCode}</bdi>
                          </div>
                        </div>
                        <div>
                          <div className="text-muted-foreground">{isAr ? 'الفعلي' : 'On Hand'}</div>
                          <div className="mt-0.5 font-semibold">
                            {formatNumber(product.onHand, locale)}
                          </div>
                        </div>
                        <div>
                          <div className="text-muted-foreground">
                            {isAr ? 'المحجوز' : 'Reserved'}
                          </div>
                          <div className="mt-0.5 font-semibold">
                            {formatNumber(product.reserved, locale)}
                          </div>
                        </div>
                        <div>
                          <div className="text-muted-foreground">
                            {isAr ? 'المتاح' : 'Available'}
                          </div>
                        <div
                          data-testid={`product-available-${product.id}`}
                          className="mt-0.5 font-bold text-foreground"
                        >
                          {formatNumber(available, locale)}
                        </div>
                        </div>
                      </div>

                      {renderProductActions(product)}
                    </div>
                  );
                })}
              </div>
              )}

              {/* Server Pagination Footer */}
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
        activeCurrencyCode={activeCurrencyCode}
        productModalMode={productModalMode}
        editingProduct={editingProduct}
        categories={categories}
        brands={brands}
        formCategoryId={formCategoryId}
        formName={formName}
        formDescription={formDescription}
        formSku={formSku}
        formPrice={formPrice}
        formBrandId={formBrandId}
        formCompareAtPrice={formCompareAtPrice}
        formWarranty={formWarranty}
        formIsFeatured={formIsFeatured}
        formSpecifications={formSpecifications}
        formInitialStock={formInitialStock}
        formSubmitting={formSubmitting}
        formApiError={formApiError}
        formValidationError={formValidationError}
        brandCreateOpen={brandCreateOpen}
        brandDraftName={brandDraftName}
        brandDraftSlug={brandDraftSlug}
        brandCreating={brandCreating}
        brandCreateError={brandCreateError}
        onCloseProductModal={closeProductModal}
        onSubmitProductForm={handleSubmitProductForm}
        onFormCategoryIdChange={setFormCategoryId}
        onFormNameChange={setFormName}
        onFormDescriptionChange={setFormDescription}
        onFormSkuChange={setFormSku}
        onFormPriceChange={setFormPrice}
        onFormBrandIdChange={setFormBrandId}
        onFormCompareAtPriceChange={setFormCompareAtPrice}
        onFormWarrantyChange={setFormWarranty}
        onFormIsFeaturedChange={setFormIsFeatured}
        onFormSpecificationsChange={setFormSpecifications}
        onFormInitialStockChange={setFormInitialStock}
        onOpenBrandCreate={() => {
          setBrandCreateOpen(true);
          setBrandCreateError(null);
        }}
        onBrandCreateOpenChange={setBrandCreateOpen}
        onBrandDraftNameChange={value => {
          setBrandDraftName(value);
          if (!brandDraftSlug) {
            setBrandDraftSlug(value.trim().toLowerCase().replace(/[^a-z0-9]+/g, '-').replace(/^-|-$/g, ''));
          }
        }}
        onBrandDraftSlugChange={setBrandDraftSlug}
        onSubmitCreateBrand={handleCreateBrand}
      />

      <MerchantProductInventoryAndArchiveDialogs
        isAr={isAr}
        locale={locale}
        inventoryTarget={inventoryTarget}
        inventoryOnHandInput={inventoryOnHandInput}
        inventorySubmitting={inventorySubmitting}
        inventoryApiError={inventoryApiError}
        inventoryValidationError={inventoryValidationError}
        archiveTarget={archiveTarget}
        archiveSubmitting={archiveSubmitting}
        onCloseInventory={() => setInventoryTarget(null)}
        onInventoryOnHandInputChange={val => {
          setInventoryOnHandInput(val);
          if (inventoryValidationError) setInventoryValidationError(null);
        }}
        onSubmitInventory={handleSubmitInventory}
        onCloseArchive={() => setArchiveTarget(null)}
        onConfirmArchive={() => void handleConfirmArchive()}
      />
      <ProductMediaDialog
        key={mediaTarget?.id ?? 'product-media-dialog'}
        slug={slug}
        product={mediaTarget}
        onClose={() => setMediaTarget(null)}
      />
      <MerchantProductVariantsDialog
        key={variantsTarget?.id ?? 'none'}
        slug={slug}
        product={variantsTarget}
        isAr={isAr}
        locale={locale}
        onClose={() => setVariantsTarget(null)}
        onSaved={updated => {
          setNotice(
            isAr
              ? `تم تحديث متغيرات المنتج «${updated.name}».`
              : `Updated variants for "${updated.name}".`
          );
          setReloadTick(t => t + 1);
        }}
        onConcurrencyConflict={err => {
          setConflictError(err);
          setReloadTick(t => t + 1);
        }}
      />
    </div>
  );
}
