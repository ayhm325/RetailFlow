import { useEffect, useState } from 'react';
import { CheckCircle2, ChevronLeft, ChevronRight, Mail, MapPin, Package, Phone, RotateCcw, Search, XCircle } from 'lucide-react';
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
import { ProductImage } from '@/components/shared/ProductImage';
import { Badge } from '@/components/ui/badge';
import { Button } from '@/components/ui/button';
import { Card, CardContent, CardDescription, CardFooter, CardHeader, CardTitle } from '@/components/ui/card';
import {
  Dialog,
  DialogContent,
  DialogDescription,
  DialogHeader,
  DialogTitle,
} from '@/components/ui/dialog';
import { Input } from '@/components/ui/input';
import {
  Select,
  SelectContent,
  SelectItem,
  SelectTrigger,
  SelectValue,
} from '@/components/ui/select';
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
  const [logoFailed, setLogoFailed] = useState(false);
  const [reloadTick, setReloadTick] = useState(0);
  const [addingId, setAddingId] = useState<string | null>(null);
  const queryKey = `${slug}|${page}|${search}|${categorySlug}|${sort}|${reloadTick}`;
  const loading = settledKey !== queryKey;

  const safePrimaryColor =
    store?.primaryColor && /^#[0-9a-fA-F]{3,8}$/.test(store.primaryColor.trim())
      ? store.primaryColor.trim()
      : null;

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

  const sortedGalleryImages = detail
    ? [...detail.images].sort((a, b) => a.sortOrder - b.sortOrder)
    : [];
  const activeGalleryImage = sortedGalleryImages[galleryIndex] ?? null;
  const hasActiveFilters = Boolean(search.trim() || categorySlug !== 'all' || sort !== 'newest');

  return (
    <main className="mx-auto max-w-7xl space-y-6 p-4 sm:p-6">
      {store && (
        <Card
          interactive
          style={safePrimaryColor ? { borderTopWidth: '4px', borderTopColor: safePrimaryColor } : undefined}
        >
          <CardHeader>
            <div className="flex flex-wrap items-center justify-between gap-3">
              <div className="flex items-center gap-3">
                {store.logoUrl && !logoFailed ? (
                  <img
                    src={store.logoUrl}
                    alt={store.storeName}
                    onError={() => setLogoFailed(true)}
                    className="size-12 rounded-[var(--radius-control)] border border-border object-cover"
                  />
                ) : (
                  <div
                    className="flex size-12 items-center justify-center rounded-[var(--radius-control)] border border-border bg-primary/10 text-base font-bold text-primary"
                    style={safePrimaryColor ? { backgroundColor: `${safePrimaryColor}1a`, color: safePrimaryColor } : undefined}
                    aria-hidden="true"
                  >
                    {store.storeName.trim().slice(0, 1).toUpperCase()}
                  </div>
                )}
                <div>
                  <CardTitle className="text-xl">{store.storeName}</CardTitle>
                  {store.publicAddress && (
                    <CardDescription className="mt-0.5 flex items-center gap-1">
                      <MapPin className="size-3.5 shrink-0" aria-hidden="true" />
                      <span>{store.publicAddress}</span>
                    </CardDescription>
                  )}
                </div>
              </div>
              <div className="flex flex-wrap gap-2">
                {store.deliveryEnabled && (
                  <Badge variant="success">{isAr ? 'توصيل متاح' : 'Delivery Enabled'}</Badge>
                )}
                {store.pickupEnabled && (
                  <Badge variant="secondary">{isAr ? 'استلام من المتجر' : 'Pickup Enabled'}</Badge>
                )}
                <Badge variant="outline">
                  <bdi dir="ltr">{store.currencyCode}</bdi>
                </Badge>
              </div>
            </div>
            {(store.contactEmail || store.contactPhone) && (
              <div className="mt-2 flex flex-wrap gap-4 text-xs text-muted-foreground">
                {store.contactPhone && (
                  <span className="inline-flex items-center gap-1">
                    <Phone className="size-3.5" aria-hidden="true" />
                    <bdi dir="ltr">{store.contactPhone}</bdi>
                  </span>
                )}
                {store.contactEmail && (
                  <span className="inline-flex items-center gap-1">
                    <Mail className="size-3.5" aria-hidden="true" />
                    <bdi dir="ltr">{store.contactEmail}</bdi>
                  </span>
                )}
              </div>
            )}
          </CardHeader>
        </Card>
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
          className="rounded-[var(--radius-control)] border border-ok-ink/25 bg-ok-bg px-4 py-2.5 text-sm font-semibold text-ok-ink"
        >
          {feedback}
        </div>
      )}

      <div className="flex flex-wrap items-center gap-3">
        <div className="relative min-w-[220px] flex-1">
          <Search
            className="pointer-events-none absolute top-1/2 start-3 size-4 -translate-y-1/2 text-muted-foreground"
            aria-hidden="true"
          />
          <Input
            aria-label={isAr ? 'البحث في المنتجات' : 'Search products'}
            placeholder={isAr ? 'ابحث عن منتج...' : 'Search products...'}
            value={search}
            onChange={e => {
              setSearch(e.target.value);
              setPage(1);
            }}
            className="ps-9"
          />
        </div>

        <Select
          value={categorySlug}
          onValueChange={val => {
            setCategorySlug(val);
            setPage(1);
          }}
        >
          <SelectTrigger className="w-[190px]" aria-label={isAr ? 'التصنيف' : 'Category'}>
            <SelectValue placeholder={isAr ? 'كل التصنيفات' : 'All Categories'} />
          </SelectTrigger>
          <SelectContent>
            <SelectItem value="all">{isAr ? 'كل التصنيفات' : 'All Categories'}</SelectItem>
            {categories.map(c => (
              <SelectItem key={c.id} value={c.slug}>
                {c.name}
              </SelectItem>
            ))}
          </SelectContent>
        </Select>

        <Select value={sort} onValueChange={val => setSort(val as CatalogSort)}>
          <SelectTrigger className="w-[180px]" aria-label={isAr ? 'الترتيب' : 'Sort'}>
            <SelectValue />
          </SelectTrigger>
          <SelectContent>
            <SelectItem value="newest">{isAr ? 'الأحدث' : 'Newest'}</SelectItem>
            <SelectItem value="price_asc">{isAr ? 'السعر: الأقل أولاً' : 'Price: Low to High'}</SelectItem>
            <SelectItem value="price_desc">{isAr ? 'السعر: الأعلى أولاً' : 'Price: High to Low'}</SelectItem>
            <SelectItem value="name_asc">{isAr ? 'الاسم: أ-ي' : 'Name: A-Z'}</SelectItem>
            <SelectItem value="name_desc">{isAr ? 'الاسم: ي-أ' : 'Name: Z-A'}</SelectItem>
          </SelectContent>
        </Select>
      </div>

      {loading ? (
        <div className="grid grid-cols-1 gap-4 sm:grid-cols-2 lg:grid-cols-3">
          {[1, 2, 3].map(n => (
            <Card key={n} className="h-44 animate-pulse opacity-65" />
          ))}
        </div>
      ) : !products || products.items.length === 0 ? (
        <Card>
          <CardContent className="flex flex-col items-center gap-3 py-10 text-center text-muted-foreground">
            <Package className="size-8" aria-hidden="true" />
            <p className="font-medium">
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
              <Button
                size="sm"
                variant="outline"
                onClick={() => {
                  setSearch('');
                  setCategorySlug('all');
                  setSort('newest');
                  setPage(1);
                }}
              >
                {isAr ? 'مسح الفلاتر' : 'Clear Filters'}
              </Button>
            )}
          </CardContent>
        </Card>
      ) : (
        <>
          <div className="grid grid-cols-1 gap-4 sm:grid-cols-2 lg:grid-cols-3">
            {products.items.map(item => (
              <Card key={item.id} interactive className="justify-between">
                <CardHeader className="space-y-3">
                  <ProductImage
                    src={item.primaryImageUrl}
                    alt={item.name}
                    emptyLabel={isAr ? 'لا توجد صورة' : 'No image'}
                    unavailableLabel={isAr ? 'تعذر تحميل الصورة' : 'Image unavailable'}
                  />
                  <div className="flex items-start justify-between gap-2">
                    <CardTitle className="text-base">{item.name}</CardTitle>
                    <Badge variant={item.isAvailable ? 'success' : 'warning'} className="shrink-0 gap-1">
                      {item.isAvailable ? (
                        <CheckCircle2 className="size-3" aria-hidden="true" />
                      ) : (
                        <XCircle className="size-3" aria-hidden="true" />
                      )}
                      {item.isAvailable
                        ? isAr
                          ? 'متوفر'
                          : 'In Stock'
                        : isAr
                          ? 'غير متوفر'
                          : 'Out of Stock'}
                    </Badge>
                  </div>
                  <CardDescription>{item.categoryName}</CardDescription>
                </CardHeader>
                <CardContent>
                  <p className="text-lg font-bold text-primary">
                    {formatNumber(item.price, locale)} <bdi dir="ltr">{item.currencyCode}</bdi>
                  </p>
                </CardContent>
                <CardFooter className="justify-between">
                  <Button size="sm" variant="outline" onClick={() => openDetails(item.id)}>
                    {isAr ? 'التفاصيل' : 'Details'}
                  </Button>
                  <Button
                    size="sm"
                    disabled={!item.isAvailable || addingId === item.id}
                    onClick={() => handleAddToCart(item.id)}
                  >
                    {addingId === item.id
                      ? isAr
                        ? 'جارٍ الإضافة...'
                        : 'Adding...'
                      : isAr
                        ? 'أضف للسلة'
                        : 'Add to Cart'}
                  </Button>
                </CardFooter>
              </Card>
            ))}
          </div>

          {products.totalPages > 1 && (
            <div className="flex items-center justify-center gap-3">
              <Button
                size="sm"
                variant="outline"
                disabled={page <= 1}
                onClick={() => setPage(p => Math.max(1, p - 1))}
              >
                {isAr ? 'السابق' : 'Previous'}
              </Button>
              <span className="text-sm font-medium">
                {formatNumber(page, locale)} / {formatNumber(products.totalPages, locale)}
              </span>
              <Button
                size="sm"
                variant="outline"
                disabled={page >= products.totalPages}
                onClick={() => setPage(p => p + 1)}
              >
                {isAr ? 'التالي' : 'Next'}
              </Button>
            </div>
          )}
        </>
      )}

      <Dialog open={Boolean(detail)} onOpenChange={open => !open && setDetail(null)}>
        <DialogContent>
          {detail && (
            <>
              <DialogHeader>
                <DialogTitle>{detail.name}</DialogTitle>
                <DialogDescription>{detail.categoryName}</DialogDescription>
              </DialogHeader>
              <div
                className="space-y-3 text-sm"
                onKeyDown={e => {
                  if (sortedGalleryImages.length <= 1) return;
                  if (e.key === 'ArrowRight') {
                    e.preventDefault();
                    setGalleryIndex(i =>
                      isAr
                        ? (i - 1 + sortedGalleryImages.length) % sortedGalleryImages.length
                        : (i + 1) % sortedGalleryImages.length
                    );
                  } else if (e.key === 'ArrowLeft') {
                    e.preventDefault();
                    setGalleryIndex(i =>
                      isAr
                        ? (i + 1) % sortedGalleryImages.length
                        : (i - 1 + sortedGalleryImages.length) % sortedGalleryImages.length
                    );
                  }
                }}
              >
                <ProductImage
                  src={activeGalleryImage?.imageUrl}
                  alt={activeGalleryImage?.altText?.trim() || detail.name}
                  emptyLabel={isAr ? 'لا توجد صور لهذا المنتج' : 'No images for this product'}
                  unavailableLabel={isAr ? 'تعذر تحميل الصورة' : 'Image unavailable'}
                />
                {sortedGalleryImages.length > 1 && (
                  <div className="space-y-2">
                    <div className="flex items-center justify-between gap-2">
                      <Button
                        type="button"
                        size="sm"
                        variant="outline"
                        aria-label={isAr ? 'الصورة السابقة' : 'Previous image'}
                        onClick={() =>
                          setGalleryIndex(i => (i - 1 + sortedGalleryImages.length) % sortedGalleryImages.length)
                        }
                      >
                        <ChevronLeft className="size-4 rtl:rotate-180" aria-hidden="true" />
                      </Button>
                      <span className="text-xs text-muted-foreground">
                        {formatNumber(galleryIndex + 1, locale)} / {formatNumber(sortedGalleryImages.length, locale)}
                      </span>
                      <Button
                        type="button"
                        size="sm"
                        variant="outline"
                        aria-label={isAr ? 'الصورة التالية' : 'Next image'}
                        onClick={() => setGalleryIndex(i => (i + 1) % sortedGalleryImages.length)}
                      >
                        <ChevronRight className="size-4 rtl:rotate-180" aria-hidden="true" />
                      </Button>
                    </div>
                    <div className="flex flex-wrap gap-2">
                      {sortedGalleryImages.map((img, idx) => (
                        <button
                          key={`${img.imageUrl}-${idx}`}
                          type="button"
                          onClick={() => setGalleryIndex(idx)}
                          aria-label={
                            img.altText?.trim() ||
                            (isAr ? `عرض الصورة ${formatNumber(idx + 1, locale)}` : `View image ${idx + 1}`)
                          }
                          aria-pressed={idx === galleryIndex}
                          className={`size-12 overflow-hidden rounded-[var(--radius-control)] border transition ${
                            idx === galleryIndex
                              ? 'border-primary ring-2 ring-primary/30'
                              : 'border-border opacity-75 hover:opacity-100'
                          }`}
                        >
                          <img
                            src={img.imageUrl}
                            alt=""
                            className="h-full w-full object-cover"
                          />
                        </button>
                      ))}
                    </div>
                  </div>
                )}
                {detail.sku && (
                  <p className="text-muted-foreground">
                    SKU: <bdi dir="ltr">{detail.sku}</bdi>
                  </p>
                )}
                <p>{detail.description || (isAr ? 'لا يوجد وصف إضافي.' : 'No description provided.')}</p>
                <p className="text-base font-bold text-primary">
                  {formatNumber(detail.price, locale)} <bdi dir="ltr">{detail.currencyCode}</bdi>
                </p>
                <Button
                  className="w-full"
                  disabled={!detail.isAvailable}
                  onClick={() => {
                    const id = detail.id;
                    setDetail(null);
                    handleAddToCart(id);
                  }}
                >
                  {isAr ? 'إضافة إلى السلة' : 'Add to Cart'}
                </Button>
              </div>
            </>
          )}
        </DialogContent>
      </Dialog>
    </main>
  );
}
