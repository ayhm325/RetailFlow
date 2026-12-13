import { useEffect, useState, type FormEvent } from 'react';
import { ImagePlus, Trash2 } from 'lucide-react';
import type { ApiError } from '@/api/client';
import {
  ProductStatus,
  type CatalogProductImageDto,
  type MerchantProductDto,
  type MerchantProductImageDto,
} from '@/api/contracts';
import { merchantApi, storePublicApi } from '@/api/endpoints';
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
import { toApiError } from './merchant-labels';

interface ProductMediaDialogProps {
  slug: string;
  product: MerchantProductDto | null;
  onClose: () => void;
}

export function ProductMediaDialog({ slug, product, onClose }: ProductMediaDialogProps) {
  const { isAr, locale } = useAppPreferences();
  const [imageUrl, setImageUrl] = useState('');
  const [altText, setAltText] = useState('');
  const [sortOrder, setSortOrder] = useState('0');
  const [urlError, setUrlError] = useState<string | null>(null);
  const [loadedPublic, setLoadedPublic] = useState<{
    productId: string;
    images: CatalogProductImageDto[];
  } | null>(null);
  const [addedImages, setAddedImages] = useState<MerchantProductImageDto[]>([]);
  const [submitting, setSubmitting] = useState(false);
  const [removingId, setRemovingId] = useState<string | null>(null);
  const [error, setError] = useState<ApiError | null>(null);

  useEffect(() => {
    if (!product || product.status !== ProductStatus.Published) {
      return;
    }
    const controller = new AbortController();
    storePublicApi
      .getProductDetails(slug, product.id, controller.signal)
      .then(res => {
        if (!controller.signal.aborted) {
          setLoadedPublic({ productId: product.id, images: res.images ?? [] });
        }
      })
      .catch(() => {
        if (!controller.signal.aborted) {
          setLoadedPublic({ productId: product.id, images: [] });
        }
      });
    return () => controller.abort();
  }, [slug, product]);

  const existingPublicImages =
    product &&
    product.status === ProductStatus.Published &&
    loadedPublic?.productId === product.id
      ? loadedPublic.images
      : [];

  const productImages = product
    ? addedImages.filter(img => img.productId === product.id).sort((a, b) => a.sortOrder - b.sortOrder)
    : [];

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
        imageUrl: imageUrl.trim(),
        sortOrder: Number.parseInt(sortOrder || '0', 10) || 0,
        altText: altText.trim() || null,
      });
      setAddedImages(prev => [...prev, created]);
      setImageUrl('');
      setAltText('');
      setSortOrder(String(productImages.length + 1));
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
      setAddedImages(prev => prev.filter(img => img.id !== imageId));
    } catch (err) {
      setError(toApiError(err, isAr ? 'تعذر تحديث صور المنتج.' : 'Failed to update product media.'));
    } finally {
      setRemovingId(null);
    }
  };

  return (
    <Dialog open={Boolean(product)} onOpenChange={open => !open && onClose()}>
      <DialogContent className="max-h-[90vh] overflow-y-auto sm:max-w-xl">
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

            {product.status === ProductStatus.Archived ? (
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
                      value={sortOrder}
                      onValueChange={setSortOrder}
                    />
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
                <Button type="submit" size="sm" disabled={submitting || !imageUrl.trim()}>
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

            {productImages.length === 0 && existingPublicImages.length === 0 ? (
              <p className="py-4 text-center text-xs text-muted-foreground">
                {isAr ? 'لا توجد صور مضافة لهذا المنتج حتى الآن.' : 'No images added for this product yet.'}
              </p>
            ) : null}

            {existingPublicImages.length > 0 && (
              <div className="space-y-2">
                <p className="text-xs font-semibold text-muted-foreground">
                  {isAr
                    ? 'الصور المنشورة الحالية (للمعاينة — عقد التاجر لا يعيد معرّفات الحذف للصور السابقة)'
                    : 'Current published images (preview — merchant DTO does not expose prior image IDs)'}
                </p>
                <div className="grid grid-cols-1 gap-3 sm:grid-cols-2">
                  {existingPublicImages.map((img, idx) => (
                    <div
                      key={`${img.imageUrl}-${idx}`}
                      className="space-y-1.5 rounded-[var(--radius-control)] border border-border/70 p-2.5"
                    >
                      <ProductImage
                        src={img.imageUrl}
                        alt={img.altText || product.name}
                        emptyLabel={isAr ? 'لا توجد صورة' : 'No image'}
                        unavailableLabel={isAr ? 'تعذر التحميل' : 'Image unavailable'}
                      />
                      <Badge variant="outline">
                        {isAr ? 'الترتيب' : 'Order'}: {formatNumber(img.sortOrder, locale)}
                      </Badge>
                    </div>
                  ))}
                </div>
              </div>
            )}

            {productImages.length > 0 && (
              <div className="space-y-2">
                <p className="text-xs font-semibold text-muted-foreground">
                  {isAr ? 'الصور المضافة في هذه الجلسة' : 'Images added in this session'}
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
