import { ArrowLeft, ArrowRight, BadgeCheck } from 'lucide-react';
import type { StoreBrandDto } from '@/api/contracts';

interface ElectronicsHomeBrandRailProps {
  brands: StoreBrandDto[];
  isAr: boolean;
  onOpenBrand: (brandSlug: string) => void;
  onViewAll: () => void;
}

export function ElectronicsHomeBrandRail({ brands, isAr, onOpenBrand, onViewAll }: ElectronicsHomeBrandRailProps) {
  if (!brands.length) return null;
  return (
    <section className="rf-electronics-brands" id="rf-electronics-brands" aria-labelledby="rf-electronics-brands-title">
      <div className="rf-electronics-brands__heading">
        <div>
          <p>{isAr ? 'اكتشف أبرز المصنّعين' : 'DISCOVER THE MAKERS'}</p>
          <h2 id="rf-electronics-brands-title">{isAr ? 'تسوق حسب العلامة التجارية' : 'Shop by brand'}</h2>
        </div>
        <button type="button" onClick={onViewAll}>{isAr ? 'كل العلامات التجارية' : 'All brands'}{isAr ? <ArrowLeft className="size-4" /> : <ArrowRight className="size-4" />}</button>
      </div>
      <div className="rf-electronics-brands__grid">
        {brands.slice(0, 8).map(brand => (
          <button type="button" className="rf-electronics-brand-tile" key={brand.id} onClick={() => onOpenBrand(brand.slug)} aria-label={`${isAr ? 'تصفح منتجات' : 'Browse'} ${brand.name}`}>
            <span className="rf-electronics-brand-tile__logo">
              {brand.logoUrl ? <img src={brand.logoUrl} alt={`${brand.name} logo`} loading="lazy" /> : <BadgeCheck className="size-8" aria-hidden="true" />}
            </span>
            <strong>{brand.name}</strong>
            {typeof brand.productCount === 'number' && <small>{brand.productCount} {isAr ? 'منتج' : 'products'}</small>}
          </button>
        ))}
      </div>
    </section>
  );
}
