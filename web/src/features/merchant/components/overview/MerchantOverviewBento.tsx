import { useMemo, type ReactNode } from 'react';
import { Boxes, Package, ShoppingBag, ShoppingCart } from 'lucide-react';
import type { ApiError } from '@/api/client';
import type {
  MerchantOverviewSummaryDto,
  OrderDto,
  OverviewCompareMode,
  OverviewDatePreset,
} from '@/api/contracts';
import MagicBento, { type MagicBentoItem } from '@/components/effects/MagicBento';
import { Skeleton } from '@/components/ui/skeleton';
import { formatDateTime, formatMoneyAmount, formatNumber } from '@/lib/format';
import { MerchantAnimatedCounter } from '../shared/MerchantAnimatedCounter';
import { MERCHANT_THEME_COLORS } from '../shared/merchant-theme-colors';
import { BentoKpiTile } from './MerchantBentoParts';
import { MerchantBentoPerformanceTile } from './MerchantBentoPerformanceTile';
import { MerchantBentoSalesHero } from './MerchantBentoSalesHero';
import {
  MerchantBentoActivityTile,
  MerchantBentoInventoryTile,
  MerchantBentoOperationsTile,
  type BentoActivityRecord,
} from './MerchantBentoStatusTiles';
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
  renderTrendBadge: (
    trendPercent: number | null | undefined,
    hasBaseline: boolean | undefined
  ) => ReactNode;
}

const shortDate = { month: 'short', day: 'numeric' } as const;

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
  const salesSpark = useMemo(() => salesSeries.map(p => p.salesAmount), [salesSeries]);
  const ordersSpark = useMemo(() => salesSeries.map(p => p.ordersCount), [salesSeries]);
  const aovSpark = useMemo(
    () => salesSeries.map(p => (p.ordersCount > 0 ? p.salesAmount / p.ordersCount : 0)),
    [salesSeries]
  );

  const activityRecords: BentoActivityRecord[] = useMemo(() => {
    const records: BentoActivityRecord[] = [];
    for (const order of recentOrders.slice(0, 4)) {
      records.push({
        id: `ord-${order.id}`,
        kind: 'order',
        icon: <ShoppingCart className="size-3.5" />,
        title: (
          <span className="font-mono">
            <bdi dir="ltr">{order.orderNumber}</bdi>
          </span>
        ),
        description: `${formatMoneyAmount(order.total, locale, order.currencyCode)} ${order.currencyCode}`,
        meta: formatDateTime(new Date(order.createdAtUtc), locale, shortDate),
        onActivate: () => onOpenOrder(order),
      });
    }
    for (const mov of (summary?.recentStockMovements ?? []).slice(0, 3)) {
      const sign = mov.onHandDelta > 0 ? '+' : '';
      records.push({
        id: `mov-${mov.id}`,
        kind: 'stock',
        icon: <Boxes className="size-3.5" />,
        title: mov.productName,
        description: `${sign}${formatNumber(mov.onHandDelta, locale)} ${isAr ? 'وحدة' : 'units'}`,
        meta: formatDateTime(new Date(mov.occurredAtUtc), locale, shortDate),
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

  const isInitialLoading = loading && !summary;
  const isHardError = Boolean(error) && !summary;
  const dash = (testId?: string) => (
    <p data-testid={testId} className="text-[1.65rem] font-bold leading-tight text-muted-foreground tabular-nums">
      —
    </p>
  );
  const counter = (value: number, money: boolean) => (
    <MerchantAnimatedCounter
      value={value}
      currencyCode={money ? currencyCode : undefined}
      locale={locale}
      fontSize="1.65rem"
      fontWeight={800}
    />
  );

  const bentoItems: MagicBentoItem[] = [
    {
      id: 'confirmed-sales',
      colSpan: 2,
      rowSpan: 2,
      content: (
        <MerchantBentoSalesHero
          loading={loading}
          hasSummary={Boolean(summary)}
          hasError={Boolean(error)}
          confirmedSales={confirmedSales}
          previousSalesAmount={previousSalesAmount}
          salesDelta={salesDelta}
          salesSpark={salesSpark}
          currencyCode={currencyCode}
          locale={locale}
          isAr={isAr}
          trendBadge={renderTrendBadge(
            kpis?.confirmedProductSalesTrendPercent ?? summary?.periodMetrics.salesTrendPercent,
            hasValidSalesBaseline
          )}
          periodControls={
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
          }
        />
      ),
    },
    {
      id: 'confirmed-orders',
      content: (
        <BentoKpiTile
          testId="kpi-orders-card"
          tone="primary"
          icon={<ShoppingCart className="size-4" aria-hidden="true" />}
          title={isAr ? 'الطلبات المؤكدة' : 'Confirmed Orders'}
          hintTitle={
            isAr
              ? 'عدد الطلبات التي حالتها الحالية مؤكد أو مكتمل ضمن الفترة المحددة (حسب تاريخ الإنشاء). يستثني المعلقة والملغاة والمرفوضة.'
              : 'Count of orders currently Confirmed or Completed within the selected range (by creation date). Excludes Pending, Cancelled, and Rejected.'
          }
          hintLabel={
            isAr
              ? 'عدد الطلبات المؤكدة والمكتملة ضمن الفترة'
              : 'Count of Confirmed and Completed orders within the period'
          }
          spark={ordersSpark}
          value={
            isInitialLoading ? (
              <Skeleton className="h-8 w-20" />
            ) : isHardError ? (
              dash('kpi-orders-value')
            ) : (
              <div className="leading-tight text-foreground tabular-nums">
                <span data-testid="kpi-orders-value" className="sr-only">
                  {formatNumber(confirmedOrders, locale)}
                </span>
                <span aria-hidden="true">{counter(confirmedOrders, false)}</span>
              </div>
            )
          }
          trend={renderTrendBadge(
            kpis?.confirmedOrdersTrendPercent ?? summary?.periodMetrics.ordersTrendPercent,
            kpis?.hasOrdersBaseline ?? (summary?.periodMetrics.previousPeriodOrdersCount ?? 0) > 0
          )}
        />
      ),
    },
    {
      id: 'average-order-value',
      content: (
        <BentoKpiTile
          testId="kpi-aov-card"
          tone="gold"
          icon={<ShoppingBag className="size-4" aria-hidden="true" />}
          title={isAr ? 'متوسط قيمة الطلب' : 'Average Order Value'}
          hintTitle={
            isAr
              ? 'مبيعات المنتجات المؤكدة ÷ عدد الطلبات المؤكدة في الفترة (بدون رسوم التوصيل). يُعرض كـ "—" عند عدم وجود طلبات مؤكدة.'
              : 'Confirmed Product Sales ÷ Confirmed Orders in the selected range (excludes delivery fees). Displays "—" when Confirmed Orders = 0.'
          }
          hintLabel={
            isAr
              ? 'متوسط قيمة الطلب: مبيعات المنتجات المؤكدة مقسومة على عدد الطلبات المؤكدة'
              : 'Average Order Value: Confirmed Product Sales divided by Confirmed Orders'
          }
          spark={confirmedOrders > 0 ? aovSpark : undefined}
          value={
            isInitialLoading ? (
              <Skeleton className="h-8 w-24" />
            ) : isHardError || confirmedOrders === 0 ? (
              dash()
            ) : (
              <div className="leading-tight text-foreground tabular-nums">{counter(aov, true)}</div>
            )
          }
          trend={renderTrendBadge(kpis?.averageOrderValueTrendPercent, kpis?.hasAovBaseline)}
        />
      ),
    },
    {
      id: 'units-sold',
      content: (
        <BentoKpiTile
          testId="kpi-units-card"
          tone="info"
          icon={<Package className="size-4" aria-hidden="true" />}
          title={isAr ? 'الوحدات المباعة' : 'Units Sold'}
          hintTitle={
            isAr
              ? 'مجموع كميات البنود في الطلبات المؤكدة والمكتملة خلال الفترة المحددة.'
              : 'Total line-item quantities across Confirmed and Completed orders in the selected range.'
          }
          hintLabel={
            isAr
              ? 'مجموع الوحدات في الطلبات المؤكدة والمكتملة'
              : 'Total units across Confirmed and Completed orders'
          }
          value={
            isInitialLoading ? (
              <Skeleton className="h-8 w-20" />
            ) : isHardError ? (
              dash()
            ) : (
              <div className="leading-tight text-foreground tabular-nums">{counter(unitsSold, false)}</div>
            )
          }
          trend={renderTrendBadge(kpis?.unitsTrendPercent, kpis?.hasUnitsBaseline)}
        />
      ),
    },
    {
      id: 'operational-summary',
      content: (
        <MerchantBentoOperationsTile
          actionItems={actionItems}
          locale={locale}
          isAr={isAr}
          onHandle={() =>
            topAction
              ? onNavigate(`${basePath}/${topAction.targetRoute}`)
              : onNavigate(`${basePath}/orders`)
          }
        />
      ),
    },
    {
      id: 'sales-performance',
      colSpan: 2,
      rowSpan: 2,
      content: (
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
      ),
    },
    {
      id: 'inventory-alerts',
      colSpan: 2,
      content: (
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
      ),
    },
    {
      id: 'recent-activity',
      colSpan: 2,
      content: <MerchantBentoActivityTile records={activityRecords} isAr={isAr} />,
    },
  ];

  return (
    <div className="rf-merchant-bento">
      <MagicBento
        items={bentoItems}
        columns={4}
        rowHeight={176}
        gap={16}
        radius={18}
        theme="dark"
        glowColor={MERCHANT_THEME_COLORS.primary}
        enableBorderGlow={true}
        enableSpotlight={true}
        spotlightRadius={240}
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
