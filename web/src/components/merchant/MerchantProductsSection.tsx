import { useCallback, useEffect, useState, type FormEvent } from 'react';
import { Boxes, Edit3, ImagePlus, Plus, RefreshCw } from 'lucide-react';
import { ApiError } from '@/api/client';
import {
  ProductStatus,
  type MerchantCategoryDto,
  type MerchantBrandDto,
  type MerchantPagedProductsDto,
  type MerchantProductDto,
  type ProductSpecificationInput,
  type PublicStoreIdentityDto,
} from '@/api/contracts';
import { merchantApi } from '@/api/endpoints';
import { ApiErrorBanner } from '@/components/shared/ApiErrorBanner';
import { Badge } from '@/components/ui/badge';
import { Button } from '@/components/ui/button';
import {
  Card,
  CardContent,
  CardDescription,
  CardHeader,
} from '@/components/ui/card';
import {
  Dialog,
  DialogContent,
  DialogDescription,
  DialogFooter,
  DialogHeader,
  DialogTitle,
} from '@/components/ui/dialog';
import { Input } from '@/components/ui/input';
import { Label } from '@/components/ui/label';
import { NumericInput } from '@/components/ui/numeric-input';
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
import { Textarea } from '@/components/ui/textarea';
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
  getProductStatusPresentation,
  isAbortError,
  isConcurrencyConflictError,
  toApiError,
} from './merchant-labels';
import { useCompactViewport } from './use-compact-viewport';
import { ProductMediaDialog } from './ProductMediaDialog';

const PRODUCTS_PAGE_SIZE = 20;

export function MerchantProductsSection({
  slug,
  store,
  onNavigate,
}: {
  slug: string;
  store?: PublicStoreIdentityDto | null;
  onNavigate: (to: string) => void;
}) {
  const { isAr, locale } = useAppPreferences();
  const isCompactViewport = useCompactViewport();

  const [productsPage, setProductsPage] = useState<MerchantPagedProductsDto | null>(null);
  const [categories, setCategories] = useState<MerchantCategoryDto[]>([]);
  const [brands, setBrands] = useState<MerchantBrandDto[]>([]);
  const [statusFilter, setStatusFilter] = useState<string>('all');
  const [page, setPage] = useState(1);

  const [settledKey, setSettledKey] = useState('');
  const [loadError, setLoadError] = useState<ApiError | null>(null);
  const [mutationError, setMutationError] = useState<ApiError | null>(null);
  const [conflictError, setConflictError] = useState<ApiError | null>(null);
  const [refreshFailedAfterConflict, setRefreshFailedAfterConflict] = useState(false);
  const [notice, setNotice] = useState<string | null>(null);
  const [reloadTick, setReloadTick] = useState(0);

  const queryKey = `${slug}:${statusFilter}:${page}:${reloadTick}`;
  const loadingProducts = settledKey !== queryKey;
  const activeLoadError = settledKey === queryKey ? loadError : null;

  const [busyProductIds, setBusyProductIds] = useState<Record<string, boolean>>({});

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

    merchantApi
      .getProducts(slug, parsedStatus, page, PRODUCTS_PAGE_SIZE, controller.signal)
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
  }, [slug, statusFilter, page, queryKey]);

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
    async (productId: string): Promise<boolean> => {
      try {
        if (statusFilter !== 'all') {
          const parsedStatus = Number(statusFilter) as ProductStatus;
          const freshPage = await merchantApi.getProducts(
            slug,
            parsedStatus,
            page,
            PRODUCTS_PAGE_SIZE
          );
          setProductsPage(freshPage);
        } else {
          const freshProduct = await merchantApi.getProductById(slug, productId);
          setProductsPage(prev =>
            prev
              ? {
                  ...prev,
                  items: prev.items.map(p => (p.id === productId ? freshProduct : p)),
                }
              : prev
          );
        }
        setRefreshFailedAfterConflict(false);
        return true;
      } catch {
        setRefreshFailedAfterConflict(true);
        return false;
      }
    },
    [slug, statusFilter, page]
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
    setFormSpecifications((product.specifications ?? []).map(spec => `${spec.groupName} | ${spec.name} | ${spec.value}`).join('\n'));
    setFormInitialStock(String(product.onHand));
    setFormValidationError(null);
    setFormApiError(null);
  };

  const handleCreateBrand = async (event: FormEvent) => {
    event.preventDefault();
    if (brandCreating) return;
    const name = brandDraftName.trim();
    const brandSlug = brandDraftSlug.trim().toLowerCase();
    if (!name || !brandSlug || !/^[a-z0-9]+(?:-[a-z0-9]+)*$/.test(brandSlug)) {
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

    const specifications: ProductSpecificationInput[] = [];
    for (const [index, line] of formSpecifications.split('\n').entries()) {
      if (!line.trim()) continue;
      const parts = line.split('|').map(part => part.trim());
      if (parts.length !== 3 || parts.some(part => !part)) {
        setFormValidationError(isAr
          ? `صيغة المواصفة في السطر ${index + 1} غير صحيحة. استخدم: المجموعة | الخاصية | القيمة.`
          : `Invalid specification on line ${index + 1}. Use: Group | Name | Value.`);
        return;
      }
      specifications.push({ groupName: parts[0], name: parts[1], value: parts[2], sortOrder: specifications.length });
    }
    if (specifications.length > 100) {
      setFormValidationError(isAr ? 'الحد الأقصى 100 مواصفة لكل منتج.' : 'A product can have at most 100 specifications.');
      return;
    }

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
        setPage(1);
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
        const targetId = editingProduct.id;
        setProductModalMode(null);
        setEditingProduct(null);
        setConflictError(apiErr);
        await refreshSingleOrPage(targetId);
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
      await refreshSingleOrPage(product.id);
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
        await refreshSingleOrPage(product.id);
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
      await refreshSingleOrPage(archiveTarget.id);
      setNotice(
        isAr
          ? `تمت أرشفة المنتج «${archiveTarget.name}».`
          : `Archived "${archiveTarget.name}".`
      );
      setArchiveTarget(null);
    } catch (err) {
      const apiErr = toApiError(err, 'Failed to archive product');
      const targetId = archiveTarget.id;
      setArchiveTarget(null);
      if (isConcurrencyConflictError(apiErr)) {
        setConflictError(apiErr);
        await refreshSingleOrPage(targetId);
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
      await refreshSingleOrPage(inventoryTarget.id);
      setNotice(
        isAr
          ? `تم تحديث مخزون «${inventoryTarget.name}» إلى ${formatNumber(nextOnHand, locale)}.`
          : `Updated on-hand stock for "${inventoryTarget.name}" to ${formatNumber(nextOnHand, locale)}.`
      );
      setInventoryTarget(null);
    } catch (err) {
      const apiErr = toApiError(err, 'Failed to update inventory');
      if (isConcurrencyConflictError(apiErr)) {
        const targetId = inventoryTarget.id;
        setInventoryTarget(null);
        setConflictError(apiErr);
        await refreshSingleOrPage(targetId);
      } else if (apiErr.code === 'inventory_reservation_conflict') {
        setInventoryApiError(apiErr);
        await refreshSingleOrPage(inventoryTarget.id);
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

  const renderProductActions = (product: MerchantProductDto) => {
    const isBusy = Boolean(busyProductIds[product.id]);

    return (
      <div className="flex flex-wrap items-center gap-1.5">
        <Button
          size="sm"
          variant="outline"
          disabled={isBusy}
          onClick={() => openEditModal(product)}
        >
          <Edit3 className="size-3.5" aria-hidden="true" />
          <span>{isAr ? 'تعديل' : 'Edit'}</span>
        </Button>

        <Button
          size="sm"
          variant="secondary"
          disabled={isBusy}
          onClick={() => openInventoryModal(product)}
        >
          <Boxes className="size-3.5" aria-hidden="true" />
          <span>{isAr ? 'تحديث المخزون' : 'Inventory'}</span>
        </Button>

        <Button
          size="sm"
          variant="outline"
          disabled={isBusy}
          onClick={() => setMediaTarget(product)}
        >
          <ImagePlus className="size-3.5" aria-hidden="true" />
          <span>{isAr ? 'الصور' : 'Media'}</span>
        </Button>

        {product.status === ProductStatus.Draft && (
          <Button
            size="sm"
            disabled={isBusy}
            onClick={() => void handleTransitionStatus(product, 'publish')}
          >
            {isAr ? 'نشر' : 'Publish'}
          </Button>
        )}

        {(product.status === ProductStatus.Published ||
          product.status === ProductStatus.Archived) && (
          <Button
            size="sm"
            variant="outline"
            disabled={isBusy}
            onClick={() => void handleTransitionStatus(product, 'draft')}
          >
            {isAr ? 'تحويل لمسودة' : 'Move to Draft'}
          </Button>
        )}

        {product.status !== ProductStatus.Archived && (
          <Button
            size="sm"
            variant="ghost"
            className="text-destructive hover:bg-destructive/10 hover:text-destructive"
            disabled={isBusy}
            onClick={() => setArchiveTarget(product)}
          >
            {isAr ? 'أرشفة' : 'Archive'}
          </Button>
        )}
      </div>
    );
  };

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

      <Card>
        <CardHeader className="flex flex-col gap-3 sm:flex-row sm:items-center sm:justify-between">
          <div>
            <h1 className="text-xl font-bold tracking-tight text-foreground">
              {isAr ? 'المنتجات والمخزون' : 'Products & Inventory'}
            </h1>
            <CardDescription>
              {isAr
                ? 'إدارة كتالوج المتجر، حالات النشر، وتحديث المخزون الفعلي بحماية نسخة التزامن (If-Match).'
                : 'Manage your product catalog, publication states, and on-hand stock with optimistic concurrency (If-Match).'}
            </CardDescription>
          </div>

          <div className="flex flex-wrap items-center gap-2">
            <Select
              dir={isAr ? 'rtl' : 'ltr'}
              value={statusFilter}
              onValueChange={val => {
                setStatusFilter(val);
                setPage(1);
              }}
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

            <Button size="sm" effect="specular" onClick={openCreateModal}>
              <Plus className="size-3.5" aria-hidden="true" />
              <span>{isAr ? 'منتج جديد' : 'New Product'}</span>
            </Button>
          </div>
        </CardHeader>

        <CardContent className="space-y-4">
          {activeLoadError && !productsPage ? (
            <SectionErrorState
              error={activeLoadError}
              slug={slug}
              onRetry={reloadAll}
              onNavigate={onNavigate}
            />
          ) : loadingProducts && !productsPage ? (
            <div role="status" aria-live="polite" className="space-y-3">
              <span className="sr-only">
                {isAr ? 'جارٍ تحميل المنتجات...' : 'Loading products...'}
              </span>
              <Skeleton className="h-12 w-full" />
              <Skeleton className="h-14 w-full" />
              <Skeleton className="h-14 w-full" />
            </div>
          ) : !productsPage || productsPage.items.length === 0 ? (
            <div className="space-y-3 rounded-[var(--radius-control)] border border-dashed border-border bg-well/45 px-4 py-10 text-center">
              {statusFilter !== 'all' ? (
                <>
                  <p className="text-base font-semibold text-foreground">
                    {isAr
                      ? 'لا توجد منتجات تطابق حالة التصفية المحددة.'
                      : 'No products match the selected status filter.'}
                  </p>
                  <Button
                    size="sm"
                    variant="outline"
                    onClick={() => {
                      setStatusFilter('all');
                      setPage(1);
                    }}
                  >
                    {isAr ? 'إعادة ضبط التصفية' : 'Reset Filter'}
                  </Button>
                </>
              ) : (
                <>
                  <p className="text-base font-semibold text-foreground">
                    {isAr ? 'لا توجد منتجات في الكتالوج بعد.' : 'No products in your catalog yet.'}
                  </p>
                  <p className="text-sm text-muted-foreground">
                    {categories.length === 0
                      ? isAr
                        ? 'ابدأ بإنشاء تصنيف أولاً قبل إضافة أول منتج.'
                        : 'Create a category first before adding your first product.'
                      : isAr
                        ? 'أضف منتجك الأول وحدد السعر والكمية الابتدائية.'
                        : 'Create your first product with price and initial stock.'}
                  </p>
                  <div className="flex flex-wrap justify-center gap-2">
                    {categories.length === 0 ? (
                      <Button
                        size="sm"
                        onClick={() =>
                          onNavigate(`/s/${encodeURIComponent(slug)}/merchant/categories`)
                        }
                      >
                        {isAr ? 'الانتقال إلى التصنيفات' : 'Go to Categories'}
                      </Button>
                    ) : (
                      <Button size="sm" onClick={openCreateModal}>
                        {isAr ? 'منتج جديد' : 'New Product'}
                      </Button>
                    )}
                  </div>
                </>
              )}
            </div>
          ) : (
            <>
              {activeLoadError && <ApiErrorBanner error={activeLoadError} />}

              {!isCompactViewport ? (
                <div>
                  <Table>
                  <TableCaption className="sr-only">
                    {isAr ? 'جدول المنتجات والمخزون' : 'Products and inventory table'}
                  </TableCaption>
                  <TableHeader>
                    <TableRow>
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
                    {productsPage.items.map(product => {
                      const st = getProductStatusPresentation(product.status, isAr);
                      const available = Math.max(0, product.onHand - product.reserved);
                      const catLabel =
                        categoryNameById.get(product.categoryId) ??
                        (isAr ? 'غير مصنف' : 'Uncategorized');

                      return (
                        <TableRow key={product.id}>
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
                            <Badge variant={st.variant}>{st.label}</Badge>
                          </TableCell>
                          <TableCell>{renderProductActions(product)}</TableCell>
                        </TableRow>
                      );
                    })}
                  </TableBody>
                </Table>
              </div>
              ) : (
              <div className="space-y-3">
                {productsPage.items.map(product => {
                  const st = getProductStatusPresentation(product.status, isAr);
                  const available = Math.max(0, product.onHand - product.reserved);
                  const catLabel =
                    categoryNameById.get(product.categoryId) ??
                    (isAr ? 'غير مصنف' : 'Uncategorized');

                  return (
                    <div
                      key={product.id}
                      className="rounded-[var(--radius-card)] border border-border bg-well/40 p-4 space-y-3"
                    >
                      <div className="flex items-start justify-between gap-2">
                        <div className="min-w-0">
                          <div className="font-semibold text-foreground">{product.name}</div>
                          <div className="flex flex-wrap items-center gap-2 text-xs text-muted-foreground">
                            <span>{catLabel}</span>
                            {product.sku && (
                              <span className="font-mono">
                                <bdi dir="ltr">{product.sku}</bdi>
                              </span>
                            )}
                          </div>
                        </div>
                        <Badge variant={st.variant}>{st.label}</Badge>
                      </div>

                      <div className="grid grid-cols-4 gap-2 rounded-[var(--radius-control)] bg-card p-2.5 text-center text-xs">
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
              <div className="flex flex-wrap items-center justify-between gap-3 border-t border-border pt-3">
                <span className="text-xs text-muted-foreground">
                  {isAr ? 'إجمالي المنتجات:' : 'Total products:'}{' '}
                  <span className="font-semibold text-foreground">
                    {formatNumber(productsPage.totalCount, locale)}
                  </span>
                  {totalPages > 1 && (
                    <>
                      {' • '}
                      {isAr ? 'صفحة' : 'Page'}{' '}
                      <span className="font-semibold text-foreground">
                        {formatNumber(productsPage.page, locale)}
                      </span>{' '}
                      {isAr ? 'من' : 'of'}{' '}
                      <span className="font-semibold text-foreground">
                        {formatNumber(totalPages, locale)}
                      </span>
                    </>
                  )}
                </span>

                {totalPages > 1 && (
                  <div className="flex items-center gap-2">
                    <Button
                      size="sm"
                      variant="outline"
                      disabled={page <= 1 || loadingProducts}
                      onClick={() => setPage(p => Math.max(1, p - 1))}
                    >
                      {isAr ? 'السابق' : 'Previous'}
                    </Button>
                    <Button
                      size="sm"
                      variant="outline"
                      disabled={page >= totalPages || loadingProducts}
                      onClick={() => setPage(p => p + 1)}
                    >
                      {isAr ? 'التالي' : 'Next'}
                    </Button>
                  </div>
                )}
              </div>
            </>
          )}
        </CardContent>
      </Card>

      {/* Create / Edit Product Dialog */}
      <Dialog
        open={Boolean(productModalMode)}
        onOpenChange={open => {
          if (!open) closeProductModal();
        }}
      >
        <DialogContent>
          <DialogHeader>
            <DialogTitle>
              {productModalMode === 'edit'
                ? isAr
                  ? 'تعديل بيانات المنتج'
                  : 'Edit Product'
                : isAr
                  ? 'إنشاء منتج جديد'
                  : 'Create Product'}
            </DialogTitle>
            <DialogDescription>
              {productModalMode === 'edit' && editingProduct ? (
                <>
                  {isAr
                    ? 'يتم حفظ تفاصيل المنتج مع الإبقاء على حالة النشر الحالية ('
                    : 'Updates product details while preserving current publication status ('}
                  {getProductStatusPresentation(editingProduct.status, isAr).label}
                  ).
                </>
              ) : isAr ? (
                'يُنشأ المنتج الجديد كمسودة ويمكنك نشره فور المراجعة.'
              ) : (
                'New products start as Draft and can be published immediately when ready.'
              )}
            </DialogDescription>
          </DialogHeader>

          <form onSubmit={handleSubmitProductForm} className="space-y-3.5" noValidate>
            {formApiError && <ApiErrorBanner error={formApiError} />}

            <div className="space-y-1.5">
              <Label htmlFor="mProdCategory">{isAr ? 'التصنيف' : 'Category'}</Label>
              <Select
                dir={isAr ? 'rtl' : 'ltr'}
                value={formCategoryId}
                onValueChange={setFormCategoryId}
                disabled={formSubmitting}
              >
                <SelectTrigger id="mProdCategory" className="w-full">
                  <SelectValue
                    placeholder={isAr ? 'اختر التصنيف' : 'Select category'}
                  />
                </SelectTrigger>
                <SelectContent>
                  {categories.map(c => (
                    <SelectItem key={c.id} value={c.id}>
                      {c.name}
                    </SelectItem>
                  ))}
                </SelectContent>
              </Select>
            </div>

            <div className="space-y-1.5">
              <Label htmlFor="mProdName">
                {isAr ? 'اسم المنتج' : 'Product Name'}
              </Label>
              <Input
                id="mProdName"
                value={formName}
                onChange={e => setFormName(e.target.value)}
                maxLength={200}
                disabled={formSubmitting}
                required
              />
            </div>

            <div className="space-y-1.5">
              <Label htmlFor="mProdDesc">
                {isAr ? 'الوصف (اختياري)' : 'Description (Optional)'}
              </Label>
              <Textarea
                id="mProdDesc"
                value={formDescription}
                onChange={e => setFormDescription(e.target.value)}
                maxLength={2000}
                disabled={formSubmitting}
              />
            </div>

            <div className="grid grid-cols-1 gap-3 sm:grid-cols-2">
              <div className="space-y-1.5">
                <Label htmlFor="mProdSku">
                  {isAr ? 'رمز SKU (اختياري)' : 'SKU (Optional)'}
                </Label>
                <Input
                  id="mProdSku"
                  dir="ltr"
                  value={formSku}
                  onChange={e => setFormSku(e.target.value)}
                  maxLength={64}
                  disabled={formSubmitting}
                  placeholder="SKU-001"
                />
              </div>

              <div className="space-y-1.5">
                <Label htmlFor="mProdPrice">
                  {isAr ? 'السعر' : 'Price'}
                  {activeCurrencyCode ? ` (${activeCurrencyCode})` : ''}
                </Label>
                <NumericInput
                  id="mProdPrice"
                  value={formPrice}
                  onValueChange={setFormPrice}
                  disabled={formSubmitting}
                  placeholder="0.00"
                />
              </div>
            </div>

            <div className="grid grid-cols-1 gap-3 sm:grid-cols-2">
              <div className="space-y-1.5">
                <Label htmlFor="mProdBrand">{isAr ? 'العلامة التجارية' : 'Brand'}</Label>
                <Select dir={isAr ? 'rtl' : 'ltr'} value={formBrandId || 'none'} onValueChange={value => setFormBrandId(value === 'none' ? '' : value)} disabled={formSubmitting}>
                  <SelectTrigger id="mProdBrand" className="w-full"><SelectValue placeholder={isAr ? 'اختر العلامة' : 'Select brand'} /></SelectTrigger>
                  <SelectContent>
                    <SelectItem value="none">{isAr ? 'بدون علامة' : 'No brand'}</SelectItem>
                    {brands.filter(brand => brand.isActive || brand.id === formBrandId).map(brand => <SelectItem key={brand.id} value={brand.id} disabled={!brand.isActive}>{brand.name}{!brand.isActive ? (isAr ? ' (معطّلة — مرتبطة حاليًا)' : ' (inactive — currently assigned)') : ''}</SelectItem>)}
                  </SelectContent>
                </Select>
                <button type="button" className="text-xs font-semibold text-primary hover:underline" onClick={() => { setBrandCreateOpen(true); setBrandCreateError(null); }} disabled={formSubmitting}>{isAr ? '+ إضافة علامة تجارية' : '+ Add a brand'}</button>
              </div>
              <div className="space-y-1.5">
                <Label htmlFor="mProdCompareAt">{isAr ? 'السعر قبل الخصم' : 'Regular / Compare-at Price'}</Label>
                <NumericInput id="mProdCompareAt" value={formCompareAtPrice} onValueChange={setFormCompareAtPrice} disabled={formSubmitting} placeholder="0.00" />
              </div>
            </div>

            <div className="space-y-1.5">
              <Label htmlFor="mProdWarranty">{isAr ? 'الضمان' : 'Warranty'}</Label>
              <Input id="mProdWarranty" value={formWarranty} onChange={event => setFormWarranty(event.target.value)} maxLength={200} disabled={formSubmitting} placeholder={isAr ? 'مثال: ضمان سنة' : 'e.g. 1 year warranty'} />
            </div>

            <label className="flex items-center gap-2 text-sm font-medium">
              <input type="checkbox" checked={formIsFeatured} onChange={event => setFormIsFeatured(event.target.checked)} disabled={formSubmitting} className="size-4 accent-primary" />
              {isAr ? 'منتج مميز للصفحة الرئيسية' : 'Feature this product on the storefront'}
            </label>

            <div className="space-y-1.5">
              <Label htmlFor="mProdSpecs">{isAr ? 'المواصفات (كل سطر: المجموعة | الخاصية | القيمة)' : 'Specifications (one per line: Group | Name | Value)'}</Label>
              <Textarea id="mProdSpecs" value={formSpecifications} onChange={event => setFormSpecifications(event.target.value)} disabled={formSubmitting} rows={5} placeholder={'Processor | Model | Intel Core i7\nMemory | Capacity | 32 GB\nGraphics | Model | RTX 4070'} />
              <p className="text-xs text-muted-foreground">{isAr ? 'مثال: Processor | Model | Intel Core i7' : 'Example: Processor | Model | Intel Core i7'}</p>
            </div>

            {productModalMode === 'create' && (
              <div className="space-y-1.5">
                <Label htmlFor="mProdInitialStock">
                  {isAr ? 'الكمية الابتدائية في المخزون' : 'Initial On-Hand Quantity'}
                </Label>
                <NumericInput
                  id="mProdInitialStock"
                  allowDecimal={false}
                  value={formInitialStock}
                  onValueChange={setFormInitialStock}
                  disabled={formSubmitting}
                />
              </div>
            )}

            {formValidationError && (
              <p role="alert" className="text-xs font-medium text-destructive">
                {formValidationError}
              </p>
            )}

            <DialogFooter>
              <Button
                type="button"
                variant="outline"
                disabled={formSubmitting}
                onClick={closeProductModal}
              >
                {isAr ? 'إلغاء' : 'Cancel'}
              </Button>
              <Button type="submit" disabled={formSubmitting}>
                {formSubmitting
                  ? isAr
                    ? 'جارٍ الحفظ...'
                    : 'Saving...'
                  : productModalMode === 'edit'
                    ? isAr
                      ? 'حفظ التعديلات'
                      : 'Save Changes'
                    : isAr
                      ? 'إنشاء المنتج'
                      : 'Create Product'}
              </Button>
            </DialogFooter>
          </form>
        </DialogContent>
      </Dialog>

      <Dialog open={brandCreateOpen} onOpenChange={open => { if (!brandCreating) setBrandCreateOpen(open); }}>
        <DialogContent>
          <DialogHeader>
            <DialogTitle>{isAr ? 'إضافة علامة تجارية' : 'Add brand'}</DialogTitle>
            <DialogDescription>{isAr ? 'سيتم إنشاء العلامة ضمن المتجر الحالي فقط.' : 'The brand is created within the current store only.'}</DialogDescription>
          </DialogHeader>
          <form onSubmit={handleCreateBrand} className="space-y-3.5">
            {brandCreateError && <ApiErrorBanner error={brandCreateError} />}
            <div className="space-y-1.5">
              <Label htmlFor="mBrandName">{isAr ? 'اسم العلامة' : 'Brand name'}</Label>
              <Input id="mBrandName" value={brandDraftName} onChange={event => { const value = event.target.value; setBrandDraftName(value); if (!brandDraftSlug) setBrandDraftSlug(value.trim().toLowerCase().replace(/[^a-z0-9]+/g, '-').replace(/^-|-$/g, '')); }} maxLength={120} required disabled={brandCreating} />
            </div>
            <div className="space-y-1.5">
              <Label htmlFor="mBrandSlug">Slug</Label>
              <Input id="mBrandSlug" dir="ltr" value={brandDraftSlug} onChange={event => setBrandDraftSlug(event.target.value)} maxLength={120} required disabled={brandCreating} />
            </div>
            <DialogFooter>
              <Button type="button" variant="outline" disabled={brandCreating} onClick={() => setBrandCreateOpen(false)}>{isAr ? 'إلغاء' : 'Cancel'}</Button>
              <Button type="submit" disabled={brandCreating}>{brandCreating ? (isAr ? 'جارٍ الإنشاء...' : 'Creating...') : (isAr ? 'إنشاء العلامة' : 'Create brand')}</Button>
            </DialogFooter>
          </form>
        </DialogContent>
      </Dialog>

      {/* Focused Inventory Update Dialog (Optimistic Concurrency via InventoryVersion) */}
      <Dialog
        open={Boolean(inventoryTarget)}
        onOpenChange={open => {
          if (!open && !inventorySubmitting) setInventoryTarget(null);
        }}
      >
        <DialogContent>
          <DialogHeader>
            <DialogTitle>
              {isAr ? 'تحديث المخزون الفعلي' : 'Update On-Hand Inventory'}
            </DialogTitle>
            <DialogDescription>
              {inventoryTarget && (
                <>
                  {inventoryTarget.name}
                  {inventoryTarget.sku ? (
                    <>
                      {' • '}
                      <bdi dir="ltr" className="font-mono">
                        {inventoryTarget.sku}
                      </bdi>
                    </>
                  ) : null}
                </>
              )}
            </DialogDescription>
          </DialogHeader>

          {inventoryTarget && (
            <form onSubmit={handleSubmitInventory} className="space-y-4" noValidate>
              {inventoryApiError && <ApiErrorBanner error={inventoryApiError} />}

              <div className="grid grid-cols-3 gap-2 rounded-[var(--radius-control)] bg-well p-3 text-center text-xs">
                <div>
                  <div className="text-muted-foreground">
                    {isAr ? 'الفعلي الحالي' : 'Current On Hand'}
                  </div>
                  <div className="mt-1 text-base font-bold text-foreground">
                    {formatNumber(inventoryTarget.onHand, locale)}
                  </div>
                </div>
                <div>
                  <div className="text-muted-foreground">
                    {isAr ? 'المحجوز للطلبات' : 'Reserved'}
                  </div>
                  <div className="mt-1 text-base font-bold text-foreground">
                    {formatNumber(inventoryTarget.reserved, locale)}
                  </div>
                </div>
                <div>
                  <div className="text-muted-foreground">
                    {isAr ? 'المتاح للبيع' : 'Available'}
                  </div>
                  <div className="mt-1 text-base font-bold text-ok-ink">
                    {formatNumber(
                      Math.max(0, inventoryTarget.onHand - inventoryTarget.reserved),
                      locale
                    )}
                  </div>
                </div>
              </div>

              <div className="space-y-1.5">
                <Label htmlFor="mInvOnHand">
                  {isAr ? 'الكمية الفعلية الجديدة' : 'New On-Hand Quantity'}
                </Label>
                <NumericInput
                  id="mInvOnHand"
                  allowDecimal={false}
                  value={inventoryOnHandInput}
                  onValueChange={val => {
                    setInventoryOnHandInput(val);
                    if (inventoryValidationError) setInventoryValidationError(null);
                  }}
                  disabled={inventorySubmitting}
                  aria-invalid={Boolean(inventoryValidationError)}
                  aria-describedby={inventoryValidationError ? 'mInvOnHandError' : undefined}
                />
                <p className="text-xs text-muted-foreground">
                  {isAr
                    ? `الحد الأدنى المسموح به حالياً: ${formatNumber(inventoryTarget.reserved, locale)} (بسبب الحجوزات النشطة).`
                    : `Minimum permitted quantity: ${formatNumber(inventoryTarget.reserved, locale)} (active reservations).`}
                </p>
                {inventoryValidationError && (
                  <p
                    id="mInvOnHandError"
                    role="alert"
                    className="text-xs font-medium text-destructive"
                  >
                    {inventoryValidationError}
                  </p>
                )}
              </div>

              <DialogFooter>
                <Button
                  type="button"
                  variant="outline"
                  disabled={inventorySubmitting}
                  onClick={() => setInventoryTarget(null)}
                >
                  {isAr ? 'إلغاء' : 'Cancel'}
                </Button>
                <Button type="submit" disabled={inventorySubmitting}>
                  {inventorySubmitting
                    ? isAr
                      ? 'جارٍ التحديث...'
                      : 'Updating...'
                    : isAr
                      ? 'حفظ المخزون'
                      : 'Update Inventory'}
                </Button>
              </DialogFooter>
            </form>
          )}
        </DialogContent>
      </Dialog>

      {/* Archive Product Confirmation Dialog */}
      <Dialog
        open={Boolean(archiveTarget)}
        onOpenChange={open => {
          if (!open && !archiveSubmitting) setArchiveTarget(null);
        }}
      >
        <DialogContent>
          <DialogHeader>
            <DialogTitle>
              {isAr ? 'تأكيد أرشفة المنتج' : 'Confirm Product Archival'}
            </DialogTitle>
            <DialogDescription>
              {archiveTarget &&
                (isAr
                  ? `سيتم إخفاء المنتج «${archiveTarget.name}» من واجهة المتجر العامة وتعطيل إتمام شرائه في سلال التسوق الحالية.`
                  : `Archiving "${archiveTarget.name}" removes it from the public storefront and marks existing cart items unavailable for checkout.`)}
            </DialogDescription>
          </DialogHeader>
          <DialogFooter>
            <Button
              type="button"
              variant="outline"
              disabled={archiveSubmitting}
              onClick={() => setArchiveTarget(null)}
            >
              {isAr ? 'إلغاء' : 'Cancel'}
            </Button>
            <Button
              type="button"
              variant="destructive"
              disabled={archiveSubmitting}
              onClick={() => void handleConfirmArchive()}
            >
              {archiveSubmitting
                ? isAr
                  ? 'جارٍ الأرشفة...'
                  : 'Archiving...'
                : isAr
                  ? 'تأكيد الأرشفة'
                  : 'Confirm Archive'}
            </Button>
          </DialogFooter>
        </DialogContent>
      </Dialog>
      <ProductMediaDialog
        slug={slug}
        product={mediaTarget}
        onClose={() => setMediaTarget(null)}
      />
    </div>
  );
}
