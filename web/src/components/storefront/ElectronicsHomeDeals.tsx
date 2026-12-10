import { useRef } from 'react';
import { ArrowLeft, ArrowRight, BadgePercent } from 'lucide-react';
import type { CatalogProductSummaryDto } from '@/api/contracts';
import { StoreProductCard } from '@/components/storefront/StoreProductCard';

interface ElectronicsHomeDealsProps {
  products: CatalogProductSummaryDto[];
  isAr: boolean;
  locale: string;
  slug: string;
  addingId: (id: string) => boolean;
  recentlyAddedId: (id: string) => boolean;
  isSaved: (id: string) => boolean;
  isCompared: (id: string) => boolean;
  onToggleSaved: (product: CatalogProductSummaryDto) => void;
  onToggleCompare: (product: CatalogProductSummaryDto) => void;
  onOpenProduct: (id: string) => void;
  onQuickView: (id: string) => void;
  onAddToCart: (id: string) => void;
  onViewAll: () => void;
}

export function ElectronicsHomeDeals({
  products, isAr, locale, slug, addingId, recentlyAddedId, isSaved, isCompared,
  onToggleSaved, onToggleCompare, onOpenProduct, onQuickView, onAddToCart, onViewAll,
}: ElectronicsHomeDealsProps) {
  const trackRef = useRef<HTMLDivElement | null>(null);
  if (!products.length) return null;
  const scroll = (direction: -1 | 1) => trackRef.current?.scrollBy({
    left: direction * Math.max(240, (trackRef.current?.clientWidth ?? 800) * 0.75),
    behavior: 'smooth',
  });

  return (
    <section className="rf-electronics-deals" id="rf-electronics-deals" aria-labelledby="rf-electronics-deals-title">
      <div className="rf-electronics-deals__heading">
        <div className="rf-electronics-deals__title-wrap">
          <span className="rf-electronics-deals__icon"><BadgePercent className="size-5" /></span>
          <div>
            <p>{isAr ? 'أسعار مختارة لفترة محدودة' : 'LIMITED-TIME PRICES'}</p>
            <h2 id="rf-electronics-deals-title">{isAr ? 'أفضل العروض' : 'Best offers'}</h2>
          </div>
        </div>
        <div className="rf-electronics-deals__actions">
          <button type="button" className="rf-electronics-deals__view-all" onClick={onViewAll}>{isAr ? 'كل العروض' : 'View all deals'}{isAr ? <ArrowLeft className="size-4" /> : <ArrowRight className="size-4" />}</button>
          <div className="rf-electronics-deals__arrows">
            <button type="button" onClick={() => scroll(-1)} aria-label={isAr ? 'العروض السابقة' : 'Previous deals'}><ArrowLeft className="size-4 rtl:rotate-180" /></button>
            <button type="button" onClick={() => scroll(1)} aria-label={isAr ? 'العروض التالية' : 'Next deals'}><ArrowRight className="size-4 rtl:rotate-180" /></button>
          </div>
        </div>
      </div>
      <div className="rf-electronics-deals__track" ref={trackRef}>
        {products.map(product => (
          <div className="rf-electronics-deals__item" key={product.id}>
            <StoreProductCard
              item={product} isAr={isAr} locale={locale}
              isAdding={addingId(product.id)} isRecentlyAdded={recentlyAddedId(product.id)}
              isSaved={isSaved(product.id)} onToggleSaved={onToggleSaved}
              isCompared={isCompared(product.id)} onToggleCompare={onToggleCompare}
              onOpenDetails={onOpenProduct} onQuickView={onQuickView} onOpenPage={onOpenProduct}
              productHref={`/s/${encodeURIComponent(slug)}/products/${encodeURIComponent(product.id)}`}
              onAddToCart={onAddToCart}
            />
          </div>
        ))}
      </div>
    </section>
  );
}
