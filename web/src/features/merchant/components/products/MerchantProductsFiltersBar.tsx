import { Search, X } from 'lucide-react';
import {
  MerchantProductAvailabilityFilter,
  type MerchantBrandDto,
  type MerchantCategoryDto,
} from '@/api/contracts';
import { Button } from '@/components/ui/button';
import type { MerchantProductsFilterState, TriStateFilter } from '../merchant-filters';
import { MerchantActiveFilterChips, type ActiveFilterChip } from '../shared/MerchantActiveFilterChips';

export function MerchantProductsFiltersBar({
  isAr,
  filterState,
  searchInput,
  hasExtraFilters,
  categories,
  brands,
  activeFilterChips,
  onSearchInputChange,
  onUpdateFilterState,
  onClearAll,
}: {
  isAr: boolean;
  filterState: MerchantProductsFilterState;
  searchInput: string;
  hasExtraFilters: boolean;
  categories: MerchantCategoryDto[];
  brands: MerchantBrandDto[];
  activeFilterChips: ActiveFilterChip[];
  onSearchInputChange: (value: string) => void;
  onUpdateFilterState: (updater: (prev: MerchantProductsFilterState) => MerchantProductsFilterState) => void;
  onClearAll: () => void;
}) {
  const {
    status: statusFilter,
    availabilityStatus: availabilityFilter,
    categoryId: categoryFilter,
    brandId: brandFilter,
    hasReservations: hasReservationsFilter,
  } = filterState;

  return (
    <div className="space-y-2.5 px-4 sm:px-6">
      <div className="flex flex-wrap items-center gap-2.5">
        <form
          onSubmit={e => {
            e.preventDefault();
            onUpdateFilterState(prev => ({ ...prev, q: searchInput, page: 1 }));
          }}
          className="relative min-w-[200px] flex-1"
        >
          <Search
            className="pointer-events-none absolute top-1/2 size-4 -translate-y-1/2 text-muted-foreground start-3"
            aria-hidden="true"
          />
          <input
            type="search"
            data-slot="input"
            value={searchInput}
            onChange={e => onSearchInputChange(e.target.value)}
            placeholder={isAr ? 'بحث باسم المنتج أو SKU...' : 'Search by product name or SKU...'}
            aria-label={isAr ? 'بحث في المنتجات' : 'Search products'}
            className="h-9 w-full rounded-[var(--radius-control)] border border-input bg-well/60 ps-9 pe-3 text-xs text-foreground placeholder:text-muted-foreground"
          />
        </form>

        {(statusFilter !== 'all' || hasExtraFilters) && (
          <Button type="button" size="sm" variant="ghost" onClick={onClearAll}>
            <X className="size-3.5" aria-hidden="true" />
            <span>{isAr ? 'مسح' : 'Clear'}</span>
          </Button>
        )}
      </div>

      <div className="grid grid-cols-1 gap-2 sm:grid-cols-2 lg:grid-cols-4">
        <select
          aria-label={isAr ? 'تصفية حسب توفر المخزون' : 'Filter by stock availability'}
          value={availabilityFilter}
          onChange={e =>
            onUpdateFilterState(prev => ({ ...prev, availabilityStatus: e.target.value, page: 1 }))
          }
          className="h-9 w-full rounded-[var(--radius-control)] border border-input px-2.5 text-xs"
        >
          <option value="all">{isAr ? 'كل حالات المخزون' : 'All Stock Levels'}</option>
          <option value={String(MerchantProductAvailabilityFilter.InStock)}>
            {isAr ? 'متوفر' : 'In Stock'}
          </option>
          <option value={String(MerchantProductAvailabilityFilter.LowStock)}>
            {isAr ? 'مخزون منخفض (<= 5)' : 'Low Stock (<= 5)'}
          </option>
          <option value={String(MerchantProductAvailabilityFilter.OutOfStock)}>
            {isAr ? 'نافد من المخزون' : 'Out of Stock'}
          </option>
        </select>

        <select
          aria-label={isAr ? 'تصفية حسب التصنيف' : 'Filter by category'}
          value={categoryFilter}
          onChange={e =>
            onUpdateFilterState(prev => ({ ...prev, categoryId: e.target.value, page: 1 }))
          }
          className="h-9 w-full rounded-[var(--radius-control)] border border-input px-2.5 text-xs"
        >
          <option value="all">{isAr ? 'كل التصنيفات' : 'All Categories'}</option>
          {categories.map(cat => (
            <option key={cat.id} value={cat.id}>
              {cat.name}
            </option>
          ))}
        </select>

        <select
          aria-label={isAr ? 'تصفية حسب العلامة التجارية' : 'Filter by brand'}
          value={brandFilter}
          onChange={e =>
            onUpdateFilterState(prev => ({ ...prev, brandId: e.target.value, page: 1 }))
          }
          className="h-9 w-full rounded-[var(--radius-control)] border border-input px-2.5 text-xs"
        >
          <option value="all">{isAr ? 'كل العلامات' : 'All Brands'}</option>
          {brands.map(brand => (
            <option key={brand.id} value={brand.id}>
              {brand.name}
            </option>
          ))}
          {brandFilter !== 'all' && !brands.some(b => b.id === brandFilter) && (
            <option value={brandFilter}>{isAr ? 'علامة غير معروفة' : 'Unknown brand'}</option>
          )}
        </select>

        <select
          aria-label={isAr ? 'تصفية حسب الحجوزات' : 'Filter by reservations'}
          value={hasReservationsFilter}
          onChange={e =>
            onUpdateFilterState(prev => ({
              ...prev,
              hasReservations: e.target.value as TriStateFilter,
              page: 1,
            }))
          }
          className="h-9 w-full rounded-[var(--radius-control)] border border-input px-2.5 text-xs"
        >
          <option value="all">{isAr ? 'كل الحجوزات' : 'All Reservations'}</option>
          <option value="true">{isAr ? 'يوجد مخزون محجوز' : 'Has Reservations'}</option>
          <option value="false">{isAr ? 'بدون مخزون محجوز' : 'No Reservations'}</option>
        </select>
      </div>

      <MerchantActiveFilterChips chips={activeFilterChips} onClearAll={onClearAll} />
    </div>
  );
}
