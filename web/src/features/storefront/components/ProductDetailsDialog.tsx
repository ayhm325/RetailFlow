import { useState } from 'react';
import { CheckCircle2, ChevronLeft, ChevronRight, Heart, ShoppingBag, XCircle } from 'lucide-react';
import type { CatalogProductDetailsDto } from '@/api/contracts';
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
import { useCardTiltPhysics } from '@/features/storefront/components/useCardTiltPhysics';
import { formatMoneyAmount, formatNumber } from '@/lib/format';
import { cn } from 'cn';

interface ProductDetailsDialogProps {
  detail: CatalogProductDetailsDto | null;
  galleryIndex: number;
  onGalleryIndexChange: (updater: (prev: number) => number) => void;
  onClose: () => void;
  onAddToCart: (productId: string) => void;
  onOpenProduct?: (productId: string) => void;
  isAdding: boolean;
  isAr: boolean;
  locale: string;
  isSaved?: boolean;
  onToggleSaved?: (detail: CatalogProductDetailsDto) => void;
}

export function ProductDetailsDialog({
  detail,
  galleryIndex,
  onGalleryIndexChange,
  onClose,
  onAddToCart,
  onOpenProduct,
  isAdding,
  isAr,
  locale,
  isSaved = false,
  onToggleSaved,
}: ProductDetailsDialogProps) {
  const [dialogEl, setDialogEl] = useState<HTMLDivElement | null>(null);
  const isStorefront = typeof document !== 'undefined' && Boolean(document.querySelector('.rf-app-shell--storefront'));

  useCardTiltPhysics(dialogEl, {
    enabled: isStorefront && Boolean(detail),
    tiltStrength: 7,
    parallaxDepth: 8,
  });

  const sortedGalleryImages = detail
    ? [...detail.images].sort((a, b) => a.sortOrder - b.sortOrder)
    : [];
  const activeGalleryImage = sortedGalleryImages[galleryIndex] ?? null;

  const handleActionClick = () => {
    if (!detail) return;
    const id = detail.id;
    onClose();
    if (detail.hasVariants) {
      onOpenProduct?.(id);
      return;
    }
    onAddToCart(id);
  };

  return (
    <Dialog open={Boolean(detail)} onOpenChange={open => !open && onClose()}>
      <DialogContent
        ref={setDialogEl}
        className={cn(
          'rf-product-dialog flex max-h-[calc(100vh-1.5rem)] max-h-[calc(100dvh-1.5rem)] flex-col gap-0 overflow-hidden p-0',
          'sm:max-h-[calc(100vh-2rem)] sm:max-h-[calc(100dvh-2rem)] sm:max-w-3xl lg:max-w-4xl',
          '[&_[data-slot=dialog-close]]:z-20 [&_[data-slot=dialog-close]]:border [&_[data-slot=dialog-close]]:border-border/70 [&_[data-slot=dialog-close]]:bg-card/90 [&_[data-slot=dialog-close]]:backdrop-blur-xs',
          isStorefront && 'rf-product-dialog--storefront'
        )}
      >
        {isStorefront && detail && (
          <>
            <span className="rf-product-dialog__glare" aria-hidden="true" />
            <span className="rf-product-dialog__rim" aria-hidden="true" />
          </>
        )}
        {detail && (
          <div
            className="flex min-h-0 flex-1 flex-col md:grid md:grid-cols-12"
            onKeyDown={e => {
              if (sortedGalleryImages.length <= 1) return;
              if (e.key === 'ArrowRight') {
                e.preventDefault();
                onGalleryIndexChange(i =>
                  isAr
                    ? (i - 1 + sortedGalleryImages.length) % sortedGalleryImages.length
                    : (i + 1) % sortedGalleryImages.length
                );
              } else if (e.key === 'ArrowLeft') {
                e.preventDefault();
                onGalleryIndexChange(i =>
                  isAr
                    ? (i + 1) % sortedGalleryImages.length
                    : (i - 1 + sortedGalleryImages.length) % sortedGalleryImages.length
                );
              }
            }}
          >
            {/* Scrollable body on mobile; split 2-column on desktop */}
            <div className="min-h-0 flex-1 overflow-y-auto overscroll-contain md:col-span-12 md:grid md:grid-cols-12 md:overflow-hidden">
              <div className="space-y-3 border-b border-border bg-well/45 p-4 sm:p-6 md:col-span-7 md:border-e md:border-b-0">
                <ProductImage
                  src={activeGalleryImage?.imageUrl}
                  alt={activeGalleryImage?.altText?.trim() || detail.name}
                  emptyLabel={isAr ? 'لا توجد صور لهذا المنتج' : 'No images for this product'}
                  unavailableLabel={isAr ? 'تعذر تحميل الصورة' : 'Image unavailable'}
                  eyebrow={detail.categoryName}
                  aspectClassName="aspect-[4/3] sm:aspect-square"
                  className="bg-card"
                />

                {sortedGalleryImages.length > 1 && (
                  <div className="space-y-2.5">
                    <div className="flex items-center justify-between gap-2">
                      <Button
                        type="button"
                        size="sm"
                        variant="outline"
                        className="bg-card"
                        aria-label={isAr ? 'الصورة السابقة' : 'Previous image'}
                        onClick={() =>
                          onGalleryIndexChange(
                            i => (i - 1 + sortedGalleryImages.length) % sortedGalleryImages.length
                          )
                        }
                      >
                        <ChevronLeft className="size-4 rtl:rotate-180" aria-hidden="true" />
                      </Button>
                      <span
                        role="status"
                        aria-live="polite"
                        aria-label={
                          isAr
                            ? `الصورة ${formatNumber(galleryIndex + 1, locale)} من ${formatNumber(sortedGalleryImages.length, locale)}`
                            : `Image ${formatNumber(galleryIndex + 1, locale)} of ${formatNumber(sortedGalleryImages.length, locale)}`
                        }
                        className="text-xs font-medium text-muted-foreground tabular-nums"
                      >
                        <bdi dir="ltr">
                          {formatNumber(galleryIndex + 1, locale)} /{' '}
                          {formatNumber(sortedGalleryImages.length, locale)}
                        </bdi>
                      </span>
                      <Button
                        type="button"
                        size="sm"
                        variant="outline"
                        className="bg-card"
                        aria-label={isAr ? 'الصورة التالية' : 'Next image'}
                        onClick={() =>
                          onGalleryIndexChange(i => (i + 1) % sortedGalleryImages.length)
                        }
                      >
                        <ChevronRight className="size-4 rtl:rotate-180" aria-hidden="true" />
                      </Button>
                    </div>

                    <div className="flex flex-wrap gap-2">
                      {sortedGalleryImages.map((img, idx) => (
                        <button
                          key={`${img.imageUrl}-${idx}`}
                          type="button"
                          onClick={() => onGalleryIndexChange(() => idx)}
                          aria-label={
                            img.altText?.trim() ||
                            (isAr
                              ? `عرض الصورة ${formatNumber(idx + 1, locale)}`
                              : `View image ${idx + 1}`)
                          }
                          aria-pressed={idx === galleryIndex}
                          className={cn(
                            'size-12 cursor-pointer overflow-hidden rounded-[var(--radius-control)] border bg-card transition sm:size-14',
                            idx === galleryIndex
                              ? 'border-primary ring-2 ring-primary/35'
                              : 'border-border opacity-70 hover:opacity-100'
                          )}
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
              </div>

              <div className="flex min-h-0 flex-col justify-between p-4 sm:p-6 md:col-span-5">
                <div className="min-h-0 space-y-3.5 md:flex-1 md:overflow-y-auto md:pe-1">
                  <DialogHeader className="space-y-1.5 text-start">
                    <div className="flex items-center justify-between gap-3 pe-8">
                      <span className="text-[11px] font-semibold tracking-wider text-primary uppercase">
                        {detail.categoryName}
                      </span>
                      {onToggleSaved && (
                        <button
                          type="button"
                          aria-pressed={isSaved}
                          aria-label={
                            isSaved
                              ? isAr
                                ? `إزالة ${detail.name} من المفضلة`
                                : `Remove ${detail.name} from saved items`
                              : isAr
                                ? `حفظ ${detail.name}`
                                : `Save ${detail.name}`
                          }
                          title={isSaved ? (isAr ? 'محفوظ' : 'Saved') : (isAr ? 'حفظ المنتج' : 'Save item')}
                          className={cn(
                            'inline-flex size-11 shrink-0 cursor-pointer items-center justify-center rounded-full border-0 bg-transparent p-0 transition-transform duration-200 hover:scale-115 active:scale-95 focus-visible:outline-2 focus-visible:outline-offset-2 focus-visible:outline-ring',
                            isSaved
                              ? 'text-rose-600 hover:text-rose-700'
                              : 'text-muted-foreground hover:text-rose-500'
                          )}
                          onClick={() => onToggleSaved(detail)}
                        >
                          <Heart className="size-7 transition-transform duration-200" strokeWidth={2.1} fill={isSaved ? 'currentColor' : 'none'} aria-hidden="true" />
                        </button>
                      )}
                    </div>
                    <DialogTitle className="text-lg font-bold leading-tight text-foreground sm:text-2xl">
                      {detail.name}
                    </DialogTitle>
                    <DialogDescription className="sr-only">
                      {detail.categoryName}
                    </DialogDescription>
                  </DialogHeader>

                  <div className="flex flex-wrap items-center justify-between gap-2 border-y border-border/80 py-2.5 sm:py-3">
                    <p className="text-xl font-bold tracking-tight text-primary tabular-nums sm:text-2xl">
                      {formatMoneyAmount(detail.price, locale, detail.currencyCode)}{' '}
                      <bdi dir="ltr" className="text-xs font-semibold text-muted-foreground sm:text-sm">
                        {detail.currencyCode}
                      </bdi>
                    </p>

                    <Badge variant={detail.isAvailable ? 'success' : 'warning'} className="gap-1">
                      {detail.isAvailable ? (
                        <CheckCircle2 className="size-3.5" aria-hidden="true" />
                      ) : (
                        <XCircle className="size-3.5" aria-hidden="true" />
                      )}
                      {detail.isAvailable
                        ? isAr
                          ? 'متوفر'
                          : 'In Stock'
                        : isAr
                          ? 'غير متوفر'
                          : 'Out of Stock'}
                    </Badge>
                  </div>

                  <div className="space-y-2.5 pb-1">
                    <p dir="auto" className="text-sm leading-relaxed text-foreground/90">
                      {detail.description ||
                        (isAr ? 'لا يوجد وصف إضافي لهذا المنتج.' : 'No description provided.')}
                    </p>
                    {detail.sku && (
                      <p className="text-xs text-muted-foreground">
                        {isAr ? 'رمز المنتج:' : 'SKU:'}{' '}
                        <bdi dir="ltr" className="font-mono font-medium text-foreground">
                          {detail.sku}
                        </bdi>
                      </p>
                    )}
                  </div>
                </div>

                {/* Desktop CTA pinned at bottom of details column */}
                <div className="hidden pt-4 md:block">
                  <Button
                    type="button"
                    size="lg"
                    effect="subtle"
                    className="w-full gap-2"
                    disabled={!detail.isAvailable || (!detail.hasVariants && isAdding)}
                    onClick={handleActionClick}
                  >
                    <ShoppingBag className="size-4" aria-hidden="true" />
                    <span>
                      {!detail.isAvailable
                        ? isAr
                          ? 'غير متوفر حالياً'
                          : 'Currently Out of Stock'
                        : detail.hasVariants
                          ? isAr ? 'اختيار الخيارات' : 'Choose options'
                          : isAr ? 'إضافة إلى السلة' : 'Add to Cart'}
                    </span>
                  </Button>
                </div>
              </div>
            </div>

            {/* Sticky mobile purchase footer — always visible without scrolling */}
            <div className="shrink-0 border-t border-border bg-card px-4 py-3 pb-[max(0.75rem,env(safe-area-inset-bottom))] md:hidden">
              <div className="flex items-center gap-3">
                <div className="min-w-0 shrink-0">
                  <p className="text-base font-bold text-primary tabular-nums">
                    {formatMoneyAmount(detail.price, locale, detail.currencyCode)}{' '}
                    <bdi dir="ltr" className="text-[11px] font-semibold text-muted-foreground">
                      {detail.currencyCode}
                    </bdi>
                  </p>
                </div>
                <Button
                  type="button"
                  size="lg"
                  effect="subtle"
                  className="min-h-11 flex-1 gap-2"
                  disabled={!detail.isAvailable || (!detail.hasVariants && isAdding)}
                  onClick={handleActionClick}
                >
                  <ShoppingBag className="size-4" aria-hidden="true" />
                  <span>
                    {!detail.isAvailable
                      ? isAr
                        ? 'غير متوفر حالياً'
                        : 'Out of Stock'
                      : detail.hasVariants
                        ? isAr ? 'اختيار الخيارات' : 'Choose options'
                        : isAr ? 'إضافة إلى السلة' : 'Add to Cart'}
                  </span>
                </Button>
              </div>
            </div>
          </div>
        )}
      </DialogContent>
    </Dialog>
  );
}
