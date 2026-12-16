import { useRef, useState } from 'react';
import { ArrowLeft, Heart, Trash2 } from 'lucide-react';
import type { ApiError } from '@/api/client';
import type { AuthenticatedUserDto, CatalogProductDetailsDto, PublicStoreIdentityDto } from '@/api/contracts';
import { customerApi, storePublicApi } from '@/api/endpoints';
import { ApiErrorBanner } from '@/components/shared/ApiErrorBanner';
import { StoreBreadcrumbs } from '@/components/shared/StoreBreadcrumbs';
import { ProductDetailsDialog } from '@/features/storefront/components/ProductDetailsDialog';
import { StoreProductCard } from '@/features/storefront/components/StoreProductCard';
import { Button } from '@/components/ui/button';
import { Card, CardContent } from '@/components/ui/card';
import { useAppPreferences } from '@/lib/app-preferences';
import { useSavedProducts } from '@/features/storefront/state/saved-products';
import { notifyCartUpdated } from '@/state/store-events';
import { addGuestCartItem } from '@/features/cart';
import { completeCartAddOperation, getCartAddOperationId, releaseRejectedCartAddOperation } from '@/features/cart/state/cart-add-operation';
import { rememberProductImage } from '@/features/catalog';

interface SavedItemsPageProps {
  slug: string;
  store: PublicStoreIdentityDto | null;
  user: AuthenticatedUserDto | null;
  onNavigate: (to: string) => void;
}

export function SavedItemsPage({ slug, store, user, onNavigate }: SavedItemsPageProps) {
  const { isAr, locale } = useAppPreferences();
  const saved = useSavedProducts(slug, user);
  const [detail, setDetail] = useState<CatalogProductDetailsDto | null>(null);
  const [galleryIndex, setGalleryIndex] = useState(0);
  const [addingId, setAddingId] = useState<string | null>(null);
  const [recentlyAddedId, setRecentlyAddedId] = useState<string | null>(null);
  const [error, setError] = useState<ApiError | null>(null);
  const inFlightAddRef = useRef(new Set<string>());

  const openDetails = async (productId: string) => {
    try {
      const result = await storePublicApi.getProductDetails(slug, productId);
      setGalleryIndex(0);
      setDetail(result);
    } catch (err) {
      setError(err as ApiError);
    }
  };

  const addToCart = async (productId: string) => {
    const product = saved.products.find(item => item.id === productId);
    if (product) rememberProductImage(slug, product);
    if (product?.hasVariants) {
      await openDetails(productId);
      return;
    }
    if (inFlightAddRef.current.has(productId)) return;
    inFlightAddRef.current.add(productId);
    if (!user) {
      try {
        if (product) {
          addGuestCartItem(slug, product, 1);
          setRecentlyAddedId(productId);
          window.setTimeout(() => setRecentlyAddedId(current => current === productId ? null : current), 2200);
        }
      } finally { inFlightAddRef.current.delete(productId); }
      return;
    }
    setAddingId(productId);
    setError(null);
    const operationLineKey = `${slug}:${user.userId}:${productId}:simple`;
    try {
      await customerApi.addCartItem(slug, { productId, quantity: 1 }, getCartAddOperationId(operationLineKey));
      completeCartAddOperation(operationLineKey);
      notifyCartUpdated(slug);
      setRecentlyAddedId(productId);
      window.setTimeout(() => setRecentlyAddedId(current => current === productId ? null : current), 2200);
    } catch (err) {
      releaseRejectedCartAddOperation(operationLineKey, err);
      setError(err as ApiError);
    } finally {
      setAddingId(null);
      inFlightAddRef.current.delete(productId);
    }
  };

  return (
    <main className="rf-storefront-page mx-auto space-y-7 sm:space-y-9">
      <StoreBreadcrumbs slug={slug} current={isAr ? 'المنتجات المحفوظة' : 'Saved items'} onNavigate={onNavigate} />
      <section className="rf-page-heading">
        <div className="rf-page-heading__icon"><Heart className="size-6" /></div>
        <div className="min-w-0 flex-1">
          <p className="rf-page-heading__eyebrow">{isAr ? 'قائمتك الشخصية' : 'YOUR PERSONAL LIST'}</p>
          <h1>{isAr ? 'المنتجات المحفوظة' : 'Saved items'}</h1>
          <p>{isAr ? 'احتفظ بالمنتجات التي أعجبتك للعودة إليها لاحقاً.' : 'Keep the products you like close, and come back to them whenever you are ready.'}</p>
        </div>
        <span className="rf-page-heading__count">{saved.count} {isAr ? 'منتج' : 'items'}</span>
      </section>

      <ApiErrorBanner error={error} />

      {saved.products.length === 0 ? (
        <Card>
          <CardContent className="flex flex-col items-center gap-4 py-16 text-center">
            <div className="flex size-16 items-center justify-center rounded-full border border-primary/15 bg-primary/5 text-primary"><Heart className="size-7" /></div>
            <div className="space-y-1.5"><h2 className="text-lg font-bold">{isAr ? 'قائمتك فارغة حالياً' : 'Your saved list is empty'}</h2><p className="max-w-md text-sm text-muted-foreground">{isAr ? 'استخدم رمز القلب على بطاقة المنتج لحفظ المنتجات التي تريد الرجوع إليها.' : 'Use the heart on any product card to save products you want to revisit.'}</p></div>
            <Button onClick={() => onNavigate(`/s/${encodeURIComponent(slug)}`)} className="gap-2">{isAr ? 'استكشف المنتجات' : 'Explore products'} <ArrowLeft className="size-4 rtl:rotate-180" /></Button>
          </CardContent>
        </Card>
      ) : (
        <>
          <div className="flex flex-wrap items-center justify-between gap-3">
            <p className="text-sm text-muted-foreground">{isAr ? `لديك ${saved.count} منتج محفوظ في هذا المتصفح.` : `${saved.count} products saved in this browser.`}</p>
            <Button size="sm" variant="outline" className="gap-2" onClick={saved.clear}><Trash2 className="size-3.5" />{isAr ? 'مسح القائمة' : 'Clear list'}</Button>
          </div>
          <div className="rf-product-grid">
            {saved.products.map(item => (
              <StoreProductCard
                key={item.id}
                item={item}
                isAr={isAr}
                locale={locale}
                isAdding={addingId === item.id}
                isRecentlyAdded={recentlyAddedId === item.id}
                isSaved
                onToggleSaved={saved.toggle}
                onOpenDetails={openDetails}
                onOpenPage={productId => onNavigate(`/s/${encodeURIComponent(slug)}/products/${encodeURIComponent(productId)}`)}
                productHref={`/s/${encodeURIComponent(slug)}/products/${encodeURIComponent(item.id)}`}
                onAddToCart={addToCart}
                newProductBadgeDays={store?.newProductBadgeDays}
                minDiscountBadgePercent={store?.minDiscountBadgePercent}
              />
            ))}
          </div>
        </>
      )}

      <ProductDetailsDialog
        detail={detail}
        galleryIndex={galleryIndex}
        onGalleryIndexChange={setGalleryIndex}
        onClose={() => setDetail(null)}
        onAddToCart={addToCart}
        onOpenProduct={productId => onNavigate(`/s/${encodeURIComponent(slug)}/products/${encodeURIComponent(productId)}`)}
        isAdding={Boolean(detail && addingId === detail.id)}
        isAr={isAr}
        locale={locale}
        isSaved={Boolean(detail && saved.isSaved(detail.id))}
        onToggleSaved={detail => saved.toggle({ id: detail.id, categoryId: detail.categoryId, categoryName: detail.categoryName, categorySlug: detail.categorySlug, name: detail.name, price: detail.price, currencyCode: detail.currencyCode, primaryImageUrl: [...detail.images].sort((a, b) => a.sortOrder - b.sortOrder)[0]?.imageUrl ?? null, isAvailable: detail.isAvailable, hasVariants: detail.hasVariants })}
      />
      {store?.storeName && <span className="sr-only">{store.storeName}</span>}
    </main>
  );
}
