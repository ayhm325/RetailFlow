import { useEffect, useRef, useState } from 'react';
import { CheckCircle2, ChevronLeft, ChevronRight, Package, RotateCcw } from 'lucide-react';
import type { ApiError } from '@/api/client';
import type {
  AuthenticatedUserDto,
  CatalogCategoryDto,
  CatalogProductDetailsDto,
  CatalogProductsResponse,
  CatalogSort,
  PublicStoreIdentityDto,
} from '@/api/contracts';
import { customerApi, storePublicApi } from '@/api/endpoints';
import { ApiErrorBanner } from '@/components/shared/ApiErrorBanner';
import { ProductDetailsDialog } from '@/components/storefront/ProductDetailsDialog';
import { StoreDiscoveryBar } from '@/components/storefront/StoreDiscoveryBar';
import { StoreIntroduction } from '@/components/storefront/StoreIntroduction';
import { StoreProductCard } from '@/components/storefront/StoreProductCard';
import { Button } from '@/components/ui/button';
import { Card, CardContent } from '@/components/ui/card';
import { Skeleton } from '@/components/ui/skeleton';
import { useAppPreferences } from '@/lib/app-preferences';
import { formatNumber } from '@/lib/format';

interface StorefrontPageProps {
  slug: string;
  store: PublicStoreIdentityDto | null;
  user: AuthenticatedUserDto | null;
  onNavigate: (to: string) => void;
}

export function StorefrontPage({ slug, store, user, onNavigate }: StorefrontPageProps) {
  const { isAr, locale } = useAppPreferences();
  const [categories, setCategories] = useState<CatalogCategoryDto[]>([]);
  const [products, setProducts] = useState<CatalogProductsResponse | null>(null);
  const [search, setSearch] = useState('');
  const [categorySlug, setCategorySlug] = useState<string>('all');
  const [sort, setSort] = useState<CatalogSort>('newest');
  const [page, setPage] = useState(1);
  const [settledKey, setSettledKey] = useState('');
  const [error, setError] = useState<ApiError | null>(null);
  const [feedback, setFeedback] = useState<string | null>(null);
  const [detail, setDetail] = useState<CatalogProductDetailsDto | null>(null);
  const [galleryIndex, setGalleryIndex] = useState(0);
  const [reloadTick, setReloadTick] = useState(0);
  const [addingId, setAddingId] = useState<string | null>(null);
  const [recentlyAddedId, setRecentlyAddedId] = useState<string | null>(null);
  const catalogSectionRef = useRef<HTMLDivElement | null>(null);

  const queryKey = `${slug}|${page}|${search}|${categorySlug}|${sort}|${reloadTick}`;
  const loading = settledKey !== queryKey;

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
    const controller = new AbortController();
    storePublicApi
      .getProducts(
        slug,
        {
          page,
          pageSize: 12,
          search: search || undefined,
          categorySlug: categorySlug === 'all' ? undefined : categorySlug,
          sort,
        },
        controller.signal
      )
      .then(res => {
        if (!controller.signal.aborted) {
          setProducts(res);
          setError(null);
        }
      })
      .catch(err => {
        if (!controller.signal.aborted) setError(err as ApiError);
      })
      .finally(() => {
        if (!controller.signal.aborted) setSettledKey(queryKey);
      });
    return () => controller.abort();
  }, [slug, page, search, categorySlug, sort, reloadTick, queryKey]);

  const handleAddToCart = async (productId: string) => {
    if (!user) {
      onNavigate(`/s/${encodeURIComponent(slug)}/auth`);
      return;
    }
    setAddingId(productId);
    setFeedback(null);
    setError(null);
    try {
      await customerApi.upsertCartItem(slug, { productId, quantity: 1 });
      setFeedback(isAr ? 'تمت إضافة المنتج إلى السلة.' : 'Item added to cart.');
      setRecentlyAddedId(productId);
      window.setTimeout(() => {
        setRecentlyAddedId(prev => (prev === productId ? null : prev));
      }, 2200);
    } catch (err) {
      setError(err as ApiError);
    } finally {
      setAddingId(null);
    }
  };

  const openDetails = async (productId: string) => {
    try {
      const res = await storePublicApi.getProductDetails(slug, productId);
      setGalleryIndex(0);
      setDetail(res);
    } catch (err) {
      setError(err as ApiError);
    }
  };

  const clearFilters = () => {
    setSearch('');
    setCategorySlug('all');
    setSort('newest');
    setPage(1);
  };

  const hasActiveFilters = Boolean(search.trim() || categorySlug !== 'all' || sort !== 'newest');

  return (
    <main className="mx-auto max-w-7xl space-y-6 px-4 py-6 sm:space-y-8 sm:px-6 sm:py-8">
      {store && (
        <StoreIntroduction
          store={store}
          isAr={isAr}
          locale={locale}
          totalCount={products?.totalCount}
          onBrowseCatalog={() => catalogSectionRef.current?.scrollIntoView({ behavior: 'smooth' })}
        />
      )}

      <ApiErrorBanner error={error} />
      {error && (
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

      <div ref={catalogSectionRef} className="space-y-6">
        <StoreDiscoveryBar
          isAr={isAr}
          locale={locale}
          categories={categories}
          categorySlug={categorySlug}
          onCategoryChange={nextSlug => {
            setCategorySlug(nextSlug);
            setPage(1);
          }}
          search={search}
          onSearchChange={val => {
            setSearch(val);
            setPage(1);
          }}
          sort={sort}
          onSortChange={val => {
            setSort(val);
            setPage(1);
          }}
          totalCount={products?.totalCount}
          hasActiveFilters={Boolean(hasActiveFilters && products && products.items.length > 0)}
          onClearFilters={clearFilters}
        />

        {loading ? (
          <div className="grid grid-cols-1 gap-5 sm:grid-cols-2 lg:grid-cols-3 lg:gap-6">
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
            <div className="grid grid-cols-1 gap-5 sm:grid-cols-2 lg:grid-cols-3 lg:gap-6">
              {products.items.map(item => (
                <StoreProductCard
                  key={item.id}
                  item={item}
                  isAr={isAr}
                  locale={locale}
                  isAdding={addingId === item.id}
                  isRecentlyAdded={recentlyAddedId === item.id}
                  onOpenDetails={openDetails}
                  onAddToCart={handleAddToCart}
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

      <ProductDetailsDialog
        detail={detail}
        galleryIndex={galleryIndex}
        onGalleryIndexChange={setGalleryIndex}
        onClose={() => setDetail(null)}
        onAddToCart={handleAddToCart}
        isAdding={Boolean(detail && addingId === detail.id)}
        isAr={isAr}
        locale={locale}
      />
    </main>
  );
}
