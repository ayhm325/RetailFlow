import { useMemo, type ReactNode } from 'react';
import { Package, ShoppingBag, ShoppingCart, Wallet } from 'lucide-react';
import type { ApiError } from '@/api/client';
import type {
  MerchantOverviewSummaryDto,
  OrderDto,
  OverviewCompareMode,
  OverviewDatePreset,
} from '@/api/contracts';
import { Skeleton } from '@/components/ui/skeleton';
import { formatNumber } from '@/lib/format';
import { MerchantAnimatedCounter } from '../shared/MerchantAnimatedCounter';
import { MerchantSparkline } from '../shared/charts';
import { MerchantActionCenterCard } from './MerchantActionCenterCard';
import { BentoInfoHint } from './MerchantBentoParts';
import { MerchantBentoPerformanceTile } from './MerchantBentoPerformanceTile';
import { MerchantBentoInventoryTile } from './MerchantBentoStatusTiles';
import { MerchantOverviewPeriodControls } from './MerchantOverviewPeriodControls';
import type { SalesChartMetric } from './MerchantSalesAreaChart';

export interface MerchantOverviewBentoProps {
  summary: MerchantOverviewSummaryDto | null;
  recentOrders: OrderDto[];
  loading: boolean;
  error: ApiError | null;
  currencyCode: string;
  locale: string;
  isAr: boolean;
  basePath: string;
  preset: OverviewDatePreset;
  onPresetChange: (preset: OverviewDatePreset) => void;
  customFromDate: string;
  customToDate: string;
  onCustomRangeApply: (fromDate: string, toDate: string) => void;
  compareMode: OverviewCompareMode;
  onCompareModeChange: (mode: OverviewCompareMode) => void;
  chartMetric: SalesChartMetric;
  onChartMetricChange: (metric: SalesChartMetric) => void;
  onRetrySummary: () => void;
  onNavigate: (to: string) => void;
  onOpenOrder: (order: OrderDto) => void;
  onOpenOrderById?: (orderId: string) => void;
  renderTrendBadge: (
    trendPercent: number | null | undefined,
    hasBaseline: boolean | undefined
  ) => ReactNode;
}

export function MerchantOverviewBento({
  summary,
  loading,
  error,
  currencyCode,
  locale,
  isAr,
  basePath,
  preset,
  onPresetChange,
  customFromDate,
  customToDate,
  onCustomRangeApply,
  compareMode,
  onCompareModeChange,
  chartMetric,
  onChartMetricChange,
  onRetrySummary,
  onNavigate,
  onOpenOrderById,
  renderTrendBadge,
}: MerchantOverviewBentoProps) {
  const kpis = summary?.salesKpis ?? null;
  const confirmedSales =
    kpis?.confirmedProductSales ?? summary?.periodMetrics.periodSalesAmount ?? 0;
  const hasValidSalesBaseline = Boolean(
    kpis?.hasProductSalesBaseline ??
      (summary?.periodMetrics.previousPeriodSalesAmount ?? 0) > 0
  );
  const confirmedOrders =
    kpis?.confirmedOrders ?? summary?.periodMetrics.periodOrdersCount ?? 0;
  const aov = kpis?.averageOrderValue ?? 0;
  const unitsSold = kpis?.unitsInConfirmedOrders ?? 0;

  const salesSeries = useMemo(() => summary?.salesSeries ?? [], [summary?.salesSeries]);
  const salesSparkData = useMemo(() => salesSeries.map(pt => pt.salesAmount), [salesSeries]);
  const ordersSparkData = useMemo(() => salesSeries.map(pt => pt.ordersCount), [salesSeries]);
  const aovSparkData = useMemo(
    () => salesSeries.map(pt => (pt.ordersCount > 0 ? pt.salesAmount / pt.ordersCount : 0)),
    [salesSeries]
  );
  const hasUnitsSeries = useMemo(
    () => salesSeries.some(pt => typeof pt.unitsCount === 'number'),
    [salesSeries]
  );
  const unitsSparkData = useMemo(
    () => (hasUnitsSeries ? salesSeries.map(pt => pt.unitsCount ?? 0) : []),
    [salesSeries, hasUnitsSeries]
  );
  const chartInterval = summary?.periodMetadata?.chartInterval ?? 'daily';

  const inventory = summary?.inventory;
  const pubOos = inventory ? (inventory.publishedOutOfStockCount ?? inventory.outOfStockCount) : 0;
  const pubLow = inventory ? (inventory.publishedLowStockCount ?? inventory.lowStockCount) : 0;
  const onHand = inventory?.totalOnHandUnits ?? 0;
  const reserved = inventory?.totalReservedUnits ?? 0;
  const available = inventory?.totalAvailableUnits ?? Math.max(0, onHand - reserved);

  const isInitialLoading = loading && !summary;
  const isHardError = Boolean(error) && !summary;
  const dash = (testId?: string) => (
    <p data-testid={testId} className="text-2xl font-semibold leading-tight text-muted-foreground tabular-nums">
      —
    </p>
  );

  const salesHasBaseline = hasValidSalesBaseline;
  const ordersHasBaseline = Boolean(
    kpis?.hasOrdersBaseline ?? (summary?.periodMetrics.previousPeriodOrdersCount ?? 0) > 0
  );
  const aovHasBaseline = Boolean(kpis?.hasAovBaseline);
  const unitsHasBaseline = Boolean(kpis?.hasUnitsBaseline);
  const showGroupBaselineNote =
    !isInitialLoading &&
    !isHardError &&
    (compareMode === 'none' || (!salesHasBaseline && !ordersHasBaseline && !aovHasBaseline && !unitsHasBaseline));

  return (
    <div className="rf-merchant-bento space-y-5">
      {/* Period & Comparison Control Bar */}
      <MerchantOverviewPeriodControls
        preset={preset}
        onPresetChange={onPresetChange}
        customFromDate={customFromDate}
        customToDate={customToDate}
        onCustomRangeApply={onCustomRangeApply}
        compareMode={compareMode}
        onCompareModeChange={onCompareModeChange}
        fromDate={summary?.periodMetadata?.fromDate}
        toDate={summary?.periodMetadata?.toDate}
        timeZoneId={summary?.timeZoneId}
        generatedAtUtc={summary?.generatedAtUtc}
        isAr={isAr}
        locale={locale}
      />

      {/* Stage 02 — Unified Grouped KPI Summary (Single Container, Selective Charcoal Lead + Hairline Dividers) */}
      <section
        data-testid="grouped-kpi-summary"
        aria-label={isAr ? 'ملخص مؤشرات الأداء الرئيسية' : 'Key performance indicators summary'}
        className="rf-card-default overflow-hidden"
      >
        <div className="grid grid-cols-2 xl:grid-cols-[1.35fr_0.9fr_1.15fr_0.85fr]">
          {/* Primary Metric — Selective Charcoal Lead Cell */}
          <div
            data-testid="kpi-sales-card"
            data-surface="featured"
            className="order-1 col-span-2 flex min-w-0 flex-col justify-between gap-2 bg-[var(--merchant-card-featured)] p-4 text-start text-[var(--merchant-card-featured-fg)] sm:col-span-1 sm:p-5"
          >
            <div className="flex items-center justify-between gap-2">
              <div className="flex min-w-0 items-center gap-1.5 text-[13px] font-medium text-[var(--merchant-card-featured-muted)]">
                <Wallet className="size-4 shrink-0 text-[var(--merchant-card-featured-accent)]" aria-hidden="true" />
                <span className="leading-snug">{isAr ? 'مبيعات المنتجات المؤكدة' : 'Confirmed Product Sales'}</span>
                <BentoInfoHint
                  title={
                    isAr
                      ? 'مجموع (سعر الوحدة × الكمية) للطلبات المؤكدة والمكتملة حالياً، منسوباً إلى تاريخ إنشاء الطلب.'
                      : 'Sum of (UnitPrice × Quantity) for Confirmed and Completed orders.'
                  }
                  label={isAr ? 'مبيعات المنتجات المؤكدة بدون رسوم التوصيل' : 'Confirmed Product Sales excluding delivery fees'}
                />
              </div>
            </div>
            {isInitialLoading ? (
              <Skeleton className="h-9 w-36 bg-white/15" />
            ) : isHardError ? (
              <p className="text-[1.75rem] font-bold leading-tight text-[var(--merchant-card-featured-muted)] tabular-nums">—</p>
            ) : (
              <div className="whitespace-nowrap text-[1.65rem] font-bold tracking-tight text-[var(--merchant-card-featured-fg)] tabular-nums sm:text-[1.85rem]">
                <MerchantAnimatedCounter
                  value={confirmedSales}
                  currencyCode={currencyCode}
                  locale={locale}
                  fontSize="1.75rem"
                  fontWeight={700}
                  currencyClassName="text-[var(--merchant-card-featured-muted)]"
                />
              </div>
            )}
            {!showGroupBaselineNote && (
              <div>
                {renderTrendBadge(
                  kpis?.confirmedProductSalesTrendPercent ?? summary?.periodMetrics.salesTrendPercent,
                  salesHasBaseline
                )}
              </div>
            )}
            {!isInitialLoading && !isHardError && salesSparkData.length >= 2 && (
              <MerchantSparkline
                data={salesSparkData}
                tone="featured"
                height={36}
                className="mt-1 hidden sm:block"
              />
            )}
          </div>

          {/* Secondary Metric 1 — Confirmed Orders */}
          <div
            data-testid="kpi-orders-card"
            className="order-2 col-span-1 flex min-w-0 flex-col justify-between gap-2 border-b border-border/80 p-3.5 text-start sm:border-b sm:border-e-0 sm:p-5 xl:border-b-0 xl:border-e"
          >
            <div className="flex items-center gap-1.5 text-[12.5px] font-medium text-muted-foreground sm:text-[13px]">
              <ShoppingCart className="size-3.5 shrink-0 text-[var(--merchant-info)]" aria-hidden="true" />
              <span className="leading-snug">{isAr ? 'الطلبات المؤكدة' : 'Confirmed Orders'}</span>
            </div>
            {isInitialLoading ? (
              <Skeleton className="h-8 w-16" />
            ) : isHardError ? (
              dash('kpi-orders-value')
            ) : (
              <div className="whitespace-nowrap text-2xl font-bold tracking-tight text-foreground tabular-nums sm:text-[1.65rem]">
                <span data-testid="kpi-orders-value" className="sr-only">
                  {formatNumber(confirmedOrders, locale)}
                </span>
                <span aria-hidden="true">
                  <MerchantAnimatedCounter
                    value={confirmedOrders}
                    locale={locale}
                    fontSize="1.65rem"
                    fontWeight={700}
                  />
                </span>
              </div>
            )}
            {!showGroupBaselineNote && (
              <div>
                {renderTrendBadge(
                  kpis?.confirmedOrdersTrendPercent ?? summary?.periodMetrics.ordersTrendPercent,
                  ordersHasBaseline
                )}
              </div>
            )}
            {!isInitialLoading && !isHardError && ordersSparkData.length >= 2 && (
              <MerchantSparkline
                data={ordersSparkData}
                tone="info"
                height={36}
                className="mt-1 hidden sm:block"
              />
            )}
          </div>

          {/* Secondary Metric 2 — Average Order Value */}
          <div
            data-testid="kpi-aov-card"
            className="order-4 col-span-2 flex min-w-0 flex-row items-center justify-between gap-3 border-t border-border/80 px-4 py-3 text-start sm:order-3 sm:col-span-1 sm:flex-col sm:items-start sm:justify-between sm:gap-2 sm:border-e sm:border-t-0 sm:p-5 xl:border-e"
          >
            <div className="flex items-center gap-1.5 text-[12.5px] font-medium text-muted-foreground sm:text-[13px]">
              <ShoppingBag className="size-3.5 shrink-0 text-[var(--merchant-accent-gold)]" aria-hidden="true" />
              <span className="leading-snug">{isAr ? 'متوسط قيمة الطلب' : 'Average Order Value'}</span>
            </div>
            <div className="flex flex-col items-end gap-1 sm:items-start sm:gap-2">
              {isInitialLoading ? (
                <Skeleton className="h-8 w-24" />
              ) : isHardError || confirmedOrders === 0 ? (
                dash()
              ) : (
                <div className="whitespace-nowrap text-xl font-bold tracking-tight text-foreground tabular-nums sm:text-[1.65rem]">
                  <MerchantAnimatedCounter
                    value={aov}
                    currencyCode={currencyCode}
                    locale={locale}
                    fontSize="1.6rem"
                    fontWeight={700}
                  />
                </div>
              )}
              {!showGroupBaselineNote && (
                <div>{renderTrendBadge(kpis?.averageOrderValueTrendPercent, aovHasBaseline)}</div>
              )}
            </div>
            {!isInitialLoading && !isHardError && aovSparkData.length >= 2 && (
              <MerchantSparkline
                data={aovSparkData}
                tone="warm"
                height={36}
                className="mt-1 hidden w-full sm:block"
              />
            )}
          </div>

          {/* Secondary Metric 3 — Units Sold */}
          <div
            data-testid="kpi-units-card"
            className="order-3 col-span-1 flex min-w-0 flex-col justify-between gap-2 border-b border-s border-border/80 p-3.5 text-start sm:order-4 sm:border-b-0 sm:border-s-0 sm:p-5"
          >
            <div className="flex items-center gap-1.5 text-[12.5px] font-medium text-muted-foreground sm:text-[13px]">
              <Package className="size-3.5 shrink-0 text-[var(--merchant-text-secondary)]" aria-hidden="true" />
              <span className="leading-snug">{isAr ? 'الوحدات المباعة' : 'Units Sold'}</span>
            </div>
            {isInitialLoading ? (
              <Skeleton className="h-8 w-16" />
            ) : isHardError ? (
              dash()
            ) : (
              <div className="whitespace-nowrap text-2xl font-bold tracking-tight text-foreground tabular-nums sm:text-[1.65rem]">
                <MerchantAnimatedCounter
                  value={unitsSold}
                  locale={locale}
                  fontSize="1.65rem"
                  fontWeight={700}
                />
              </div>
            )}
            {!showGroupBaselineNote && (
              <div>{renderTrendBadge(kpis?.unitsTrendPercent, unitsHasBaseline)}</div>
            )}
            {!isInitialLoading && !isHardError && unitsSparkData.length >= 2 && (
              <MerchantSparkline
                data={unitsSparkData}
                tone="emerald"
                height={36}
                className="mt-1 hidden w-full sm:block"
              />
            )}
          </div>
        </div>

        {/* Single calm group-level baseline note when no metric has a prior comparison */}
        {showGroupBaselineNote && (
          <div className="flex items-center justify-between gap-2 border-t border-border/70 bg-[var(--merchant-surface-secondary)]/45 px-4 py-2 text-[11px] text-muted-foreground sm:px-5">
            <span>
              {compareMode === 'none'
                ? (isAr ? 'المقارنة معطلة — تُعرض قيم الفترة الحالية فقط.' : 'Comparison off — showing current period values only.')
                : (isAr ? 'لا يوجد أساس سابق متاح للمقارنة في هذه الفترة.' : 'No prior comparison baseline available for this period.')}
            </span>
          </div>
        )}
      </section>

      {/* Row 2 — Balanced 12-Col Analytics (8) + Action Center & Soft Beige Inventory (4) */}
      <div className="grid grid-cols-1 gap-5 lg:grid-cols-12 lg:items-stretch">
        <section className="rf-card-default flex min-h-[340px] min-w-0 flex-col p-5 lg:col-span-8">
          <MerchantBentoPerformanceTile
            loading={loading}
            hasSummary={Boolean(summary)}
            error={error}
            salesSeries={salesSeries}
            previousSeries={compareMode === 'previous_period' ? summary?.previousSalesSeries : null}
            chartInterval={chartInterval}
            chartMetric={chartMetric}
            onChartMetricChange={onChartMetricChange}
            onRetrySummary={onRetrySummary}
            currencyCode={currencyCode}
            locale={locale}
            isAr={isAr}
          />
        </section>

        <div className="flex min-w-0 flex-col gap-5 lg:col-span-4">
          <MerchantActionCenterCard
            items={summary?.actionCenter ?? []}
            basePath={basePath}
            currencyCode={currencyCode}
            locale={locale}
            isAr={isAr}
            loading={loading && !summary}
            onNavigate={onNavigate}
            onOpenOrderById={onOpenOrderById}
          />

          <section data-surface="soft" className="rf-card-soft min-w-0 flex-1 p-5">
            <MerchantBentoInventoryTile
              onHand={onHand}
              reserved={reserved}
              available={available}
              outOfStock={pubOos}
              lowStock={pubLow}
              locale={locale}
              isAr={isAr}
              onOpenCatalog={() => onNavigate(`${basePath}/products`)}
              onOpenOutOfStock={() => onNavigate(`${basePath}/products?status=2&availabilityStatus=2`)}
              onOpenLowStock={() => onNavigate(`${basePath}/products?status=2&availabilityStatus=3`)}
            />
          </section>
        </div>
      </div>
    </div>
  );
}
