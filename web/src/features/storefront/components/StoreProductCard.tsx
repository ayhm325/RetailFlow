import { useRef, type MouseEvent as ReactMouseEvent } from 'react';
import { Check, CheckCircle2, Eye, GitCompareArrows, Heart, ShoppingBag, Star, XCircle } from 'lucide-react';
import type { CatalogProductSummaryDto } from '@/api/contracts';
import { ProductImage } from '@/components/shared/ProductImage';
import { Badge } from '@/components/ui/badge';
import { Button } from '@/components/ui/button';
import { useNexaTiltPhysics } from '@/features/storefront/components/useNexaTiltPhysics';
import { formatMoneyAmount, formatNumber } from '@/lib/format';
import { shouldHandleSpaNavigation } from '@/lib/navigation';

// A stable page-load reference keeps the 'New' badge calculation pure during React renders.
const CATALOG_BADGE_REFERENCE_TIME = Date.now();

interface StoreProductCardProps {
  item: CatalogProductSummaryDto;
  isAr: boolean;
  locale: string;
  isAdding: boolean;
  isRecentlyAdded: boolean;
  isSaved: boolean;
  onToggleSaved: (product: CatalogProductSummaryDto) => void;
  onOpenDetails: (productId: string) => void;
  onQuickView?: (productId: string) => void;
  onAddToCart: (productId: string) => void;
  isCompared?: boolean;
  onToggleCompare?: (product: CatalogProductSummaryDto) => void;
  onOpenPage?: (productId: string) => void;
  productHref?: string;
  isCartBusy?: boolean;
  newProductBadgeDays?: number;
  minDiscountBadgePercent?: number;
}

export function StoreProductCard({
  item,
  isAr,
  locale,
  isAdding,
  isRecentlyAdded,
  isSaved,
  onToggleSaved,
  onOpenDetails,
  onQuickView,
  onAddToCart,
  isCompared = false,
  onToggleCompare,
  onOpenPage,
  productHref,
  isCartBusy = false,
  newProductBadgeDays = 14,
  minDiscountBadgePercent = 5,
}: StoreProductCardProps) {
  const cardRef = useRef<HTMLElement>(null);
  const isNexaCore = typeof document !== 'undefined' && Boolean(document.querySelector('.rf-app-shell--nexacore'));

  useNexaTiltPhysics(cardRef, {
    enabled: isNexaCore,
    tiltStrength: 13,
    parallaxDepth: 8,
  });

  const hasDiscount = typeof item.regularPrice === 'number' && item.regularPrice > item.price;
  const rawDiscountPercent =
    typeof item.discountPercent === 'number' && item.discountPercent > 0
      ? item.discountPercent
      : hasDiscount && item.regularPrice
        ? ((item.regularPrice - item.price) / item.regularPrice) * 100
        : 0;
  const flooredDiscountPercent = Math.floor(rawDiscountPercent);
  const showDiscountBadge = hasDiscount && flooredDiscountPercent >= minDiscountBadgePercent;
  const hasRating = typeof item.rating === 'number' && Number.isFinite(item.rating);
  const parsedCreatedAt = item.createdAtUtc ? Date.parse(item.createdAtUtc) : Number.NaN;
  const isNew =
    newProductBadgeDays > 0 &&
    Number.isFinite(parsedCreatedAt) &&
    CATALOG_BADGE_REFERENCE_TIME - parsedCreatedAt <= newProductBadgeDays * 24 * 60 * 60 * 1000;

  const productMedia = (
    <>
      <ProductImage
        src={item.primaryImageUrl}
        alt={item.name}
        emptyLabel={isAr ? 'لا توجد صورة' : 'No image'}
        unavailableLabel={isAr ? 'تعذر تحميل الصورة' : 'Image unavailable'}
        eyebrow={item.categoryName}
        aspectClassName="aspect-[4/5]"
        className="rf-product-card__image"
        imageClassName="transition-transform duration-500 ease-out group-hover:scale-[1.03] motion-reduce:group-hover:scale-100"
      />
      <span className="rf-product-card__category" aria-hidden="true">{item.categoryName}</span>
      <div className="rf-product-card__badges">
        {isNew && <Badge variant="secondary" className="rf-product-card__badge-new">{isAr ? 'جديد' : 'New'}</Badge>}
        {showDiscountBadge && <Badge variant="destructive" className="rf-product-card__badge-sale">{flooredDiscountPercent > 0 ? `-${flooredDiscountPercent}%` : (isAr ? 'عرض' : 'Sale')}</Badge>}
      </div>
      {!item.isAvailable && (
        <div className="rf-product-card__stock-overlay pointer-events-none absolute top-3 start-3">
          <Badge variant="warning" className="gap-1 bg-card/95 shadow-xs backdrop-blur-xs">
            <XCircle className="size-3" aria-hidden="true" />
            {isAr ? 'غير متوفر' : 'Out of Stock'}
          </Badge>
        </div>
      )}
    </>
  );

  const openProductLink = (event: ReactMouseEvent<HTMLAnchorElement>) => {
    if (!onOpenPage || !shouldHandleSpaNavigation(event)) return;
    event.preventDefault();
    onOpenPage(item.id);
  };

  return (
    <article ref={cardRef} className="group rf-product-card flex flex-col justify-between overflow-hidden">
      <span className="rf-product-card__glare hidden" aria-hidden="true" />
      <span className="rf-product-card__rim hidden" aria-hidden="true" />
      <div className="flex flex-1 flex-col">
        <div className="rf-product-card__media">
          {productHref && onOpenPage ? (
            <a
              href={productHref}
              onClick={openProductLink}
              className="rf-product-card__media-button cursor-pointer outline-none"
            >
              <span className="sr-only">
                {isAr ? `عرض تفاصيل ${item.name}` : `View details for ${item.name}`}
              </span>
              <span aria-hidden="true" className="contents">
                {productMedia}
              </span>
            </a>
          ) : (
            <button
              type="button"
              onClick={() => (onOpenPage ? onOpenPage(item.id) : onOpenDetails(item.id))}
              className="rf-product-card__media-button cursor-pointer outline-none"
            >
              <span className="sr-only">
                {isAr ? `عرض تفاصيل ${item.name}` : `View details for ${item.name}`}
              </span>
              <span aria-hidden="true" className="contents">
                {productMedia}
              </span>
            </button>
          )}
          <button
            type="button"
            className={`rf-product-save-button ${isSaved ? 'is-saved' : ''}`}
            aria-label={isSaved ? (isAr ? `إزالة ${item.name} من المفضلة` : `Remove ${item.name} from saved items`) : (isAr ? `حفظ ${item.name}` : `Save ${item.name}`)}
            aria-pressed={isSaved}
            onClick={() => onToggleSaved(item)}
          >
            <Heart className="size-[1.05rem]" fill={isSaved ? 'currentColor' : 'none'} aria-hidden="true" />
          </button>
          {onToggleCompare && (
            <button
              type="button"
              className={`rf-product-compare-button ${isCompared ? 'is-compared' : ''}`}
              aria-label={isCompared
                ? (isAr ? `إزالة ${item.name} من المقارنة` : `Remove ${item.name} from comparison`)
                : (isAr ? `إضافة ${item.name} للمقارنة` : `Add ${item.name} to comparison`)}
              aria-pressed={isCompared}
              onClick={() => onToggleCompare(item)}
            >
              <GitCompareArrows className="size-4" aria-hidden="true" />
            </button>
          )}
          {onQuickView && (
            <button type="button" className="rf-product-quick-view-button inline-flex min-h-7 min-w-7 items-center justify-center" aria-label={isAr ? `عرض سريع لـ ${item.name}` : `Quick view ${item.name}`} onClick={() => onQuickView(item.id)}>
              <Eye className="size-4" aria-hidden="true" />
            </button>
          )}
        </div>

        <div className="rf-product-card__body">
          <div className="flex min-h-5 items-center justify-between gap-2">
            {item.brandName && <span className="rf-product-card__brand">{item.brandName}</span>}
            {item.isAvailable && (
              <span className="inline-flex shrink-0 items-center gap-1 text-[11px] font-semibold text-ok-ink">
                <CheckCircle2 className="size-3" aria-hidden="true" />
                {isAr ? 'متوفر' : 'In Stock'}
              </span>
            )}
          </div>

          <h2 className="rf-product-card__name line-clamp-2">
            {productHref && onOpenPage ? (
              <a href={productHref} onClick={openProductLink} className="text-start transition-colors hover:text-primary">
                <bdi dir="auto">{item.name}</bdi>
              </a>
            ) : (
              <button
                type="button"
                onClick={() => (onOpenPage ? onOpenPage(item.id) : onOpenDetails(item.id))}
                className="cursor-pointer text-start transition-colors hover:text-primary"
              >
                <bdi dir="auto">{item.name}</bdi>
              </button>
            )}
          </h2>

          {item.shortDescription && <p className="rf-product-card__description line-clamp-2">{item.shortDescription}</p>}
          {hasRating && (
            <div className="rf-product-card__rating" aria-label={isAr ? `التقييم ${item.rating} من 5` : `Rated ${item.rating} out of 5`}>
              <Star className="size-3.5" fill="currentColor" aria-hidden="true" />
              <bdi dir="ltr">{item.rating?.toFixed(1)}</bdi>
              {typeof item.reviewCount === 'number' && <small className="tabular-nums">({formatNumber(item.reviewCount, locale)})</small>}
            </div>
          )}
          <div className="rf-product-card__price-row">
            <p className="rf-product-card__price">
              {formatMoneyAmount(item.price, locale, item.currencyCode)}{' '}
              <bdi dir="ltr" className="text-xs font-semibold text-muted-foreground">{item.currencyCode}</bdi>
            </p>
            {hasDiscount && <del className="rf-product-card__old-price">{formatMoneyAmount(item.regularPrice!, locale, item.currencyCode)}</del>}
          </div>
        </div>
      </div>

      <div className="rf-product-card__footer">
        <Button
          type="button"
          size="sm"
          variant="outline"
          className="flex-1 bg-card"
          onClick={() => (onOpenPage ? onOpenPage(item.id) : onOpenDetails(item.id))}
        >
          {isAr ? 'التفاصيل' : 'Details'}
        </Button>

        <Button
          type="button"
          size="sm"
          className="flex-1 gap-1.5"
          disabled={!item.isAvailable || (!item.hasVariants && isAdding) || isCartBusy}
          onClick={() => item.hasVariants
            ? (onOpenPage ? onOpenPage(item.id) : onOpenDetails(item.id))
            : onAddToCart(item.id)}
        >
          {isRecentlyAdded && !item.hasVariants ? (
            <>
              <Check className="size-3.5" aria-hidden="true" />
              <span>{isAr ? 'تمت الإضافة' : 'Added'}</span>
            </>
          ) : (
            <>
              <ShoppingBag className="size-3.5" aria-hidden="true" />
              <span>
                {item.hasVariants
                  ? isAr ? 'اختر الخيارات' : 'Choose options'
                  : isAdding
                  ? isAr
                    ? 'جارٍ الإضافة...'
                    : 'Adding...'
                  : isAr
                    ? 'أضف للسلة'
                    : 'Add to Cart'}
              </span>
            </>
          )}
        </Button>
      </div>
    </article>
  );
}
