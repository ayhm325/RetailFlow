import { useRef, useState } from 'react';
import { ArrowLeft, ArrowRight, ChevronDown, ChevronUp, LayoutGrid, Shapes } from 'lucide-react';
import { getCategoryIcon } from '@/features/storefront/components/category-icon';
import { getMotionSafeScrollBehavior } from '@/lib/motion';
import { useSpecularRim } from '@/lib/use-specular-rim';
import type { CatalogCategoryDto, CatalogProductSummaryDto } from '@/api/contracts';

const categoryEnglishLabels: Record<string, string> = {
  motherboard: 'Motherboards', motherboards: 'Motherboards',
  ram: 'RAM', memory: 'RAM',
  storage: 'SSD / HDD', ssd: 'SSD / HDD', 'ssd-hdd': 'SSD / HDD',
  cooling: 'Cooling', cooler: 'Cooling',
  networking: 'Networking', network: 'Networking', routers: 'Networking',
  accessories: 'Accessories', peripherals: 'Accessories', 'accessories-peripherals': 'Accessories',
  cpus: 'CPUs', cpu: 'CPUs', processors: 'CPUs',
  'graphics-cards': 'Graphics Cards', gpu: 'Graphics Cards',
  'pc-builds': 'PC Builds', desktops: 'PC Builds',
  laptops: 'Laptops',
};

function getCategoryEnglishLabel(slug: string): string {
  const normalized = slug.trim().toLowerCase();
  return categoryEnglishLabels[normalized] ?? normalized.replace(/[-_]+/g, ' ').replace(/\b\w/g, char => char.toUpperCase());
}

interface StoreCategoryShowcaseProps {
  categories: CatalogCategoryDto[];
  products?: CatalogProductSummaryDto[];
  isAr: boolean;
  isNexaCore?: boolean;
  onSelect: (categorySlug: string) => void;
  onViewAll: () => void;
}

export function StoreCategoryShowcase({
  categories,
  products = [],
  isAr,
  isNexaCore = false,
  onSelect,
  onViewAll,
}: StoreCategoryShowcaseProps) {
  const [showAll, setShowAll] = useState(false);
  const trackRef = useRef<HTMLDivElement | null>(null);
  useSpecularRim(trackRef, '.rf-ruby-specular', isNexaCore && categories.length > 0);
  if (categories.length === 0) return null;
  const sortedCategories = [...categories].sort((a, b) => a.sortOrder - b.sortOrder);
  const visibleLimit = isNexaCore ? sortedCategories.length : 8;
  const visibleCategories = showAll ? sortedCategories : sortedCategories.slice(0, visibleLimit);
  const ArrowIcon = isAr ? ArrowLeft : ArrowRight;
  const scrollCategories = (direction: -1 | 1) => trackRef.current?.scrollBy({
    left: direction * Math.max(240, (trackRef.current?.clientWidth ?? 900) * .72),
    behavior: getMotionSafeScrollBehavior(),
  });

  return (
    <section className={`rf-category-showcase ${isNexaCore ? 'rf-category-showcase--nexacore' : ''}`} aria-labelledby="rf-category-showcase-title" id="rf-nexa-categories">
      <div className="rf-category-showcase__heading">
        {isNexaCore ? (
          <div className="rf-nexa-deals__title-wrap">
            <span className="rf-nexa-deals__icon"><LayoutGrid className="size-5" aria-hidden="true" /></span>
            <div>
              <p className="rf-section-eyebrow">{isAr ? 'تصفح حسب القسم' : 'BROWSE DEPARTMENTS'}</p>
              <h2 id="rf-category-showcase-title">{isAr ? 'استكشف أقسامنا' : 'Explore our categories'}</h2>
            </div>
          </div>
        ) : (
          <div>
            <p className="rf-discovery__eyebrow">{isAr ? 'اكتشف مجموعات المتجر' : 'FIND YOUR NEXT FAVORITE'}</p>
            <h2 id="rf-category-showcase-title">{isAr ? 'تسوّق حسب التصنيف' : 'Shop by category'}</h2>
            <p>{isAr ? 'ابدأ من القسم الأقرب لما تبحث عنه.' : 'Start with the category closest to what you need.'}</p>
          </div>
        )}
        <div className="rf-category-showcase__heading-actions">
          {!isNexaCore && sortedCategories.length > visibleLimit && (
            <button type="button" className="rf-category-showcase__all" aria-expanded={showAll} aria-controls="rf-category-showcase-grid" onClick={() => setShowAll(value => !value)}>
              {showAll ? (isAr ? 'عرض أقل' : 'Show less') : (isAr ? 'عرض جميع الأقسام' : 'All categories')}
              {showAll ? <ChevronUp className="size-4" aria-hidden="true" /> : <ChevronDown className="size-4" aria-hidden="true" />}
            </button>
          )}
          {!isNexaCore && <button type="button" className="rf-category-showcase__all" onClick={onViewAll}>{isAr ? 'عرض كل المنتجات' : 'View all products'} <ArrowIcon className="size-4" aria-hidden="true" /></button>}
          {isNexaCore && <button type="button" className="rf-category-showcase__view-all" onClick={onViewAll}>{isAr ? 'عرض جميع الأقسام' : 'View all categories'} <ArrowIcon className="size-4" aria-hidden="true" /></button>}
        </div>
      </div>

      <div className={isNexaCore ? 'rf-category-showcase__viewport' : undefined} dir={isNexaCore && isAr ? 'rtl' : 'ltr'}>
        {isNexaCore && <button type="button" className="rf-category-showcase__scroll" aria-label={isAr ? 'الأقسام السابقة' : 'Previous categories'} onClick={() => scrollCategories(isAr ? 1 : -1)}><ArrowLeft className="size-4" aria-hidden="true" /></button>}
        <div id="rf-category-showcase-grid" ref={trackRef} className="rf-category-showcase__grid">
        {visibleCategories.map((category, index) => {
          const CategoryIcon = isNexaCore ? getCategoryIcon(category.name, category.slug) : Shapes;
          const categoryProduct = products.find(product => (product.categoryId === category.id || product.categorySlug === category.slug) && Boolean(product.primaryImageUrl));
          return (
            <button
              key={category.id}
              type="button"
              className={`rf-category-showcase__tile rf-category-showcase__tile--${index % 3}${isNexaCore ? ' rf-ruby-specular' : ''}`}
              onClick={() => onSelect(category.slug)}
            >
              {!isNexaCore && <span className="rf-category-showcase__index">{String(index + 1).padStart(2, '0')}</span>}
              <span className="rf-category-showcase__symbol" aria-hidden="true">
                {isNexaCore && categoryProduct?.primaryImageUrl
                  ? <img src={categoryProduct.primaryImageUrl} alt="" loading="lazy" />
                  : <CategoryIcon className={isNexaCore ? 'size-11' : 'size-5'} strokeWidth={isNexaCore ? 2.1 : 1.8} />}
              </span>
              <span className="rf-category-showcase__name">{isAr ? category.nameAr || category.name : category.name}</span>
              {isNexaCore && <span className="rf-category-showcase__subtitle">{getCategoryEnglishLabel(category.slug)}</span>}
              {!isNexaCore && <span className="rf-category-showcase__arrow"><ArrowIcon className="size-4" aria-hidden="true" /></span>}
            </button>
          );
        })}
        </div>
        {isNexaCore && <button type="button" className="rf-category-showcase__scroll" aria-label={isAr ? 'الأقسام التالية' : 'Next categories'} onClick={() => scrollCategories(isAr ? -1 : 1)}><ArrowRight className="size-4" aria-hidden="true" /></button>}
      </div>
    </section>
  );
}
