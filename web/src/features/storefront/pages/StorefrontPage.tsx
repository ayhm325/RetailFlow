import { useEffect, useRef, useState } from 'react';
import { ArrowLeft, ArrowRight, CheckCircle2, ChevronLeft, ChevronRight, Heart, History, Package, RotateCcw, Store, Truck } from 'lucide-react';
import type { ApiError } from '@/api/client';
import type {
  AuthenticatedUserDto,
  CatalogCategoryDto,
  CatalogProductDetailsDto,
  CatalogProductSummaryDto,
  CatalogProductsResponse,
  CatalogSort,
  PublicStoreIdentityDto,
  StoreBrandDto,
} from '@/api/contracts';
import { customerApi, storePublicApi } from '@/api/endpoints';
import { ApiErrorBanner } from '@/components/shared/ApiErrorBanner';
import { ProductDetailsDialog } from '@/features/storefront/components/ProductDetailsDialog';
import { StoreDiscoveryBar } from '@/features/storefront/components/StoreDiscoveryBar';
import { StoreCategoryShowcase } from '@/features/storefront/components/StoreCategoryShowcase';
import { ProductCompareBar } from '@/features/storefront/components/ProductCompareBar';
import { StoreIntroduction } from '@/features/storefront/components/StoreIntroduction';
import { StoreProductCard } from '@/features/storefront/components/StoreProductCard';
import { NexaHomeArrivals } from '@/features/storefront/components/NexaHomeArrivals';
import { NexaHomeDeals } from '@/features/storefront/components/NexaHomeDeals';
import { NexaHomeBrandRail } from '@/features/storefront/components/NexaHomeBrandRail';
import { Button } from '@/components/ui/button';
import { Card, CardContent } from '@/components/ui/card';
import { Skeleton } from '@/components/ui/skeleton';
import { useAppPreferences } from '@/lib/app-preferences';
import { formatNumber } from '@/lib/format';
import { isNexaCoreStore } from '@/lib/store-brand';
import { getMotionSafeScrollBehavior } from '@/lib/motion';
import { useRecentProducts, useSavedProducts } from '@/features/storefront/state/saved-products';
import { notifyCartUpdated } from '@/state/store-events';
import { useCompareProducts } from '@/features/storefront/state/compare-products';
import { addGuestCartItem } from '@/features/cart';
import { completeCartAddOperation, getCartAddOperationId, releaseRejectedCartAddOperation } from '@/features/cart/state/cart-add-operation';
import { rememberProductImage } from '@/features/catalog';

interface StorefrontPageProps {
  slug: string;
  store: PublicStoreIdentityDto | null;
  user: AuthenticatedUserDto | null;
  onNavigate: (to: string) => void;
  locationSearch?: string;
}

export function StorefrontPage({ slug, store, user, onNavigate, locationSearch = '' }: StorefrontPageProps) {
  const { isAr, locale } = useAppPreferences();
  const [categories, setCategories] = useState<CatalogCategoryDto[]>([]);
  const [products, setProducts] = useState<CatalogProductsResponse | null>(null);
  const initialParams = new URLSearchParams(locationSearch);
  const [search, setSearch] = useState(() => initialParams.get('search') ?? '');
  const rootCategories = categories
    .filter(category => !category.parentCategoryId)
    .sort((a, b) => a.sortOrder - b.sortOrder || a.name.localeCompare(b.name));
  const savedProducts = useSavedProducts(slug, user);
  const recentProducts = useRecentProducts(slug);
  const [categorySlug, setCategorySlug] = useState<string>(() => initialParams.get('category') ?? 'all');
  const [sort, setSort] = useState<CatalogSort>('random');
  const [randomSeed, setRandomSeed] = useState<number>(() => Math.floor(Math.random() * 1_000_000_000) + 1);
  const nextRandomSeed = () => Math.floor(Math.random() * 1_000_000_000) + 1;
  const [page, setPage] = useState(1);
  const [settledKey, setSettledKey] = useState('');
  const [error, setError] = useState<ApiError | null>(null);
  const [homeCatalogLoadFailed, setHomeCatalogLoadFailed] = useState(false);
  const [feedback, setFeedback] = useState<string | null>(null);
  const [detail, setDetail] = useState<CatalogProductDetailsDto | null>(null);
  const [galleryIndex, setGalleryIndex] = useState(0);
  const [reloadTick, setReloadTick] = useState(0);
  const [addingId, setAddingId] = useState<string | null>(null);
  const inFlightAddRef = useRef(new Set<string>());
  const [recentlyAddedId, setRecentlyAddedId] = useState<string | null>(null);
  const compared = useCompareProducts(slug);
  const [dealProducts, setDealProducts] = useState<CatalogProductSummaryDto[]>([]);
  const [brands, setBrands] = useState<StoreBrandDto[]>([]);
  const [categoryImages, setCategoryImages] = useState<Record<string, string>>({});
  const [compareNotice, setCompareNotice] = useState<string | null>(null);
  const catalogSectionRef = useRef<HTMLDivElement | null>(null);
  const recentTrackRef = useRef<HTMLDivElement | null>(null);
  const scrollRecent = (direction: -1 | 1) => recentTrackRef.current?.scrollBy({
    left: direction * Math.max(240, (recentTrackRef.current?.clientWidth ?? 900) * .72),
    behavior: getMotionSafeScrollBehavior(),
  });

  const queryKey = `${slug}|${page}|${search}|${categorySlug}|${sort}|${sort === 'random' ? randomSeed : 0}|${reloadTick}`;
  const loading = settledKey !== queryKey;
  const catalogStatus = loading
    ? 'loading'
    : error
      ? 'error'
      : !products || products.items.length === 0
        ? 'empty'
        : 'ready';

  useEffect(() => {
    const targetId = window.location.hash.slice(1);
    if (!targetId) return;
    const target = document.getElementById(targetId) ?? document.getElementById('rf-product-list');
    if (target) {
      window.requestAnimationFrame(() => target.scrollIntoView({ behavior: getMotionSafeScrollBehavior(), block: 'start' }));
    }
  }, [categories, settledKey]);

  useEffect(() => {
    const controller = new AbortController();
    storePublicApi
      .getCategories(slug, controller.signal)
      .then(res => {
        if (!controller.signal.aborted) setCategories(res.categories);
      })
      .catch(() => {
        if (!controller.signal.aborted) setCategories([]);
      });
    return () => controller.abort();
  }, [slug]);

  useEffect(() => {
    if (!isNexaCoreStore(store, slug)) return;
    const controller = new AbortController();
    Promise.all([
      storePublicApi.getProducts(slug, { page: 1, pageSize: 10, onSale: true, sort: 'discount' }, controller.signal).catch(() => null),
      storePublicApi.getBrands(slug, controller.signal).catch(() => []),
    ]).then(([dealResult, brandResult]) => {
      if (controller.signal.aborted) return;
      setDealProducts(dealResult?.items ?? []);
      setBrands(brandResult);
      (dealResult?.items ?? []).forEach(item => rememberProductImage(slug, item));
    });
    return () => controller.abort();
  }, [slug, store]);

  useEffect(() => {
    if (!isNexaCoreStore(store, slug)) return;
    const targets = categories.filter(category => !category.parentCategoryId && (category.productCount ?? 0) > 0);
    if (targets.length === 0) return;
    const controller = new AbortController();
    const seed = Math.floor(Math.random() * 1_000_000_000) + 1;
    Promise.all(targets.map(category =>
      storePublicApi
        .getProducts(slug, { page: 1, pageSize: 12, categorySlug: category.slug, sort: 'random', seed }, controller.signal)
        .then(res => [category.id, res.items.find(item => item.primaryImageUrl)?.primaryImageUrl] as const)
        .catch(() => [category.id, undefined] as const)
    )).then(entries => {
      if (controller.signal.aborted) return;
      const images: Record<string, string> = {};
      entries.forEach(([id, url]) => { if (url) images[id] = url; });
      setCategoryImages(images);
    });
    return () => controller.abort();
  }, [categories, slug, store]);

  useEffect(() => {
    const controller = new AbortController();
    storePublicApi
      .getProducts(
        slug,
        {
          page,
          pageSize: 15,
          search: search || undefined,
          categorySlug: categorySlug === 'all' ? undefined : categorySlug,
          sort,
          seed: sort === 'random' ? randomSeed : undefined,
        },
        controller.signal
      )
      .then(res => {
        if (!controller.signal.aborted) {
          setProducts(res);
          res.items.forEach(item => rememberProductImage(slug, item));
          setError(null);
          setHomeCatalogLoadFailed(false);
        }
      })
      .catch(err => {
        if (!controller.signal.aborted) {
          setError(err as ApiError);
          setHomeCatalogLoadFailed(!search.trim() && categorySlug === 'all' && page === 1);
        }
      })
      .finally(() => {
        if (!controller.signal.aborted) setSettledKey(queryKey);
      });
    return () => controller.abort();
  }, [slug, page, search, categorySlug, sort, randomSeed, reloadTick, queryKey]);

  const handleAddToCart = async (productId: string) => {
    const productSummary = products?.items.find(item => item.id === productId) ?? dealProducts.find(item => item.id === productId);
    if (productSummary) recentProducts.add(productSummary);
    if (productSummary?.hasVariants) {
      await openDetails(productId);
      return;
    }
    if (inFlightAddRef.current.has(productId)) return;
    inFlightAddRef.current.add(productId);
    if (!user) {
      try {
        if (productSummary) {
          addGuestCartItem(slug, productSummary, 1);
          setFeedback(isAr ? 'تمت إضافة المنتج إلى السلة.' : 'Item added to cart.');
          setRecentlyAddedId(productId);
          window.setTimeout(() => setRecentlyAddedId(prev => (prev === productId ? null : prev)), 2200);
        }
      } finally { inFlightAddRef.current.delete(productId); }
      return;
    }
    setAddingId(productId);
    setFeedback(null);
    setError(null);
    const operationLineKey = `${slug}:${user.userId}:${productId}:simple`;
    try {
      await customerApi.addCartItem(slug, { productId, quantity: 1 }, getCartAddOperationId(operationLineKey));
      completeCartAddOperation(operationLineKey);
      notifyCartUpdated(slug);
      setFeedback(isAr ? 'تمت إضافة المنتج إلى السلة.' : 'Item added to cart.');
      setRecentlyAddedId(productId);
      window.setTimeout(() => {
        setRecentlyAddedId(prev => (prev === productId ? null : prev));
      }, 2200);
    } catch (err) {
      releaseRejectedCartAddOperation(operationLineKey, err);
      setError(err as ApiError);
      setHomeCatalogLoadFailed(false);
    } finally {
      setAddingId(null);
      inFlightAddRef.current.delete(productId);
    }
  };

  const openDetails = async (productId: string) => {
    const summary = products?.items.find(item => item.id === productId);
    if (summary) recentProducts.add(summary);
    try {
      const res = await storePublicApi.getProductDetails(slug, productId);
      setGalleryIndex(0);
      setDetail(res);
    } catch (err) {
      setError(err as ApiError);
      setHomeCatalogLoadFailed(false);
    }
  };

  const openProductPage = (productId: string) => {
    const summary = products?.items.find(item => item.id === productId)
      ?? recentProducts.products.find(item => item.id === productId);
    if (summary) recentProducts.add(summary);
    onNavigate(`/s/${encodeURIComponent(slug)}/products/${encodeURIComponent(productId)}`);
  };

  const clearFilters = () => {
    setSearch('');
    setCategorySlug('all');
    setSort('random');
    setRandomSeed(nextRandomSeed());
    setPage(1);
    if (locationSearch) {
      onNavigate(`/s/${encodeURIComponent(slug)}`);
    }
  };

  const toggleCompare = (product: CatalogProductSummaryDto) => {
    setCompareNotice(null);
    if (!compared.isCompared(product.id) && compared.count >= 4) {
      setCompareNotice(isAr ? 'يمكنك مقارنة 4 منتجات كحد أقصى.' : 'You can compare up to 4 products at a time.');
      return;
    }
    compared.toggle(product);
  };

  const hasActiveFilters = Boolean(search.trim() || categorySlug !== 'all' || sort !== 'newest');
  const isNexaCore = isNexaCoreStore(store, slug);
  const showHomeSections = !search.trim() && categorySlug === 'all' && page === 1;
  const showErrorBanner = !isNexaCore || !showHomeSections || !homeCatalogLoadFailed;
  const storeServices = store && (store.deliveryEnabled || store.pickupEnabled || store.contactPhone || store.contactEmail) ? (
    <section className="rf-store-benefits" aria-label={isAr ? 'معلومات وخدمات المتجر' : 'Store services'}>
      {store.deliveryEnabled && <div className="rf-store-benefit"><span><Truck className="size-4" /></span><div><b>{isAr ? 'خيارات توصيل' : 'Delivery options'}</b><small>{isAr ? 'تعرّف على مناطق ورسوم التوصيل أثناء إتمام الطلب.' : 'Delivery areas and fees are shown during checkout.'}</small></div></div>}
      {store.pickupEnabled && <div className="rf-store-benefit"><span><Store className="size-4" /></span><div><b>{isAr ? 'الاستلام من المتجر' : 'Store pickup'}</b><small>{isAr ? 'اختر الاستلام عند توفره ضمن خيارات الطلب.' : 'Choose pickup when it is available in order options.'}</small></div></div>}
      {(store.contactPhone || store.contactEmail) && <div className="rf-store-benefit"><span><Heart className="size-4" /></span><div><b>{isAr ? 'تواصل مباشر' : 'Direct contact'}</b><small>{isAr ? 'بيانات التواصل متاحة في أسفل الصفحة.' : 'Store contact details are available in the footer.'}</small></div></div>}
    </section>
  ) : null;
  return (
    <main className={`rf-storefront-page mx-auto ${isNexaCore ? 'rf-storefront-page--nexacore' : 'space-y-7 sm:space-y-9'}`}>
      {store && showHomeSections && (
        <StoreIntroduction
          store={store}
          isAr={isAr}
          locale={locale}
          totalCount={products?.totalCount}
          onBrowseCatalog={() => onNavigate(`/s/${encodeURIComponent(slug)}/shop`)}
        />
      )}


      {!isNexaCore && storeServices}

      {showErrorBanner && <ApiErrorBanner error={error} />}
      {error && showErrorBanner && (
        <div>
          <Button
            size="sm"
            variant="outline"
            onClick={() => {
              setError(null);
              setReloadTick(t => t + 1);
            }}
          >
            <RotateCcw className="me-1.5 size-3.5" aria-hidden="true" />
            {isAr ? 'إعادة المحاولة' : 'Retry'}
          </Button>
        </div>
      )}

      {feedback && (
        <div
          role="status"
          className="flex items-center justify-between gap-3 rounded-[var(--radius-control)] border border-ok-ink/25 bg-ok-bg px-4 py-3 text-sm font-semibold text-ok-ink"
        >
          <span className="flex items-center gap-2">
            <CheckCircle2 className="size-4 shrink-0" aria-hidden="true" />
            <span>{feedback}</span>
          </span>
          <Button
            type="button"
            size="sm"
            variant="outline"
            className="border-ok-ink/30 bg-card text-ok-ink hover:bg-ok-bg"
            onClick={() => onNavigate(`/s/${encodeURIComponent(slug)}/cart`)}
          >
            {isAr ? 'عرض السلة' : 'View Cart'}
          </Button>
        </div>
      )}

      {showHomeSections && categories.length > 0 && (
        <StoreCategoryShowcase
          categories={rootCategories}
          categoryImages={categoryImages}
          isAr={isAr}
          isNexaCore={isNexaCore}
          onSelect={nextSlug => {
            setCategorySlug(nextSlug);
            setRandomSeed(nextRandomSeed());
            setPage(1);
            onNavigate(`/s/${encodeURIComponent(slug)}?category=${encodeURIComponent(nextSlug)}`);
            window.requestAnimationFrame(() => {
              if (isNexaCore) {
                window.scrollTo({ top: 0, behavior: getMotionSafeScrollBehavior() });
              } else {
                catalogSectionRef.current?.scrollIntoView({ behavior: getMotionSafeScrollBehavior(), block: 'start' });
              }
            });
          }}
          onViewAll={() => onNavigate(`/s/${encodeURIComponent(slug)}/shop`)}
        />
      )}


      {isNexaCore && showHomeSections && dealProducts.length > 0 && (
        <NexaHomeDeals
          products={dealProducts}
          isAr={isAr}
          locale={locale}
          slug={slug}
          addingId={productId => addingId === productId}
          recentlyAddedId={productId => recentlyAddedId === productId}
          isSaved={productId => savedProducts.isSaved(productId)}
          isCompared={productId => compared.isCompared(productId)}
          onToggleSaved={savedProducts.toggle}
          onToggleCompare={toggleCompare}
          onOpenProduct={openProductPage}
          onQuickView={openDetails}
          onAddToCart={handleAddToCart}
          onViewAll={() => onNavigate(`/s/${encodeURIComponent(slug)}/deals`)}
          newProductBadgeDays={store?.newProductBadgeDays}
          minDiscountBadgePercent={store?.minDiscountBadgePercent}
        />
      )}

      {isNexaCore && showHomeSections && (sort === 'newest' || sort === 'random') && products?.items.length ? (
        <NexaHomeArrivals
          products={products.items}
          isAr={isAr}
          locale={locale}
          slug={slug}
          isAdding={productId => addingId === productId}
          isRecentlyAdded={productId => recentlyAddedId === productId}
          isSaved={productId => savedProducts.isSaved(productId)}
          isCompared={productId => compared.isCompared(productId)}
          onToggleSaved={savedProducts.toggle}
          onToggleCompare={toggleCompare}
          onOpenProduct={openProductPage}
          onQuickView={openDetails}
          onAddToCart={handleAddToCart}
          onViewAll={() => onNavigate(`/s/${encodeURIComponent(slug)}/new-arrivals`)}
          newProductBadgeDays={store?.newProductBadgeDays}
          minDiscountBadgePercent={store?.minDiscountBadgePercent}
        />
      ) : null}

      {isNexaCore && showHomeSections && brands.length > 0 && (
        <NexaHomeBrandRail
          brands={brands}
          isAr={isAr}
          onOpenBrand={brandSlug => onNavigate(`/s/${encodeURIComponent(slug)}/brand/${encodeURIComponent(brandSlug)}`)}
          onViewAll={() => onNavigate(`/s/${encodeURIComponent(slug)}/brands`)}
        />
      )}

      {(!isNexaCore || !showHomeSections) && (
      <div
        ref={catalogSectionRef}
        id="rf-product-list"
        className="rf-store-catalog space-y-5"
        data-catalog-status={catalogStatus}
        aria-busy={loading}
      >
        {compareNotice && (
          <p role="status" className="rf-compare-notice">{compareNotice}</p>
        )}

        <StoreDiscoveryBar
          isAr={isAr}
          locale={locale}
          categories={rootCategories}
          categorySlug={categorySlug}
          onCategoryChange={nextSlug => {
            setCategorySlug(nextSlug);
            setRandomSeed(nextRandomSeed());
            setPage(1);
            const params = new URLSearchParams();
            if (nextSlug !== 'all') params.set('category', nextSlug);
            if (search.trim()) params.set('search', search.trim());
            const qs = params.toString();
            onNavigate(`/s/${encodeURIComponent(slug)}${qs ? `?${qs}` : ''}`);
          }}
          search={search}
          onSearchChange={val => {
            setSearch(val);
            setPage(1);
          }}
          sort={sort}
          onSortChange={val => {
            setSort(val);
            if (val === 'random') setRandomSeed(nextRandomSeed());
            setPage(1);
          }}
          totalCount={products?.totalCount}
          hasActiveFilters={Boolean(hasActiveFilters && products && products.items.length > 0)}
          onClearFilters={clearFilters}
        />

        {loading ? (
          <div className="rf-product-grid">
            {[1, 2, 3, 4, 5, 6].map(n => (
              <div
                key={n}
                className="overflow-hidden rounded-[var(--radius-card)] border border-border bg-card"
              >
                <Skeleton className="aspect-[4/5] w-full rounded-none" />
                <div className="space-y-2.5 p-4">
                  <Skeleton className="h-3 w-20" />
                  <Skeleton className="h-5 w-3/4" />
                  <Skeleton className="h-5 w-24" />
                </div>
              </div>
            ))}
          </div>
        ) : !products || products.items.length === 0 ? (
          <Card>
            <CardContent className="flex flex-col items-center gap-3 py-14 text-center text-muted-foreground">
              <div className="flex size-12 items-center justify-center rounded-full border border-border bg-well">
                <Package className="size-6" aria-hidden="true" />
              </div>
              <p className="max-w-md text-base font-medium text-foreground">
                {search.trim()
                  ? isAr
                    ? 'لا توجد منتجات تطابق عبارة البحث.'
                    : 'No products match your search query.'
                  : categorySlug !== 'all'
                    ? isAr
                      ? 'لا توجد منتجات في هذا التصنيف حالياً.'
                      : 'No products in this category yet.'
                    : isAr
                      ? 'لا توجد منتجات منشورة في هذا المتجر حالياً.'
                      : 'No published products are available in this store yet.'}
              </p>
              {hasActiveFilters && (
                <Button size="sm" variant="outline" onClick={clearFilters}>
                  {isAr ? 'مسح الفلاتر' : 'Clear Filters'}
                </Button>
              )}
            </CardContent>
          </Card>
        ) : (
          <>
            <div className="rf-product-grid">
              {products.items.map(item => (
                <StoreProductCard
                  key={item.id}
                  item={item}
                  isAr={isAr}
                  locale={locale}
                  isAdding={addingId === item.id}
                  isRecentlyAdded={recentlyAddedId === item.id}
                  isSaved={savedProducts.isSaved(item.id)}
                  onToggleSaved={savedProducts.toggle}
                  onOpenDetails={openDetails}
                  onQuickView={openDetails}
                  onOpenPage={openProductPage}
                  productHref={`/s/${encodeURIComponent(slug)}/products/${encodeURIComponent(item.id)}`}
                  isCompared={compared.isCompared(item.id)}
                  onToggleCompare={toggleCompare}
                  onAddToCart={handleAddToCart}
                  newProductBadgeDays={store?.newProductBadgeDays}
                  minDiscountBadgePercent={store?.minDiscountBadgePercent}
                />
              ))}
            </div>

            {products.totalPages > 1 && (
              <nav
                aria-label={isAr ? 'ترقيم الصفحات' : 'Pagination'}
                className="flex items-center justify-center gap-3 pt-2"
              >
                <Button
                  size="sm"
                  variant="outline"
                  disabled={page <= 1}
                  onClick={() => setPage(p => Math.max(1, p - 1))}
                  className="gap-1"
                >
                  <ChevronLeft className="size-4 rtl:rotate-180" aria-hidden="true" />
                  <span>{isAr ? 'السابق' : 'Previous'}</span>
                </Button>
                <span className="text-sm font-medium text-muted-foreground tabular-nums">
                  {formatNumber(page, locale)} / {formatNumber(products.totalPages, locale)}
                </span>
                <Button
                  size="sm"
                  variant="outline"
                  disabled={page >= products.totalPages}
                  onClick={() => setPage(p => p + 1)}
                  className="gap-1"
                >
                  <span>{isAr ? 'التالي' : 'Next'}</span>
                  <ChevronRight className="size-4 rtl:rotate-180" aria-hidden="true" />
                </Button>
              </nav>
            )}
          </>
        )}
      </div>
      )}

      {recentProducts.products.length > 0 && (
        <section className="rf-recently-viewed space-y-4" aria-labelledby="rf-recently-viewed-title">
          <div className="rf-discovery__heading">
            <div className="rf-nexa-deals__title-wrap">
              <span className="rf-nexa-deals__icon"><History className="size-5" aria-hidden="true" /></span>
              <div>
                <p className="rf-section-eyebrow">{isAr ? 'تابع من حيث توقفت' : 'PICK UP WHERE YOU LEFT OFF'}</p>
                <h2 id="rf-recently-viewed-title" className="rf-discovery__title">{isAr ? 'شاهدتها مؤخراً' : 'Recently viewed'}</h2>
              </div>
            </div>
          </div>
          <div className="rf-recently-viewed__viewport" dir={isAr ? 'rtl' : 'ltr'}>
            <button type="button" className="rf-recently-viewed__scroll" aria-label={isAr ? 'المنتجات السابقة' : 'Previous items'} onClick={() => scrollRecent(isAr ? 1 : -1)}><ArrowLeft className="size-4" aria-hidden="true" /></button>
            <div ref={recentTrackRef} className="rf-product-grid">
              {recentProducts.products.map(item => (
                <StoreProductCard key={item.id} item={item} isAr={isAr} locale={locale} isAdding={addingId === item.id} isRecentlyAdded={recentlyAddedId === item.id} isSaved={savedProducts.isSaved(item.id)} onToggleSaved={savedProducts.toggle} onOpenDetails={openDetails} onQuickView={openDetails} onOpenPage={openProductPage} productHref={`/s/${encodeURIComponent(slug)}/products/${encodeURIComponent(item.id)}`} onAddToCart={handleAddToCart} newProductBadgeDays={store?.newProductBadgeDays} minDiscountBadgePercent={store?.minDiscountBadgePercent} />
              ))}
            </div>
            <button type="button" className="rf-recently-viewed__scroll" aria-label={isAr ? 'المنتجات التالية' : 'Next items'} onClick={() => scrollRecent(isAr ? -1 : 1)}><ArrowRight className="size-4" aria-hidden="true" /></button>
          </div>
        </section>
      )}

      <ProductCompareBar
        items={compared.products}
        isAr={isAr}
        locale={locale}
        onRemove={compared.remove}
        onClear={() => { compared.clear(); setCompareNotice(null); }}
      />

      <ProductDetailsDialog
        detail={detail}
        galleryIndex={galleryIndex}
        onGalleryIndexChange={setGalleryIndex}
        onClose={() => setDetail(null)}
        onAddToCart={handleAddToCart}
        isAdding={Boolean(detail && addingId === detail.id)}
        isAr={isAr}
        locale={locale}
        isSaved={Boolean(detail && savedProducts.isSaved(detail.id))}
        onToggleSaved={detail => savedProducts.toggle({ id: detail.id, categoryId: detail.categoryId, categoryName: detail.categoryName, categorySlug: detail.categorySlug, name: detail.name, price: detail.price, currencyCode: detail.currencyCode, primaryImageUrl: [...detail.images].sort((a, b) => a.sortOrder - b.sortOrder)[0]?.imageUrl ?? null, isAvailable: detail.isAvailable, hasVariants: detail.hasVariants })}
        onOpenProduct={openProductPage}
      />
    </main>
  );
}
