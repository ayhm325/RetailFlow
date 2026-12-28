import { useState } from 'react';
import { Search, SlidersHorizontal, X } from 'lucide-react';
import {
  MerchantProductAvailabilityFilter,
  ProductStatus,
  type MerchantBrandDto,
  type MerchantCategoryDto,
} from '@/api/contracts';
import { Button } from '@/components/ui/button';
import type { MerchantProductsFilterState, TriStateFilter } from '../merchant-filters';
import { MerchantActiveFilterChips, type ActiveFilterChip } from '../shared/MerchantActiveFilterChips';
import { MerchantFilterToolbar } from '../shared/MerchantFilterToolbar';
import { MobileFilterSheet } from '../shared/MobileFilterSheet';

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

  const secondaryFilterCount = [
    availabilityFilter !== 'all',
    categoryFilter !== 'all',
    brandFilter !== 'all',
    hasReservationsFilter !== 'all',
  ].filter(Boolean).length;

  const appliedMobileKey = `${availabilityFilter}|${categoryFilter}|${brandFilter}|${hasReservationsFilter}`;
  const [filtersOpen, setFiltersOpen] = useState(secondaryFilterCount > 0);
  const [mobileSheetOpen, setMobileSheetOpen] = useState(false);
  const [mobileDraftState, setMobileDraftState] = useState<{
    baseKey: string;
    values: {
      availabilityStatus: string;
      categoryId: string;
      brandId: string;
      hasReservations: TriStateFilter;
    };
  } | null>(null);
  const showAdvancedFilters = filtersOpen || secondaryFilterCount > 0;
  const currentMobileValues = {
    availabilityStatus: availabilityFilter,
    categoryId: categoryFilter,
    brandId: brandFilter,
    hasReservations: hasReservationsFilter,
  };
  const mobileDraft =
    mobileDraftState && mobileDraftState.baseKey === appliedMobileKey
      ? mobileDraftState.values
      : currentMobileValues;

  const updateMobileDraft = (
    updater: (prev: typeof currentMobileValues) => typeof currentMobileValues
  ) => {
    setMobileDraftState(prev => {
      const base =
        prev && prev.baseKey === appliedMobileKey ? prev.values : currentMobileValues;
      return { baseKey: appliedMobileKey, values: updater(base) };
    });
  };

  const handleMobileSheetOpenChange = (nextOpen: boolean) => {
    if (nextOpen) {
      setMobileDraftState({ baseKey: appliedMobileKey, values: currentMobileValues });
    } else {
      setMobileDraftState(null);
    }
    setMobileSheetOpen(nextOpen);
  };

  const statusTabs = [
    { value: 'all', label: isAr ? 'الكل' : 'All' },
    { value: String(ProductStatus.Published), label: isAr ? 'منشور' : 'Active' },
    { value: String(ProductStatus.Draft), label: isAr ? 'مسودة' : 'Draft' },
    { value: String(ProductStatus.Archived), label: isAr ? 'مؤرشف' : 'Archived' },
  ];

  return (
    <div className="space-y-3 px-4 sm:px-6">
      {/* Shopify-style Index Row: Status Tabs + Compact Search & Filters Toggle */}
      <div className="flex flex-col gap-2.5 lg:flex-row lg:items-center lg:justify-between">
        <div
          role="tablist"
          aria-label={isAr ? 'تصفية المنتجات حسب الحالة' : 'Filter products by status'}
          className="inline-flex max-w-full flex-nowrap items-center gap-[3px] overflow-x-auto rounded-full border border-[var(--merchant-border)] bg-[var(--merchant-surface-secondary)] p-[3px] [scrollbar-width:none] [-ms-overflow-style:none] [&::-webkit-scrollbar]:hidden"
        >
          {statusTabs.map(tab => {
            const active = statusFilter === tab.value;
            return (
              <button
                key={tab.value}
                type="button"
                role="tab"
                aria-selected={active}
                onClick={() =>
                  onUpdateFilterState(prev => ({ ...prev, status: tab.value, page: 1 }))
                }
                className={`shrink-0 whitespace-nowrap rounded-full px-3.5 py-1.5 text-xs transition-all duration-200 ${
                  active
                    ? 'border border-[var(--merchant-border-strong)] bg-white font-semibold text-[var(--merchant-text-primary)] shadow-[var(--merchant-btn-shadow-pill)]'
                    : 'border border-transparent font-medium text-[var(--merchant-text-secondary)] hover:text-[var(--merchant-text-primary)]'
                }`}
              >
                {tab.label}
              </button>
            );
          })}
        </div>

        <MerchantFilterToolbar
          activeFilterCount={secondaryFilterCount}
          filterLabel={isAr ? 'الفلاتر' : 'Filter Products'}
          onOpenMobileFilters={() => handleMobileSheetOpenChange(true)}
          search={
            <form
              onSubmit={e => {
                e.preventDefault();
                onUpdateFilterState(prev => ({ ...prev, q: searchInput, page: 1 }));
              }}
              className="relative min-w-0 flex-1 sm:w-64 sm:flex-none"
            >
              <Search
                className="pointer-events-none absolute top-1/2 size-3.5 -translate-y-1/2 text-muted-foreground start-2.5"
                aria-hidden="true"
              />
              <input
                type="search"
                data-slot="input"
                value={searchInput}
                onChange={e => onSearchInputChange(e.target.value)}
                placeholder={isAr ? 'بحث باسم المنتج أو SKU...' : 'Search name or SKU...'}
                aria-label={isAr ? 'بحث في المنتجات' : 'Search products'}
                className="h-11 w-full rounded-[var(--radius-control)] border border-input bg-card ps-8 pe-3 text-xs text-foreground placeholder:text-muted-foreground md:h-8"
              />
            </form>
          }
          desktopFilters={
            <div className="flex flex-wrap items-center gap-2">
              <Button
                type="button"
                variant="outline"
                size="sm"
                aria-expanded={showAdvancedFilters}
                aria-controls="products-advanced-filters"
                onClick={() => setFiltersOpen(prev => !prev)}
                className="h-8 gap-1.5 px-2.5 text-xs"
              >
                <SlidersHorizontal className="size-3.5" aria-hidden="true" />
                <span>{isAr ? 'فلاتر' : 'Filters'}</span>
                {secondaryFilterCount > 0 && (
                  <span className="inline-flex min-w-4 items-center justify-center rounded-full bg-[var(--merchant-primary-soft)] px-1 text-[10px] font-bold text-[var(--merchant-primary)] tabular-nums">
                    {secondaryFilterCount}
                  </span>
                )}
              </Button>

              {(statusFilter !== 'all' || hasExtraFilters) && (
                <Button type="button" size="sm" variant="ghost" className="h-8 px-2 text-xs" onClick={onClearAll}>
                  <X className="size-3.5" aria-hidden="true" />
                  <span>{isAr ? 'مسح' : 'Clear'}</span>
                </Button>
              )}
            </div>
          }
        />

        <MobileFilterSheet
          open={mobileSheetOpen}
          onOpenChange={handleMobileSheetOpenChange}
          title={isAr ? 'تصفية المنتجات' : 'Filter Products'}
          description={isAr ? 'اختر المخزون والتصنيف والعلامة التجارية.' : 'Filter catalog by stock, category, brand, and reservations.'}
          applyLabel={isAr ? 'تطبيق' : 'Apply'}
          resetLabel={isAr ? 'إعادة ضبط' : 'Reset'}
          closeOnReset={false}
          onReset={() =>
            setMobileDraftState({
              baseKey: appliedMobileKey,
              values: {
                availabilityStatus: 'all',
                categoryId: 'all',
                brandId: 'all',
                hasReservations: 'all',
              },
            })
          }
          onApply={() => {
            const snapshot = mobileDraft;
            setMobileDraftState(null);
            onUpdateFilterState(prev => ({
              ...prev,
              ...snapshot,
              page: 1,
            }));
          }}
        >
          <div className="space-y-3">
            <select
              aria-label={isAr ? 'المخزون (موبايل)' : 'Stock level (mobile)'}
              value={mobileDraft.availabilityStatus}
              onChange={e =>
                updateMobileDraft(prev => ({ ...prev, availabilityStatus: e.target.value }))
              }
              className="h-11 w-full rounded-[var(--radius-control)] border border-input bg-background px-3 text-xs"
            >
              <option value="all">{isAr ? 'كل حالات المخزون' : 'All Stock Levels'}</option>
              <option value={String(MerchantProductAvailabilityFilter.InStock)}>{isAr ? 'متوفر' : 'In Stock'}</option>
              <option value={String(MerchantProductAvailabilityFilter.LowStock)}>{isAr ? 'مخزون منخفض (<= 5)' : 'Low Stock (<= 5)'}</option>
              <option value={String(MerchantProductAvailabilityFilter.OutOfStock)}>{isAr ? 'نافد من المخزون' : 'Out of Stock'}</option>
            </select>

            <select
              aria-label={isAr ? 'التصنيف (موبايل)' : 'Category (mobile)'}
              value={mobileDraft.categoryId}
              onChange={e =>
                updateMobileDraft(prev => ({ ...prev, categoryId: e.target.value }))
              }
              className="h-11 w-full rounded-[var(--radius-control)] border border-input bg-background px-3 text-xs"
            >
              <option value="all">{isAr ? 'كل التصنيفات' : 'All Categories'}</option>
              {categories.map(cat => (
                <option key={cat.id} value={cat.id}>{cat.name}</option>
              ))}
            </select>

            <select
              aria-label={isAr ? 'العلامة التجارية (موبايل)' : 'Brand (mobile)'}
              value={mobileDraft.brandId}
              onChange={e =>
                updateMobileDraft(prev => ({ ...prev, brandId: e.target.value }))
              }
              className="h-11 w-full rounded-[var(--radius-control)] border border-input bg-background px-3 text-xs"
            >
              <option value="all">{isAr ? 'كل العلامات' : 'All Brands'}</option>
              {brands.map(brand => (
                <option key={brand.id} value={brand.id}>{brand.name}</option>
              ))}
            </select>

            <select
              aria-label={isAr ? 'الحجوزات (موبايل)' : 'Reservations (mobile)'}
              value={mobileDraft.hasReservations}
              onChange={e =>
                updateMobileDraft(prev => ({
                  ...prev,
                  hasReservations: e.target.value as TriStateFilter,
                }))
              }
              className="h-11 w-full rounded-[var(--radius-control)] border border-input bg-background px-3 text-xs"
            >
              <option value="all">{isAr ? 'كل الحجوزات' : 'All Reservations'}</option>
              <option value="true">{isAr ? 'يوجد مخزون محجوز' : 'Has Reservations'}</option>
              <option value="false">{isAr ? 'بدون مخزون محجوز' : 'No Reservations'}</option>
            </select>
          </div>
        </MobileFilterSheet>
      </div>

      {/* Collapsible Secondary Filters */}
      {showAdvancedFilters && (
        <div
          id="products-advanced-filters"
          className="grid grid-cols-1 gap-2 rounded-[var(--radius-control)] border border-border bg-muted/40 p-3 sm:grid-cols-2 lg:grid-cols-4"
        >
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
      )}

      <MerchantActiveFilterChips chips={activeFilterChips} onClearAll={onClearAll} />
    </div>
  );
}
