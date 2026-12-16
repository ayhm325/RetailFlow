import { useEffect, useRef, useState } from 'react';
import { ChevronLeft, ChevronRight, LayoutGrid, Search, X } from 'lucide-react';
import type { CatalogCategoryDto, CatalogSort } from '@/api/contracts';
import { Button } from '@/components/ui/button';
import { Input } from '@/components/ui/input';
import {
  Select,
  SelectContent,
  SelectItem,
  SelectTrigger,
  SelectValue,
} from '@/components/ui/select';
import { formatNumber } from '@/lib/format';
import { getMotionSafeScrollBehavior } from '@/lib/motion';
import { cn } from 'cn';

interface StoreDiscoveryBarProps {
  isAr: boolean;
  locale: string;
  categories: CatalogCategoryDto[];
  categorySlug: string;
  onCategoryChange: (slug: string) => void;
  search: string;
  onSearchChange: (value: string) => void;
  sort: CatalogSort;
  onSortChange: (sort: CatalogSort) => void;
  totalCount?: number;
  hasActiveFilters: boolean;
  onClearFilters: () => void;
}

export function StoreDiscoveryBar({
  isAr,
  locale,
  categories,
  categorySlug,
  onCategoryChange,
  search,
  onSearchChange,
  sort,
  onSortChange,
  totalCount,
  hasActiveFilters,
  onClearFilters,
}: StoreDiscoveryBarProps) {
  const railRef = useRef<HTMLDivElement | null>(null);
  const [isRailPaused, setIsRailPaused] = useState(false);

  // Smooth, low-cost marquee movement for the category chips rail.
  // Pauses on hover, focus, or reduced-motion preference.
  useEffect(() => {
    const rail = railRef.current;
    if (!rail || isRailPaused || categories.length === 0) return;

    const reducedMotion = typeof window.matchMedia === 'function'
      ? window.matchMedia('(prefers-reduced-motion: reduce)')
      : null;
    if (reducedMotion?.matches || typeof window.requestAnimationFrame !== 'function') return;

    let frame = 0;
    let previousTime = 0;
    const pixelsPerMillisecond = 0.028;

    const animate = (time: number) => {
      if (previousTime > 0) {
        const elapsed = Math.min(time - previousTime, 48);
        const loopWidth = rail.scrollWidth / 2;

        if (loopWidth > rail.clientWidth) {
          rail.scrollLeft += elapsed * pixelsPerMillisecond;
          if (rail.scrollLeft >= loopWidth) rail.scrollLeft -= loopWidth;
        }
      }

      previousTime = time;
      frame = window.requestAnimationFrame(animate);
    };

    const start = () => {
      if (!frame && document.visibilityState === 'visible') {
        previousTime = 0;
        frame = window.requestAnimationFrame(animate);
      }
    };
    const stop = () => {
      if (frame) window.cancelAnimationFrame(frame);
      frame = 0;
      previousTime = 0;
    };
    const handleVisibilityChange = () => (document.visibilityState === 'visible' ? start() : stop());

    start();
    document.addEventListener('visibilitychange', handleVisibilityChange);
    return () => {
      stop();
      document.removeEventListener('visibilitychange', handleVisibilityChange);
    };
  }, [isRailPaused, categories.length]);

  const scrollRail = (direction: -1 | 1) => {
    railRef.current?.scrollBy({ left: direction * 260, behavior: getMotionSafeScrollBehavior() });
  };

  const renderCategoryChips = (isDuplicate: boolean) => (
    <div
      className="rf-category-rail__group"
      aria-hidden={isDuplicate || undefined}
      dir={isAr ? 'rtl' : 'ltr'}
    >
      <button
        type="button"
        tabIndex={isDuplicate ? -1 : undefined}
        aria-pressed={isDuplicate ? undefined : categorySlug === 'all'}
        onClick={() => onCategoryChange('all')}
        className={cn(
          'rf-category-chip cursor-pointer outline-none',
          categorySlug === 'all'
            ? 'is-active border-primary bg-primary text-primary-foreground'
            : 'border-border bg-card text-foreground hover:border-primary/40 hover:bg-well'
        )}
      >
        {isAr ? 'كل التصنيفات' : 'All Categories'}
      </button>

      {categories.map(cat => {
        const active = categorySlug === cat.slug;
        return (
          <button
            key={isDuplicate ? `${cat.id}-dup` : cat.id}
            type="button"
            tabIndex={isDuplicate ? -1 : undefined}
            aria-pressed={isDuplicate ? undefined : active}
            onClick={() => onCategoryChange(cat.slug)}
            className={cn(
              'rf-category-chip cursor-pointer outline-none',
              active
                ? 'is-active border-primary bg-primary text-primary-foreground font-semibold'
                : 'border-border bg-card text-foreground hover:border-primary/40 hover:bg-well'
            )}
          >
            {isAr ? cat.nameAr || cat.name : cat.name}
          </button>
        );
      })}
    </div>
  );

  return (
    <section
      aria-label={isAr ? 'البحث والتصنيف' : 'Catalog discovery'}
      className="rf-discovery"
    >
      <div className="rf-discovery__heading">
        <div className="rf-discovery__heading-main">
          <span className="rf-discovery__icon" aria-hidden="true">
            <LayoutGrid className="size-5" />
          </span>
          <div>
            <span className="rf-discovery__eyebrow">{isAr ? 'الكتالوج' : 'The collection'}</span>
            <h2 className="rf-discovery__title">{isAr ? 'اكتشف المنتجات' : 'Explore the collection'}</h2>
          </div>
        </div>
        {typeof totalCount === 'number' && (
          <span className="rf-discovery__count tabular-nums">
            {isAr ? `${formatNumber(totalCount, locale)} منتج` : `${formatNumber(totalCount, locale)} products`}
          </span>
        )}
      </div>

      {categories.length > 0 && (
        <nav
          aria-label={isAr ? 'تصنيفات المتجر' : 'Store categories'}
          className={cn('rf-category-rail-shell', isRailPaused && 'is-paused')}
          onMouseEnter={() => setIsRailPaused(true)}
          onMouseLeave={event => {
            if (!event.currentTarget.contains(document.activeElement)) setIsRailPaused(false);
          }}
          onFocusCapture={() => setIsRailPaused(true)}
          onBlurCapture={event => {
            const nextFocused = event.relatedTarget as Node | null;
            if (!nextFocused || !event.currentTarget.contains(nextFocused)) {
              setIsRailPaused(false);
            }
          }}
          onTouchStart={() => setIsRailPaused(true)}
        >
          <button
            type="button"
            className="rf-category-rail__arrow"
            aria-label={isAr ? 'التصنيفات السابقة' : 'Previous categories'}
            onClick={() => scrollRail(-1)}
          >
            <ChevronLeft className="size-4" aria-hidden="true" />
          </button>

          <div ref={railRef} className="rf-category-rail" dir="ltr">
            {renderCategoryChips(false)}
            {renderCategoryChips(true)}
          </div>

          <button
            type="button"
            className="rf-category-rail__arrow"
            aria-label={isAr ? 'التصنيفات التالية' : 'Next categories'}
            onClick={() => scrollRail(1)}
          >
            <ChevronRight className="size-4" aria-hidden="true" />
          </button>
        </nav>
      )}

      <div className="rf-catalog-tools">
        <div className="relative min-w-0 flex-1">
          <Search
            className="pointer-events-none absolute top-1/2 start-3 size-4 -translate-y-1/2 text-muted-foreground"
            aria-hidden="true"
          />
          <Input
            aria-label={isAr ? 'البحث في المنتجات' : 'Search products'}
            placeholder={isAr ? 'ابحث عن منتج...' : 'Search products...'}
            value={search}
            onChange={e => onSearchChange(e.target.value)}
            className="bg-well/70 ps-9 pe-9"
          />
          {search.length > 0 && (
            <button
              type="button"
              aria-label={isAr ? 'مسح البحث' : 'Clear search'}
              onClick={() => onSearchChange('')}
              className="absolute top-1/2 end-2.5 flex size-6 -translate-y-1/2 cursor-pointer items-center justify-center rounded-full text-foreground transition-colors hover:bg-border/60"
            >
              <X className="size-3.5" aria-hidden="true" />
            </button>
          )}
        </div>

        <div className="flex flex-wrap items-center justify-between gap-2.5 sm:justify-end">
          {typeof totalCount === 'number' && (
            <span className="rf-catalog-tools__count text-xs font-medium text-muted-foreground tabular-nums">
              {isAr
                ? `${formatNumber(totalCount, locale)} نتيجة`
                : `${formatNumber(totalCount, locale)} items`}
            </span>
          )}

          <Select value={sort} onValueChange={val => onSortChange(val as CatalogSort)}>
            <SelectTrigger className="w-full sm:w-[190px]" aria-label={isAr ? 'الترتيب' : 'Sort'}>
              <SelectValue />
            </SelectTrigger>
            <SelectContent>
              <SelectItem value="random">{isAr ? 'عشوائي' : 'Random'}</SelectItem>
              <SelectItem value="newest">{isAr ? 'الأحدث' : 'Newest'}</SelectItem>
              <SelectItem value="price_asc">{isAr ? 'السعر: الأقل أولاً' : 'Price: Low to High'}</SelectItem>
              <SelectItem value="price_desc">{isAr ? 'السعر: الأعلى أولاً' : 'Price: High to Low'}</SelectItem>
              <SelectItem value="name_asc">{isAr ? 'الاسم: أ-ي' : 'Name: A-Z'}</SelectItem>
              <SelectItem value="name_desc">{isAr ? 'الاسم: ي-أ' : 'Name: Z-A'}</SelectItem>
            </SelectContent>
          </Select>

          {hasActiveFilters && (
            <Button
              type="button"
              size="sm"
              variant="ghost"
              onClick={onClearFilters}
              className="rf-catalog-tools__clear text-xs text-primary hover:bg-well"
            >
              {isAr ? 'مسح الفلاتر' : 'Clear Filters'}
            </Button>
          )}
        </div>
      </div>
    </section>
  );
}
