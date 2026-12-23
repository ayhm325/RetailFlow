import { useEffect, useState, type FormEvent } from 'react';
import { ImagePlus, Trash2 } from 'lucide-react';
import type { ApiError } from '@/api/client';
import {
  ProductStatus,
  type MerchantProductDto,
  type MerchantProductImageDto,
} from '@/api/contracts';
import { merchantApi } from '@/api/endpoints';
import { ApiErrorBanner } from '@/components/shared/ApiErrorBanner';
import { ProductImage } from '@/components/shared/ProductImage';
import { Badge } from '@/components/ui/badge';
import { Button } from '@/components/ui/button';
import {
  Dialog,
  DialogContent,
  DialogDescription,
  DialogHeader,
  DialogTitle,
} from '@/components/ui/dialog';
import { Input } from '@/components/ui/input';
import { Label } from '@/components/ui/label';
import { NumericInput } from '@/components/ui/numeric-input';
import { useAppPreferences } from '@/lib/app-preferences';
import { formatNumber } from '@/lib/format';
import { isAbortError, toApiError } from '../merchant-labels';

interface ProductMediaDialogProps {
  slug: string;
  product: MerchantProductDto | null;
  onClose: () => void;
}

export function ProductMediaDialog({ slug, product, onClose }: ProductMediaDialogProps) {
  const { isAr, locale } = useAppPreferences();
  const [imageUrl, setImageUrl] = useState('');
  const [altText, setAltText] = useState('');
  const [sortOrderDraft, setSortOrderDraft] = useState<string | null>(null);
  const [urlError, setUrlError] = useState<string | null>(null);
  const [loadedMedia, setLoadedMedia] = useState<{
    productId: string;
    images: MerchantProductImageDto[];
  } | null>(null);
  const [submitting, setSubmitting] = useState(false);
  const [removingId, setRemovingId] = useState<string | null>(null);
  const [error, setError] = useState<ApiError | null>(null);
  const [failedProductId, setFailedProductId] = useState<string | null>(null);
  const [retryTick, setRetryTick] = useState(0);

  useEffect(() => {
    if (!product) {
      return;
    }
    const controller = new AbortController();
    merchantApi
      .getProductImages(slug, product.id, controller.signal)
      .then(images => {
        if (!controller.signal.aborted) {
          setLoadedMedia({ productId: product.id, images: Array.isArray(images) ? images : [] });
        }
      })
      .catch(err => {
        if (!controller.signal.aborted && !isAbortError(err)) {
          setFailedProductId(product.id);
          setError(toApiError(err, isAr ? 'تعذر تحميل صور المنتج.' : 'Failed to load product media.'));
        }
      });
    return () => controller.abort();
  }, [slug, product, isAr, retryTick]);

  const loadingImages = Boolean(product && loadedMedia?.productId !== product.id);
  const productImages =
    product && loadedMedia?.productId === product.id
      ? [...loadedMedia.images].sort((a, b) => a.sortOrder - b.sortOrder)
      : [];

  const allKnownSortOrders = productImages.map(img => img.sortOrder);
  const nextAvailableSortOrder =
    allKnownSortOrders.length > 0 ? Math.max(...allKnownSortOrders) + 1 : 0;
  const effectiveSortOrder = sortOrderDraft ?? String(nextAvailableSortOrder);
  const parsedSortOrder = Number.parseInt(effectiveSortOrder || '0', 10) || 0;
  const isDuplicateSortOrder =
    effectiveSortOrder.trim() !== '' && allKnownSortOrders.includes(parsedSortOrder);

  const handleAddImage = async (e: FormEvent) => {
    e.preventDefault();
    setUrlError(null);
    const trimmedUrl = imageUrl.trim();
    if (!product || !trimmedUrl) return;
    if (!/^https?:\/\//i.test(trimmedUrl)) {
      setUrlError(
        isAr
          ? 'رابط الصورة يجب أن يكون رابطاً كاملاً يبدأ بـ http:// أو https://.'
          : 'Image URL must be an absolute URL starting with http:// or https://.'
      );
      return;
    }
    setSubmitting(true);
    setError(null);
    try {
      const created = await merchantApi.addProductImage(slug, product.id, {
        imageUrl: trimmedUrl,
        sortOrder: parsedSortOrder,
        altText: altText.trim() || null,
      });
      setLoadedMedia(prev => ({
        productId: product.id,
        images: prev?.productId === product.id ? [...prev.images, created] : [created],
      }));
      setImageUrl('');
      setAltText('');
      setSortOrderDraft(null);
    } catch (err) {
      setError(toApiError(err, isAr ? 'تعذر تحديث صور المنتج.' : 'Failed to update product media.'));
    } finally {
      setSubmitting(false);
    }
  };

  const handleRemoveImage = async (imageId: string) => {
    if (!product) return;
    setRemovingId(imageId);
    setError(null);
    try {
      await merchantApi.removeProductImage(slug, product.id, imageId);
      setLoadedMedia(prev =>
        prev?.productId === product.id
          ? { productId: product.id, images: prev.images.filter(img => img.id !== imageId) }
          : prev
      );
    } catch (err) {
      setError(toApiError(err, isAr ? 'تعذر حذف الصورة.' : 'Failed to remove product image.'));
    } finally {
      setRemovingId(null);
    }
  };

  return (
    <Dialog
      open={Boolean(product)}
      onOpenChange={open => {
        if (!open) {
          setSortOrderDraft(null);
          setError(null);
          setUrlError(null);
          onClose();
        }
      }}
    >
      <DialogContent className="rf-merchant-portal max-h-[90vh] overflow-y-auto sm:max-w-xl">
        {product && (
          <>
            <DialogHeader>
              <DialogTitle className="flex items-center gap-2">
                <ImagePlus className="size-5 text-primary" aria-hidden="true" />
                <span>{isAr ? `صور المنتج: ${product.name}` : `Product Media: ${product.name}`}</span>
              </DialogTitle>
              <DialogDescription>
                {isAr
                  ? 'أضف روابط الصور والنص البديل وترتيب العرض (الترتيب 0 هو الصورة الرئيسية).'
                  : 'Add image URLs, alt text, and display order (sort order 0 is the primary image).'}
              </DialogDescription>
            </DialogHeader>

            <ApiErrorBanner error={error} />
            {urlError && (
              <p role="alert" className="text-xs font-medium text-destructive">
                {urlError}
              </p>
            )}

            {failedProductId === product.id ? (
              <div role="alert" className="space-y-2">
                <p className="text-sm text-destructive">{isAr ? 'تعذر تحميل الصور. أعد المحاولة قبل إدارة الصور.' : 'Could not load images. Retry before managing product media.'}</p>
                <Button type="button" variant="outline" onClick={() => { setFailedProductId(null); setError(null); setRetryTick(value => value + 1); }}>
                  {isAr ? 'إعادة المحاولة' : 'Retry'}
                </Button>
              </div>
            ) : loadingImages ? null : product.status === ProductStatus.Archived ? (
              <p className="rounded-[var(--radius-control)] border border-warn-ink/30 bg-warn-bg px-3 py-2 text-xs text-warn-ink">
                {isAr
                  ? 'لا يمكن إضافة صور لمنتج مؤرشف. حوّله إلى مسودة أولاً.'
                  : 'Cannot add images to an archived product. Move it to Draft first.'}
              </p>
            ) : (
              <form onSubmit={handleAddImage} className="space-y-3 rounded-[var(--radius-control)] border border-border/70 p-3">
                <div className="space-y-1.5">
                  <Label htmlFor="mProdImgUrl">{isAr ? 'رابط الصورة' : 'Image URL'}</Label>
                  <Input
                    id="mProdImgUrl"
                    value={imageUrl}
                    onChange={e => setImageUrl(e.target.value)}
                    placeholder="https://example.com/product.jpg"
                    required
                  />
                </div>
                <div className="grid grid-cols-1 gap-3 sm:grid-cols-3">
                  <div className="space-y-1.5 sm:col-span-2">
                    <Label htmlFor="mProdImgAlt">{isAr ? 'النص البديل (Alt Text)' : 'Alt Text'}</Label>
                    <Input
                      id="mProdImgAlt"
                      value={altText}
                      onChange={e => setAltText(e.target.value)}
                    />
                  </div>
                  <div className="space-y-1.5">
                    <Label htmlFor="mProdImgSort">{isAr ? 'الترتيب' : 'Sort Order'}</Label>
                    <NumericInput
                      id="mProdImgSort"
                      allowDecimal={false}
                      value={effectiveSortOrder}
                      onValueChange={setSortOrderDraft}
                    />
                    {isDuplicateSortOrder && (
                      <p className="text-[11px] text-warn-ink">
                        {isAr
                          ? 'هذا الترتيب مستخدم بالفعل لصورة أخرى.'
                          : 'This sort order is already used by another image.'}
                      </p>
                    )}
                  </div>
                </div>
                {imageUrl.trim() && (
                  <div className="max-w-[200px]">
                    <ProductImage
                      src={imageUrl.trim()}
                      alt={altText.trim() || product.name}
                      emptyLabel={isAr ? 'معاينة' : 'Preview'}
                      unavailableLabel={isAr ? 'تعذر معاينة الرابط' : 'Preview unavailable'}
                    />
                  </div>
                )}
                <Button type="submit" size="sm" disabled={submitting || !imageUrl.trim() || isDuplicateSortOrder || parsedSortOrder < 0}>
                  {submitting
                    ? isAr
                      ? 'جارٍ الإضافة...'
                      : 'Adding...'
                    : isAr
                      ? 'إضافة صورة'
                      : 'Add Image'}
                </Button>
              </form>
            )}

            {failedProductId === product.id ? null : loadingImages ? (
              <p className="py-4 text-center text-xs text-muted-foreground">
                {isAr ? 'جارٍ تحميل صور المنتج...' : 'Loading product images...'}
              </p>
            ) : productImages.length === 0 ? (
              <p className="py-4 text-center text-xs text-muted-foreground">
                {isAr ? 'لا توجد صور مضافة لهذا المنتج حتى الآن.' : 'No images added for this product yet.'}
              </p>
            ) : (
              <div className="space-y-2">
                <p className="text-xs font-semibold text-muted-foreground">
                  {isAr ? 'صور المنتج الحالية' : 'Product Images'}
                </p>
                <div className="grid grid-cols-1 gap-3 sm:grid-cols-2">
                  {productImages.map(img => (
                    <div
                      key={img.id}
                      className="space-y-2 rounded-[var(--radius-control)] border border-border/70 p-2.5"
                    >
                      <ProductImage
                        src={img.imageUrl}
                        alt={img.altText || product.name}
                        emptyLabel={isAr ? 'لا توجد صورة' : 'No image'}
                        unavailableLabel={isAr ? 'تعذر التحميل' : 'Image unavailable'}
                      />
                      <div className="flex items-center justify-between gap-2">
                        <Badge variant="outline">
                          {isAr ? 'الترتيب' : 'Order'}: {formatNumber(img.sortOrder, locale)}
                        </Badge>
                        <Button
                          type="button"
                          size="sm"
                          variant="destructive"
                          disabled={removingId === img.id}
                          onClick={() => void handleRemoveImage(img.id)}
                        >
                          <Trash2 className="size-3.5" aria-hidden="true" />
                          <span>{isAr ? 'حذف' : 'Remove'}</span>
                        </Button>
                      </div>
                    </div>
                  ))}
                </div>
              </div>
            )}
          </>
        )}
      </DialogContent>
    </Dialog>
  );
}
