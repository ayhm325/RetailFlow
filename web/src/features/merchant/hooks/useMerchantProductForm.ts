import { useState, type Dispatch, type FormEvent, type SetStateAction } from 'react';
import { ApiError } from '@/api/client';
import {
  ProductStatus,
  type MerchantBrandDto,
  type MerchantCategoryDto,
  type MerchantPagedProductsDto,
  type MerchantProductDto,
} from '@/api/contracts';
import { merchantApi } from '@/api/endpoints';
import { formatNumber, getCurrencyMinorUnit, hasValidCurrencyPrecision } from '@/lib/format';
import { isConcurrencyConflictError, toApiError } from '../components/merchant-labels';
import {
  formatProductSpecifications,
  isValidBrandSlug,
  parseProductSpecifications,
} from '../components/products/merchant-product-form.utils';

export function useMerchantProductForm({
  slug,
  isAr,
  locale,
  storeCurrencyCode,
  firstProductCurrencyCode,
  categories,
  brands,
  setBrands,
  setProductsPage,
  onCreated,
  onNotice,
  onConflict,
  onRefreshPage,
}: {
  slug: string;
  isAr: boolean;
  locale: string;
  storeCurrencyCode: string | null | undefined;
  firstProductCurrencyCode: string | null | undefined;
  categories: MerchantCategoryDto[];
  brands: MerchantBrandDto[];
  setBrands: Dispatch<SetStateAction<MerchantBrandDto[]>>;
  setProductsPage: Dispatch<SetStateAction<MerchantPagedProductsDto | null>>;
  onCreated: () => void;
  onNotice: (message: string | null) => void;
  onConflict: (error: ApiError) => void;
  onRefreshPage: () => Promise<boolean>;
}) {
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

  const activeCurrencyCode =
    storeCurrencyCode ??
    editingProduct?.currencyCode ??
    firstProductCurrencyCode ??
    null;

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

  const closeProductModal = () => {
    if (formSubmitting) return;
    setProductModalMode(null);
    setEditingProduct(null);
  };

  const handleCreateBrand = async (event: FormEvent) => {
    event.preventDefault();
    if (brandCreating) return;
    const name = brandDraftName.trim();
    const brandSlug = brandDraftSlug.trim().toLowerCase();
    if (!name || !brandSlug || !isValidBrandSlug(brandSlug)) {
      setBrandCreateError(
        new ApiError(400, {
          title: isAr
            ? 'أدخل اسم العلامة ومعرّفًا إنجليزيًا صالحًا.'
            : 'Enter a brand name and a valid lowercase URL slug.',
        })
      );
      return;
    }
    setBrandCreating(true);
    setBrandCreateError(null);
    try {
      const created = await merchantApi.createBrand(slug, {
        name,
        slug: brandSlug,
        isActive: true,
        sortOrder: brands.length,
      });
      setBrands(current =>
        [...current, created].sort((a, b) => a.sortOrder - b.sortOrder || a.name.localeCompare(b.name))
      );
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
      setFormValidationError(isAr ? 'لا يمكن أن يكون السعر سالباً.' : 'Price cannot be negative.');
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
        setFormValidationError(
          isAr ? 'السعر السابق يجب أن يكون أكبر من سعر البيع.' : 'Compare-at price must exceed the selling price.'
        );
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
            : `Invalid specification on line ${formatNumber(parsedSpecifications.line, locale)}. Use: Group | Name | Value.`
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
    onNotice(null);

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
        onNotice(
          isAr
            ? `تم إنشاء المنتج «${created.name}» كمسودة.`
            : `Product "${created.name}" created as Draft.`
        );
        setProductModalMode(null);
        onCreated();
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
        onNotice(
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
        onConflict(apiErr);
        await onRefreshPage();
      } else {
        setFormApiError(apiErr);
      }
    } finally {
      setFormSubmitting(false);
    }
  };

  return {
    activeCurrencyCode,
    productModalMode,
    editingProduct,
    formCategoryId,
    setFormCategoryId,
    formName,
    setFormName,
    formDescription,
    setFormDescription,
    formSku,
    setFormSku,
    formPrice,
    setFormPrice,
    formCompareAtPrice,
    setFormCompareAtPrice,
    formBrandId,
    setFormBrandId,
    formWarranty,
    setFormWarranty,
    formIsFeatured,
    setFormIsFeatured,
    formSpecifications,
    setFormSpecifications,
    formInitialStock,
    setFormInitialStock,
    formValidationError,
    formApiError,
    formSubmitting,
    brandCreateOpen,
    setBrandCreateOpen,
    brandDraftName,
    setBrandDraftName,
    brandDraftSlug,
    setBrandDraftSlug,
    brandCreateError,
    setBrandCreateError,
    brandCreating,
    openCreateModal,
    openEditModal,
    closeProductModal,
    handleCreateBrand,
    handleSubmitProductForm,
  };
}
