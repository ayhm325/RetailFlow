import { useRef } from 'react';
import { ArrowLeft, ArrowRight, Heart, ShoppingCart } from 'lucide-react';
import type { CatalogProductSummaryDto } from '@/api/contracts';
import { getMotionSafeScrollBehavior } from '@/lib/motion';
import { shouldHandleSpaNavigation } from '@/lib/navigation';
import { ProductImage } from '@/components/shared/ProductImage';
import { formatMoneyAmount } from '@/lib/format';

interface NexaHomeArrivalsProps {
  products: CatalogProductSummaryDto[];
  isAr: boolean;
  locale: string;
  slug: string;
  isAdding: (productId: string) => boolean;
  isRecentlyAdded: (productId: string) => boolean;
  isSaved: (productId: string) => boolean;
  onToggleSaved: (product: CatalogProductSummaryDto) => void;
  onOpenProduct: (productId: string) => void;
  onAddToCart: (productId: string) => void;
  onViewAll: () => void;
  heading?: string;
  viewAllLabel?: string;
  sectionId?: string;
}

/**
 * Reusable storefront product rail for arrivals, featured products, and other
 * curated sections. Product prices and availability always come from the public catalog API.
 */
export function NexaHomeArrivals({
  products,
  isAr,
  locale,
  slug,
  isAdding,
  isRecentlyAdded,
  isSaved,
  onToggleSaved,
  onOpenProduct,
  onAddToCart,
  onViewAll,
  heading,
  viewAllLabel,
  sectionId = 'rf-nexa-arrivals',
}: NexaHomeArrivalsProps) {
  const trackRef = useRef<HTMLDivElement | null>(null);
  if (products.length === 0) return null;

  const scrollTrack = (direction: -1 | 1) => {
    const track = trackRef.current;
    if (!track) return;
    track.scrollBy({ left: direction * Math.max(220, track.clientWidth * 0.72), behavior: getMotionSafeScrollBehavior() });
  };

  return (
    <section className="rf-nexa-arrivals" id={sectionId} aria-labelledby={`${sectionId}-title`}>
      <div className="rf-nexa-arrivals__heading">
        <div className="rf-nexa-arrivals__heading-main">
          <h2 id={`${sectionId}-title`}>{heading ?? (isAr ? 'وصل حديثًا' : 'New arrivals')}</h2>
        </div>
        <div className="rf-nexa-arrivals__heading-actions">
          <button type="button" className="rf-nexa-arrivals__view-all" onClick={onViewAll}>
            {viewAllLabel ?? (isAr ? 'عرض جميع المنتجات' : 'View all products')}
            {isAr ? <ArrowLeft className="size-4" aria-hidden="true" /> : <ArrowRight className="size-4" aria-hidden="true" />}
          </button>
          <div className="rf-nexa-arrivals__arrows">
            <button type="button" onClick={() => scrollTrack(-1)} aria-label={isAr ? 'المنتجات السابقة' : 'Previous products'}><ArrowLeft className="size-4 rtl:rotate-180" aria-hidden="true" /></button>
            <button type="button" onClick={() => scrollTrack(1)} aria-label={isAr ? 'المنتجات التالية' : 'Next products'}><ArrowRight className="size-4 rtl:rotate-180" aria-hidden="true" /></button>
          </div>
        </div>
      </div>

      <div className="rf-nexa-arrivals__track" ref={trackRef}>
        {products.slice(0, 10).map(product => {
          const productHref = `/s/${encodeURIComponent(slug)}/products/${encodeURIComponent(product.id)}`;
          return (
            <article className="rf-nexa-arrival-card" key={product.id}>
              <div className="rf-nexa-arrival-card__media">
                <a
                  href={productHref}
                  onClick={event => {
                    if (!shouldHandleSpaNavigation(event)) return;
                    event.preventDefault();
                    onOpenProduct(product.id);
                  }}
                  aria-label={isAr ? `عرض ${product.name}` : `View ${product.name}`}
                >
                  <ProductImage
                    src={product.primaryImageUrl}
                    alt={product.name}
                    emptyLabel={isAr ? 'لا توجد صورة' : 'No image'}
                    unavailableLabel={isAr ? 'تعذر تحميل الصورة' : 'Image unavailable'}
                    aspectClassName="aspect-square"
                    className="rf-nexa-arrival-card__image"
                  />
                </a>
                <button
                  type="button"
                  className={`rf-nexa-arrival-card__save ${isSaved(product.id) ? 'is-saved' : ''}`}
                  aria-label={isSaved(product.id) ? (isAr ? `إزالة ${product.name} من المفضلة` : `Remove ${product.name} from saved items`) : (isAr ? `حفظ ${product.name}` : `Save ${product.name}`)}
                  aria-pressed={isSaved(product.id)}
                  onClick={() => onToggleSaved(product)}
                >
                  <Heart className="size-4" fill={isSaved(product.id) ? 'currentColor' : 'none'} aria-hidden="true" />
                </button>
                {!product.isAvailable && <span className="rf-nexa-arrival-card__availability">{isAr ? 'غير متوفر' : 'Out of stock'}</span>}
              </div>
              <button type="button" className="rf-nexa-arrival-card__name" onClick={() => onOpenProduct(product.id)}>{product.name}</button>
              <div className="rf-nexa-arrival-card__footer">
                <p className="rf-nexa-arrival-card__price"><bdi dir="ltr">{formatMoneyAmount(product.price, locale, product.currencyCode)}</bdi></p>
                <button
                  type="button"
                  className="rf-nexa-arrival-card__add"
                  aria-label={isAr ? `أضف ${product.name} إلى السلة` : `Add ${product.name} to cart`}
                  disabled={!product.isAvailable || isAdding(product.id)}
                  onClick={() => onAddToCart(product.id)}
                >
                  <ShoppingCart className="size-4" aria-hidden="true" />
                </button>
              </div>
              {isRecentlyAdded(product.id) && <span className="rf-nexa-arrival-card__added" role="status">{isAr ? 'تمت الإضافة' : 'Added'}</span>}
            </article>
          );
        })}
      </div>
    </section>
  );
}
