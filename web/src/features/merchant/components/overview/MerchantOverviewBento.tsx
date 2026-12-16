import { useMemo, useState, type ReactNode } from 'react';
import {
  Activity,
  AlertTriangle,
  ArrowUpRight,
  Boxes,
  CheckCircle2,
  Info,
  Package,
  ShoppingBag,
  ShoppingCart,
  TrendingUp,
  Wallet,
} from 'lucide-react';
import type { ApiError } from '@/api/client';
import type {
  MerchantOverviewSummaryDto,
  OrderDto,
  OverviewCompareMode,
  OverviewDatePreset,
} from '@/api/contracts';
import AnimatedList, { type AnimatedListEntry } from '@/components/AnimatedList';
import MagicBento, { type MagicBentoItem } from '@/components/MagicBento';
import { Badge } from '@/components/ui/badge';
import { Button } from '@/components/ui/button';
import { Skeleton } from '@/components/ui/skeleton';
import { formatDateTime, formatMoneyAmount, formatNumber } from '@/lib/format';
import { MerchantAnimatedCounter } from '../shared/MerchantAnimatedCounter';
import { MerchantAnimatedBarChart } from './MerchantAnimatedBarChart';
import { MerchantOverviewPeriodControls } from './MerchantOverviewPeriodControls';
import { MerchantSalesAreaChart, type SalesChartMetric } from './MerchantSalesAreaChart';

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
  renderTrendBadge: (
    trendPercent: number | null | undefined,
    hasBaseline: boolean | undefined
  ) => ReactNode;
}

interface ActivityRecord {
  id: string;
  entry: AnimatedListEntry;
  onActivate: () => void;
}

export function MerchantOverviewBento({
  summary,
  recentOrders,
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
  onOpenOrder,
  renderTrendBadge,
}: MerchantOverviewBentoProps) {
  const [chartView, setChartView] = useState<'ribbon' | 'area'>('ribbon');

  const kpis = summary?.salesKpis ?? null;
  const confirmedSales =
    kpis?.confirmedProductSales ?? summary?.periodMetrics.periodSalesAmount ?? 0;
  const hasValidSalesBaseline = Boolean(
    kpis?.hasProductSalesBaseline ??
      (summary?.periodMetrics.previousPeriodSalesAmount ?? 0) > 0
  );
  const previousSalesAmount =
    compareMode === 'previous_period' && hasValidSalesBaseline
      ? (kpis?.previousConfirmedProductSales ??
          summary?.periodMetrics.previousPeriodSalesAmount ??
          null)
      : null;
  const salesDelta =
    previousSalesAmount !== null ? confirmedSales - previousSalesAmount : null;
  const confirmedOrders =
    kpis?.confirmedOrders ?? summary?.periodMetrics.periodOrdersCount ?? 0;
  const aov = kpis?.averageOrderValue ?? 0;
  const unitsSold = kpis?.unitsInConfirmedOrders ?? 0;

  const salesSeries = useMemo(() => summary?.salesSeries ?? [], [summary?.salesSeries]);
  const chartInterval = summary?.periodMetadata?.chartInterval ?? 'daily';

  const activityRecords: ActivityRecord[] = useMemo(() => {
    const records: ActivityRecord[] = [];
    for (const order of recentOrders.slice(0, 4)) {
      records.push({
        id: `ord-${order.id}`,
        entry: {
          id: `ord-${order.id}`,
          icon: <ShoppingCart className="size-4 text-[var(--merchant-primary)]" aria-hidden="true" />,
          title: (
            <span className="font-mono text-xs font-semibold text-foreground">
              <bdi dir="ltr">{order.orderNumber}</bdi>
            </span>
          ),
          description: `${formatMoneyAmount(order.total, locale, order.currencyCode)} ${order.currencyCode}`,
          meta: formatDateTime(new Date(order.createdAtUtc), locale, {
            month: 'short',
            day: 'numeric',
          }),
        },
        onActivate: () => onOpenOrder(order),
      });
    }
    for (const mov of (summary?.recentStockMovements ?? []).slice(0, 3)) {
      const sign = mov.onHandDelta > 0 ? '+' : '';
      records.push({
        id: `mov-${mov.id}`,
        entry: {
          id: `mov-${mov.id}`,
          icon: <Boxes className="size-4 text-[var(--merchant-info)]" aria-hidden="true" />,
          title: mov.productName,
          description: `${sign}${formatNumber(mov.onHandDelta, locale)} ${isAr ? 'وحدة' : 'units'}`,
          meta: formatDateTime(new Date(mov.occurredAtUtc), locale, {
            month: 'short',
            day: 'numeric',
          }),
        },
        onActivate: () => onNavigate(`${basePath}/inventory-movements`),
      });
    }
    return records;
  }, [recentOrders, summary?.recentStockMovements, locale, isAr, basePath, onNavigate, onOpenOrder]);

  const actionItems = summary?.actionCenter ?? [];
  const topAction = actionItems[0] ?? null;

  const inventory = summary?.inventory;
  const pubOos = inventory ? (inventory.publishedOutOfStockCount ?? inventory.outOfStockCount) : 0;
  const pubLow = inventory ? (inventory.publishedLowStockCount ?? inventory.lowStockCount) : 0;
  const onHand = inventory?.totalOnHandUnits ?? 0;
  const reserved = inventory?.totalReservedUnits ?? 0;
  const available = inventory?.totalAvailableUnits ?? Math.max(0, onHand - reserved);

  const bentoItems: MagicBentoItem[] = [
    {
      id: 'confirmed-sales',
      colSpan: 2,
      rowSpan: 2,
      content: (
        <div
          data-testid="kpi-sales-card"
          className="flex h-full flex-col justify-between gap-3 text-start"
        >
          <div className="flex items-start justify-between gap-3">
            <div className="space-y-1.5">
              <div className="flex items-center gap-1.5">
                <span className="text-[15px] font-semibold text-foreground">
                  {isAr ? 'مبيعات المنتجات المؤكدة' : 'Confirmed Product Sales'}
                </span>
                <span
                  role="img"
                  title={
                    isAr
                      ? 'مجموع (سعر الوحدة × الكمية) للطلبات المؤكدة والمكتملة حالياً، منسوباً إلى تاريخ إنشاء الطلب. يستثني رسوم التوصيل والطلبات المعلقة والملغاة والمرفوضة.'
                      : 'Sum of (UnitPrice × Quantity) for currently Confirmed and Completed orders, attributed by order creation date. Excludes delivery fees, Pending, Cancelled, and Rejected orders.'
                  }
                  aria-label={
                    isAr
                      ? 'مجموع قيمة المنتجات للطلبات المؤكدة والمكتملة بدون رسوم التوصيل'
                      : 'Sum of product line values for Confirmed and Completed orders excluding delivery fees'
                  }
                  className="text-muted-foreground/80"
                >
                  <Info className="size-3.5" aria-hidden="true" />
                </span>
              </div>
              {loading && !summary ? (
                <Skeleton className="h-9 w-36" />
              ) : error && !summary ? (
                <p className="text-[2rem] font-bold leading-tight text-muted-foreground tabular-nums">
                  —
                </p>
              ) : (
                <div className="text-[2rem] font-bold leading-tight tracking-tight text-foreground tabular-nums">
                  <MerchantAnimatedCounter
                    value={confirmedSales}
                    currencyCode={currencyCode}
                    locale={locale}
                    fontSize="2rem"
                    fontWeight={700}
                  />
                </div>
              )}
              <div className="flex flex-wrap items-center gap-2 pt-0.5">
                {renderTrendBadge(
                  kpis?.confirmedProductSalesTrendPercent ?? summary?.periodMetrics.salesTrendPercent,
                  hasValidSalesBaseline
                )}
                {!loading && summary && previousSalesAmount !== null && salesDelta !== null && (
                  <div className="flex flex-wrap items-center gap-x-2.5 gap-y-1 text-[11.5px] text-[var(--merchant-text-secondary)]">
                    <span>
                      {isAr ? 'السابق:' : 'Prev:'}{' '}
                      <bdi dir="ltr" className="font-mono font-medium text-foreground">
                        {formatMoneyAmount(previousSalesAmount, locale, currencyCode)} {currencyCode}
                      </bdi>
                    </span>
                    <span
                      className={`font-mono font-semibold ${
                        salesDelta >= 0 ? 'text-[var(--ok-ink)]' : 'text-[var(--err-ink)]'
                      }`}
                    >
                      {isAr ? 'الفرق: ' : 'Diff: '}
                      <bdi dir="ltr">
                        {salesDelta >= 0 ? '+' : ''}
                        {formatMoneyAmount(salesDelta, locale, currencyCode)} {currencyCode}
                      </bdi>
                    </span>
                  </div>
                )}
              </div>
            </div>
            <span className="inline-flex size-10 shrink-0 items-center justify-center rounded-xl border border-[var(--merchant-primary)]/35 bg-[var(--merchant-primary-soft)] text-[var(--merchant-primary)]">
              <Wallet className="size-5" aria-hidden="true" />
            </span>
          </div>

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
        </div>
      ),
    },
    {
      id: 'confirmed-orders',
      colSpan: 1,
      rowSpan: 1,
      content: (
        <div
          data-testid="kpi-orders-card"
          className="flex h-full flex-col justify-between gap-2 text-start"
        >
          <div className="flex items-start justify-between gap-2">
            <div className="flex items-center gap-1.5">
              <span className="text-[13px] font-semibold text-muted-foreground">
                {isAr ? 'الطلبات المؤكدة' : 'Confirmed Orders'}
              </span>
              <span
                role="img"
                title={
                  isAr
                    ? 'عدد الطلبات التي حالتها الحالية مؤكد أو مكتمل ضمن الفترة المحددة (حسب تاريخ الإنشاء). يستثني المعلقة والملغاة والمرفوضة.'
                    : 'Count of orders currently Confirmed or Completed within the selected range (by creation date). Excludes Pending, Cancelled, and Rejected.'
                }
                aria-label={
                  isAr
                    ? 'عدد الطلبات المؤكدة والمكتملة ضمن الفترة'
                    : 'Count of Confirmed and Completed orders within the period'
                }
                className="text-muted-foreground/80"
              >
                <Info className="size-3.5" aria-hidden="true" />
              </span>
            </div>
            <span className="inline-flex size-8 shrink-0 items-center justify-center rounded-lg border border-border bg-[var(--merchant-surface-elevated)] text-[var(--merchant-primary)]">
              <ShoppingCart className="size-4" aria-hidden="true" />
            </span>
          </div>

          {loading && !summary ? (
            <Skeleton className="h-8 w-20" />
          ) : error && !summary ? (
            <p
              data-testid="kpi-orders-value"
              className="text-2xl font-bold leading-tight text-muted-foreground tabular-nums"
            >
              —
            </p>
          ) : (
            <div className="text-2xl font-bold leading-tight text-foreground tabular-nums">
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
              kpis?.hasOrdersBaseline ??
                (summary?.periodMetrics.previousPeriodOrdersCount ?? 0) > 0
            )}
          </div>
        </div>
      ),
    },
    {
      id: 'average-order-value',
      colSpan: 1,
      rowSpan: 1,
      content: (
        <div
          data-testid="kpi-aov-card"
          className="flex h-full flex-col justify-between gap-2 text-start"
        >
          <div className="flex items-start justify-between gap-2">
            <div className="flex items-center gap-1.5">
              <span className="text-[13px] font-semibold text-muted-foreground">
                {isAr ? 'متوسط قيمة الطلب' : 'Average Order Value'}
              </span>
              <span
                role="img"
                title={
                  isAr
                    ? 'مبيعات المنتجات المؤكدة ÷ عدد الطلبات المؤكدة في الفترة (بدون رسوم التوصيل). يُعرض كـ "—" عند عدم وجود طلبات مؤكدة.'
                    : 'Confirmed Product Sales ÷ Confirmed Orders in the selected range (excludes delivery fees). Displays "—" when Confirmed Orders = 0.'
                }
                aria-label={
                  isAr
                    ? 'متوسط قيمة الطلب: مبيعات المنتجات المؤكدة مقسومة على عدد الطلبات المؤكدة'
                    : 'Average Order Value: Confirmed Product Sales divided by Confirmed Orders'
                }
                className="text-muted-foreground/80"
              >
                <Info className="size-3.5" aria-hidden="true" />
              </span>
            </div>
            <span className="inline-flex size-8 shrink-0 items-center justify-center rounded-lg border border-border bg-[var(--merchant-surface-elevated)] text-[var(--merchant-accent-gold)]">
              <ShoppingBag className="size-4" aria-hidden="true" />
            </span>
          </div>

          {loading && !summary ? (
            <Skeleton className="h-8 w-24" />
          ) : (error && !summary) || confirmedOrders === 0 ? (
            <p className="text-2xl font-bold leading-tight text-muted-foreground tabular-nums">
              —
            </p>
          ) : (
            <div className="text-2xl font-bold leading-tight text-foreground tabular-nums">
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
      ),
    },
    {
      id: 'units-sold',
      colSpan: 1,
      rowSpan: 1,
      content: (
        <div
          data-testid="kpi-units-card"
          className="flex h-full flex-col justify-between gap-2 text-start"
        >
          <div className="flex items-start justify-between gap-2">
            <div className="flex items-center gap-1.5">
              <span className="text-[13px] font-semibold text-muted-foreground">
                {isAr ? 'الوحدات المباعة' : 'Units Sold'}
              </span>
              <span
                role="img"
                title={
                  isAr
                    ? 'مجموع كميات البنود في الطلبات المؤكدة والمكتملة خلال الفترة المحددة.'
                    : 'Total line-item quantities across Confirmed and Completed orders in the selected range.'
                }
                aria-label={
                  isAr
                    ? 'مجموع الوحدات في الطلبات المؤكدة والمكتملة'
                    : 'Total units across Confirmed and Completed orders'
                }
                className="text-muted-foreground/80"
              >
                <Info className="size-3.5" aria-hidden="true" />
              </span>
            </div>
            <span className="inline-flex size-8 shrink-0 items-center justify-center rounded-lg border border-border bg-[var(--merchant-surface-elevated)] text-[var(--merchant-info)]">
              <Package className="size-4" aria-hidden="true" />
            </span>
          </div>

          {loading && !summary ? (
            <Skeleton className="h-8 w-20" />
          ) : error && !summary ? (
            <p className="text-2xl font-bold leading-tight text-muted-foreground tabular-nums">
              —
            </p>
          ) : (
            <div className="text-2xl font-bold leading-tight text-foreground tabular-nums">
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
      ),
    },
    {
      id: 'operational-summary',
      colSpan: 1,
      rowSpan: 1,
      content: (
        <div className="flex h-full flex-col justify-between gap-2 text-start">
          <div className="flex items-start justify-between gap-2">
            <span className="text-[13px] font-semibold text-muted-foreground">
              {isAr ? 'ملخص العمليات' : 'Operational Pulse'}
            </span>
            {actionItems.length > 0 ? (
              <Badge variant="warning">
                <AlertTriangle className="size-3" aria-hidden="true" />
                <span>{formatNumber(actionItems.length, locale)}</span>
              </Badge>
            ) : (
              <Badge variant="success">
                <CheckCircle2 className="size-3" aria-hidden="true" />
                <span>{isAr ? 'مستقر' : 'Clear'}</span>
              </Badge>
            )}
          </div>

          <div className="space-y-1">
            <p className="text-sm font-semibold text-foreground">
              {actionItems.length > 0
                ? isAr
                  ? `${formatNumber(actionItems.length, locale)} مسارات تحتاج متابعة`
                  : `${formatNumber(actionItems.length, locale)} queues need attention`
                : isAr
                  ? 'لا توجد أولويات عاجلة'
                  : 'All queues healthy'}
            </p>
            <p className="line-clamp-1 text-[12px] text-muted-foreground">
              {topAction
                ? topAction.oldestOrderNumber
                  ? `${isAr ? 'الأقدم:' : 'Oldest:'} ${topAction.oldestOrderNumber}`
                  : topAction.reason
                : isAr
                  ? 'التجهيز والمخزون ضمن الحدود'
                  : 'Fulfillment & stock on track'}
            </p>
          </div>

          <Button
            type="button"
            size="sm"
            variant="outline"
            className="h-7 justify-between text-xs"
            onClick={() =>
              topAction
                ? onNavigate(`${basePath}/${topAction.targetRoute}`)
                : onNavigate(`${basePath}/orders`)
            }
          >
            <span>{topAction ? (isAr ? 'معالجة الأولوية' : 'Handle Top Queue') : (isAr ? 'عرض الطلبات' : 'View Orders')}</span>
            <ArrowUpRight className="size-3.5 rtl:-scale-x-100" aria-hidden="true" />
          </Button>
        </div>
      ),
    },
    {
      id: 'sales-performance',
      colSpan: 2,
      rowSpan: 2,
      content: (
        <div className="flex h-full flex-col justify-between gap-3 text-start">
          <div className="flex flex-wrap items-center justify-between gap-2">
            <div>
              <h2 className="flex items-center gap-2 text-[15px] font-semibold text-foreground">
                <TrendingUp className="size-4 text-[var(--merchant-primary)]" aria-hidden="true" />
                <span>{isAr ? 'أداء المبيعات والطلبات' : 'Sales Performance'}</span>
              </h2>
              <p className="text-[12px] text-muted-foreground">
                {isAr
                  ? 'مبيعات المنتجات المؤكدة حسب توقيت المتجر.'
                  : 'Confirmed product sales in store timezone.'}
              </p>
            </div>

            <div className="flex flex-wrap items-center gap-1.5">
              <div
                role="group"
                aria-label={isAr ? 'مقياس المخطط' : 'Chart metric'}
                className="inline-flex rounded-lg border border-border bg-[var(--merchant-background)] p-0.5 text-[11px]"
              >
                <button
                  type="button"
                  onClick={() => onChartMetricChange('sales')}
                  aria-pressed={chartMetric === 'sales'}
                  className={`rounded-md px-2 py-1 font-semibold ${
                    chartMetric === 'sales'
                      ? 'bg-[var(--merchant-primary-soft)] text-[var(--merchant-primary)]'
                      : 'text-muted-foreground hover:text-foreground'
                  }`}
                >
                  {isAr ? 'المبيعات' : 'Sales'}
                </button>
                <button
                  type="button"
                  onClick={() => onChartMetricChange('orders')}
                  aria-pressed={chartMetric === 'orders'}
                  className={`rounded-md px-2 py-1 font-semibold ${
                    chartMetric === 'orders'
                      ? 'bg-[var(--merchant-primary-soft)] text-[var(--merchant-primary)]'
                      : 'text-muted-foreground hover:text-foreground'
                  }`}
                >
                  {isAr ? 'الطلبات' : 'Orders'}
                </button>
              </div>
              <Button
                type="button"
                size="sm"
                variant="outline"
                className="h-7 px-2 text-[11px]"
                onClick={() => setChartView(v => (v === 'ribbon' ? 'area' : 'ribbon'))}
              >
                {chartView === 'ribbon'
                  ? (isAr ? 'مقارنة وجدول' : 'Compare & Table')
                  : (isAr ? 'أعمدة متحركة' : 'Animated Bars')}
              </Button>
            </div>
          </div>

          <div className="min-h-0 flex-1 overflow-hidden">
            {loading && !summary ? (
              <Skeleton className="h-52 w-full" />
            ) : error && !summary ? (
              <div
                className="flex flex-col items-start gap-2 rounded-xl border border-destructive/30 bg-destructive/10 p-4 text-xs"
                role="alert"
              >
                <p className="text-destructive">{error.message}</p>
                <Button size="sm" variant="outline" onClick={onRetrySummary}>
                  {isAr ? 'إعادة المحاولة' : 'Retry'}
                </Button>
              </div>
            ) : chartView === 'ribbon' ? (
              <MerchantAnimatedBarChart
                data={salesSeries}
                previousData={compareMode === 'previous_period' ? summary?.previousSalesSeries : null}
                currencyCode={currencyCode}
                locale={locale}
                isAr={isAr}
                metric={chartMetric}
                chartInterval={chartInterval}
              />
            ) : (
              <MerchantSalesAreaChart
                data={salesSeries}
                previousData={compareMode === 'previous_period' ? summary?.previousSalesSeries : null}
                currencyCode={currencyCode}
                locale={locale}
                isAr={isAr}
                metric={chartMetric}
                onMetricChange={onChartMetricChange}
                chartInterval={chartInterval}
              />
            )}
          </div>
        </div>
      ),
    },
    {
      id: 'inventory-alerts',
      colSpan: 2,
      rowSpan: 1,
      content: (
        <div className="flex h-full flex-col justify-between gap-2.5 text-start">
          <div className="flex items-center justify-between gap-2">
            <h2 className="flex items-center gap-2 text-[15px] font-semibold text-foreground">
              <Boxes className="size-4 text-[var(--merchant-accent-gold)]" aria-hidden="true" />
              <span>{isAr ? 'تنبيهات وحالة المخزون' : 'Inventory Alerts & Stock'}</span>
            </h2>
            <Button
              type="button"
              size="sm"
              variant="ghost"
              className="h-6 px-2 text-xs text-[var(--merchant-primary)]"
              onClick={() => onNavigate(`${basePath}/products`)}
            >
              <span>{isAr ? 'الكتالوج' : 'Catalog'}</span>
              <ArrowUpRight className="size-3.5 rtl:-scale-x-100" aria-hidden="true" />
            </Button>
          </div>

          <div className="grid grid-cols-3 gap-2">
            <div className="rounded-lg border border-border bg-[var(--merchant-background)]/65 px-2.5 py-2">
              <span className="block text-[11px] text-muted-foreground">{isAr ? 'الفعلي' : 'On Hand'}</span>
              <span className="mt-0.5 block text-base font-bold tabular-nums text-foreground">
                {formatNumber(onHand, locale)}
              </span>
            </div>
            <div className="rounded-lg border border-border bg-[var(--merchant-background)]/65 px-2.5 py-2">
              <span className="block text-[11px] text-muted-foreground">{isAr ? 'المحجوز' : 'Reserved'}</span>
              <span className="mt-0.5 block text-base font-bold tabular-nums text-[var(--merchant-warning)]">
                {formatNumber(reserved, locale)}
              </span>
            </div>
            <div className="rounded-lg border border-border bg-[var(--merchant-background)]/65 px-2.5 py-2">
              <span className="block text-[11px] text-muted-foreground">{isAr ? 'المتاح' : 'Available'}</span>
              <span className="mt-0.5 block text-base font-bold tabular-nums text-[var(--merchant-primary)]">
                {formatNumber(available, locale)}
              </span>
            </div>
          </div>

          <div className="flex flex-wrap items-center gap-2 text-xs">
            <button
              type="button"
              onClick={() => onNavigate(`${basePath}/products?status=2&availabilityStatus=2`)}
              className="inline-flex items-center gap-1.5 rounded-lg border border-[var(--merchant-danger)]/50 bg-[var(--merchant-danger-soft)] px-2.5 py-1 font-medium text-[var(--merchant-danger)] hover:brightness-110"
            >
              <span>{isAr ? 'نافد:' : 'Out of Stock:'}</span>
              <span className="font-mono font-bold">{formatNumber(pubOos, locale)}</span>
            </button>
            <button
              type="button"
              onClick={() => onNavigate(`${basePath}/products?status=2&availabilityStatus=3`)}
              className="inline-flex items-center gap-1.5 rounded-lg border border-[var(--merchant-warning)]/50 bg-[var(--merchant-warning-soft)] px-2.5 py-1 font-medium text-[var(--merchant-warning)] hover:brightness-110"
            >
              <span>{isAr ? 'منخفض:' : 'Low Stock:'}</span>
              <span className="font-mono font-bold">{formatNumber(pubLow, locale)}</span>
            </button>
          </div>
        </div>
      ),
    },
    {
      id: 'recent-activity',
      colSpan: 2,
      rowSpan: 1,
      content: (
        <div className="flex h-full flex-col justify-start gap-3 text-start">
          <div className="flex items-center justify-between gap-2">
            <h2 className="flex items-center gap-2 text-[15px] font-semibold text-foreground">
              <Activity className="size-4 text-[var(--merchant-info)]" aria-hidden="true" />
              <span>{isAr ? 'النشاط التشغيلي الأخير' : 'Recent Operational Activity'}</span>
            </h2>
            <span className="text-[11px] text-[var(--merchant-text-muted)]">
              {isAr ? 'طلبات وحركات مخزون' : 'Orders & stock'}
            </span>
          </div>

          {activityRecords.length > 0 ? (
            <AnimatedList
              items={activityRecords.map(r => r.entry)}
              onItemSelect={(_, idx) => {
                const record = activityRecords[idx];
                if (record) record.onActivate();
              }}
              showGradients={false}
              enableArrowNavigation={true}
              displayScrollbar={true}
              initialSelectedIndex={-1}
              frame={false}
              theme="dark"
              accentColor="#35B985"
              maxHeight={88}
              gap={26}
              ariaLabel={isAr ? 'النشاط التشغيلي الأخير' : 'Recent operational activity'}
              className="w-full max-w-full"
              itemClassName="border border-border bg-[var(--merchant-surface-elevated)] text-foreground rounded-lg"
            />
          ) : (
            <p className="py-4 text-xs text-muted-foreground">
              {isAr
                ? 'لا يوجد نشاط تشغيلي مسجل في هذه الفترة.'
                : 'No recent operational activity recorded yet.'}
            </p>
          )}
        </div>
      ),
    },
  ];

  return (
    <div className="rf-merchant-bento">
      <MagicBento
        items={bentoItems}
        columns={4}
        rowHeight={176}
        gap={14}
        radius={14}
        theme="dark"
        glowColor="#35B985"
        enableBorderGlow={true}
        enableSpotlight={true}
        spotlightRadius={180}
        enableStars={false}
        enableTilt={false}
        enableMagnetism={false}
        clickEffect={false}
        textAutoHide={false}
        intro={false}
      />
    </div>
  );
}
