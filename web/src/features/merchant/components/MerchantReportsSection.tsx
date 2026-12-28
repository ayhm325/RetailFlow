import { useCallback, useEffect, useState, type ButtonHTMLAttributes } from 'react';
import { BarChart3, Boxes, PackageCheck, RefreshCw, TrendingUp } from 'lucide-react';
import type { ApiError } from '@/api/client';
import type {
  MerchantInventoryReportDto,
  MerchantOrdersBreakdownReportDto,
  MerchantReportQueryParams,
  MerchantSalesReportDto,
} from '@/api/contracts';
import { merchantApi } from '@/api/endpoints';
import PillNav from '@/components/effects/PillNav';
import { MerchantAnimatedBarChart } from './overview/MerchantAnimatedBarChart';
import { ApiErrorBanner } from '@/components/shared/ApiErrorBanner';
import { Badge } from '@/components/ui/badge';
import { Button } from '@/components/ui/button';
import { Card, CardContent, CardDescription, CardHeader, CardTitle } from '@/components/ui/card';
import { Input } from '@/components/ui/input';
import {
  Table,
  TableBody,
  TableCaption,
  TableCell,
  TableFooter,
  TableHead,
  TableHeader,
  TableRow,
} from '@/components/ui/table';
import { useAppPreferences } from '@/lib/app-preferences';
import { formatMoneyAmount, formatNumber } from '@/lib/format';
import {
  getFulfillmentModeLabel,
  getFulfillmentStatusLabel,
  getOrderStatusLabel,
  getPaymentStatusLabel,
} from '@/lib/order-labels';
import { InventoryAdjustmentOperationType } from '@/api/contracts';
import { isAbortError, toApiError } from './merchant-labels';
import { useCompactViewport } from './use-compact-viewport';
import { MerchantAnimatedCounter } from './shared/MerchantAnimatedCounter';
import { MerchantDataTable } from './shared/MerchantDataTable';
import { MerchantEmptyState } from './shared/MerchantEmptyState';
import { MerchantFilterToolbar } from './shared/MerchantFilterToolbar';
import { MerchantPageHeader } from './shared/MerchantPageHeader';
import { MobileFilterSheet } from './shared/MobileFilterSheet';
import {
  MerchantBarList,
  MerchantCategoryBar,
  RETAILFLOW_CHART_COLORS,
} from './shared/charts';

function PillNavTabButton({
  href: _href,
  ...props
}: ButtonHTMLAttributes<HTMLButtonElement> & { href?: string }) {
  void _href;
  return <button type="button" {...props} />;
}

function getInventoryOperationLabel(op: InventoryAdjustmentOperationType, isAr: boolean): string {
  switch (op) {
    case InventoryAdjustmentOperationType.InitialStock:
      return isAr ? 'رصيد ابتدائي' : 'Initial Stock';
    case InventoryAdjustmentOperationType.ManualIncrease:
      return isAr ? 'زيادة يدوية' : 'Manual Increase';
    case InventoryAdjustmentOperationType.ManualDecrease:
      return isAr ? 'نقص يدوي' : 'Manual Decrease';
    case InventoryAdjustmentOperationType.OrderCommitted:
      return isAr ? 'تخصيص لطلب' : 'Order Committed';
    case InventoryAdjustmentOperationType.WriteOffDamaged:
      return isAr ? 'إتلاف بضاعة' : 'Write-Off Damaged';
    case InventoryAdjustmentOperationType.WriteOffLost:
      return isAr ? 'بضاعة مفقودة' : 'Write-Off Lost';
    default:
      return isAr ? 'حركة مخزون' : 'Inventory Adjustment';
  }
}

type ReportTab = 'sales' | 'orders' | 'inventory';

interface MerchantReportsSectionProps {
  slug: string;
  onNavigate: (to: string) => void;
}

export function MerchantReportsSection({ slug, onNavigate }: MerchantReportsSectionProps) {
  const { isAr, locale } = useAppPreferences();
  const isCompactViewport = useCompactViewport();
  const [tab, setTab] = useState<ReportTab>('sales');
  const [preset, setPreset] = useState<'last7' | 'last30' | 'last90' | 'custom'>('last30');
  const [fromDate, setFromDate] = useState('');
  const [toDate, setToDate] = useState('');
  const [compare, setCompare] = useState<'previous' | 'none'>('previous');
  const appliedMobileKey = `${slug}|${tab}|${preset}|${fromDate}|${toDate}|${compare}`;
  const [mobileFiltersState, setMobileFiltersState] = useState<{ open: boolean; slug: string }>({
    open: false,
    slug,
  });
  const [mobileDraftState, setMobileDraftState] = useState<{
    baseKey: string;
    values: {
      preset: 'last7' | 'last30' | 'last90' | 'custom';
      fromDate: string;
      toDate: string;
      compare: 'previous' | 'none';
    };
  } | null>(null);
  const mobileFiltersOpen = mobileFiltersState.open && mobileFiltersState.slug === slug;
  const currentMobileValues = { preset, fromDate, toDate, compare };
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

  const handleMobileFiltersOpenChange = (nextOpen: boolean) => {
    if (nextOpen) {
      setMobileDraftState({ baseKey: appliedMobileKey, values: currentMobileValues });
      setMobileFiltersState({ open: true, slug });
      return;
    }
    setMobileDraftState(null);
    setMobileFiltersState({ open: false, slug });
  };

  const [salesReport, setSalesReport] = useState<MerchantSalesReportDto | null>(null);
  const [ordersReport, setOrdersReport] = useState<MerchantOrdersBreakdownReportDto | null>(null);
  const [inventoryReport, setInventoryReport] = useState<MerchantInventoryReportDto | null>(null);
  const [loading, setLoading] = useState(true);
  const [error, setError] = useState<ApiError | null>(null);
  const [validationNote, setValidationNote] = useState<string | null>(null);

  const loadActiveReport = useCallback(
    async (signal?: AbortSignal) => {
      if (preset === 'custom' && (!fromDate || !toDate)) {
        setValidationNote(
          isAr ? 'اختر تاريخ البداية والنهاية للنطاق المخصص.' : 'Select both start and end dates for a custom range.'
        );
        return;
      }

      setValidationNote(null);
      setLoading(true);
      setError(null);

      const query: MerchantReportQueryParams =
        preset === 'custom' ? { preset, fromDate, toDate, compare } : { preset, compare };

      try {
        if (tab === 'sales') {
          const data = await merchantApi.getSalesReport(slug, query, signal);
          if (!signal?.aborted) setSalesReport(data);
        } else if (tab === 'orders') {
          const data = await merchantApi.getOrdersReport(slug, query, signal);
          if (!signal?.aborted) setOrdersReport(data);
        } else {
          const data = await merchantApi.getInventoryReport(slug, query, signal);
          if (!signal?.aborted) setInventoryReport(data);
        }
      } catch (err) {
        if (signal?.aborted || isAbortError(err)) return;
        setError(toApiError(err, 'Failed to load report'));
      } finally {
        if (!signal?.aborted) setLoading(false);
      }
    },
    [slug, tab, preset, fromDate, toDate, compare, isAr]
  );

  useEffect(() => {
    const controller = new AbortController();
    void Promise.resolve().then(() => {
      if (!controller.signal.aborted) {
        return loadActiveReport(controller.signal);
      }
      return undefined;
    });
    return () => controller.abort();
  }, [loadActiveReport]);

  const reportNavItems = [
    {
      label: isAr ? 'المبيعات' : 'Sales',
      href: '#sales',
      icon: <TrendingUp className="size-3.5" aria-hidden="true" />,
    },
    {
      label: isAr ? 'الطلبات' : 'Orders',
      href: '#orders',
      icon: <PackageCheck className="size-3.5" aria-hidden="true" />,
    },
    {
      label: isAr ? 'المخزون' : 'Inventory',
      href: '#inventory',
      icon: <Boxes className="size-3.5" aria-hidden="true" />,
    },
  ];

  const activeFilterCount =
    (preset === 'custom' ? 1 : 0) + (tab === 'sales' && compare === 'none' ? 1 : 0);

  const renderDelta = (current: number, previous: number | null) => {
    if (previous === null || previous === 0) return null;
    const pct = ((current - previous) / Math.abs(previous)) * 100;
    const rounded = Math.round(pct * 10) / 10;
    const tone =
      rounded > 0
        ? 'text-[var(--merchant-success)]'
        : rounded < 0
          ? 'text-[var(--merchant-danger)]'
          : 'text-[var(--merchant-text-muted)]';
    return (
      <bdi dir="ltr" className={`font-semibold tabular-nums ${tone}`}>
        {`${rounded > 0 ? '+' : ''}${formatNumber(rounded, locale)}%`}
      </bdi>
    );
  };

  return (
    <div className="space-y-5">
      <MerchantPageHeader
        eyebrow={isAr ? 'التحليلات' : 'Analytics'}
        title={isAr ? 'مركز التقارير التشغيلية' : 'Operational Reports Center'}
        description={
          isAr
            ? 'تقارير المبيعات المؤكدة وحالات الطلبات والمخزون حسب توقيت المتجر.'
            : 'Confirmed product sales, order pipeline states, and inventory movement reports in store timezone.'
        }
        leading={
          <span className="inline-flex size-10 items-center justify-center rounded-xl border border-[var(--merchant-primary)]/30 bg-[var(--merchant-primary-soft)] text-[var(--merchant-primary)]">
            <BarChart3 className="size-5" aria-hidden="true" />
          </span>
        }
        actions={
          <PillNav
            items={reportNavItems}
            activeHref={`#${tab}`}
            linkComponent={PillNavTabButton}
            onItemClick={item => {
              const key = (item.href ?? '').replace('#', '') as ReportTab;
              if (key === 'sales' || key === 'orders' || key === 'inventory') {
                setTab(key);
              }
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
            ariaLabel={isAr ? 'أقسام التقارير' : 'Report sections'}
          />
        }
      />

      <Card>
        <CardContent className="space-y-2.5 py-3.5">
          <MerchantFilterToolbar
            search={
              <select
                id="report-preset"
                aria-label={isAr ? 'الفترة الزمنية' : 'Date range'}
                value={preset}
                onChange={e => setPreset(e.target.value as typeof preset)}
                className="h-11 w-full rounded-[var(--radius-control)] border border-input bg-card px-3 text-xs font-medium md:h-9 md:w-auto md:min-w-[10.5rem]"
              >
                <option value="last7">{isAr ? 'آخر 7 أيام' : 'Last 7 days'}</option>
                <option value="last30">{isAr ? 'آخر 30 يوماً' : 'Last 30 days'}</option>
                <option value="last90">{isAr ? 'آخر 90 يوماً' : 'Last 90 days'}</option>
                <option value="custom">{isAr ? 'نطاق مخصص' : 'Custom range'}</option>
              </select>
            }
            desktopFilters={
              <>
                {preset === 'custom' && (
                  <>
                    <Input
                      id="report-from"
                      type="date"
                      aria-label={isAr ? 'من تاريخ' : 'From'}
                      value={fromDate}
                      onChange={e => setFromDate(e.target.value)}
                      className="h-9 w-36 text-xs"
                    />
                    <Input
                      id="report-to"
                      type="date"
                      aria-label={isAr ? 'إلى تاريخ' : 'To'}
                      value={toDate}
                      onChange={e => setToDate(e.target.value)}
                      className="h-9 w-36 text-xs"
                    />
                  </>
                )}

                {tab === 'sales' && (
                  <select
                    id="report-compare"
                    aria-label={isAr ? 'المقارنة' : 'Comparison'}
                    value={compare}
                    onChange={e => setCompare(e.target.value as 'previous' | 'none')}
                    className="h-9 rounded-[var(--radius-control)] border border-input bg-card px-2.5 text-xs"
                  >
                    <option value="previous">{isAr ? 'مقارنة بالفترة السابقة' : 'Previous period'}</option>
                    <option value="none">{isAr ? 'بدون مقارنة' : 'No comparison'}</option>
                  </select>
                )}
              </>
            }
            activeFilterCount={activeFilterCount}
            filterLabel={isAr ? 'الفلاتر' : 'Filter Reports'}
            onOpenMobileFilters={() => handleMobileFiltersOpenChange(true)}
            primaryAction={
              <Button
                type="button"
                size="sm"
                variant="outline"
                className="min-h-11 md:min-h-[2.25rem]"
                onClick={() => void loadActiveReport()}
                aria-label={isAr ? 'تحديث' : 'Refresh'}
              >
                <RefreshCw className="size-3.5" aria-hidden="true" />
                <span className="hidden sm:inline">{isAr ? 'تحديث' : 'Refresh'}</span>
              </Button>
            }
          />

          {validationNote && <p className="text-xs text-[var(--merchant-danger)]">{validationNote}</p>}
        </CardContent>
      </Card>

      <MobileFilterSheet
        open={mobileFiltersOpen}
        onOpenChange={handleMobileFiltersOpenChange}
        title={isAr ? 'تصفية التقرير والفترة' : 'Filter Report Period'}
        applyLabel={isAr ? 'تطبيق' : 'Apply'}
        resetLabel={isAr ? 'إعادة ضبط' : 'Reset'}
        closeOnReset={false}
        onReset={() =>
          setMobileDraftState({
            baseKey: appliedMobileKey,
            values: {
              preset: 'last30',
              fromDate: '',
              toDate: '',
              compare: 'previous',
            },
          })
        }
        onApply={() => {
          const snapshot = mobileDraft;
          setMobileDraftState(null);
          if (snapshot.preset !== preset) setPreset(snapshot.preset);
          if (snapshot.fromDate !== fromDate) setFromDate(snapshot.fromDate);
          if (snapshot.toDate !== toDate) setToDate(snapshot.toDate);
          if (snapshot.compare !== compare) setCompare(snapshot.compare);
        }}
      >
        <div className="space-y-3">
          <div className="space-y-1.5">
            <label htmlFor="mobile-report-preset" className="block text-xs font-medium text-foreground">
              {isAr ? 'الفترة الزمنية' : 'Date range'}
            </label>
            <select
              id="mobile-report-preset"
              value={mobileDraft.preset}
              onChange={e =>
                updateMobileDraft(prev => ({
                  ...prev,
                  preset: e.target.value as typeof preset,
                }))
              }
              className="h-11 w-full rounded-[var(--radius-control)] border border-input bg-card px-3 text-sm"
            >
              <option value="last7">{isAr ? 'آخر 7 أيام' : 'Last 7 days'}</option>
              <option value="last30">{isAr ? 'آخر 30 يوماً' : 'Last 30 days'}</option>
              <option value="last90">{isAr ? 'آخر 90 يوماً' : 'Last 90 days'}</option>
              <option value="custom">{isAr ? 'نطاق مخصص' : 'Custom range'}</option>
            </select>
          </div>

          {mobileDraft.preset === 'custom' && (
            <div className="grid grid-cols-1 gap-3 sm:grid-cols-2">
              <div className="space-y-1.5">
                <label htmlFor="mobile-report-from" className="block text-xs font-medium text-foreground">
                  {isAr ? 'من تاريخ' : 'From'}
                </label>
                <Input
                  id="mobile-report-from"
                  type="date"
                  value={mobileDraft.fromDate}
                  onChange={e =>
                    updateMobileDraft(prev => ({ ...prev, fromDate: e.target.value }))
                  }
                  className="h-11 text-sm"
                />
              </div>
              <div className="space-y-1.5">
                <label htmlFor="mobile-report-to" className="block text-xs font-medium text-foreground">
                  {isAr ? 'إلى تاريخ' : 'To'}
                </label>
                <Input
                  id="mobile-report-to"
                  type="date"
                  value={mobileDraft.toDate}
                  onChange={e =>
                    updateMobileDraft(prev => ({ ...prev, toDate: e.target.value }))
                  }
                  className="h-11 text-sm"
                />
              </div>
            </div>
          )}

          {tab === 'sales' && (
            <div className="space-y-1.5">
              <label htmlFor="mobile-report-compare" className="block text-xs font-medium text-foreground">
                {isAr ? 'المقارنة' : 'Comparison'}
              </label>
              <select
                id="mobile-report-compare"
                value={mobileDraft.compare}
                onChange={e =>
                  updateMobileDraft(prev => ({
                    ...prev,
                    compare: e.target.value as 'previous' | 'none',
                  }))
                }
                className="h-11 w-full rounded-[var(--radius-control)] border border-input bg-card px-3 text-sm"
              >
                <option value="previous">{isAr ? 'مقارنة بالفترة السابقة' : 'Previous period'}</option>
                <option value="none">{isAr ? 'بدون مقارنة' : 'No comparison'}</option>
              </select>
            </div>
          )}
        </div>
      </MobileFilterSheet>

      {error && (
        <div className="space-y-2">
          <ApiErrorBanner error={error} />
          <Button type="button" size="sm" variant="outline" onClick={() => void loadActiveReport()}>
            {isAr ? 'إعادة المحاولة' : 'Retry'}
          </Button>
        </div>
      )}

      {loading ? (
        <Card>
          <CardContent className="py-10 text-center text-sm text-muted-foreground" role="status">
            {isAr ? 'جاري تحميل التقرير...' : 'Loading report...'}
          </CardContent>
        </Card>
      ) : tab === 'sales' && salesReport ? (
        <div className="space-y-4">
          {/* Grouped Sales KPI Summary — compact 2×2 on mobile */}
          <section
            aria-label={isAr ? 'ملخص المبيعات' : 'Sales summary'}
            className="overflow-hidden rounded-[var(--radius-card)] border border-border bg-[var(--merchant-card-default)] shadow-[var(--shadow-card)]"
          >
            <div className="flex flex-wrap items-center justify-between gap-2 border-b border-border/70 px-4 py-2.5 sm:px-5">
              <span className="text-xs font-semibold text-[var(--merchant-text-secondary)]">
                {isAr ? 'ملخص أداء المبيعات المؤكدة' : 'Confirmed Sales Performance'}
              </span>
              <span className="text-[11px] font-medium text-[var(--merchant-text-muted)] tabular-nums">
                <bdi dir="ltr">{salesReport.fromDate}</bdi> → <bdi dir="ltr">{salesReport.toDate}</bdi> · {salesReport.timeZoneId}
              </span>
            </div>
            <div className="grid grid-cols-2 divide-y divide-border/70 lg:grid-cols-4 lg:divide-y-0">
              <div className="col-span-2 flex flex-col gap-1 bg-[var(--merchant-surface-elevated)]/50 p-4 sm:col-span-1 lg:border-e lg:border-border/70">
                <span className="text-[11px] font-medium text-[var(--merchant-text-secondary)]">
                  {isAr ? 'مبيعات المنتجات المؤكدة' : 'Confirmed Product Sales'}
                </span>
                <div className="text-xl font-bold text-foreground tabular-nums">
                  <MerchantAnimatedCounter
                    value={salesReport.confirmedProductSales}
                    currencyCode={salesReport.currencyCode}
                    locale={locale}
                    fontSize="1.35rem"
                    fontWeight={700}
                  />
                </div>
                {salesReport.previousConfirmedProductSales !== null && (
                  <div className="flex flex-wrap items-center gap-1.5 text-[11px] text-[var(--merchant-text-muted)] tabular-nums">
                    {renderDelta(salesReport.confirmedProductSales, salesReport.previousConfirmedProductSales)}
                    <span>
                      {isAr ? 'السابقة: ' : 'Prev: '}
                      <bdi dir="ltr">{formatMoneyAmount(salesReport.previousConfirmedProductSales, locale, salesReport.currencyCode)}</bdi>
                    </span>
                  </div>
                )}
              </div>

              <div className="flex flex-col gap-1 border-e border-border/70 p-3.5 sm:p-4">
                <span className="text-[11px] font-medium text-[var(--merchant-text-muted)]">
                  {isAr ? 'الطلبات المؤكدة' : 'Confirmed Orders'}
                </span>
                <div className="text-xl font-bold text-foreground tabular-nums">
                  <MerchantAnimatedCounter
                    value={salesReport.confirmedOrders}
                    locale={locale}
                    fontSize="1.25rem"
                    fontWeight={700}
                  />
                </div>
                {salesReport.previousConfirmedOrders !== null && (
                  <div className="flex flex-wrap items-center gap-1.5 text-[11px] text-[var(--merchant-text-muted)] tabular-nums">
                    {renderDelta(salesReport.confirmedOrders, salesReport.previousConfirmedOrders)}
                    <span>
                      {isAr ? 'السابقة: ' : 'Prev: '}
                      {formatNumber(salesReport.previousConfirmedOrders, locale)}
                    </span>
                  </div>
                )}
              </div>

              <div className="flex flex-col gap-1 p-3.5 sm:p-4 lg:border-e lg:border-border/70">
                <span className="text-[11px] font-medium text-[var(--merchant-text-muted)]">
                  {isAr ? 'الوحدات المباعة' : 'Units Sold'}
                </span>
                <div className="text-xl font-bold text-foreground tabular-nums">
                  <MerchantAnimatedCounter
                    value={salesReport.unitsSold}
                    locale={locale}
                    fontSize="1.25rem"
                    fontWeight={700}
                  />
                </div>
                {salesReport.previousUnitsSold !== null && (
                  <div className="flex flex-wrap items-center gap-1.5 text-[11px] text-[var(--merchant-text-muted)] tabular-nums">
                    {renderDelta(salesReport.unitsSold, salesReport.previousUnitsSold)}
                    <span>
                      {isAr ? 'السابقة: ' : 'Prev: '}
                      {formatNumber(salesReport.previousUnitsSold, locale)}
                    </span>
                  </div>
                )}
              </div>

              <div className="col-span-2 flex flex-col gap-1 p-3.5 sm:col-span-1 sm:p-4">
                <span className="text-[11px] font-medium text-[var(--merchant-text-muted)]">
                  {isAr ? 'متوسط قيمة الطلب' : 'Average Order Value'}
                </span>
                <div className="text-xl font-bold text-foreground tabular-nums">
                  <MerchantAnimatedCounter
                    value={salesReport.averageOrderValue}
                    currencyCode={salesReport.currencyCode}
                    locale={locale}
                    fontSize="1.25rem"
                    fontWeight={700}
                  />
                </div>
                {salesReport.previousAverageOrderValue !== null && (
                  <div className="flex flex-wrap items-center gap-1.5 text-[11px] text-[var(--merchant-text-muted)] tabular-nums">
                    {renderDelta(salesReport.averageOrderValue, salesReport.previousAverageOrderValue)}
                    <span>
                      {isAr ? 'السابقة: ' : 'Prev: '}
                      <bdi dir="ltr">{formatMoneyAmount(salesReport.previousAverageOrderValue, locale, salesReport.currencyCode)}</bdi>
                    </span>
                  </div>
                )}
              </div>
            </div>
          </section>

          <Card>
            <CardHeader>
              <CardTitle className="text-[15px] font-semibold">
                {isAr ? 'السلسلة اليومية لمبيعات المنتجات المؤكدة' : 'Daily Confirmed Product Sales'}
              </CardTitle>
              <CardDescription className="tabular-nums">
                <bdi dir="ltr">{salesReport.fromDate}</bdi> → <bdi dir="ltr">{salesReport.toDate}</bdi> ({salesReport.timeZoneId})
              </CardDescription>
            </CardHeader>
            <CardContent>
              {salesReport.dailySeries.length === 0 ? (
                <MerchantEmptyState
                  icon={TrendingUp}
                  title={isAr ? 'لا توجد بيانات' : 'No data in period'}
                  description={isAr ? 'لم تسجل طلبات مؤكدة خلال هذه الفترة.' : 'No confirmed orders in this date range.'}
                />
              ) : (
                <MerchantAnimatedBarChart
                  data={salesReport.dailySeries}
                  currencyCode={salesReport.currencyCode}
                  locale={locale}
                  isAr={isAr}
                  metric="sales"
                />
              )}
            </CardContent>
          </Card>

          <div className="grid grid-cols-1 gap-4 lg:grid-cols-2 lg:items-start">
            <Card>
              <CardHeader>
                <CardTitle className="text-sm">{isAr ? 'المبيعات حسب التصنيف' : 'Sales by Category'}</CardTitle>
              </CardHeader>
              <CardContent className="space-y-4">
                {salesReport.byCategory.length === 0 ? (
                  <MerchantEmptyState
                    icon={BarChart3}
                    title={isAr ? 'لا توجد مبيعات مصنفة' : 'No category sales in range'}
                    description={isAr ? 'اختر فترة زمنية أخرى لعرض توزيع التصنيفات.' : 'Try a different period to see category breakdown.'}
                  />
                ) : (
                  <>
                    <MerchantBarList
                      tone="emerald"
                      ariaLabel={isAr ? 'توزيع المبيعات حسب التصنيف' : 'Sales by category bar list'}
                      items={salesReport.byCategory.map(row => ({
                        key: row.categoryId,
                        label: row.categoryName,
                        sublabel: `${formatNumber(row.unitsSold, locale)} ${isAr ? 'وحدة' : 'units'}`,
                        value: row.confirmedProductSales,
                        formattedValue: `${formatMoneyAmount(row.confirmedProductSales, locale, salesReport.currencyCode)} ${salesReport.currencyCode}`,
                      }))}
                    />
                    <MerchantDataTable
                      isCompactViewport={isCompactViewport}
                      desktopTable={
                        <Table className="text-xs">
                          <TableCaption className="sr-only">
                            {isAr ? 'المبيعات حسب التصنيف' : 'Sales by category'}
                          </TableCaption>
                          <TableHeader>
                            <TableRow>
                              <TableHead>{isAr ? 'التصنيف' : 'Category'}</TableHead>
                              <TableHead className="text-end">{isAr ? 'الوحدات' : 'Units'}</TableHead>
                              <TableHead className="text-end">{isAr ? 'المبيعات' : 'Sales'}</TableHead>
                            </TableRow>
                          </TableHeader>
                          <TableBody>
                            {salesReport.byCategory.map(row => (
                              <TableRow key={row.categoryId}>
                                <TableCell className="font-medium">{row.categoryName}</TableCell>
                                <TableCell className="text-end tabular-nums">{formatNumber(row.unitsSold, locale)}</TableCell>
                                <TableCell className="whitespace-nowrap text-end tabular-nums">
                                  <bdi dir="ltr">{formatMoneyAmount(row.confirmedProductSales, locale, salesReport.currencyCode)}</bdi>
                                </TableCell>
                              </TableRow>
                            ))}
                          </TableBody>
                          <TableFooter>
                            <TableRow className="bg-[var(--merchant-surface-elevated)]/70 font-semibold">
                              <TableCell>{isAr ? 'الإجمالي' : 'Total'}</TableCell>
                              <TableCell className="text-end tabular-nums">
                                {formatNumber(salesReport.byCategory.reduce((s, r) => s + r.unitsSold, 0), locale)}
                              </TableCell>
                              <TableCell className="whitespace-nowrap text-end tabular-nums">
                                <bdi dir="ltr">
                                  {formatMoneyAmount(
                                    salesReport.byCategory.reduce((s, r) => s + r.confirmedProductSales, 0),
                                    locale,
                                    salesReport.currencyCode
                                  )}
                                </bdi>{' '}
                                <bdi dir="ltr" className="text-[11px] font-medium text-[var(--merchant-text-muted)]">
                                  {salesReport.currencyCode}
                                </bdi>
                              </TableCell>
                            </TableRow>
                          </TableFooter>
                        </Table>
                      }
                      mobileCards={
                        <div className="divide-y divide-border/60 rounded-[var(--radius-control)] border border-border text-xs">
                          {salesReport.byCategory.map(row => (
                            <div key={row.categoryId} className="flex items-center justify-between gap-2 px-3.5 py-2.5">
                              <span className="min-w-0 truncate font-medium text-foreground">{row.categoryName}</span>
                              <div className="flex shrink-0 items-center gap-3 tabular-nums">
                                <span className="text-[var(--merchant-text-muted)]">
                                  {formatNumber(row.unitsSold, locale)} {isAr ? 'وحدة' : 'u'}
                                </span>
                                <bdi dir="ltr" className="font-semibold text-foreground">
                                  {formatMoneyAmount(row.confirmedProductSales, locale, salesReport.currencyCode)}
                                </bdi>
                              </div>
                            </div>
                          ))}
                        </div>
                      }
                    />
                  </>
                )}
              </CardContent>
            </Card>

            <Card>
              <CardHeader>
                <CardTitle className="text-sm">{isAr ? 'أعلى المنتجات مبيعاً' : 'Top Products'}</CardTitle>
              </CardHeader>
              <CardContent className="space-y-4">
                {salesReport.topProducts.length === 0 ? (
                  <MerchantEmptyState
                    icon={TrendingUp}
                    title={isAr ? 'لا توجد مبيعات منتجات' : 'No product sales in range'}
                    description={isAr ? 'اختر فترة أخرى لعرض المنتجات الأعلى مبيعاً.' : 'Try a different period to see top products.'}
                  />
                ) : (
                  <>
                    <MerchantBarList
                      tone="warm"
                      ariaLabel={isAr ? 'ترتيب أعلى المنتجات مبيعاً' : 'Top products bar list'}
                      items={salesReport.topProducts.map(row => ({
                        key: row.productId,
                        label: <bdi dir="auto">{row.productName}</bdi>,
                        sublabel: `${formatNumber(row.unitsSold, locale)} ${isAr ? 'وحدة' : 'units'}`,
                        value: row.confirmedProductSales,
                        formattedValue: `${formatMoneyAmount(row.confirmedProductSales, locale, salesReport.currencyCode)} ${salesReport.currencyCode}`,
                      }))}
                    />
                    <MerchantDataTable
                      isCompactViewport={isCompactViewport}
                      desktopTable={
                        <Table className="w-full table-fixed text-xs">
                          <TableCaption className="sr-only">
                            {isAr ? 'أعلى المنتجات مبيعاً' : 'Top products by sales'}
                          </TableCaption>
                          <TableHeader>
                            <TableRow>
                              <TableHead className="w-[56%]">{isAr ? 'المنتج' : 'Product'}</TableHead>
                              <TableHead className="w-[16%] text-end">{isAr ? 'الوحدات' : 'Units'}</TableHead>
                              <TableHead className="w-[28%] text-end">{isAr ? 'المبيعات' : 'Sales'}</TableHead>
                            </TableRow>
                          </TableHeader>
                          <TableBody>
                            {salesReport.topProducts.map(row => (
                              <TableRow key={row.productId}>
                                <TableCell className="whitespace-normal break-words font-medium leading-snug">
                                  <bdi dir="auto">{row.productName}</bdi>
                                </TableCell>
                                <TableCell className="text-end tabular-nums">{formatNumber(row.unitsSold, locale)}</TableCell>
                                <TableCell className="whitespace-nowrap text-end tabular-nums">
                                  <bdi dir="ltr">{formatMoneyAmount(row.confirmedProductSales, locale, salesReport.currencyCode)}</bdi>
                                </TableCell>
                              </TableRow>
                            ))}
                          </TableBody>
                          <TableFooter>
                            <TableRow className="bg-[var(--merchant-surface-elevated)]/70 font-semibold">
                              <TableCell>{isAr ? 'الإجمالي' : 'Total'}</TableCell>
                              <TableCell className="text-end tabular-nums">
                                {formatNumber(salesReport.topProducts.reduce((s, r) => s + r.unitsSold, 0), locale)}
                              </TableCell>
                              <TableCell className="whitespace-nowrap text-end tabular-nums">
                                <bdi dir="ltr">
                                  {formatMoneyAmount(
                                    salesReport.topProducts.reduce((s, r) => s + r.confirmedProductSales, 0),
                                    locale,
                                    salesReport.currencyCode
                                  )}
                                </bdi>{' '}
                                <bdi dir="ltr" className="text-[11px] font-medium text-[var(--merchant-text-muted)]">
                                  {salesReport.currencyCode}
                                </bdi>
                              </TableCell>
                            </TableRow>
                          </TableFooter>
                        </Table>
                      }
                      mobileCards={
                        <div className="divide-y divide-border/60 rounded-[var(--radius-control)] border border-border text-xs">
                          {salesReport.topProducts.map(row => (
                            <div key={row.productId} className="flex items-start justify-between gap-2 px-3.5 py-2.5">
                              <div className="min-w-0">
                                <p className="font-medium leading-snug text-foreground">
                                  <bdi dir="auto">{row.productName}</bdi>
                                </p>
                                <p className="mt-0.5 text-[11px] text-[var(--merchant-text-muted)] tabular-nums">
                                  {formatNumber(row.unitsSold, locale)} {isAr ? 'وحدة' : 'units'}
                                </p>
                              </div>
                              <bdi dir="ltr" className="shrink-0 font-semibold text-foreground tabular-nums">
                                {formatMoneyAmount(row.confirmedProductSales, locale, salesReport.currencyCode)}
                              </bdi>
                            </div>
                          ))}
                        </div>
                      }
                    />
                  </>
                )}
              </CardContent>
            </Card>
          </div>
        </div>
      ) : tab === 'orders' && ordersReport ? (
        <div className="space-y-4">
          <section
            aria-label={isAr ? 'ملخص الطلبات' : 'Orders summary'}
            className="overflow-hidden rounded-[var(--radius-card)] border border-border bg-[var(--merchant-card-default)] shadow-[var(--shadow-card)]"
          >
            <div className="flex flex-wrap items-center justify-between gap-2 border-b border-border/70 px-4 py-2.5 sm:px-5">
              <span className="text-xs font-semibold text-[var(--merchant-text-secondary)]">
                {isAr ? 'ملخص حالات الطلبات وCOD' : 'Orders & COD Exposure Summary'}
              </span>
              <span className="text-[11px] font-medium text-[var(--merchant-text-muted)] tabular-nums">
                <bdi dir="ltr">{ordersReport.fromDate}</bdi> → <bdi dir="ltr">{ordersReport.toDate}</bdi> · {ordersReport.timeZoneId}
              </span>
            </div>
            <div className="grid grid-cols-2 divide-y divide-border/70 lg:grid-cols-4 lg:divide-y-0">
              <div className="border-e border-border/70 p-3.5 sm:p-4">
                <p className="text-[11px] font-medium text-[var(--merchant-text-muted)]">
                  {isAr ? 'إجمالي الطلبات' : 'Total Orders'}
                </p>
                <p className="mt-1 text-xl font-bold text-foreground tabular-nums">
                  {formatNumber(ordersReport.totalOrders, locale)}
                </p>
              </div>
              <div className="p-3.5 sm:p-4 lg:border-e lg:border-border/70">
                <p className="text-[11px] font-medium text-[var(--merchant-text-muted)]">
                  {isAr ? 'المحصّل عند الاستلام (COD)' : 'COD Collected'}
                </p>
                <p className="mt-1 text-xl font-bold text-[var(--merchant-success)] tabular-nums">
                  <bdi dir="ltr">{formatMoneyAmount(ordersReport.codCollectedAmount, locale, ordersReport.currencyCode)}</bdi>
                </p>
              </div>
              <div className="border-e border-border/70 p-3.5 sm:p-4">
                <p className="text-[11px] font-medium text-[var(--merchant-text-muted)]">
                  {isAr ? 'ذمم COD مؤكدة غير محصّلة' : 'Confirmed Unpaid COD Exposure'}
                </p>
                <p className="mt-1 text-xl font-bold text-foreground tabular-nums">
                  <bdi dir="ltr">{formatMoneyAmount(ordersReport.confirmedUnpaidCodExposure, locale, ordersReport.currencyCode)}</bdi>
                </p>
              </div>
              <div className="p-3.5 sm:p-4">
                <p className="text-[11px] font-medium text-[var(--merchant-text-muted)]">
                  {isAr ? 'طلبات قيد الانتظار' : 'Pending Awaiting COD'}
                </p>
                <p className="mt-1 text-xl font-bold text-foreground tabular-nums">
                  <bdi dir="ltr">{formatMoneyAmount(ordersReport.pendingAwaitingCodAmount, locale, ordersReport.currencyCode)}</bdi>
                </p>
              </div>
            </div>
          </section>

          <div className="grid grid-cols-1 gap-4 lg:grid-cols-2 lg:items-start">
            <Card>
              <CardHeader>
                <CardTitle className="text-sm">{isAr ? 'توزيع الحالات التجارية' : 'By Order Status'}</CardTitle>
              </CardHeader>
              <CardContent className="space-y-4">
                <MerchantCategoryBar
                  segments={ordersReport.byOrderStatus.map(r => {
                    const colorMap: Record<number, string> = {
                      1: RETAILFLOW_CHART_COLORS.warm,
                      2: RETAILFLOW_CHART_COLORS.info,
                      3: RETAILFLOW_CHART_COLORS.emerald,
                      4: RETAILFLOW_CHART_COLORS.danger,
                      5: RETAILFLOW_CHART_COLORS.neutral,
                    };
                    return {
                      key: String(r.orderStatus),
                      label: getOrderStatusLabel(r.orderStatus, isAr),
                      value: r.count,
                      color: colorMap[r.orderStatus] ?? RETAILFLOW_CHART_COLORS.charcoal,
                    };
                  })}
                  locale={locale}
                  isAr={isAr}
                />
                <MerchantDataTable
                  desktopTable={
                    <Table className="text-xs">
                      <TableCaption className="sr-only">
                        {isAr ? 'توزيع الطلبات حسب الحالة التجارية' : 'Orders breakdown by status'}
                      </TableCaption>
                      <TableHeader>
                        <TableRow>
                          <TableHead>{isAr ? 'الحالة' : 'Status'}</TableHead>
                          <TableHead className="text-end">{isAr ? 'العدد' : 'Count'}</TableHead>
                          <TableHead className="text-end">{isAr ? 'الإجمالي' : 'Total'}</TableHead>
                        </TableRow>
                      </TableHeader>
                      <TableBody>
                        {ordersReport.byOrderStatus.map(r => (
                          <TableRow key={r.orderStatus}>
                            <TableCell className="font-medium">{getOrderStatusLabel(r.orderStatus, isAr)}</TableCell>
                            <TableCell className="text-end tabular-nums">{formatNumber(r.count, locale)}</TableCell>
                            <TableCell className="whitespace-nowrap text-end tabular-nums">
                              <bdi dir="ltr">{formatMoneyAmount(r.orderTotalSum, locale, ordersReport.currencyCode)}</bdi>
                            </TableCell>
                          </TableRow>
                        ))}
                      </TableBody>
                      <TableFooter>
                        <TableRow className="bg-[var(--merchant-surface-elevated)]/70 font-semibold">
                          <TableCell>{isAr ? 'الإجمالي' : 'Total'}</TableCell>
                          <TableCell className="text-end tabular-nums">
                            {formatNumber(ordersReport.byOrderStatus.reduce((s, r) => s + r.count, 0), locale)}
                          </TableCell>
                          <TableCell className="whitespace-nowrap text-end tabular-nums">
                            <bdi dir="ltr">
                              {formatMoneyAmount(
                                ordersReport.byOrderStatus.reduce((s, r) => s + r.orderTotalSum, 0),
                                locale,
                                ordersReport.currencyCode
                              )}
                            </bdi>{' '}
                            <bdi dir="ltr" className="text-[11px] font-medium text-[var(--merchant-text-muted)]">
                              {ordersReport.currencyCode}
                            </bdi>
                          </TableCell>
                        </TableRow>
                      </TableFooter>
                    </Table>
                  }
                />
              </CardContent>
            </Card>

            <Card>
              <CardHeader>
                <CardTitle className="text-sm">{isAr ? 'توزيع التنفيذ والتحصيل' : 'By Fulfillment & Payment'}</CardTitle>
              </CardHeader>
              <CardContent className="space-y-1 text-xs">
                {ordersReport.byFulfillmentStatus.map(r => (
                  <div key={r.fulfillmentStatus} className="flex items-center justify-between border-b border-border/40 py-2">
                    <span>{getFulfillmentStatusLabel(r.fulfillmentStatus, isAr)}</span>
                    <Badge variant="outline" className="tabular-nums">{formatNumber(r.count, locale)}</Badge>
                  </div>
                ))}
                {ordersReport.byPaymentStatus.map(r => (
                  <div key={`pay-${r.paymentStatus}`} className="flex items-center justify-between border-b border-border/40 py-2">
                    <span>{getPaymentStatusLabel(r.paymentStatus, isAr)}</span>
                    <Badge variant="secondary" className="tabular-nums">{formatNumber(r.count, locale)}</Badge>
                  </div>
                ))}
                {ordersReport.byFulfillmentMode.map(r => (
                  <div key={`mode-${r.fulfillmentMode}`} className="flex items-center justify-between py-2">
                    <span>{getFulfillmentModeLabel(r.fulfillmentMode, isAr)}</span>
                    <Badge variant="outline" className="tabular-nums">{formatNumber(r.count, locale)}</Badge>
                  </div>
                ))}
              </CardContent>
            </Card>
          </div>
        </div>
      ) : tab === 'inventory' && inventoryReport ? (
        <div className="space-y-4">
          <section
            aria-label={isAr ? 'ملخص المخزون' : 'Inventory summary'}
            className="overflow-hidden rounded-[var(--radius-card)] border border-border bg-[var(--merchant-card-default)] shadow-[var(--shadow-card)]"
          >
            <div className="flex flex-wrap items-center justify-between gap-2 border-b border-border/70 px-4 py-2.5 sm:px-5">
              <span className="text-xs font-semibold text-[var(--merchant-text-secondary)]">
                {isAr ? 'ملخص حالة المخزون' : 'Inventory Health Snapshot'}
              </span>
              <span className="text-[11px] font-medium text-[var(--merchant-text-muted)] tabular-nums">
                <bdi dir="ltr">{inventoryReport.fromDate}</bdi> → <bdi dir="ltr">{inventoryReport.toDate}</bdi> · {inventoryReport.timeZoneId}
              </span>
            </div>
            <div className="grid grid-cols-2 divide-y divide-border/70 lg:grid-cols-4 lg:divide-y-0">
              <div className="border-e border-border/70 p-3.5 sm:p-4">
                <p className="text-[11px] font-medium text-[var(--merchant-text-muted)]">
                  {isAr ? 'المتاح للبيع' : 'Total Available Units'}
                </p>
                <p className="mt-1 text-xl font-bold text-foreground tabular-nums">
                  {formatNumber(inventoryReport.snapshot.totalAvailableUnits ?? 0, locale)}
                </p>
              </div>
              <div className="p-3.5 sm:p-4 lg:border-e lg:border-border/70">
                <p className="text-[11px] font-medium text-[var(--merchant-text-muted)]">
                  {isAr ? 'الوحدات المحجوزة' : 'Reserved Units'}
                </p>
                <p className="mt-1 text-xl font-bold text-foreground tabular-nums">
                  {formatNumber(inventoryReport.snapshot.totalReservedUnits, locale)}
                </p>
              </div>
              <div className="border-e border-border/70 p-3.5 sm:p-4">
                <p className="text-[11px] font-medium text-[var(--merchant-text-muted)]">
                  {isAr ? 'مخزون منخفض' : 'Low Stock Products'}
                </p>
                <p className="mt-1 text-xl font-bold text-foreground tabular-nums">
                  {formatNumber(inventoryReport.snapshot.lowStockCount, locale)}
                </p>
              </div>
              <div className="p-3.5 sm:p-4">
                <p className="text-[11px] font-medium text-[var(--merchant-text-muted)]">
                  {isAr ? 'نفاد المخزون' : 'Out of Stock Products'}
                </p>
                <p className="mt-1 text-xl font-bold text-[var(--merchant-danger)] tabular-nums">
                  {formatNumber(inventoryReport.snapshot.outOfStockCount, locale)}
                </p>
              </div>
            </div>
            <div className="border-t border-border/70 bg-[var(--merchant-surface-secondary)]/35 px-4 py-3 sm:px-5">
              <MerchantCategoryBar
                segments={[
                  {
                    key: 'healthy',
                    label: isAr ? 'مخزون سليم' : 'Healthy',
                    value:
                      inventoryReport.snapshot.publishedHealthyCount ??
                      Math.max(
                        0,
                        inventoryReport.snapshot.publishedProducts -
                          inventoryReport.snapshot.lowStockCount -
                          inventoryReport.snapshot.outOfStockCount
                      ),
                    color: RETAILFLOW_CHART_COLORS.emerald,
                  },
                  {
                    key: 'low',
                    label: isAr ? 'مخزون منخفض' : 'Low Stock',
                    value:
                      inventoryReport.snapshot.publishedLowStockCount ??
                      inventoryReport.snapshot.lowStockCount,
                    color: RETAILFLOW_CHART_COLORS.warm,
                  },
                  {
                    key: 'out',
                    label: isAr ? 'نافد' : 'Out of Stock',
                    value:
                      inventoryReport.snapshot.publishedOutOfStockCount ??
                      inventoryReport.snapshot.outOfStockCount,
                    color: RETAILFLOW_CHART_COLORS.danger,
                  },
                ]}
                locale={locale}
                isAr={isAr}
                ariaLabel={
                  isAr ? 'توزيع صحة مخزون المنتجات المنشورة' : 'Published inventory health distribution'
                }
              />
            </div>
          </section>

          <div className="grid grid-cols-1 gap-4 lg:grid-cols-2 lg:items-start">
            <Card>
              <CardHeader>
                <CardTitle className="text-sm">{isAr ? 'ملخص حركات المخزون' : 'Inventory Movements Summary'}</CardTitle>
              </CardHeader>
              <CardContent>
                {inventoryReport.movementSummary.length === 0 ? (
                  <MerchantEmptyState
                    icon={Boxes}
                    title={isAr ? 'لا توجد حركات خلال الفترة' : 'No movements in range'}
                    description={isAr ? 'لم تسجل أي تعديلات مخزنية في هذه الفترة.' : 'No stock adjustments were recorded in this period.'}
                  />
                ) : (
                  <div className="divide-y divide-border/40 text-xs">
                    {inventoryReport.movementSummary.map(m => (
                      <div key={m.operationType} className="flex items-center justify-between py-2">
                        <span>{getInventoryOperationLabel(m.operationType, isAr)}</span>
                        <div className="flex items-center gap-3 tabular-nums">
                          <Badge variant="outline">{formatNumber(m.eventCount, locale)}</Badge>
                          <span
                            dir="ltr"
                            className={`font-semibold ${
                              m.netQuantityDelta > 0
                                ? 'text-[var(--merchant-success)]'
                                : m.netQuantityDelta < 0
                                  ? 'text-[var(--merchant-danger)]'
                                  : 'text-foreground'
                            }`}
                          >
                            {m.netQuantityDelta >= 0 ? `+${m.netQuantityDelta}` : m.netQuantityDelta}
                          </span>
                        </div>
                      </div>
                    ))}
                  </div>
                )}
              </CardContent>
            </Card>

            <Card>
              <CardHeader className="flex flex-row items-center justify-between gap-2">
                <CardTitle className="text-sm">{isAr ? 'منتجات تحتاج متابعة المخزون' : 'Low / Out-of-Stock Published Products'}</CardTitle>
                <Button
                  type="button"
                  size="sm"
                  variant="ghost"
                  className="min-h-11 text-xs sm:min-h-8"
                  onClick={() => onNavigate(`/s/${encodeURIComponent(slug)}/merchant/products`)}
                >
                  {isAr ? 'إدارة المنتجات' : 'Manage Products'}
                </Button>
              </CardHeader>
              <CardContent>
                {inventoryReport.attentionProducts.length === 0 ? (
                  <MerchantEmptyState
                    icon={PackageCheck}
                    title={isAr ? 'المخزون سليم' : 'All products stocked'}
                    description={isAr ? 'جميع المنتجات المنشورة بمخزون سليم.' : 'All published products are stocked.'}
                  />
                ) : (
                  <div className="divide-y divide-border/40 text-xs">
                    {inventoryReport.attentionProducts.map(p => (
                      <div key={p.productId} className="flex items-center justify-between gap-2 py-2">
                        <span className="min-w-0 truncate font-medium">{p.name}</span>
                        <Badge variant={p.available <= 0 ? 'destructive' : 'secondary'} className="shrink-0 tabular-nums">
                          {isAr ? `متاح: ${formatNumber(p.available, locale)}` : `Avail: ${formatNumber(p.available, locale)}`}
                        </Badge>
                      </div>
                    ))}
                  </div>
                )}
              </CardContent>
            </Card>
          </div>
        </div>
      ) : null}
    </div>
  );
}
