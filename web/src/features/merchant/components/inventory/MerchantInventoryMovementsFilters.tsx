import { Search, X } from 'lucide-react';
import {
  InventoryAdjustmentOperationType,
  type MerchantProductDto,
} from '@/api/contracts';
import { Button } from '@/components/ui/button';
import { MerchantActiveFilterChips, type ActiveFilterChip } from '../shared/MerchantActiveFilterChips';

interface MerchantInventoryMovementsFiltersProps {
  isAr: boolean;
  searchInput: string;
  productFilter: string;
  operationFilter: string;
  fromDate: string;
  toDate: string;
  products: MerchantProductDto[];
  productsHaveMore: boolean;
  loadingMoreProducts: boolean;
  productsLoadError: boolean;
  hasActiveFilters: boolean;
  dateRangeInvalid: boolean;
  activeFilterChips: ActiveFilterChip[];
  onSearchInputChange: (value: string) => void;
  onSearchSubmit: () => void;
  onFromDateChange: (value: string) => void;
  onToDateChange: (value: string) => void;
  onProductFilterChange: (value: string) => void;
  onOperationFilterChange: (value: string) => void;
  onLoadMoreProducts: () => void;
  onResetAllFilters: () => void;
}

export function MerchantInventoryMovementsFilters({
  isAr,
  searchInput,
  productFilter,
  operationFilter,
  fromDate,
  toDate,
  products,
  productsHaveMore,
  loadingMoreProducts,
  productsLoadError,
  hasActiveFilters,
  dateRangeInvalid,
  activeFilterChips,
  onSearchInputChange,
  onSearchSubmit,
  onFromDateChange,
  onToDateChange,
  onProductFilterChange,
  onOperationFilterChange,
  onLoadMoreProducts,
  onResetAllFilters,
}: MerchantInventoryMovementsFiltersProps) {
  return (
    <>
      <div className="space-y-2.5 px-4 sm:px-6">
        <div className="flex flex-col gap-2.5 lg:flex-row lg:items-center">
          <form
            onSubmit={e => {
              e.preventDefault();
              onSearchSubmit();
            }}
            className="relative min-w-0 flex-1"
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
              placeholder={
                isAr
                  ? 'بحث باسم المنتج أو SKU أو رقم الطلب...'
                  : 'Search by product name, SKU, or order #...'
              }
              aria-label={isAr ? 'بحث في حركات المخزون' : 'Search inventory movements'}
              className="h-9 w-full rounded-[var(--radius-control)] border border-input bg-well/60 ps-9 pe-3 text-xs text-foreground placeholder:text-muted-foreground"
            />
          </form>

          <div className="flex flex-wrap items-center gap-1.5">
            <span className="text-[11px] font-medium text-muted-foreground">
              {isAr ? 'تاريخ الحركة:' : 'Movement date:'}
            </span>
            <input
              type="date"
              aria-label={isAr ? 'تاريخ الحركة من' : 'Movement from date'}
              value={fromDate}
              onChange={e => onFromDateChange(e.target.value)}
              className="h-9 rounded-[var(--radius-control)] border border-input bg-background px-2 text-xs"
            />
            <span className="text-xs text-muted-foreground">–</span>
            <input
              type="date"
              aria-label={isAr ? 'تاريخ الحركة إلى' : 'Movement to date'}
              value={toDate}
              onChange={e => onToDateChange(e.target.value)}
              className="h-9 rounded-[var(--radius-control)] border border-input bg-background px-2 text-xs"
            />
            {hasActiveFilters && (
              <Button
                type="button"
                size="sm"
                variant="ghost"
                onClick={onResetAllFilters}
              >
                <X className="size-3.5" aria-hidden="true" />
                <span>{isAr ? 'مسح' : 'Clear'}</span>
              </Button>
            )}
          </div>
        </div>

        <div className="grid grid-cols-1 gap-2 sm:grid-cols-2">
          <div className="flex flex-wrap items-center gap-2">
            <select
              aria-label={isAr ? 'تصفية حسب المنتج' : 'Filter by product'}
              value={productFilter}
              onChange={e => onProductFilterChange(e.target.value)}
              className="h-9 min-w-0 flex-1 rounded-[var(--radius-control)] border border-input px-2.5 text-xs"
            >
              <option value="all">{isAr ? 'كل المنتجات' : 'All Products'}</option>
              {products.map(prod => (
                <option key={prod.id} value={prod.id}>
                  {prod.name}
                  {prod.sku ? ` (${prod.sku})` : ''}
                </option>
              ))}
              {productFilter !== 'all' && !products.some(p => p.id === productFilter) && (
                <option value={productFilter}>
                  {isAr ? 'منتج محدد' : 'Selected product'}
                </option>
              )}
            </select>
            {productsHaveMore && (
              <Button type="button" size="sm" variant="outline" disabled={loadingMoreProducts} onClick={onLoadMoreProducts}>
                {loadingMoreProducts ? (isAr ? 'جارٍ التحميل...' : 'Loading...') : (isAr ? 'تحميل منتجات إضافية' : 'Load more products')}
              </Button>
            )}
            {productsLoadError && (
              <span role="status" className="text-xs text-muted-foreground">
                {isAr ? 'تعذر تحميل المنتجات الإضافية؛ سجل الحركات ما زال متاحًا.' : 'Could not load products; inventory movements remain available.'}
              </span>
            )}
          </div>

          <select
            aria-label={isAr ? 'تصفية حسب نوع العملية' : 'Filter by operation type'}
            value={operationFilter}
            onChange={e => onOperationFilterChange(e.target.value)}
            className="h-9 w-full rounded-[var(--radius-control)] border border-input px-2.5 text-xs"
          >
            <option value="all">{isAr ? 'كل العمليات' : 'All Operations'}</option>
            <option value={String(InventoryAdjustmentOperationType.InitialStock)}>
              {isAr ? 'مخزون ابتدائي' : 'Initial Stock'}
            </option>
            <option value={String(InventoryAdjustmentOperationType.ManualIncrease)}>
              {isAr ? 'زيادة يدوية' : 'Manual Increase'}
            </option>
            <option value={String(InventoryAdjustmentOperationType.ManualDecrease)}>
              {isAr ? 'تخفيض يدوي' : 'Manual Decrease'}
            </option>
            <option value={String(InventoryAdjustmentOperationType.OrderCommitted)}>
              {isAr ? 'خصم تحصيل طلب' : 'Order Committed (COD)'}
            </option>
            <option value={String(InventoryAdjustmentOperationType.WriteOffDamaged)}>
              {isAr ? 'شطب تالف' : 'Damaged Write-Off'}
            </option>
            <option value={String(InventoryAdjustmentOperationType.WriteOffLost)}>
              {isAr ? 'شطب مفقود' : 'Lost Write-Off'}
            </option>
          </select>
        </div>

        <MerchantActiveFilterChips
          chips={activeFilterChips}
          onClearAll={onResetAllFilters}
        />
      </div>

      {dateRangeInvalid && (
        <p role="alert" className="px-4 text-xs text-destructive sm:px-6">
          {isAr
            ? 'تاريخ البداية يجب أن يكون أقدم من أو مساوياً لتاريخ النهاية.'
            : 'Start date must be on or before end date.'}
        </p>
      )}
    </>
  );
}
