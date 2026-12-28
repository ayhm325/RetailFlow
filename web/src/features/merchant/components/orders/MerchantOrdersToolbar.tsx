import { useState, type ButtonHTMLAttributes } from 'react';
import { Search, SlidersHorizontal, X } from 'lucide-react';
import PillNav from '@/components/effects/PillNav';
import type { ApiError } from '@/api/client';
import {
  FulfillmentMode,
  FulfillmentStatus,
  OrderStatus,
  PaymentStatus,
} from '@/api/contracts';
import type {
  MerchantOrderSortDirection,
  MerchantOrderSortField,
} from '@/api/endpoints';
import { Button } from '@/components/ui/button';
import type { MerchantOrdersFilterState, TriStateFilter } from '../merchant-filters';
import {
  MerchantActiveFilterChips,
  type ActiveFilterChip,
} from '../shared/MerchantActiveFilterChips';
import { MerchantFilterToolbar } from '../shared/MerchantFilterToolbar';
import { MobileFilterSheet } from '../shared/MobileFilterSheet';
import { MerchantSavedOrderViewsBar } from './MerchantSavedOrderViewsBar';

function PillNavOrderButton({
  href: _href,
  ...props
}: ButtonHTMLAttributes<HTMLButtonElement> & { href?: string }) {
  void _href;
  return <button type="button" {...props} />;
}

export function MerchantOrdersToolbar({
  slug,
  isAr,
  filterState,
  searchInput,
  hasActiveFilters,
  hasExplicitUrlParams,
  activeFilterChips,
  onSearchInputChange,
  onUpdateFilterState,
  onApplySavedViewDefinition,
  onResetAllFilters,
  onConflictError,
}: {
  slug: string;
  isAr: boolean;
  filterState: MerchantOrdersFilterState;
  searchInput: string;
  hasActiveFilters: boolean;
  hasExplicitUrlParams: boolean;
  activeFilterChips: ActiveFilterChip[];
  onSearchInputChange: (value: string) => void;
  onUpdateFilterState: (
    updater: (prev: MerchantOrdersFilterState) => MerchantOrdersFilterState
  ) => void;
  onApplySavedViewDefinition: (patch: Omit<MerchantOrdersFilterState, 'q' | 'page'>) => void;
  onResetAllFilters: () => void;
  onConflictError: (err: ApiError) => void;
}) {
  const {
    orderStatus: orderStatusFilter,
    fulfillmentStatus: fulfillmentStatusFilter,
    fulfillmentMode: fulfillmentModeFilter,
    paymentStatus: paymentStatusFilter,
    hasPendingDisposition: pendingDispositionFilter,
    fromDate,
    toDate,
    sortBy,
    sortDir,
  } = filterState;

  const secondaryFilterCount = [
    orderStatusFilter !== 'all',
    fulfillmentStatusFilter !== 'all',
    fulfillmentModeFilter !== 'all',
    paymentStatusFilter !== 'all',
    pendingDispositionFilter !== 'all',
  ].filter(Boolean).length;

  const appliedMobileKey = `${slug}|${fromDate}|${toDate}|${orderStatusFilter}|${fulfillmentStatusFilter}|${paymentStatusFilter}`;
  const [filtersOpen, setFiltersOpen] = useState(secondaryFilterCount > 0);
  const [mobileSheetState, setMobileSheetState] = useState<{
    open: boolean;
    slug: string;
  }>({ open: false, slug });
  const [mobileDraftState, setMobileDraftState] = useState<{
    baseKey: string;
    values: {
      fromDate: string;
      toDate: string;
      orderStatus: string;
      fulfillmentStatus: string;
      paymentStatus: string;
    };
  } | null>(null);
  const showAdvancedFilters = filtersOpen || secondaryFilterCount > 0;
  const mobileSheetOpen = mobileSheetState.open && mobileSheetState.slug === slug;
  const currentMobileValues = {
    fromDate,
    toDate,
    orderStatus: orderStatusFilter,
    fulfillmentStatus: fulfillmentStatusFilter,
    paymentStatus: paymentStatusFilter,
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
      setMobileSheetState({ open: true, slug });
      return;
    }
    setMobileDraftState(null);
    setMobileSheetState({ open: false, slug });
  };

  const quickTabs = [
    {
      id: 'all',
      label: isAr ? 'جميع الطلبات' : 'All Orders',
      active:
        orderStatusFilter === 'all' &&
        paymentStatusFilter === 'all' &&
        fulfillmentStatusFilter === 'all',
      onSelect: () =>
        onUpdateFilterState(prev => ({
          ...prev,
          orderStatus: 'all',
          fulfillmentStatus: 'all',
          paymentStatus: 'all',
          page: 1,
        })),
    },
    {
      id: 'pending',
      label: isAr ? 'بانتظار التأكيد' : 'Pending',
      active: orderStatusFilter === String(OrderStatus.Pending),
      onSelect: () =>
        onUpdateFilterState(prev => ({
          ...prev,
          orderStatus: String(OrderStatus.Pending),
          fulfillmentStatus: 'all',
          paymentStatus: 'all',
          page: 1,
        })),
    },
    {
      id: 'confirmed',
      label: isAr ? 'الطلبات المؤكدة' : 'Confirmed Orders',
      active:
        orderStatusFilter === String(OrderStatus.Confirmed) &&
        fulfillmentStatusFilter === 'all' &&
        paymentStatusFilter === 'all',
      onSelect: () =>
        onUpdateFilterState(prev => ({
          ...prev,
          orderStatus: String(OrderStatus.Confirmed),
          fulfillmentStatus: 'all',
          paymentStatus: 'all',
          page: 1,
        })),
    },
    {
      id: 'cod-pending',
      label: isAr ? 'بانتظار تحصيل COD' : 'Awaiting COD',
      active: paymentStatusFilter === String(PaymentStatus.Pending),
      onSelect: () =>
        onUpdateFilterState(prev => ({
          ...prev,
          orderStatus: 'all',
          fulfillmentStatus: 'all',
          paymentStatus: String(PaymentStatus.Pending),
          page: 1,
        })),
    },
    {
      id: 'failed',
      label: isAr ? 'فشل التوصيل' : 'Failed Delivery',
      active: fulfillmentStatusFilter === String(FulfillmentStatus.Failed),
      onSelect: () =>
        onUpdateFilterState(prev => ({
          ...prev,
          orderStatus: 'all',
          fulfillmentStatus: String(FulfillmentStatus.Failed),
          paymentStatus: 'all',
          page: 1,
        })),
    },
  ];
  const activeTab = quickTabs.find(t => t.active);

  return (
    <div className="min-w-0 space-y-3">
      <MerchantSavedOrderViewsBar
        slug={slug}
        isAr={isAr}
        filterState={filterState}
        hasExplicitUrlParams={hasExplicitUrlParams}
        onApplyDefinition={onApplySavedViewDefinition}
        onResetToAllOrders={onResetAllFilters}
        onConflictError={onConflictError}
      />
      <div className="flex min-w-0 flex-wrap items-center justify-between gap-2">
        <div
          role="region"
          tabIndex={0}
          aria-label={isAr ? 'تصفية سريعة للطلبات' : 'Quick order filters'}
          className="w-full min-w-0 max-w-full overflow-x-auto pb-1.5 pe-4 [scrollbar-width:none] [-ms-overflow-style:none] [&::-webkit-scrollbar]:hidden"
        >
          <div className="w-max min-w-full">
            <PillNav
              items={quickTabs.map(t => ({ label: t.label, href: `#${t.id}` }))}
              activeHref={activeTab ? `#${activeTab.id}` : undefined}
              linkComponent={PillNavOrderButton}
              onItemClick={item => {
                const targetId = (item.href ?? '').replace('#', '');
                quickTabs.find(t => t.id === targetId)?.onSelect();
              }}
              theme="light"
              size="sm"
              surface="solid"
              indicator="none"
              highlightColor="var(--merchant-primary)"
              highlightTextColor="var(--merchant-primary-foreground)"
              barColor="var(--merchant-surface-secondary)"
              textColor="var(--merchant-text-secondary)"
              collapse="never"
              intro={false}
              ariaLabel={isAr ? 'تصفية سريعة للطلبات' : 'Quick order filters'}
            />
          </div>
        </div>

        {hasActiveFilters && (
          <Button type="button" size="sm" variant="ghost" onClick={onResetAllFilters}>
            <X className="size-3.5" aria-hidden="true" />
            <span>{isAr ? 'مسح' : 'Clear'}</span>
          </Button>
        )}
      </div>

      <MerchantFilterToolbar
        activeFilterCount={secondaryFilterCount + (fromDate || toDate ? 1 : 0)}
        filterLabel={isAr ? 'الفلاتر' : 'Filter Orders'}
        onOpenMobileFilters={() => handleMobileSheetOpenChange(true)}
        search={
          <form
            onSubmit={e => {
              e.preventDefault();
              onUpdateFilterState(prev => ({ ...prev, q: searchInput, page: 1 }));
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
                  ? 'بحث برقم الطلب أو رقم هاتف العميل...'
                  : 'Search by order # or customer phone...'
              }
              aria-label={isAr ? 'بحث في الطلبات' : 'Search orders'}
              className="h-11 w-full rounded-[var(--radius-control)] border border-input bg-background ps-9 pe-3 text-xs text-foreground placeholder:text-muted-foreground md:h-9"
            />
          </form>
        }
        desktopFilters={
          <div className="flex flex-wrap items-center gap-2">
            <div className="flex items-center gap-1.5">
              <span className="sr-only sm:not-sr-only text-[11px] font-medium text-muted-foreground">
                {isAr ? 'تاريخ الإنشاء:' : 'Created:'}
              </span>
              <label className="sr-only" htmlFor="ordersFromDate">
                {isAr ? 'تاريخ إنشاء الطلب من' : 'Order created from date'}
              </label>
              <input
                id="ordersFromDate"
                type="date"
                aria-label={isAr ? 'تاريخ إنشاء الطلب من' : 'Order created from date'}
                value={fromDate}
                onChange={e =>
                  onUpdateFilterState(prev => ({ ...prev, fromDate: e.target.value, page: 1 }))
                }
                className="h-9 rounded-[var(--radius-control)] border border-input bg-background px-2 text-xs"
              />
              <span className="text-xs text-muted-foreground">–</span>
              <label className="sr-only" htmlFor="ordersToDate">
                {isAr ? 'تاريخ إنشاء الطلب إلى' : 'Order created to date'}
              </label>
              <input
                id="ordersToDate"
                type="date"
                aria-label={isAr ? 'تاريخ إنشاء الطلب إلى' : 'Order created to date'}
                value={toDate}
                onChange={e =>
                  onUpdateFilterState(prev => ({ ...prev, toDate: e.target.value, page: 1 }))
                }
                className="h-9 rounded-[var(--radius-control)] border border-input bg-background px-2 text-xs"
              />
            </div>

            <Button
              type="button"
              variant="outline"
              size="sm"
              aria-expanded={showAdvancedFilters}
              aria-controls="orders-advanced-filters"
              onClick={() => setFiltersOpen(prev => !prev)}
              className="h-9 gap-1.5 px-3 text-xs"
            >
              <SlidersHorizontal className="size-3.5" aria-hidden="true" />
              <span>{isAr ? 'فلاتر متقدمة' : 'Filters'}</span>
              {secondaryFilterCount > 0 && (
                <span className="inline-flex min-w-4 items-center justify-center rounded-full bg-[var(--merchant-primary-soft)] px-1 text-[10px] font-bold text-[var(--merchant-primary-active)] tabular-nums">
                  {secondaryFilterCount}
                </span>
              )}
            </Button>
          </div>
        }
      />

      <MobileFilterSheet
        open={mobileSheetOpen}
        onOpenChange={handleMobileSheetOpenChange}
        title={isAr ? 'تصفية الطلبات' : 'Filter Orders'}
        description={
          isAr
            ? 'اختر نطاق التاريخ والحالات المطلوبة لتصفية قائمة الطلبات.'
            : 'Choose date range and statuses to narrow the orders list.'
        }
        applyLabel={isAr ? 'تطبيق' : 'Apply'}
        resetLabel={isAr ? 'إعادة ضبط' : 'Reset'}
        closeOnReset={false}
        onReset={() =>
          setMobileDraftState({
            baseKey: appliedMobileKey,
            values: {
              fromDate: '',
              toDate: '',
              orderStatus: 'all',
              fulfillmentStatus: 'all',
              paymentStatus: 'all',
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
          <div className="grid grid-cols-2 gap-2">
            <label className="space-y-1 text-xs font-medium text-foreground">
              <span>{isAr ? 'من تاريخ' : 'From'}</span>
              <input
                type="date"
                value={mobileDraft.fromDate}
                onChange={e =>
                  updateMobileDraft(prev => ({ ...prev, fromDate: e.target.value }))
                }
                className="h-11 w-full rounded-[var(--radius-control)] border border-input bg-background px-2.5 text-xs"
              />
            </label>
            <label className="space-y-1 text-xs font-medium text-foreground">
              <span>{isAr ? 'إلى تاريخ' : 'To'}</span>
              <input
                type="date"
                value={mobileDraft.toDate}
                onChange={e =>
                  updateMobileDraft(prev => ({ ...prev, toDate: e.target.value }))
                }
                className="h-11 w-full rounded-[var(--radius-control)] border border-input bg-background px-2.5 text-xs"
              />
            </label>
          </div>

          <select
            aria-label={isAr ? 'حالة الطلب (موبايل)' : 'Order status (mobile)'}
            value={mobileDraft.orderStatus}
            onChange={e =>
              updateMobileDraft(prev => ({ ...prev, orderStatus: e.target.value }))
            }
            className="h-11 w-full rounded-[var(--radius-control)] border border-input bg-background px-3 text-xs"
          >
            <option value="all">{isAr ? 'كل حالات الطلب' : 'All Order Statuses'}</option>
            <option value={String(OrderStatus.Pending)}>{isAr ? 'معلق' : 'Pending'}</option>
            <option value={String(OrderStatus.Confirmed)}>{isAr ? 'مؤكد' : 'Confirmed'}</option>
            <option value={String(OrderStatus.Completed)}>{isAr ? 'مكتمل' : 'Completed'}</option>
            <option value={String(OrderStatus.Cancelled)}>{isAr ? 'ملغي' : 'Cancelled'}</option>
            <option value={String(OrderStatus.Rejected)}>{isAr ? 'مرفوض' : 'Rejected'}</option>
          </select>

          <select
            aria-label={isAr ? 'حالة التجهيز (موبايل)' : 'Fulfillment status (mobile)'}
            value={mobileDraft.fulfillmentStatus}
            onChange={e =>
              updateMobileDraft(prev => ({
                ...prev,
                fulfillmentStatus: e.target.value,
              }))
            }
            className="h-11 w-full rounded-[var(--radius-control)] border border-input bg-background px-3 text-xs"
          >
            <option value="all">{isAr ? 'كل حالات التجهيز' : 'All Fulfillment'}</option>
            <option value={String(FulfillmentStatus.Unfulfilled)}>{isAr ? 'غير مجهز' : 'Unfulfilled'}</option>
            <option value={String(FulfillmentStatus.Preparing)}>{isAr ? 'قيد التجهيز' : 'Preparing'}</option>
            <option value={String(FulfillmentStatus.OutForDelivery)}>{isAr ? 'خرج للتوصيل' : 'Out for Delivery'}</option>
            <option value={String(FulfillmentStatus.Delivered)}>{isAr ? 'تم التوصيل' : 'Delivered'}</option>
            <option value={String(FulfillmentStatus.Failed)}>{isAr ? 'فشل التوصيل' : 'Failed'}</option>
          </select>

          <select
            aria-label={isAr ? 'حالة الدفع (موبايل)' : 'Payment status (mobile)'}
            value={mobileDraft.paymentStatus}
            onChange={e =>
              updateMobileDraft(prev => ({ ...prev, paymentStatus: e.target.value }))
            }
            className="h-11 w-full rounded-[var(--radius-control)] border border-input bg-background px-3 text-xs"
          >
            <option value="all">{isAr ? 'كل حالات الدفع' : 'All Payments'}</option>
            <option value={String(PaymentStatus.Pending)}>{isAr ? 'معلق' : 'Pending'}</option>
            <option value={String(PaymentStatus.Collected)}>{isAr ? 'محصّل' : 'Collected'}</option>
            <option value={String(PaymentStatus.Voided)}>{isAr ? 'ملغي' : 'Voided'}</option>
          </select>
        </div>
      </MobileFilterSheet>

      {showAdvancedFilters && (
        <div
          id="orders-advanced-filters"
          className="grid grid-cols-1 gap-2 rounded-[var(--radius-control)] border border-border bg-card p-3 sm:grid-cols-2 lg:grid-cols-4"
        >
        <select
          aria-label={isAr ? 'تصفية حسب حالة الطلب' : 'Filter by order status'}
          value={orderStatusFilter}
          onChange={e =>
            onUpdateFilterState(prev => ({ ...prev, orderStatus: e.target.value, page: 1 }))
          }
          className="h-9 w-full rounded-[var(--radius-control)] border border-input px-2.5 text-xs"
        >
          <option value="all">{isAr ? 'كل الحالات' : 'All Order Statuses'}</option>
          <option value={String(OrderStatus.Pending)}>{isAr ? 'معلق' : 'Pending'}</option>
          <option value={String(OrderStatus.Confirmed)}>{isAr ? 'مؤكد' : 'Confirmed'}</option>
          <option value={String(OrderStatus.Completed)}>{isAr ? 'مكتمل' : 'Completed'}</option>
          <option value={String(OrderStatus.Cancelled)}>{isAr ? 'ملغي' : 'Cancelled'}</option>
          <option value={String(OrderStatus.Rejected)}>{isAr ? 'مرفوض' : 'Rejected'}</option>
        </select>

        <select
          aria-label={isAr ? 'تصفية حسب حالة التجهيز' : 'Filter by fulfillment status'}
          value={fulfillmentStatusFilter}
          onChange={e =>
            onUpdateFilterState(prev => ({
              ...prev,
              fulfillmentStatus: e.target.value,
              page: 1,
            }))
          }
          className="h-9 w-full rounded-[var(--radius-control)] border border-input px-2.5 text-xs"
        >
          <option value="all">{isAr ? 'كل مراحل التجهيز' : 'All Fulfillment'}</option>
          <option value={String(FulfillmentStatus.Unfulfilled)}>{isAr ? 'غير مجهز' : 'Unfulfilled'}</option>
          <option value={String(FulfillmentStatus.Preparing)}>{isAr ? 'قيد التجهيز' : 'Preparing'}</option>
          <option value={String(FulfillmentStatus.OutForDelivery)}>{isAr ? 'قيد التوصيل' : 'Out for Delivery'}</option>
          <option value={String(FulfillmentStatus.ReadyForPickup)}>{isAr ? 'جاهز للاستلام' : 'Ready for Pickup'}</option>
          <option value={String(FulfillmentStatus.Delivered)}>{isAr ? 'تم التوصيل' : 'Delivered'}</option>
          <option value={String(FulfillmentStatus.PickedUp)}>{isAr ? 'تم الاستلام' : 'Picked Up'}</option>
          <option value={String(FulfillmentStatus.Failed)}>{isAr ? 'فشل التوصيل' : 'Failed'}</option>
          <option value={String(FulfillmentStatus.Cancelled)}>{isAr ? 'تنفيذ ملغي' : 'Cancelled'}</option>
        </select>

        <select
          aria-label={isAr ? 'تصفية حسب طريقة الاستلام' : 'Filter by fulfillment mode'}
          value={fulfillmentModeFilter}
          onChange={e =>
            onUpdateFilterState(prev => ({ ...prev, fulfillmentMode: e.target.value, page: 1 }))
          }
          className="h-9 w-full rounded-[var(--radius-control)] border border-input px-2.5 text-xs"
        >
          <option value="all">{isAr ? 'كل الطرق' : 'All Modes'}</option>
          <option value={String(FulfillmentMode.Delivery)}>{isAr ? 'توصيل' : 'Delivery'}</option>
          <option value={String(FulfillmentMode.Pickup)}>{isAr ? 'استلام من المتجر' : 'Pickup'}</option>
        </select>

        <select
          aria-label={isAr ? 'تصفية حسب حالة الدفع' : 'Filter by payment status'}
          value={paymentStatusFilter}
          onChange={e =>
            onUpdateFilterState(prev => ({ ...prev, paymentStatus: e.target.value, page: 1 }))
          }
          className="h-9 w-full rounded-[var(--radius-control)] border border-input px-2.5 text-xs"
        >
          <option value="all">{isAr ? 'كل حالات الدفع' : 'All Payments'}</option>
          <option value={String(PaymentStatus.Pending)}>{isAr ? 'COD معلق' : 'COD Pending'}</option>
          <option value={String(PaymentStatus.Collected)}>{isAr ? 'تم التحصيل' : 'Collected'}</option>
          <option value={String(PaymentStatus.Voided)}>{isAr ? 'ملغي الدفع' : 'Voided'}</option>
        </select>

        <select
          aria-label={isAr ? 'تصفية حسب تسوية المخزون المعلقة' : 'Filter by pending disposition'}
          value={pendingDispositionFilter}
          onChange={e =>
            onUpdateFilterState(prev => ({
              ...prev,
              hasPendingDisposition: e.target.value as TriStateFilter,
              page: 1,
            }))
          }
          className="h-9 w-full rounded-[var(--radius-control)] border border-input px-2.5 text-xs"
        >
          <option value="all">{isAr ? 'كل حالات التسوية' : 'All Dispositions'}</option>
          <option value="true">{isAr ? 'بانتظار تسوية المخزون' : 'Pending Disposition'}</option>
          <option value="false">{isAr ? 'بدون تسوية معلقة' : 'No Pending Disposition'}</option>
        </select>

        <select
          aria-label={isAr ? 'ترتيب الطلبات حسب' : 'Sort orders by'}
          value={sortBy}
          onChange={e =>
            onUpdateFilterState(prev => ({
              ...prev,
              sortBy: e.target.value as MerchantOrderSortField,
              page: 1,
            }))
          }
          className="h-9 w-full rounded-[var(--radius-control)] border border-input px-2.5 text-xs"
        >
          <option value="createdAt">{isAr ? 'تاريخ الإنشاء' : 'Sort: Created Date'}</option>
          <option value="orderNumber">{isAr ? 'رقم الطلب' : 'Sort: Order Number'}</option>
          <option value="total">{isAr ? 'إجمالي الطلب' : 'Sort: Order Total'}</option>
          <option value="orderStatus">{isAr ? 'حالة الطلب' : 'Sort: Order Status'}</option>
          <option value="fulfillmentStatus">{isAr ? 'حالة التجهيز' : 'Sort: Fulfillment Status'}</option>
          <option value="paymentStatus">{isAr ? 'حالة الدفع' : 'Sort: Payment Status'}</option>
        </select>

        <select
          aria-label={isAr ? 'اتجاه الترتيب' : 'Sort direction'}
          value={sortDir}
          onChange={e =>
            onUpdateFilterState(prev => ({
              ...prev,
              sortDir: e.target.value as MerchantOrderSortDirection,
              page: 1,
            }))
          }
          className="h-9 w-full rounded-[var(--radius-control)] border border-input px-2.5 text-xs"
        >
          <option value="desc">{isAr ? 'تنازلي' : 'Descending'}</option>
          <option value="asc">{isAr ? 'تصاعدي' : 'Ascending'}</option>
        </select>
        </div>
      )}

      <MerchantActiveFilterChips chips={activeFilterChips} onClearAll={onResetAllFilters} />
    </div>
  );
}
