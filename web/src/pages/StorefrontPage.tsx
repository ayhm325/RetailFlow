import { useEffect, useState } from 'react';
import { Package, Search } from 'lucide-react';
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
  const [addingId, setAddingId] = useState<string | null>(null);
  const queryKey = `${slug}|${page}|${search}|${categorySlug}|${sort}`;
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
  }, [slug, page, search, categorySlug, sort, queryKey]);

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
      setDetail(res);
    } catch (err) {
      setError(err as ApiError);
    }
  };

  return (
    <main className="mx-auto max-w-7xl space-y-6 p-4 sm:p-6">
      {store && (
        <Card interactive>
          <CardHeader>
            <div className="flex flex-wrap items-center justify-between gap-2">
              <CardTitle className="text-xl">{store.storeName}</CardTitle>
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
            {store.publicAddress && <CardDescription>{store.publicAddress}</CardDescription>}
          </CardHeader>
        </Card>
      )}

      <ApiErrorBanner error={error} />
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
          <CardContent className="flex flex-col items-center gap-2 py-10 text-center text-muted-foreground">
            <Package className="size-8" aria-hidden="true" />
            <p className="font-medium">
              {isAr ? 'لا توجد منتجات مطابقة حالياً.' : 'No matching products found.'}
            </p>
          </CardContent>
        </Card>
      ) : (
        <>
          <div className="grid grid-cols-1 gap-4 sm:grid-cols-2 lg:grid-cols-3">
            {products.items.map(item => (
              <Card key={item.id} interactive className="justify-between">
                <CardHeader>
                  <div className="flex items-start justify-between gap-2">
                    <CardTitle className="text-base">{item.name}</CardTitle>
                    <Badge variant={item.isAvailable ? 'success' : 'warning'}>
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
              <div className="space-y-3 text-sm">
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
