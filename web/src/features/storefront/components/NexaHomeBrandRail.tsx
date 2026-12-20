import { useRef, useState } from 'react';
import { ArrowLeft, ArrowRight, Award } from 'lucide-react';
import type { StoreBrandDto } from '@/api/contracts';
import { getMotionSafeScrollBehavior } from '@/lib/motion';

function BrandLogoArtwork({ logoUrl, name }: { logoUrl: string | null | undefined; name: string }) {
  const [failed, setFailed] = useState(false);
  const url = logoUrl?.trim();

  if (!url || failed) {
    return <strong>{name}</strong>;
  }

  return (
    <img
      src={url}
      alt={`${name} logo`}
      width={96}
      height={96}
      loading="lazy"
      decoding="async"
      onError={() => setFailed(true)}
    />
  );
}

interface NexaHomeBrandRailProps {
  brands: StoreBrandDto[];
  isAr: boolean;
  onOpenBrand: (brandSlug: string) => void;
  onViewAll: () => void;
}

export function NexaHomeBrandRail({ brands, isAr, onOpenBrand, onViewAll }: NexaHomeBrandRailProps) {
  const trackRef = useRef<HTMLDivElement | null>(null);
  const visibleBrands = brands
    .filter(brand => (brand.productCount ?? 0) > 0)
    .sort((a, b) => (b.productCount ?? 0) - (a.productCount ?? 0) || a.name.localeCompare(b.name));
  if (!visibleBrands.length) return null;
  const scroll = (direction: -1 | 1) => trackRef.current?.scrollBy({
    left: direction * Math.max(220, (trackRef.current?.clientWidth ?? 900) * .72),
    behavior: getMotionSafeScrollBehavior(),
  });

  return (
    <section className="rf-nexa-brands" id="rf-nexa-brands" aria-labelledby="rf-nexa-brands-title">
      <div className="rf-nexa-brands__heading">
        <div className="rf-nexa-deals__title-wrap">
          <span className="rf-nexa-deals__icon"><Award className="size-5" aria-hidden="true" /></span>
          <div>
            <p className="rf-section-eyebrow">{isAr ? 'اكتشف أبرز المصنّعين' : 'DISCOVER THE MAKERS'}</p>
            <h2 id="rf-nexa-brands-title">{isAr ? 'تسوق حسب العلامة التجارية' : 'Shop by brand'}</h2>
          </div>
        </div>
        <button type="button" onClick={onViewAll}>{isAr ? 'كل العلامات التجارية' : 'All brands'}{isAr ? <ArrowLeft className="size-4" /> : <ArrowRight className="size-4" />}</button>
      </div>
      <div className="rf-nexa-brands__viewport" dir={isAr ? 'rtl' : 'ltr'}>
        <button type="button" className="rf-nexa-brands__scroll" onClick={() => scroll(isAr ? 1 : -1)} aria-label={isAr ? 'العلامات السابقة' : 'Previous brands'}><ArrowLeft className="size-4" /></button>
        <div className="rf-nexa-brands__grid" ref={trackRef}>
          {visibleBrands.map(brand => (
            <button type="button" className="rf-nexa-brand-tile" key={brand.id} onClick={() => onOpenBrand(brand.slug)} aria-label={`${isAr ? 'تصفح منتجات' : 'Browse'} ${brand.name}`}>
              <span className="rf-nexa-brand-tile__stage">
                <span className="rf-nexa-brand-tile__logo">
                  <BrandLogoArtwork key={brand.logoUrl ?? ''} logoUrl={brand.logoUrl} name={brand.name} />
                </span>
              </span>
              {typeof brand.productCount === 'number' && <small>{brand.productCount} {isAr ? 'منتج' : 'products'}</small>}
            </button>
          ))}
        </div>
        <button type="button" className="rf-nexa-brands__scroll" onClick={() => scroll(isAr ? -1 : 1)} aria-label={isAr ? 'العلامات التالية' : 'Next brands'}><ArrowRight className="size-4" /></button>
      </div>
    </section>
  );
}
