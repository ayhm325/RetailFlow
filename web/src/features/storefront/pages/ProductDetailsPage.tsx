import { useEffect, useMemo, useRef, useState } from 'react';
import {
  ArrowLeft,
  ArrowRight,
  BadgeCheck,
  Banknote,
  CheckCircle2,
  GitCompareArrows,
  Headphones,
  Heart,
  Minus,
  Plus,
  PackageCheck,
  RotateCcw,
  ShoppingBag,
  Star,
  Truck,
  XCircle,
} from 'lucide-react';
import { useCompactViewport } from '@/lib/use-compact-viewport';
import { useDocumentMeta } from '@/lib/document-meta';
import type { ApiError } from '@/api/client';
import type {
  AuthenticatedUserDto,
  CatalogProductDetailsDto,
  CatalogProductSummaryDto,
  PublicStoreIdentityDto,
} from '@/api/contracts';
import { customerApi, storePublicApi } from '@/api/endpoints';
import { ApiErrorBanner } from '@/components/shared/ApiErrorBanner';
import { ProductImage } from '@/components/shared/ProductImage';
import { StoreBreadcrumbs } from '@/components/shared/StoreBreadcrumbs';
import { StoreProductCard } from '@/features/storefront/components/StoreProductCard';
import { Alert, AlertDescription } from '@/components/ui/alert';
import { Badge } from '@/components/ui/badge';
import { Button } from '@/components/ui/button';
import { Card, CardContent } from '@/components/ui/card';
import { Skeleton } from '@/components/ui/skeleton';
import { useAppPreferences } from '@/lib/app-preferences';
import { formatMoneyAmount, formatNumber } from '@/lib/format';
import { useRecentProducts, useSavedProducts } from '@/features/storefront/state/saved-products';
import { useCompareProducts } from '@/features/storefront/state/compare-products';
import { addGuestCartItem } from '@/features/cart';
import { completeCartAddOperation, getCartAddOperationId, releaseRejectedCartAddOperation } from '@/features/cart/state/cart-add-operation';
import { notifyCartUpdated } from '@/state/store-events';

interface ProductDetailsPageProps {
  slug: string;
  productId: string;
  store: PublicStoreIdentityDto | null;
  user: AuthenticatedUserDto | null;
  onNavigate: (to: string) => void;
}

function toProductSummary(detail: CatalogProductDetailsDto): CatalogProductSummaryDto {
  const firstImage = [...detail.images].sort((a, b) => a.sortOrder - b.sortOrder)[0];
  return {
    id: detail.id,
    categoryId: detail.categoryId,
    categoryName: detail.categoryName,
    categorySlug: detail.categorySlug,
    name: detail.name,
    price: detail.price,
    currencyCode: detail.currencyCode,
    primaryImageUrl: firstImage?.imageUrl ?? null,
    isAvailable: detail.isAvailable,
    hasVariants: detail.hasVariants,
    brandName: detail.brandName,
    brandSlug: detail.brandSlug,
    regularPrice: detail.regularPrice,
    discountPercent: detail.discountPercent,
    rating: detail.rating,
    reviewCount: detail.reviewCount,
    specifications: Object.fromEntries((detail.specificationGroups ?? []).flatMap(group => group.items.map(item => [item.label, item.value]))),
  };
}

export function ProductDetailsPage({
  slug,
  productId,
  store,
  user,
  onNavigate,
}: ProductDetailsPageProps) {
  const { isAr, locale } = useAppPreferences();
  const saved = useSavedProducts(slug, user);
  const compared = useCompareProducts(slug);
  const { add: addRecentProduct } = useRecentProducts(slug);
  const [detail, setDetail] = useState<CatalogProductDetailsDto | null>(null);
  const [galleryIndex, setGalleryIndex] = useState(0);
  const [quantity, setQuantity] = useState(1);
  const [loading, setLoading] = useState(true);
  const [addingProductId, setAddingProductId] = useState<string | null>(null);
  const inFlightAddRef = useRef(new Set<string>());
  const [recentlyAddedProductId, setRecentlyAddedProductId] = useState<string | null>(null);
  const [relatedProductsState, setRelatedProductsState] = useState<{ productId: string; items: CatalogProductSummaryDto[] } | null>(null);
  const [brandProductsState, setBrandProductsState] = useState<{ productId: string; items: CatalogProductSummaryDto[] } | null>(null);
  const [activeInfoTab, setActiveInfoTab] = useState<'description' | 'specifications'>('description');
  const [error, setError] = useState<ApiError | null>(null);
  const [feedback, setFeedback] = useState<string | null>(null);
  const [reloadTick, setReloadTick] = useState(0);
  const [selectedOptions, setSelectedOptions] = useState<Record<string, string>>({});

  const hasVariants = Boolean(detail?.hasVariants && detail.options && detail.options.length > 0 && detail.variants);

  const selectedVariant = useMemo(() => {
    if (!hasVariants || !detail?.options || !detail.variants) return null;
    if (detail.options.some(opt => !selectedOptions[opt.name])) return null;
    return (
      detail.variants.find(v =>
        detail.options!.every(opt =>
          v.optionValues.some(
            ov =>
              ov.optionName.toLowerCase() === opt.name.toLowerCase() &&
              ov.value.toLowerCase() === (selectedOptions[opt.name] ?? '').toLowerCase()
          )
        )
      ) ?? null
    );
  }, [hasVariants, detail, selectedOptions]);

  const maxSelectableQuantity = hasVariants
    ? Math.min(99, selectedVariant?.availableQuantity ?? 0)
    : 99;
  const selectedQuantity = hasVariants && selectedVariant && maxSelectableQuantity > 0
    ? Math.min(quantity, maxSelectableQuantity)
    : quantity;

  const effectivePrice = selectedVariant ? selectedVariant.price : (detail?.price ?? 0);
  const effectiveRegularPrice = hasVariants
    ? selectedVariant?.compareAtPrice ?? null
    : detail?.regularPrice ?? null;
  const effectiveDiscountPercent = hasVariants
    ? effectiveRegularPrice && effectiveRegularPrice > effectivePrice
      ? ((effectiveRegularPrice - effectivePrice) / effectiveRegularPrice) * 100
      : null
    : detail?.discountPercent ?? null;
  const effectiveSku = selectedVariant ? (selectedVariant.sku ?? detail?.sku) : detail?.sku;
  const effectiveAvailable = hasVariants
    ? Boolean(selectedVariant && selectedVariant.inStock)
    : Boolean(detail?.isAvailable);
  const canAddToCart = hasVariants
    ? Boolean(selectedVariant && selectedVariant.inStock && selectedQuantity <= maxSelectableQuantity)
    : Boolean(detail?.isAvailable);
  const images = useMemo(
    () => (detail ? [...detail.images].sort((a, b) => a.sortOrder - b.sortOrder) : []),
    [detail]
  );
  const activeImage = images[galleryIndex] ?? images[0] ?? null;
  const relatedProducts = relatedProductsState && relatedProductsState.productId === detail?.id ? relatedProductsState.items : [];
  const brandProducts = detail?.brandName?.trim() && brandProductsState?.productId === detail.id ? brandProductsState.items : [];
  const brandSlug = detail?.brandSlug || (detail?.brandName ? detail.brandName.toLowerCase().trim().replace(/[^a-z0-9]+/g, '-').replace(/(^-|-$)/g, '') : '');
  const isSaved = Boolean(detail && saved.isSaved(detail.id));

  useEffect(() => {
    if (detail) addRecentProduct(toProductSummary(detail));
  }, [detail, addRecentProduct]);

  useEffect(() => {
    window.scrollTo({ top: 0, behavior: 'auto' });
  }, [slug, productId]);

  const retry = () => {
    setLoading(true);
    setError(null);
    setDetail(null);
    setGalleryIndex(0);
    setReloadTick(value => value + 1);
  };

  useEffect(() => {
    const controller = new AbortController();
    storePublicApi
      .getProductDetails(slug, productId, controller.signal)
      .then(result => {
        if (!controller.signal.aborted) {
          setDetail(result);
          setQuantity(1);
          setActiveInfoTab('description');
        }
      })
      .catch(err => {
        if (!controller.signal.aborted) setError(err as ApiError);
      })
      .finally(() => {
        if (!controller.signal.aborted) setLoading(false);
      });
    return () => controller.abort();
  }, [slug, productId, reloadTick]);

  useEffect(() => {
    if (!detail) return;
    const controller = new AbortController();
    storePublicApi
      .getProducts(slug, {
        page: 1,
        pageSize: 5,
        categorySlug: detail.categorySlug,
        sort: 'newest',
      }, controller.signal)
      .then(result => {
        if (!controller.signal.aborted) {
          setRelatedProductsState({
            productId: detail.id,
            items: result.items.filter(item => item.id !== detail.id).slice(0, 4),
          });
        }
      })
      .catch(() => {
        if (!controller.signal.aborted) setRelatedProductsState({ productId: detail.id, items: [] });
      });
    return () => controller.abort();
  }, [slug, detail]);

  useEffect(() => {
    if (!detail?.brandName?.trim()) return;
    const brandSlug = detail.brandSlug || detail.brandName.toLowerCase().trim().replace(/[^a-z0-9]+/g, '-').replace(/(^-|-$)/g, '');
    const controller = new AbortController();
    storePublicApi.getProducts(slug, { page: 1, pageSize: 6, brandSlug, sort: 'popular' }, controller.signal)
      .then(result => {
        if (!controller.signal.aborted) setBrandProductsState({ productId: detail.id, items: result.items.filter(item => item.id !== detail.id).slice(0, 5) });
      })
      .catch(() => {
        if (!controller.signal.aborted) setBrandProductsState({ productId: detail.id, items: [] });
      });
    return () => controller.abort();
  }, [slug, detail]);

  const isCompactViewport = useCompactViewport();
  useDocumentMeta({
    title: detail ? `${detail.name} | ${store?.storeName ?? 'Store'}` : undefined,
    description: detail?.description
      ? detail.description.replace(/\s+/g, ' ').trim().slice(0, 160)
      : detail
        ? `${detail.name} — ${store?.storeName ?? slug}`
        : undefined,
  });

  const addToCart = async (productId: string, requestedQuantity = 1) => {
    const productSummary = detail && productId === detail.id
      ? toProductSummary(detail)
      : relatedProducts.find(item => item.id === productId);
    if (productSummary) addRecentProduct(productSummary);
    if (productId !== detail?.id && productSummary?.hasVariants) {
      openRelatedProduct(productId);
      return;
    }
    if (addingProductId) return;
    const selectedVariantId = productId === detail?.id && hasVariants ? selectedVariant?.id ?? null : null;
    const operationKey = `${productId}:${selectedVariantId ?? 'simple'}`;
    if (inFlightAddRef.current.has(operationKey)) return;
    inFlightAddRef.current.add(operationKey);
    const safeGuestQuantity = Math.min(99, Math.max(1, requestedQuantity));
    if (!user) {
      try {
        if (productSummary) {
          addGuestCartItem(
            slug,
            productSummary,
            productId === detail?.id ? safeGuestQuantity : 1,
            productId === detail?.id && hasVariants && selectedVariant
              ? { id: selectedVariant.id, sku: selectedVariant.sku, optionSummary: selectedVariant.optionSummary, price: selectedVariant.price, inStock: selectedVariant.inStock }
              : undefined,
          );
          setFeedback(isAr ? 'تمت إضافة المنتج إلى السلة.' : 'Added to your cart.');
          setRecentlyAddedProductId(productId);
          window.setTimeout(() => setRecentlyAddedProductId(current => current === productId ? null : current), 2200);
        }
      } finally { inFlightAddRef.current.delete(operationKey); }
      return;
    }
    setAddingProductId(productId);
    setFeedback(null);
    setError(null);
    const operationLineKey = `${slug}:${user.userId}:${productId}:${selectedVariantId ?? 'simple'}`;
    try {
      const safeQuantity = productId === detail?.id ? Math.min(99, Math.max(1, requestedQuantity)) : 1;
      const variantId = selectedVariantId;
      await customerApi.addCartItem(slug, { productId, quantity: safeQuantity, variantId }, getCartAddOperationId(operationLineKey));
      completeCartAddOperation(operationLineKey);
      notifyCartUpdated(slug);
      setFeedback(isAr ? 'تمت إضافة المنتج إلى السلة.' : 'Added to your cart.');
      setRecentlyAddedProductId(productId);
      window.setTimeout(() => {
        setRecentlyAddedProductId(current => current === productId ? null : current);
      }, 2200);
    } catch (err) {
      releaseRejectedCartAddOperation(operationLineKey, err);
      setError(err as ApiError);
    } finally {
      setAddingProductId(null);
      inFlightAddRef.current.delete(operationKey);
    }
  };

  const openRelatedProduct = (productId: string) => {
    const product = relatedProducts.find(item => item.id === productId);
    if (product) addRecentProduct(product);
    onNavigate(`/s/${encodeURIComponent(slug)}/products/${encodeURIComponent(productId)}`);
  };


  const toggleSaved = () => {
    if (detail) saved.toggle(toProductSummary(detail));
  };

  return (
    <main className="rf-storefront-page rf-product-page mx-auto space-y-6 sm:space-y-8">
      <StoreBreadcrumbs
        slug={slug}
        parent={detail ? {
          label: detail.categoryName,
          href: `/s/${encodeURIComponent(slug)}?category=${encodeURIComponent(detail.categorySlug)}`,
        } : undefined}
        current={detail?.name ?? (isAr ? 'تفاصيل المنتج' : 'Product details')}
        onNavigate={onNavigate}
      />

      <ApiErrorBanner error={error} />
      {error && (
        <Button size="sm" variant="outline" onClick={retry}>
          <RotateCcw className="me-1.5 size-3.5" aria-hidden="true" />
          {isAr ? 'إعادة المحاولة' : 'Try again'}
        </Button>
      )}

      {loading ? (
        <div className="grid gap-6 lg:grid-cols-2">
          <Skeleton className="aspect-square w-full rounded-[var(--radius-card)]" />
          <div className="space-y-4 py-3">
            <Skeleton className="h-4 w-28" />
            <Skeleton className="h-10 w-4/5" />
            <Skeleton className="h-8 w-40" />
            <Skeleton className="h-28 w-full" />
            <Skeleton className="h-12 w-full" />
          </div>
        </div>
      ) : detail ? (
        <>
          {feedback && (
            <div role="status" className="rf-product-feedback">
              <CheckCircle2 className="size-4 shrink-0" aria-hidden="true" />
              <span>{feedback}</span>
              <Button size="sm" variant="outline" className="ms-auto" onClick={() => onNavigate(`/s/${encodeURIComponent(slug)}/cart`)}>
                {isAr ? 'عرض السلة' : 'View cart'}
              </Button>
            </div>
          )}

          <section className="rf-product-detail-layout" aria-labelledby="rf-product-title">
            <div className="rf-product-gallery">
              <div className="rf-product-gallery__main">
                <ProductImage
                  src={activeImage?.imageUrl}
                  alt={activeImage?.altText?.trim() || detail.name}
                  emptyLabel={isAr ? 'لا توجد صور لهذا المنتج' : 'No product images'}
                  unavailableLabel={isAr ? 'تعذر تحميل الصورة' : 'Image unavailable'}
                  eyebrow={detail.categoryName}
                  aspectClassName="aspect-square"
                  className="h-full rounded-none border-0 bg-transparent"
                  imageClassName="!p-5 sm:!p-8 object-contain"
                  loading="eager"
                  fetchPriority="high"
                />
                {images.length > 1 && (
                  <div className="rf-product-gallery__arrows">
                    <Button
                      size="icon"
                      variant="outline"
                      aria-label={isAr ? 'الصورة السابقة' : 'Previous image'}
                      onClick={() => setGalleryIndex(index => (index - 1 + images.length) % images.length)}
                    >
                      <ArrowLeft className="size-4 rtl:rotate-180" aria-hidden="true" />
                    </Button>
                    <span aria-live="polite" className="tabular-nums">
                      <bdi dir="ltr">{formatNumber(galleryIndex + 1, locale)} / {formatNumber(images.length, locale)}</bdi>
                    </span>
                    <Button
                      size="icon"
                      variant="outline"
                      aria-label={isAr ? 'الصورة التالية' : 'Next image'}
                      onClick={() => setGalleryIndex(index => (index + 1) % images.length)}
                    >
                      <ArrowRight className="size-4 rtl:rotate-180" aria-hidden="true" />
                    </Button>
                  </div>
                )}
              </div>
              {images.length > 1 && (
                <div className="rf-product-gallery__thumbnails" role="group" aria-label={isAr ? 'صور المنتج' : 'Product images'}>
                  {images.map((image, index) => (
                    <button
                      key={`${image.imageUrl}-${index}`}
                      type="button"
                      aria-label={image.altText?.trim() || (isAr ? `الصورة ${index + 1}` : `Image ${index + 1}`)}
                      aria-pressed={index === galleryIndex}
                      className={index === galleryIndex ? 'is-active' : ''}
                      onClick={() => setGalleryIndex(index)}
                    >
                      <img src={image.imageUrl} alt="" loading="lazy" />
                    </button>
                  ))}
                </div>
              )}
            </div>

            <div className="rf-product-detail-panel lg:sticky lg:top-24">
              <div className="space-y-3">
                <div className="flex flex-wrap items-center justify-between gap-3">
                  <a
                    href={`/s/${encodeURIComponent(slug)}?category=${encodeURIComponent(detail.categorySlug)}`}
                    onClick={event => {
                      event.preventDefault();
                      onNavigate(`/s/${encodeURIComponent(slug)}?category=${encodeURIComponent(detail.categorySlug)}`);
                    }}
                    className="rf-product-detail-category"
                  >
                    {detail.categoryName}
                  </a>
                  <Badge variant={effectiveAvailable ? 'success' : 'warning'} className="gap-1">
                    {effectiveAvailable ? <CheckCircle2 className="size-3.5" /> : <XCircle className="size-3.5" />}
                    {effectiveAvailable ? (isAr ? 'متوفر' : 'In stock') : (isAr ? 'غير متوفر' : 'Out of stock')}
                  </Badge>
                </div>
                {detail.brandName && brandSlug && (
                  <a className="rf-product-detail-brand" href={`/s/${encodeURIComponent(slug)}/brand/${encodeURIComponent(brandSlug)}`} onClick={event => { event.preventDefault(); onNavigate(`/s/${encodeURIComponent(slug)}/brand/${encodeURIComponent(brandSlug)}`); }}>
                    <BadgeCheck className="size-3.5" /> {detail.brandName}
                  </a>
                )}
                <h1 id="rf-product-title" className="rf-product-detail-title">{detail.name}</h1>
                {typeof detail.rating === 'number' && (
                  <div className="rf-product-detail-rating"><Star className="size-4" fill="currentColor" /><strong>{detail.rating.toFixed(1)}</strong><span>{typeof detail.reviewCount === 'number' ? `(${formatNumber(detail.reviewCount, locale)} ${isAr ? 'تقييم' : 'reviews'})` : (isAr ? 'تقييم العملاء' : 'Customer rating')}</span></div>
                )}
                {effectiveSku && (
                  <p className="rf-product-detail-sku">
                    SKU: <bdi dir="ltr" className="font-mono">{effectiveSku}</bdi>
                  </p>
                )}
              </div>

              <div className="rf-product-detail-price-wrap">
                <div className="rf-product-detail-price tabular-nums">
                  <strong>{formatMoneyAmount(effectivePrice, locale, detail.currencyCode)}</strong>
                  <bdi dir="ltr">{detail.currencyCode}</bdi>
                </div>
                {typeof effectiveRegularPrice === 'number' && effectiveRegularPrice > effectivePrice && (
                  <div className="rf-product-detail-price-meta tabular-nums">
                    <del>{formatMoneyAmount(effectiveRegularPrice, locale, detail.currencyCode)}</del>
                    {typeof effectiveDiscountPercent === 'number' && effectiveDiscountPercent > 0 && <Badge variant="destructive">-{Math.round(effectiveDiscountPercent)}%</Badge>}
                    <span>{isAr ? 'وفّر' : 'You save'} {formatMoneyAmount(effectiveRegularPrice - effectivePrice, locale, detail.currencyCode)}</span>
                  </div>
                )}
              </div>

              {hasVariants && detail.options && (
                <div className="space-y-3 rounded-[var(--radius-control)] border border-border p-3" data-testid="storefront-variant-selector">
                  {detail.options.map(opt => (
                    <div key={opt.id} className="space-y-1.5">
                      <div className="text-xs font-semibold text-foreground">{opt.name}</div>
                      <div className="flex flex-wrap gap-1.5">
                        {opt.values.map(val => {
                          const isSelected = selectedOptions[opt.name] === val;
                          return (
                            <Button
                              key={val}
                              type="button"
                              size="sm"
                              variant={isSelected ? 'default' : 'outline'}
                              aria-pressed={isSelected}
                              onClick={() =>
                                setSelectedOptions(prev => ({ ...prev, [opt.name]: val }))
                              }
                            >
                              {val}
                            </Button>
                          );
                        })}
                      </div>
                    </div>
                  ))}
                  {detail.options.every(opt => Boolean(selectedOptions[opt.name])) && !selectedVariant && (
                    <Alert variant="destructive" className="py-2 text-xs">
                      <AlertDescription className="text-xs font-medium text-destructive">
                        {isAr
                          ? 'هذه التركيبة غير متوفرة حالياً.'
                          : 'This combination is currently unavailable.'}
                      </AlertDescription>
                    </Alert>
                  )}
                </div>
              )}

              <section className="rf-product-info-tabs" aria-label={isAr ? 'معلومات المنتج' : 'Product information'}>
                <div className="rf-product-info-tabs__list" role="tablist" aria-label={isAr ? 'تفاصيل المنتج' : 'Product details'}>
                  <button type="button" role="tab" aria-selected={activeInfoTab === 'description'} className={activeInfoTab === 'description' ? 'is-active' : ''} onClick={() => setActiveInfoTab('description')}>{isAr ? 'الوصف والميزات' : 'Description & features'}</button>
                  <button type="button" role="tab" aria-selected={activeInfoTab === 'specifications'} className={activeInfoTab === 'specifications' ? 'is-active' : ''} onClick={() => setActiveInfoTab('specifications')}>{isAr ? 'المواصفات' : 'Specifications'}</button>
                </div>
                {activeInfoTab === 'description' ? (
                  <div className="rf-product-info-tabs__panel" role="tabpanel">
                    <h2>{isAr ? 'نظرة عامة' : 'Overview'}</h2>
                    <p dir="auto">{detail.description?.trim() || (isAr ? 'لم تتم إضافة وصف لهذا المنتج بعد.' : 'A description has not been added for this product yet.')}</p>
                    {detail.features && detail.features.length > 0 && <ul className="rf-product-feature-list">{detail.features.map((feature, index) => <li key={`${index}-${feature}`}><CheckCircle2 className="size-4" />{feature}</li>)}</ul>}
                  </div>
                ) : (
                  <div className="rf-product-info-tabs__panel" role="tabpanel">
                    {detail.specificationGroups && detail.specificationGroups.length > 0 ? detail.specificationGroups.map(group => (
                      <section className="rf-product-spec-group" key={group.title}>
                        <h3>{group.title}</h3>
                        <dl>{group.items.map(item => <div key={`${group.title}-${item.label}`}><dt>{item.label}</dt><dd>{item.value}</dd></div>)}</dl>
                      </section>
                    )) : <p className="rf-product-info-empty">{isAr ? 'لم يضف المتجر مواصفات منظمة لهذا المنتج بعد.' : 'Structured specifications have not been provided for this product yet.'}</p>}
                  </div>
                )}
              </section>

              <div className="rf-product-detail-actions">
                <div className="rf-product-quantity" role="group" aria-label={isAr ? 'الكمية' : 'Quantity'}>
                  <button
                    type="button"
                    aria-label={isAr ? 'تقليل الكمية' : 'Decrease quantity'}
                    disabled={selectedQuantity <= 1 || !(hasVariants ? selectedVariant?.inStock : detail.isAvailable) || Boolean(addingProductId)}
                    onClick={() => setQuantity(Math.max(1, selectedQuantity - 1))}
                  >
                    <Minus className="size-4" aria-hidden="true" />
                  </button>
                  <output aria-live="polite" aria-label={isAr ? 'الكمية المختارة' : 'Selected quantity'}>{formatNumber(selectedQuantity, locale)}</output>
                  <button
                    type="button"
                    aria-label={isAr ? 'زيادة الكمية' : 'Increase quantity'}
                    disabled={selectedQuantity >= maxSelectableQuantity || !(hasVariants ? selectedVariant?.inStock : detail.isAvailable) || Boolean(addingProductId)}
                    onClick={() => setQuantity(Math.min(maxSelectableQuantity, selectedQuantity + 1))}
                  >
                    <Plus className="size-4" aria-hidden="true" />
                  </button>
                </div>
                <Button className="h-12 flex-1 gap-2 text-sm font-bold" disabled={!canAddToCart || Boolean(addingProductId)} onClick={() => void addToCart(detail.id, selectedQuantity)}>
                  <ShoppingBag className="size-4" aria-hidden="true" />
                  {addingProductId === detail.id ? (isAr ? 'جارٍ الإضافة...' : 'Adding...') : (isAr ? 'أضف إلى السلة' : 'Add to cart')}
                </Button>
                <Button
                  type="button"
                  variant="outline"
                  className={`h-12 gap-2 ${isSaved ? 'border-primary/50 text-primary' : ''}`}
                  aria-pressed={isSaved}
                  onClick={toggleSaved}
                >
                  <Heart className="size-4" fill={isSaved ? 'currentColor' : 'none'} aria-hidden="true" />
                  <span className="hidden sm:inline">{isSaved ? (isAr ? 'محفوظ' : 'Saved') : (isAr ? 'حفظ' : 'Save')}</span>
                </Button>
                <Button type="button" variant="outline" className={`h-12 gap-2 ${detail && compared.isCompared(detail.id) ? 'border-primary/50 text-primary' : ''}`} aria-pressed={Boolean(detail && compared.isCompared(detail.id))} onClick={() => detail && compared.toggle(toProductSummary(detail))}>
                  <GitCompareArrows className="size-4" /><span className="hidden sm:inline">{isAr ? 'مقارنة' : 'Compare'}</span>
                </Button>
              </div>

              <div className="rf-product-detail-assurances">
                <div><Truck className="size-4" aria-hidden="true" /><span>{store?.deliveryEnabled ? (isAr ? 'التوصيل متاح وفق مناطق المتجر' : 'Delivery is available in supported store zones') : (isAr ? 'خيارات الاستلام تظهر عند إتمام الطلب' : 'Available collection options appear at checkout')}</span></div>
                <div><Banknote className="size-4" aria-hidden="true" /><span>{isAr ? 'الدفع نقداً عند الاستلام (COD)' : 'Cash on delivery (COD)'}</span></div>
                <div><PackageCheck className="size-4" aria-hidden="true" /><span>{detail.warranty ? `${isAr ? 'الضمان' : 'Warranty'}: ${detail.warranty}` : (isAr ? 'تفاصيل الضمان من دعم المتجر' : 'Ask the store for warranty details')}</span></div>
                <div><Headphones className="size-4" aria-hidden="true" /><span>{store?.contactEmail ? <>{isAr ? 'دعم المبيعات' : 'Sales support'}: <a href={`mailto:${store.contactEmail}`}>{store.contactEmail}</a></> : (isAr ? 'دعم المبيعات متاح عبر قنوات المتجر' : 'Sales support is available through store channels')}</span></div>
              </div>
            </div>
          </section>

          {relatedProducts.length > 0 && (
            <section className="rf-related-products space-y-4" aria-labelledby="rf-related-products-title">
              <div className="rf-discovery__heading">
                <div>
                  <p className="rf-discovery__eyebrow">{isAr ? 'قد يعجبك أيضاً' : 'YOU MAY ALSO LIKE'}</p>
                  <h2 id="rf-related-products-title" className="rf-discovery__title">{isAr ? 'منتجات من نفس القسم' : 'More from this category'}</h2>
                </div>
              </div>
              <div className="rf-product-grid">
                {relatedProducts.map(item => (
                  <StoreProductCard
                    key={item.id}
                    item={item}
                    isAr={isAr}
                    locale={locale}
                    isAdding={addingProductId === item.id}
                    isCartBusy={Boolean(addingProductId)}
                    isRecentlyAdded={recentlyAddedProductId === item.id}
                    isSaved={saved.isSaved(item.id)}
                    onToggleSaved={saved.toggle}
                    onOpenDetails={openRelatedProduct}
                    onOpenPage={openRelatedProduct}
                    productHref={`/s/${encodeURIComponent(slug)}/products/${encodeURIComponent(item.id)}`}
                    onAddToCart={productId => void addToCart(productId)}
                    isCompared={compared.isCompared(item.id)}
                    onToggleCompare={compared.toggle}
                    newProductBadgeDays={store?.newProductBadgeDays}
                    minDiscountBadgePercent={store?.minDiscountBadgePercent}
                  />
                ))}
              </div>
            </section>
          )}

          {brandProducts.length > 0 && (
            <section className="rf-related-products space-y-4" aria-labelledby="rf-brand-products-title">
              <div className="rf-discovery__heading"><div><p className="rf-discovery__eyebrow">{isAr ? 'المزيد من العلامة التجارية' : 'MORE FROM THIS BRAND'}</p><h2 id="rf-brand-products-title" className="rf-discovery__title">{detail.brandName}</h2></div><Button variant="outline" size="sm" onClick={() => onNavigate(`/s/${encodeURIComponent(slug)}/brand/${encodeURIComponent(detail.brandName!.toLowerCase().trim().replace(/[^a-z0-9]+/g, '-').replace(/(^-|-$)/g, ''))}`)}>{isAr ? 'عرض العلامة' : 'View brand'}</Button></div>
              <div className="rf-product-grid">{brandProducts.map(item => <StoreProductCard key={item.id} item={item} isAr={isAr} locale={locale} isAdding={addingProductId === item.id} isCartBusy={Boolean(addingProductId)} isRecentlyAdded={recentlyAddedProductId === item.id} isSaved={saved.isSaved(item.id)} onToggleSaved={saved.toggle} onOpenDetails={openRelatedProduct} onOpenPage={openRelatedProduct} productHref={`/s/${encodeURIComponent(slug)}/products/${encodeURIComponent(item.id)}`} onAddToCart={productId => void addToCart(productId)} isCompared={compared.isCompared(item.id)} onToggleCompare={compared.toggle} newProductBadgeDays={store?.newProductBadgeDays} minDiscountBadgePercent={store?.minDiscountBadgePercent} />)}</div>
            </section>
          )}

          <Card className="rf-product-detail-back-card">
            <CardContent className="flex flex-wrap items-center justify-between gap-3 py-4">
              <p className="m-0 text-sm text-muted-foreground">{isAr ? 'تريد استكشاف المزيد من المنتجات؟' : 'Want to explore more products?'}</p>
              <Button variant="outline" onClick={() => onNavigate(`/s/${encodeURIComponent(slug)}?category=${encodeURIComponent(detail.categorySlug)}`)}>
                {isAr ? 'المزيد من هذا القسم' : 'More from this category'}
              </Button>
            </CardContent>
          </Card>

          {isCompactViewport && (
            <div
              className="rf-product-sticky-cta"
              role="region"
              aria-label={isAr ? 'إضافة سريعة للسلة' : 'Quick add to cart'}
            >
              <div className="rf-product-sticky-cta__price">
                <strong>{formatMoneyAmount(effectivePrice, locale, detail.currencyCode)}</strong>
                <bdi dir="ltr">{detail.currencyCode}</bdi>
              </div>
              <Button
                type="button"
                className="h-11 flex-1 gap-2 text-sm font-bold"
                disabled={!canAddToCart || Boolean(addingProductId)}
                onClick={() => void addToCart(detail.id, selectedQuantity)}
              >
                <ShoppingBag className="size-4" aria-hidden="true" />
                {addingProductId === detail.id ? (isAr ? 'جارٍ الإضافة...' : 'Adding...') : (isAr ? 'أضف إلى السلة' : 'Add to cart')}
              </Button>
            </div>
          )}
        </>
      ) : error ? (
        <Card>
          <CardContent className="flex flex-col items-center gap-3 py-12 text-center">
            <p>{isAr ? 'تعذر تحميل تفاصيل المنتج. تحقق من الاتصال ثم أعد المحاولة.' : 'We could not load this product. Check your connection and try again.'}</p>
            <Button onClick={() => onNavigate(`/s/${encodeURIComponent(slug)}`)}>{isAr ? 'العودة إلى المتجر' : 'Back to store'}</Button>
          </CardContent>
        </Card>
      ) : (
        <Card><CardContent className="py-12 text-center"><p>{isAr ? 'لم يتم العثور على المنتج أو لم يعد منشوراً.' : 'This product could not be found or is no longer published.'}</p><Button onClick={() => onNavigate(`/s/${encodeURIComponent(slug)}`)}>{isAr ? 'العودة إلى المتجر' : 'Back to store'}</Button></CardContent></Card>
      )}
    </main>
  );
}
