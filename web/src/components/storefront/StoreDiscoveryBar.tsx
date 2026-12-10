import { Search, X } from 'lucide-react';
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
  return (
    <section
      aria-label={isAr ? 'البحث والتصنيف' : 'Catalog discovery'}
      className="rf-discovery"
    >
      <div className="rf-discovery__heading">
        <div>
          <span className="rf-discovery__eyebrow">{isAr ? 'الكتالوج' : 'The collection'}</span>
          <h2 className="rf-discovery__title">{isAr ? 'اكتشف المنتجات' : 'Explore the collection'}</h2>
        </div>
        {typeof totalCount === 'number' && (
          <span className="hidden text-sm font-semibold text-muted-foreground tabular-nums sm:inline">
            {isAr ? `${formatNumber(totalCount, locale)} منتج` : `${formatNumber(totalCount, locale)} products`}
          </span>
        )}
      </div>

      {categories.length > 0 && (
        <nav
          aria-label={isAr ? 'تصنيفات المتجر' : 'Store categories'}
          className="rf-category-rail"
        >
          <button
            type="button"
            aria-pressed={categorySlug === 'all'}
            onClick={() => onCategoryChange('all')}
            className={cn(
              'rf-category-chip cursor-pointer outline-none',
              categorySlug === 'all'
                ? 'border-primary bg-primary text-primary-foreground'
                : 'border-border bg-card text-foreground hover:border-primary/40 hover:bg-well'
            )}
          >
            {isAr ? 'كل التصنيفات' : 'All Categories'}
          </button>

          {categories.map(cat => {
            const active = categorySlug === cat.slug;
            return (
              <button
                key={cat.id}
                type="button"
                aria-pressed={active}
                onClick={() => onCategoryChange(cat.slug)}
                className={cn(
                  'rf-category-chip cursor-pointer outline-none',
                  active
                    ? 'border-primary bg-primary text-primary-foreground font-semibold'
                    : 'border-border bg-card text-foreground hover:border-primary/40 hover:bg-well'
                )}
              >
                {isAr ? cat.nameAr || cat.name : cat.name}
              </button>
            );
          })}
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
              className="absolute top-1/2 end-2.5 flex size-6 -translate-y-1/2 cursor-pointer items-center justify-center rounded-full text-muted-foreground transition-colors hover:bg-border/60 hover:text-foreground"
            >
              <X className="size-3.5" aria-hidden="true" />
            </button>
          )}
        </div>

        <div className="flex flex-wrap items-center justify-between gap-2.5 sm:justify-end">
          {typeof totalCount === 'number' && (
            <span className="text-xs font-medium text-muted-foreground tabular-nums">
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
              className="text-xs text-primary hover:bg-well"
            >
              {isAr ? 'مسح الفلاتر' : 'Clear Filters'}
            </Button>
          )}
        </div>
      </div>
    </section>
  );
}
