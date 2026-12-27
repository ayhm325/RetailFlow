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

      {/* Row 1 — 4 Balanced Vertical KPI Cards (Zero Cramped Wrapping) */}
      <div className="grid grid-cols-1 gap-4 sm:grid-cols-2 lg:grid-cols-4">
        <div
          data-testid="kpi-sales-card"
          className="flex min-w-0 flex-col justify-between gap-3 rounded-[var(--radius-card)] border border-border bg-card p-4 text-start"
        >
          <div className="flex items-center justify-between gap-2">
            <div className="flex min-w-0 items-center gap-1.5 text-xs font-medium text-muted-foreground">
              <span className="truncate">{isAr ? 'مبيعات المنتجات المؤكدة' : 'Confirmed Product Sales'}</span>
              <BentoInfoHint
                title={
                  isAr
                    ? 'مجموع (سعر الوحدة × الكمية) للطلبات المؤكدة والمكتملة حالياً، منسوباً إلى تاريخ إنشاء الطلب.'
                    : 'Sum of (UnitPrice × Quantity) for Confirmed and Completed orders.'
                }
                label={isAr ? 'مبيعات المنتجات المؤكدة بدون رسوم التوصيل' : 'Confirmed Product Sales excluding delivery fees'}
              />
            </div>
            <span className="inline-flex size-8 shrink-0 items-center justify-center rounded-full bg-[var(--merchant-primary-soft)] text-[var(--merchant-primary)]">
              <Wallet className="size-4" aria-hidden="true" />
            </span>
          </div>
          {isInitialLoading ? (
            <Skeleton className="h-8 w-32" />
          ) : isHardError ? (
            dash()
          ) : (
            <div className="whitespace-nowrap text-2xl font-bold tracking-tight text-foreground tabular-nums">
              <MerchantAnimatedCounter
                value={confirmedSales}
                currencyCode={currencyCode}
                locale={locale}
                fontSize="1.5rem"
                fontWeight={700}
              />
            </div>
          )}
          <div>
            {renderTrendBadge(
              kpis?.confirmedProductSalesTrendPercent ?? summary?.periodMetrics.salesTrendPercent,
              hasValidSalesBaseline
            )}
          </div>
        </div>

        <div
          data-testid="kpi-orders-card"
          className="flex min-w-0 flex-col justify-between gap-3 rounded-[var(--radius-card)] border border-border bg-card p-4 text-start"
        >
          <div className="flex items-center justify-between gap-2">
            <span className="truncate text-xs font-medium text-muted-foreground">
              {isAr ? 'الطلبات المؤكدة' : 'Confirmed Orders'}
            </span>
            <span className="inline-flex size-8 shrink-0 items-center justify-center rounded-full bg-[var(--merchant-info-soft)] text-[var(--merchant-info)]">
              <ShoppingCart className="size-4" aria-hidden="true" />
            </span>
          </div>
          {isInitialLoading ? (
            <Skeleton className="h-8 w-16" />
          ) : isHardError ? (
            dash('kpi-orders-value')
          ) : (
            <div className="whitespace-nowrap text-2xl font-bold tracking-tight text-foreground tabular-nums">
              <span data-testid="kpi-orders-value" className="sr-only">
                {formatNumber(confirmedOrders, locale)}
              </span>
              <span aria-hidden="true">
                <MerchantAnimatedCounter
                  value={confirmedOrders}
                  locale={locale}
                  fontSize="1.5rem"
                  fontWeight={700}
                />
              </span>
            </div>
          )}
          <div>
            {renderTrendBadge(
              kpis?.confirmedOrdersTrendPercent ?? summary?.periodMetrics.ordersTrendPercent,
              kpis?.hasOrdersBaseline ?? (summary?.periodMetrics.previousPeriodOrdersCount ?? 0) > 0
            )}
          </div>
        </div>

        <div
          data-testid="kpi-aov-card"
          className="flex min-w-0 flex-col justify-between gap-3 rounded-[var(--radius-card)] border border-border bg-card p-4 text-start"
        >
          <div className="flex items-center justify-between gap-2">
            <span className="truncate text-xs font-medium text-muted-foreground">
              {isAr ? 'متوسط قيمة الطلب' : 'Average Order Value'}
            </span>
            <span className="inline-flex size-8 shrink-0 items-center justify-center rounded-full bg-[var(--merchant-warning-soft)] text-[var(--merchant-accent-gold)]">
              <ShoppingBag className="size-4" aria-hidden="true" />
            </span>
          </div>
          {isInitialLoading ? (
            <Skeleton className="h-8 w-24" />
          ) : isHardError || confirmedOrders === 0 ? (
            dash()
          ) : (
            <div className="whitespace-nowrap text-2xl font-bold tracking-tight text-foreground tabular-nums">
              <MerchantAnimatedCounter
                value={aov}
                currencyCode={currencyCode}
                locale={locale}
                fontSize="1.5rem"
                fontWeight={700}
              />
            </div>
          )}
          <div>{renderTrendBadge(kpis?.averageOrderValueTrendPercent, kpis?.hasAovBaseline)}</div>
        </div>

        <div
          data-testid="kpi-units-card"
          className="flex min-w-0 flex-col justify-between gap-3 rounded-[var(--radius-card)] border border-border bg-card p-4 text-start"
        >
          <div className="flex items-center justify-between gap-2">
            <span className="truncate text-xs font-medium text-muted-foreground">
              {isAr ? 'الوحدات المباعة' : 'Units Sold'}
            </span>
            <span className="inline-flex size-8 shrink-0 items-center justify-center rounded-full bg-[var(--merchant-surface-elevated)] text-[var(--merchant-text-primary)]">
              <Package className="size-4" aria-hidden="true" />
            </span>
          </div>
          {isInitialLoading ? (
            <Skeleton className="h-8 w-16" />
          ) : isHardError ? (
            dash()
          ) : (
            <div className="whitespace-nowrap text-2xl font-bold tracking-tight text-foreground tabular-nums">
              <MerchantAnimatedCounter
                value={unitsSold}
                locale={locale}
                fontSize="1.5rem"
                fontWeight={700}
              />
            </div>
          )}
          <div>{renderTrendBadge(kpis?.unitsTrendPercent, kpis?.hasUnitsBaseline)}</div>
        </div>
      </div>

      {/* Row 2 — Balanced 12-Col Analytics (8) + Stacked Action Center & Inventory (4) */}
      <div className="grid grid-cols-1 gap-5 lg:grid-cols-12 lg:items-stretch">
        <section className="flex min-h-[340px] min-w-0 flex-col rounded-[var(--radius-card)] border border-border bg-card p-5 lg:col-span-8">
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

          <section className="min-w-0 flex-1 rounded-[var(--radius-card)] border border-border bg-card p-5">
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
