import { useRef } from 'react';
import { ArrowLeft, ArrowRight, Sparkles } from 'lucide-react';
import type { CatalogProductSummaryDto } from '@/api/contracts';
import { StoreProductCard } from '@/features/storefront/components/StoreProductCard';
import { getMotionSafeScrollBehavior } from '@/lib/motion';

interface NexaHomeArrivalsProps {
  products: CatalogProductSummaryDto[];
  isAr: boolean;
  locale: string;
  slug: string;
  isAdding: (productId: string) => boolean;
  isRecentlyAdded: (productId: string) => boolean;
  isSaved: (productId: string) => boolean;
  isCompared?: (productId: string) => boolean;
  onToggleSaved: (product: CatalogProductSummaryDto) => void;
  onToggleCompare?: (product: CatalogProductSummaryDto) => void;
  onOpenProduct: (productId: string) => void;
  onQuickView?: (productId: string) => void;
  onAddToCart: (productId: string) => void;
  onViewAll: () => void;
  heading?: string;
  viewAllLabel?: string;
  sectionId?: string;
  newProductBadgeDays?: number;
  minDiscountBadgePercent?: number;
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
  isCompared,
  onToggleSaved,
  onToggleCompare,
  onOpenProduct,
  onQuickView,
  onAddToCart,
  onViewAll,
  heading,
  viewAllLabel,
  sectionId = 'rf-nexa-arrivals',
  newProductBadgeDays,
  minDiscountBadgePercent,
}: NexaHomeArrivalsProps) {
  const trackRef = useRef<HTMLDivElement | null>(null);
  if (products.length === 0) return null;

  const scrollTrack = (direction: -1 | 1) => {
    const track = trackRef.current;
    if (!track) return;
    track.scrollBy({ left: direction * Math.max(240, track.clientWidth * 0.75), behavior: getMotionSafeScrollBehavior() });
  };

  return (
    <section className="rf-nexa-arrivals" id={sectionId} aria-labelledby={`${sectionId}-title`}>
      <div className="rf-nexa-arrivals__heading">
        <div className="rf-nexa-deals__title-wrap">
          <span className="rf-nexa-deals__icon"><Sparkles className="size-5" aria-hidden="true" /></span>
          <div>
            <p className="rf-section-eyebrow">{isAr ? 'أحدث الإضافات' : 'FRESH ARRIVALS'}</p>
            <h2 id={`${sectionId}-title`}>{heading ?? (isAr ? 'وصل حديثًا' : 'New arrivals')}</h2>
          </div>
        </div>
        <div className="rf-nexa-arrivals__heading-actions">
          <button type="button" className="rf-nexa-arrivals__view-all" onClick={onViewAll}>
            {viewAllLabel ?? (isAr ? 'عرض جميع المنتجات' : 'View all products')}
            {isAr ? <ArrowLeft className="size-4" aria-hidden="true" /> : <ArrowRight className="size-4" aria-hidden="true" />}
          </button>
        </div>
      </div>

      <div className="rf-nexa-arrivals__viewport" dir={isAr ? 'rtl' : 'ltr'}>
        <button type="button" className="rf-recently-viewed__scroll" onClick={() => scrollTrack(isAr ? 1 : -1)} aria-label={isAr ? 'المنتجات السابقة' : 'Previous products'}><ArrowLeft className="size-4" aria-hidden="true" /></button>
        <div className="rf-nexa-arrivals__track" ref={trackRef}>
          {products.slice(0, 10).map(product => (
            <div className="rf-nexa-deals__item" key={product.id}>
              <StoreProductCard
                item={product}
                isAr={isAr}
                locale={locale}
                isAdding={isAdding(product.id)}
                isRecentlyAdded={isRecentlyAdded(product.id)}
                isSaved={isSaved(product.id)}
                onToggleSaved={onToggleSaved}
                isCompared={isCompared ? isCompared(product.id) : false}
                onToggleCompare={onToggleCompare}
                onOpenDetails={onOpenProduct}
                onQuickView={onQuickView ?? onOpenProduct}
                onOpenPage={onOpenProduct}
                productHref={`/s/${encodeURIComponent(slug)}/products/${encodeURIComponent(product.id)}`}
                onAddToCart={onAddToCart}
                newProductBadgeDays={newProductBadgeDays}
                minDiscountBadgePercent={minDiscountBadgePercent}
              />
            </div>
          ))}
        </div>
        <button type="button" className="rf-recently-viewed__scroll" onClick={() => scrollTrack(isAr ? -1 : 1)} aria-label={isAr ? 'المنتجات التالية' : 'Next products'}><ArrowRight className="size-4" aria-hidden="true" /></button>
      </div>
    </section>
  );
}
