import { useRef, useState, type ComponentType } from 'react';
import { ArrowLeft, ArrowRight, ChevronDown, ChevronUp, LayoutGrid, Shapes } from 'lucide-react';
import { getCategoryIcon } from '@/features/storefront/components/category-icon';
import { getMotionSafeScrollBehavior } from '@/lib/motion';
import type { CatalogCategoryDto } from '@/api/contracts';

type CategoryIconComponent = ComponentType<{ className?: string; strokeWidth?: number }>;

function rotateUrls(urls: string[], seed: number, offset: number): string[] {
  if (urls.length <= 1) return urls;
  const start = Math.abs((seed + offset * 2654435761) | 0) % urls.length;
  return [...urls.slice(start), ...urls.slice(0, start)];
}

function getCategoryImageCandidates(
  category: CatalogCategoryDto,
  visitSeed: number,
  categoryIndex: number,
): string[] {
  const productUrls: string[] = [];
  for (const rawUrl of category.productImageUrls ?? []) {
    const url = rawUrl?.trim();
    if (url && !productUrls.includes(url)) {
      productUrls.push(url);
    }
  }
  const orderedProductUrls = rotateUrls(productUrls, visitSeed, categoryIndex);

  const candidates: string[] = [];
  const appendUnique = (rawUrl: string | null | undefined) => {
    const url = rawUrl?.trim();
    if (url && !candidates.includes(url)) {
      candidates.push(url);
    }
  };

  if (orderedProductUrls.length > 0) {
    // Rotate through real published product images on each visit/refresh,
    // keeping explicit category imageUrl and featured fallback behind them.
    for (const url of orderedProductUrls) appendUnique(url);
    appendUnique(category.imageUrl);
    appendUnique(category.featuredProductImageUrl);
    return candidates;
  }

  appendUnique(category.imageUrl);
  appendUnique(category.featuredProductImageUrl);
  return candidates;
}

function CategoryShowcaseArtwork({
  candidates,
  isStorefront,
  CategoryIcon,
}: {
  candidates: string[];
  isStorefront: boolean;
  CategoryIcon: CategoryIconComponent;
}) {
  const [candidateIndex, setCandidateIndex] = useState(0);
  const currentUrl = candidates[candidateIndex];

  if (!currentUrl) {
    return <CategoryIcon className={isStorefront ? 'size-11' : 'size-5'} strokeWidth={isStorefront ? 2.1 : 1.8} />;
  }

  return (
    <img
      src={currentUrl}
      alt=""
      width={120}
      height={120}
      loading="lazy"
      decoding="async"
      onError={() => setCandidateIndex(index => index + 1)}
    />
  );
}

interface StoreCategoryShowcaseProps {
  categories: CatalogCategoryDto[];
  isAr: boolean;
  isStorefront?: boolean;
  onSelect: (categorySlug: string) => void;
  onViewAll: () => void;
}

export function StoreCategoryShowcase({
  categories,
  isAr,
  isStorefront = false,
  onSelect,
  onViewAll,
}: StoreCategoryShowcaseProps) {
  const [showAll, setShowAll] = useState(false);
  const [visitSeed] = useState(() => Math.floor(Math.random() * 2_147_483_647));
  const trackRef = useRef<HTMLDivElement | null>(null);
  // Storefront hides categories that have no published products (productCount includes subcategories).
  const shownCategories = isStorefront ? categories.filter(category => (category.productCount ?? 0) > 0) : categories;
  if (shownCategories.length === 0) return null;
  const sortedCategories = [...shownCategories].sort((a, b) => a.sortOrder - b.sortOrder);
  const visibleLimit = isStorefront ? sortedCategories.length : 8;
  const visibleCategories = showAll ? sortedCategories : sortedCategories.slice(0, visibleLimit);
  const ArrowIcon = isAr ? ArrowLeft : ArrowRight;
  const scrollCategories = (direction: -1 | 1) => trackRef.current?.scrollBy({
    left: direction * Math.max(240, (trackRef.current?.clientWidth ?? 900) * .72),
    behavior: getMotionSafeScrollBehavior(),
  });

  return (
    <section className={`rf-category-showcase ${isStorefront ? 'rf-category-showcase--storefront' : ''}`} aria-labelledby="rf-category-showcase-title" id="rf-sf-categories">
      <div className="rf-category-showcase__heading">
        {isStorefront ? (
          <div className="rf-sf-deals__title-wrap">
            <span className="rf-sf-deals__icon"><LayoutGrid className="size-5" aria-hidden="true" /></span>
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
          {!isStorefront && sortedCategories.length > visibleLimit && (
            <button type="button" className="rf-category-showcase__all" aria-expanded={showAll} aria-controls="rf-category-showcase-grid" onClick={() => setShowAll(value => !value)}>
              {showAll ? (isAr ? 'عرض أقل' : 'Show less') : (isAr ? 'عرض جميع الأقسام' : 'All categories')}
              {showAll ? <ChevronUp className="size-4" aria-hidden="true" /> : <ChevronDown className="size-4" aria-hidden="true" />}
            </button>
          )}
          {!isStorefront && <button type="button" className="rf-category-showcase__all" onClick={onViewAll}>{isAr ? 'عرض كل المنتجات' : 'View all products'} <ArrowIcon className="size-4" aria-hidden="true" /></button>}
          {isStorefront && <button type="button" className="rf-category-showcase__view-all" onClick={onViewAll}>{isAr ? 'عرض جميع الأقسام' : 'View all categories'} <ArrowIcon className="size-4" aria-hidden="true" /></button>}
        </div>
      </div>

      <div className={isStorefront ? 'rf-category-showcase__viewport' : undefined} dir={isStorefront && isAr ? 'rtl' : 'ltr'}>
        {isStorefront && <button type="button" className="rf-category-showcase__scroll" aria-label={isAr ? 'الأقسام السابقة' : 'Previous categories'} onClick={() => scrollCategories(isAr ? 1 : -1)}><ArrowLeft className="size-4" aria-hidden="true" /></button>}
        <div id="rf-category-showcase-grid" ref={trackRef} className="rf-category-showcase__grid">
        {visibleCategories.map((category, index) => {
          const CategoryIcon = isStorefront ? getCategoryIcon(category.name, category.slug) : Shapes;
          const imageCandidates = isStorefront
            ? getCategoryImageCandidates(category, visitSeed, index)
            : [];
          const categoryName = <span className="rf-category-showcase__name">{isAr ? category.nameAr || category.name : category.name}</span>;
          const symbol = (
            <span className="rf-category-showcase__symbol" aria-hidden="true">
              <CategoryShowcaseArtwork
                key={imageCandidates.join('\n')}
                candidates={imageCandidates}
                isStorefront={isStorefront}
                CategoryIcon={CategoryIcon}
              />
            </span>
          );
          return (
            <button
              key={category.id}
              type="button"
              className={`rf-category-showcase__tile rf-category-showcase__tile--${index % 3}${isStorefront ? ' rf-category-showcase__tile--storefront' : ''}`}
              onClick={() => onSelect(category.slug)}
            >
              {!isStorefront && <span className="rf-category-showcase__index">{String(index + 1).padStart(2, '0')}</span>}
              {isStorefront && categoryName}
              {isStorefront ? <span className="rf-category-showcase__stage">{symbol}</span> : symbol}
              {!isStorefront && categoryName}
              {!isStorefront && <span className="rf-category-showcase__arrow"><ArrowIcon className="size-4" aria-hidden="true" /></span>}
            </button>
          );
        })}
        </div>
        {isStorefront && <button type="button" className="rf-category-showcase__scroll" aria-label={isAr ? 'الأقسام التالية' : 'Next categories'} onClick={() => scrollCategories(isAr ? -1 : 1)}><ArrowRight className="size-4" aria-hidden="true" /></button>}
      </div>
    </section>
  );
}
