import { useRef } from 'react';
import { ArrowLeft, ArrowRight, Heart, ShoppingCart } from 'lucide-react';
import type { CatalogProductSummaryDto } from '@/api/contracts';
import { shouldHandleSpaNavigation } from '@/app/router';
import { ProductImage } from '@/components/shared/ProductImage';
import { formatMoneyAmount } from '@/lib/format';

interface NexaHomeOffersProps {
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
}

/**
 * NexaCore homepage offers rail. The current public catalog contract does not
 * expose campaign dates, discount rates, or compare-at prices. Keep the exact
 * visual slots in place, but render neutral placeholders until real offer data
 * is added to the API; never turn a normal product price into a fake discount.
 */
export function NexaHomeOffers({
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
}: NexaHomeOffersProps) {
  const trackRef = useRef<HTMLDivElement | null>(null);
  if (products.length === 0) return null;

  const scrollTrack = (direction: -1 | 1) => {
    const track = trackRef.current;
    if (!track) return;
    track.scrollBy({ left: direction * Math.max(220, track.clientWidth * 0.72), behavior: 'smooth' });
  };

  return (
    <section className="rf-nexa-offers" id="rf-nexa-offers" aria-labelledby="rf-nexa-offers-title">
      <div className="rf-nexa-offers__heading">
        <div className="rf-nexa-offers__heading-main">
          <h2 id="rf-nexa-offers-title">{isAr ? 'عروض لفترة محدودة' : 'Limited-time offers'}</h2>
          <div className="rf-nexa-offers__timer" aria-label={isAr ? 'الوقت المتبقي سيظهر عند ربط العروض' : 'Offer countdown will appear when promotions are connected'}>
            {[
              { value: '--', label: isAr ? 'ساعة' : 'HRS' },
              { value: '--', label: isAr ? 'دقيقة' : 'MIN' },
              { value: '--', label: isAr ? 'ثانية' : 'SEC' },
            ].map(unit => (
              <span className="rf-nexa-offers__timer-unit" key={unit.label}>
                <b>{unit.value}</b><small>{unit.label}</small>
              </span>
            ))}
          </div>
        </div>
        <div className="rf-nexa-offers__heading-actions">
          <button type="button" className="rf-nexa-offers__view-all" onClick={onViewAll}>
            {isAr ? 'عرض جميع المنتجات' : 'View all products'}
            {isAr ? <ArrowLeft className="size-4" aria-hidden="true" /> : <ArrowRight className="size-4" aria-hidden="true" />}
          </button>
          <div className="rf-nexa-offers__arrows">
            <button type="button" onClick={() => scrollTrack(-1)} aria-label={isAr ? 'العروض السابقة' : 'Previous offers'}><ArrowLeft className="size-4 rtl:rotate-180" aria-hidden="true" /></button>
            <button type="button" onClick={() => scrollTrack(1)} aria-label={isAr ? 'العروض التالية' : 'Next offers'}><ArrowRight className="size-4 rtl:rotate-180" aria-hidden="true" /></button>
          </div>
        </div>
      </div>

      <div className="rf-nexa-offers__track" ref={trackRef}>
        {products.slice(0, 10).map(product => {
          const productHref = `/s/${encodeURIComponent(slug)}/products/${encodeURIComponent(product.id)}`;
          return (
            <article className="rf-nexa-offer-card" key={product.id}>
              <div className="rf-nexa-offer-card__media">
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
                    className="rf-nexa-offer-card__image"
                  />
                </a>
                <span className="rf-nexa-offer-card__discount" title={isAr ? 'نسبة الخصم ستظهر بعد ربط بيانات العروض' : 'Discount rate appears after promotion data is connected'}>—%</span>
                <button
                  type="button"
                  className={`rf-nexa-offer-card__save ${isSaved(product.id) ? 'is-saved' : ''}`}
                  aria-label={isSaved(product.id) ? (isAr ? `إزالة ${product.name} من المفضلة` : `Remove ${product.name} from saved items`) : (isAr ? `حفظ ${product.name}` : `Save ${product.name}`)}
                  aria-pressed={isSaved(product.id)}
                  onClick={() => onToggleSaved(product)}
                >
                  <Heart className="size-4" fill={isSaved(product.id) ? 'currentColor' : 'none'} aria-hidden="true" />
                </button>
                {!product.isAvailable && <span className="rf-nexa-offer-card__availability">{isAr ? 'غير متوفر' : 'Out of stock'}</span>}
              </div>
              <button type="button" className="rf-nexa-offer-card__name" onClick={() => onOpenProduct(product.id)}>{product.name}</button>
              <div className="rf-nexa-offer-card__footer">
                <div className="rf-nexa-offer-card__prices">
                  <p className="rf-nexa-offer-card__price"><bdi dir="ltr">{formatMoneyAmount(product.price, locale, product.currencyCode)}</bdi></p>
                  <span className="rf-nexa-offer-card__old-price" aria-label={isAr ? 'السعر قبل الخصم غير متوفر' : 'Previous price unavailable'}>—</span>
                </div>
                <button
                  type="button"
                  className="rf-nexa-offer-card__add"
                  aria-label={isAr ? `أضف ${product.name} إلى السلة` : `Add ${product.name} to cart`}
                  disabled={!product.isAvailable || isAdding(product.id)}
                  onClick={() => onAddToCart(product.id)}
                >
                  <ShoppingCart className="size-4" aria-hidden="true" />
                </button>
              </div>
              {isRecentlyAdded(product.id) && <span className="rf-nexa-offer-card__added" role="status">{isAr ? 'تمت الإضافة' : 'Added'}</span>}
            </article>
          );
        })}
      </div>
    </section>
  );
}
