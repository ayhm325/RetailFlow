import { lazy, Suspense, useEffect, useState } from 'react';
import { useReducedMotion } from 'motion/react';
import {
  ArrowRight,
  Banknote,
  Package,
  RefreshCw,
  ShoppingCart,
  TrendingDown,
  TrendingUp,
  Trophy,
} from 'lucide-react';
import {
  OrderStatus,
  StoreType,
  type OrderDto,
  type PublicStoreIdentityDto,
} from '@/api/contracts';
import { merchantApi } from '@/api/endpoints';
import { OptionalVisualEffectBoundary } from '@/components/shared/OptionalVisualEffectBoundary';
import { Badge } from '@/components/ui/badge';
import { Button } from '@/components/ui/button';
import {
  Card,
  CardContent,
  CardDescription,
  CardHeader,
  CardTitle,
} from '@/components/ui/card';
import { Skeleton } from '@/components/ui/skeleton';
import {
  Table,
  TableBody,
  TableCell,
  TableHead,
  TableHeader,
  TableRow,
} from '@/components/ui/table';
import { useAppPreferences } from '@/lib/app-preferences';
import { useDeferredVisualEffects } from '@/lib/use-deferred-visual-effects';
import { formatDateTime, formatMoneyAmount, formatNumber } from '@/lib/format';
import { useMerchantOverviewData } from '../../hooks/useMerchantOverviewData';
import { getFulfillmentModeLabel } from '../merchant-labels';
import { MerchantOrderDetailDialog } from '../orders/MerchantOrderDetailDialog';
import { MerchantActionCenterCard } from './MerchantActionCenterCard';
import { MerchantOrderPipelineCard } from './MerchantOrderPipelineCard';
import { MerchantOverviewBento } from './MerchantOverviewBento';
import { type SalesChartMetric } from './MerchantSalesAreaChart';
import { MerchantEmptyState } from '../shared/MerchantEmptyState';
import { MERCHANT_THEME_COLORS } from '../shared/merchant-theme-colors';
import { MerchantStatusBadge } from '../shared/MerchantStatusBadge';
import { SectionErrorState } from '../MerchantFeedbackBanners';

const Silk = lazy(() => import('@/components/effects/Silk'));

export function MerchantOverviewSection({
  slug,
  store,
  onNavigate,
  onSummaryCountsChange,
}: {
  slug: string;
  store?: PublicStoreIdentityDto | null;
  onNavigate: (to: string) => void;
  onSummaryCountsChange?: (counts: {
    pendingOrdersCount: number;
    outOfStockCount: number;
  }) => void;
}) {
  const { isAr, locale } = useAppPreferences();
  const visualEffectsReady = useDeferredVisualEffects();
  const {
    preset,
    setPreset,
    customFromDate,
    customToDate,
    setCustomRange,
    compareMode,
    setCompareMode,
    topProductsSort,
    setTopProductsSort,
    summarySlice,
    productsSlice,
    ordersSlice,
    refreshAll,
    retrySummary,
  } = useMerchantOverviewData(slug);

  const [chartMetric, setChartMetric] = useState<SalesChartMetric>('sales');
  const [detailsOrder, setDetailsOrder] = useState<OrderDto | null>(null);
  const [detailsLoading, setDetailsLoading] = useState(false);
  const prefersReducedMotion = useReducedMotion();

  const base = `/s/${encodeURIComponent(slug)}/merchant`;
  const rawSummary = summarySlice.data;
  const summary =
    rawSummary && rawSummary.operational && rawSummary.inventory && rawSummary.periodMetrics
      ? rawSummary
      : null;
  const currencyCode = summary?.currencyCode ?? store?.currencyCode ?? 'JOD';
  const recentOrders = summary?.recentOrders ?? ordersSlice.data?.items ?? [];

  useEffect(() => {
    if (!summary || !onSummaryCountsChange) return;
    onSummaryCountsChange({
      pendingOrdersCount:
        (summary.operational.pendingCount ?? 0) +
        (summary.operational.deliveredAwaitingCodCount ?? 0) +
        (summary.operational.failedDeliveryCount ?? 0),
      outOfStockCount:
        summary.inventory.publishedOutOfStockCount ??
        summary.inventory.outOfStockCount ??
        0,
    });
  }, [summary, onSummaryCountsChange]);

  const handleOpenOrderDetails = async (order: OrderDto) => {
    setDetailsOrder(order);
    setDetailsLoading(true);
    try {
      const fresh = await merchantApi.getOrderById(slug, order.id);
      setDetailsOrder(fresh);
    } catch {
      // Keep summary order snapshot visible if detail refresh fails
    } finally {
      setDetailsLoading(false);
    }
  };

  const handleOpenOrderById = async (orderId: string) => {
    const existing = recentOrders.find(o => o.id === orderId) ?? null;
    if (existing) {
      setDetailsOrder(existing);
    }
    setDetailsLoading(true);
    try {
      const fresh = await merchantApi.getOrderById(slug, orderId);
      setDetailsOrder(fresh);
    } catch {
      if (!existing) {
        onNavigate(`${base}/orders`);
      }
    } finally {
      setDetailsLoading(false);
    }
  };

  const renderTrendBadge = (
    trendPercent: number | null | undefined,
    hasBaseline: boolean | undefined
  ) => {
    if (compareMode === 'none') {
      return (
        <span className="inline-flex items-center rounded-full bg-secondary px-2 py-0.5 text-[11px] font-medium text-muted-foreground">
          {isAr ? 'بدون مقارنة' : 'No comparison'}
        </span>
      );
    }
    if (!hasBaseline || trendPercent === null || trendPercent === undefined) {
      return (
        <span className="inline-flex items-center rounded-full bg-secondary px-2 py-0.5 text-[11px] font-medium text-muted-foreground">
          {isAr ? 'لا يوجد أساس سابق' : 'No prior baseline'}
        </span>
      );
    }
    const positive = trendPercent >= 0;
    return (
      <span
        className={`inline-flex items-center gap-1 rounded-full px-2 py-0.5 text-[11px] font-bold ${
          positive
            ? 'bg-[var(--ok-bg)] text-[var(--ok-ink)]'
            : 'bg-[var(--err-bg)] text-[var(--err-ink)]'
        }`}
      >
        {positive ? (
          <TrendingUp className="size-3" aria-hidden="true" />
        ) : (
          <TrendingDown className="size-3" aria-hidden="true" />
        )}
        <bdi dir="ltr">
          {positive ? '+' : ''}
          {trendPercent}%
        </bdi>
      </span>
    );
  };

  return (
    <div className="space-y-4">
      {/* 1. Compact Overview Hero Header */}
      <section data-slot="merchant-page-header" className="rf-merchant-hero p-3.5 sm:px-5 sm:py-3.5">
        <div aria-hidden="true" className="pointer-events-none absolute inset-0 z-0">
          {visualEffectsReady ? (
            <OptionalVisualEffectBoundary>
              <Suspense fallback={null}>
                <Silk
                  color={MERCHANT_THEME_COLORS.primarySoft}
                  sheenColor={MERCHANT_THEME_COLORS.primary}
                  speed={prefersReducedMotion ? 0 : 2.4}
                  scale={1.2}
                  rotation={0.12}
                  sheen={0.32}
                  depth={0.5}
                  glow={0.18}
                  noiseIntensity={0.9}
                  mouseInteraction={!prefersReducedMotion}
                  clickRipple={!prefersReducedMotion}
                  intro={false}
                  ripple={1}
                  wave={1}
                  variation={1}
                  interactionStrength={0.8}
                  fade={0}
                  lightMode={false}
                />
              </Suspense>
            </OptionalVisualEffectBoundary>
          ) : null}
          <div className="absolute inset-0 bg-gradient-to-r from-[var(--merchant-background)]/70 via-[var(--merchant-background)]/55 to-[var(--merchant-background)]/75" />
        </div>
        <div className="relative z-10 flex flex-col gap-2.5 sm:flex-row sm:items-center sm:justify-between">
          <div className="space-y-1">
            <div className="flex flex-wrap items-center gap-2">
              <span className="inline-flex items-center gap-1.5 rounded-full border border-[var(--merchant-primary-active)] bg-[var(--merchant-primary-soft)] px-2.5 py-0.5 text-[11px] font-semibold text-[var(--merchant-primary-hover)]">
                <TrendingUp className="size-3" aria-hidden="true" />
                {isAr ? 'مركز قيادة التاجر' : 'Merchant Command Center'}
              </span>
              {store && (
                <>
                  <Badge variant="outline" className="border-border bg-secondary text-foreground">
                    {store.storeType === StoreType.Physical
                      ? isAr
                        ? 'متجر فعلي وإلكتروني'
                        : 'Physical & Online'
                      : isAr
                        ? 'متجر إلكتروني فقط'
                        : 'Online-Only'}
                  </Badge>
                  <Badge variant={store.deliveryEnabled ? 'success' : 'neutral'}>
                    {store.deliveryEnabled
                      ? isAr ? 'التوصيل مفعّل' : 'Delivery On'
                      : isAr ? 'التوصيل معطّل' : 'Delivery Off'}
                  </Badge>
                  <Badge variant={store.pickupEnabled ? 'success' : 'neutral'}>
                    {store.pickupEnabled
                      ? isAr ? 'الاستلام مفعّل' : 'Pickup On'
                      : isAr ? 'الاستلام معطّل' : 'Pickup Off'}
                  </Badge>
                </>
              )}
            </div>

            <h1 className="text-[1.5rem] font-extrabold leading-tight tracking-tight text-foreground sm:text-[1.65rem]">
              {isAr ? `مرحباً، ${store?.storeName ?? slug}` : `Welcome, ${store?.storeName ?? slug}`}
            </h1>
          </div>

          <div className="flex flex-wrap items-center gap-2.5 sm:justify-end">
            {summary?.generatedAtUtc && (
              <span className="text-xs text-muted-foreground">
                {isAr ? 'آخر تحديث:' : 'Last updated:'}{' '}
                {formatDateTime(new Date(summary.generatedAtUtc), locale, {
                  dateStyle: 'short',
                  timeStyle: 'short',
                })}
              </span>
            )}
            <Button size="sm" variant="outline" onClick={refreshAll}>
              <RefreshCw className="size-3.5" aria-hidden="true" />
              <span>{isAr ? 'تحديث' : 'Refresh'}</span>
            </Button>
          </div>
        </div>
      </section>

      {summarySlice.error && !summary && (
        <SectionErrorState
          error={summarySlice.error}
          slug={slug}
          onRetry={retrySummary}
          onNavigate={onNavigate}
        />
      )}

      {/* 2. Magic Bento Asymmetric Overview Grid (Sales Snapshot + Period Controls, KPIs, Performance Chart, Inventory, Recent Activity) */}
      <MerchantOverviewBento
        summary={summary}
        recentOrders={recentOrders}
        loading={summarySlice.loading && !summary}
        error={summarySlice.error}
        currencyCode={currencyCode}
        locale={locale}
        isAr={isAr}
        basePath={base}
        preset={preset}
        onPresetChange={setPreset}
        customFromDate={customFromDate}
        customToDate={customToDate}
        onCustomRangeApply={setCustomRange}
        compareMode={compareMode}
        onCompareModeChange={setCompareMode}
        chartMetric={chartMetric}
        onChartMetricChange={setChartMetric}
        onRetrySummary={retrySummary}
        onNavigate={onNavigate}
        onOpenOrder={order => void handleOpenOrderDetails(order)}
        renderTrendBadge={renderTrendBadge}
      />

      {/* 3. Order Pipeline (7 cols) + Stacked Action Center & COD Snapshot (5 cols) */}
      <div className="grid grid-cols-1 gap-4 lg:grid-cols-12 lg:items-stretch">
        <div className="lg:col-span-7">
          {summary?.orderPipeline ? (
            <MerchantOrderPipelineCard
              pipeline={summary.orderPipeline}
              basePath={base}
              locale={locale}
              isAr={isAr}
              onNavigate={onNavigate}
            />
          ) : (
            <Card>
              <CardHeader>
                <CardTitle className="text-[15px] font-semibold">{isAr ? 'مسار الطلبات' : 'Order Pipeline'}</CardTitle>
              </CardHeader>
              <CardContent>
                <Skeleton className="h-48 w-full" />
              </CardContent>
            </Card>
          )}
        </div>

        <div className="flex h-full flex-col gap-4 lg:col-span-5">
          <MerchantActionCenterCard
            items={summary?.actionCenter ?? []}
            basePath={base}
            currencyCode={currencyCode}
            locale={locale}
            isAr={isAr}
            loading={summarySlice.loading && !summary}
            onNavigate={onNavigate}
            onOpenOrderById={id => void handleOpenOrderById(id)}
          />

          {summary?.codSnapshot && (() => {
            const collected = summary.codSnapshot.collectedTotal;
            const awaiting = summary.codSnapshot.awaitingCodOrderTotal;
            const exposure = summary.codSnapshot.confirmedUnpaidCodExposure;
            const totalCodVolume = Math.max(0.001, collected + exposure);
            const collectedPct = Math.min(100, Math.round((collected / totalCodVolume) * 100));

            return (
              <Card data-testid="cod-snapshot-card" className="flex-1 justify-between">
                <CardHeader className="pb-2">
                  <div className="flex items-center justify-between gap-2">
                    <CardTitle className="flex items-center gap-2 text-[15px] font-semibold">
                      <Banknote className="size-4 text-[var(--merchant-accent-gold)]" aria-hidden="true" />
                      <span>{isAr ? 'لقطة الدفع عند الاستلام (COD) — تشغيلي' : 'COD Operational Snapshot'}</span>
                    </CardTitle>
                    <span className="rounded-full border border-[var(--merchant-primary)]/35 bg-[var(--merchant-primary-soft)] px-2 py-0.5 text-[11px] font-semibold text-[var(--merchant-primary)] tabular-nums">
                      {formatNumber(collectedPct, locale)}% {isAr ? 'محصّل' : 'Collected'}
                    </span>
                  </div>
                  <CardDescription className="text-[12px]">
                    {isAr
                      ? 'تتبع تشغيلي للذمم والتحصيل عند التسليم (منفصل عن مبيعات المنتجات).'
                      : 'Operational cash-on-delivery tracking (separate from Product Sales).'}
                  </CardDescription>
                </CardHeader>
                <CardContent className="space-y-3">
                  {/* Visual Collection Ratio Bar */}
                  <div className="h-2 w-full overflow-hidden rounded-full bg-[var(--merchant-background)] p-0.5" aria-hidden="true">
                    <div
                      className="h-full rounded-full bg-gradient-to-r from-[var(--merchant-primary-active)] to-[var(--merchant-primary-hover)] transition-[width] duration-500"
                      style={{ width: `${collectedPct}%` }}
                    />
                  </div>

                  <div className="flex items-center justify-between gap-2 rounded-xl border border-border bg-[var(--merchant-background)]/75 px-3.5 py-2.5">
                    <span className="text-[12px] text-muted-foreground">
                      {isAr
                        ? `COD محصّل خلال الفترة (${formatNumber(summary.codSnapshot.periodCollectedOrderCount ?? 0, locale)} طلب)`
                        : `COD Collected in Period (${formatNumber(summary.codSnapshot.periodCollectedOrderCount ?? 0, locale)})`}
                    </span>
                    <span
                      data-testid="cod-period-collected"
                      className="text-sm font-bold text-[var(--merchant-success)] tabular-nums"
                    >
                      <bdi dir="ltr">
                        {formatMoneyAmount(summary.codSnapshot.periodCollectedTotal ?? 0, locale, currencyCode)} {currencyCode}
                      </bdi>
                    </span>
                  </div>

                  <div className="flex items-center justify-between gap-2 rounded-xl border border-border bg-[var(--merchant-background)]/75 px-3.5 py-2.5">
                    <span className="text-[12px] text-muted-foreground">
                      {isAr ? 'ذمم COD للطلبات المؤكدة غير المحصلة' : 'Confirmed Unpaid COD Exposure'}
                    </span>
                    <span className="text-sm font-bold text-[var(--merchant-accent-gold)] tabular-nums">
                      <bdi dir="ltr">{formatMoneyAmount(exposure, locale, currencyCode)} {currencyCode}</bdi>
                    </span>
                  </div>
                  <div className="grid grid-cols-1 gap-2.5 sm:grid-cols-2">
                    <div className="rounded-xl border border-[var(--merchant-warning)]/30 bg-[var(--merchant-warning-soft)]/40 p-3">
                      <p className="text-[11px] text-muted-foreground">
                        {isAr
                          ? `بانتظار التحصيل (${formatNumber(summary.codSnapshot.awaitingCodOrderCount, locale)})`
                          : `Awaiting COD (${formatNumber(summary.codSnapshot.awaitingCodOrderCount, locale)})`}
                      </p>
                      <p className="mt-1 text-sm font-bold text-[var(--merchant-warning)] tabular-nums">
                        <bdi dir="ltr">{formatMoneyAmount(awaiting, locale, currencyCode)} {currencyCode}</bdi>
                      </p>
                    </div>
                    <div className="rounded-xl border border-[var(--merchant-primary)]/30 bg-[var(--merchant-primary-soft)]/50 p-3">
                      <p className="text-[11px] text-muted-foreground">
                        {isAr
                          ? `COD محصّل (${formatNumber(summary.codSnapshot.collectedOrderCount, locale)} طلب)`
                          : `COD Collected (${formatNumber(summary.codSnapshot.collectedOrderCount, locale)})`}
                      </p>
                      <p className="mt-1 text-sm font-bold text-[var(--merchant-success)] tabular-nums">
                        <bdi dir="ltr">{formatMoneyAmount(collected, locale, currencyCode)} {currencyCode}</bdi>
                      </p>
                    </div>
                  </div>
                </CardContent>
              </Card>
            );
          })()}
        </div>
      </div>

      {/* 6. Recent Orders & Top Performing Products */}
      <div className="grid grid-cols-1 gap-4 lg:grid-cols-12">
        <Card className="lg:col-span-12" data-testid="recent-orders-card">
          <CardHeader className="pb-3">
            <CardTitle className="flex items-center gap-2 text-lg">
              <ShoppingCart className="size-4 text-primary" aria-hidden="true" />
              <span>{isAr ? 'أحدث الطلبات' : 'Recent Orders'}</span>
            </CardTitle>
            <CardDescription className="text-xs">
              {isAr
                ? 'اضغط على أي طلب لفتح تفاصيله وإجراءاته مباشرة. يشمل الإجمالي رسوم التوصيل.'
                : 'Click any order to open its details directly. Order Total includes delivery fees.'}
            </CardDescription>
          </CardHeader>
          <CardContent className="space-y-3">
            {ordersSlice.loading && recentOrders.length === 0 ? (
              <Skeleton className="h-44 w-full" />
            ) : recentOrders.length === 0 ? (
              <MerchantEmptyState
                icon={ShoppingCart}
                title={isAr ? 'لا توجد طلبات حتى الآن.' : 'No orders placed yet.'}
                description={
                  isAr
                    ? 'ستظهر أحدث طلبات العملاء هنا بمجرد إتمام أول طلب.'
                    : 'Recent customer orders will appear here once placed.'
                }
              />
            ) : (
              <Table>
                <TableHeader>
                  <TableRow>
                    <TableHead>{isAr ? 'رقم الطلب' : 'Order #'}</TableHead>
                    <TableHead>{isAr ? 'التاريخ والعميل' : 'Created & Customer'}</TableHead>
                    <TableHead>{isAr ? 'التسليم' : 'Mode'}</TableHead>
                    <TableHead>{isAr ? 'الإجمالي' : 'Total'}</TableHead>
                    <TableHead>{isAr ? 'الحالات' : 'Statuses'}</TableHead>
                  </TableRow>
                </TableHeader>
                <TableBody>
                  {recentOrders.slice(0, 5).map(order => (
                    <TableRow key={order.id}>
                      <TableCell className="font-mono text-xs font-semibold text-foreground">
                        <button
                          type="button"
                          onClick={() => void handleOpenOrderDetails(order)}
                          className="text-start text-[var(--merchant-primary-hover)] underline-offset-2 hover:underline focus-visible:outline-2 focus-visible:outline-ring"
                        >
                          <bdi dir="ltr">{order.orderNumber}</bdi>
                        </button>
                      </TableCell>
                      <TableCell className="text-xs text-muted-foreground">
                        <div>
                          {formatDateTime(new Date(order.createdAtUtc), locale, {
                            dateStyle: 'short',
                            timeStyle: 'short',
                          })}
                        </div>
                        <div className="font-mono text-[11px]">
                          {isAr ? 'عميل' : 'Customer'} #{order.customerId.slice(0, 8)}
                        </div>
                      </TableCell>
                      <TableCell className="text-xs text-muted-foreground">
                        {getFulfillmentModeLabel(order.fulfillmentMode, isAr)}
                      </TableCell>
                      <TableCell className="font-mono text-xs font-semibold text-foreground">
                        <bdi dir="ltr">
                          {formatMoneyAmount(order.total, locale, order.currencyCode)} {order.currencyCode}
                        </bdi>
                      </TableCell>
                      <TableCell>
                        <div className="flex flex-wrap items-center gap-1">
                          <MerchantStatusBadge
                            domain="order"
                            state={order.orderStatus ?? OrderStatus.Pending}
                            isAr={isAr}
                          />
                          <MerchantStatusBadge
                            domain="fulfillment"
                            state={order.fulfillmentStatus}
                            isAr={isAr}
                          />
                          <MerchantStatusBadge
                            domain="payment"
                            state={order.paymentStatus}
                            isAr={isAr}
                          />
                        </div>
                      </TableCell>
                    </TableRow>
                  ))}
                </TableBody>
              </Table>
            )}
            <Button
              size="sm"
              variant="ghost"
              className="w-full justify-between text-xs text-[var(--merchant-primary-hover)] hover:bg-[var(--merchant-primary-soft)] hover:text-[var(--merchant-primary-hover)]"
              onClick={() => onNavigate(`${base}/orders`)}
            >
              <span>{isAr ? 'عرض جميع الطلبات' : 'View all orders'}</span>
              <ArrowRight className="size-3.5 rtl:rotate-180" aria-hidden="true" />
            </Button>
          </CardContent>
        </Card>

        <Card className="lg:col-span-12" data-testid="top-products-card">
          <CardHeader className="pb-3">
            <div className="flex flex-wrap items-center justify-between gap-2">
              <CardTitle className="flex items-center gap-2 text-lg">
                <Trophy className="size-4 text-[var(--merchant-accent-gold)]" aria-hidden="true" />
                <span>{isAr ? 'المنتجات الأفضل أداءً' : 'Top Performing Products'}</span>
              </CardTitle>
              <div
                role="group"
                aria-label={isAr ? 'ترتيب المنتجات' : 'Rank products by'}
                className="inline-flex rounded-[var(--radius-control)] border border-border bg-background p-0.5 text-[11px]"
              >
                <button
                  type="button"
                  onClick={() => setTopProductsSort('units')}
                  aria-pressed={topProductsSort === 'units'}
                  className={`rounded px-2 py-1 font-semibold ${
                    topProductsSort === 'units' ? 'bg-primary text-primary-foreground' : 'text-muted-foreground'
                  }`}
                >
                  {isAr ? 'حسب الوحدات' : 'By Units'}
                </button>
                <button
                  type="button"
                  onClick={() => setTopProductsSort('value')}
                  aria-pressed={topProductsSort === 'value'}
                  className={`rounded px-2 py-1 font-semibold ${
                    topProductsSort === 'value' ? 'bg-primary text-primary-foreground' : 'text-muted-foreground'
                  }`}
                >
                  {isAr ? 'حسب القيمة' : 'By Value'}
                </button>
              </div>
            </div>
            <CardDescription className="text-xs">
              {topProductsSort === 'units'
                ? (isAr
                    ? 'مرتبة حسب الوحدات المباعة ضمن الطلبات المؤكدة والمكتملة خلال الفترة المحددة.'
                    : 'Ranked by units sold within Confirmed & Completed orders for the selected date range.')
                : (isAr
                    ? 'مرتبة حسب قيمة المبيعات ضمن الطلبات المؤكدة والمكتملة خلال الفترة المحددة.'
                    : 'Ranked by product revenue within Confirmed & Completed orders for the selected date range.')}
            </CardDescription>
          </CardHeader>
          <CardContent className="space-y-3">
            {summarySlice.loading && !summary && productsSlice.loading ? (
              <Skeleton className="h-40 w-full" />
            ) : (summary?.topProducts.length ?? 0) > 0 ? (
              <ul className="space-y-2 text-sm">
                {(() => {
                  const maxProdVal = Math.max(
                    1,
                    ...summary!.topProducts.map(p => (topProductsSort === 'units' ? p.unitsSold : p.revenue))
                  );
                  return summary!.topProducts.map((item, idx) => {
                    const sharePct = Math.max(
                      8,
                      Math.round(((topProductsSort === 'units' ? item.unitsSold : item.revenue) / maxProdVal) * 100)
                    );
                    return (
                      <li
                        key={`${item.productId}-${item.sku ?? ''}`}
                        className="relative overflow-hidden rounded-xl border border-border/75 bg-[var(--merchant-background)]/65 px-3 py-2.5 transition-[border-color,background-color] hover:border-[var(--merchant-primary)]/45 hover:bg-[var(--merchant-surface-elevated)]/70"
                      >
                        <div className="flex items-center justify-between gap-3">
                          <div className="flex min-w-0 items-center gap-2.5">
                            <span
                              className={`inline-flex size-6 shrink-0 items-center justify-center rounded-full font-mono text-[11px] font-bold ${
                                idx === 0
                                  ? 'bg-[var(--merchant-accent-gold)]/20 text-[var(--merchant-accent-gold)]'
                                  : 'bg-[var(--merchant-surface)] text-muted-foreground'
                              }`}
                            >
                              #{idx + 1}
                            </span>
                            {item.primaryImageUrl ? (
                              <img
                                src={item.primaryImageUrl}
                                alt={item.productName}
                                className="size-9 shrink-0 rounded-lg border border-border object-cover"
                              />
                            ) : (
                              <span className="inline-flex size-9 shrink-0 items-center justify-center rounded-lg border border-border bg-well text-muted-foreground">
                                <Package className="size-4" aria-hidden="true" />
                              </span>
                            )}
                            <div className="min-w-0">
                              <div className="flex flex-wrap items-center gap-1.5">
                                <button
                                  type="button"
                                  onClick={() =>
                                    onNavigate(
                                      `${base}/products?q=${encodeURIComponent(item.sku || item.productName)}`
                                    )
                                  }
                                  className="truncate text-start text-[13px] font-semibold text-foreground underline-offset-2 hover:text-[var(--merchant-primary-hover)] hover:underline focus-visible:outline-2 focus-visible:outline-ring"
                                >
                                  <bdi dir="auto">{item.productName}</bdi>
                                </button>
                                {item.isArchived && (
                                  <Badge variant="neutral">{isAr ? 'مؤرشف' : 'Archived'}</Badge>
                                )}
                              </div>
                              <p className="text-[11px] text-muted-foreground">
                                {item.sku ? <><bdi dir="ltr" className="font-mono">{item.sku}</bdi> • </> : null}
                                {formatNumber(item.unitsSold, locale)} {isAr ? 'وحدة مؤكدة' : 'units'}
                                {' • '}
                                {isAr ? 'المتاح:' : 'Avail:'} {formatNumber(item.availableStock ?? 0, locale)}
                              </p>
                            </div>
                          </div>
                          <span className="shrink-0 font-mono text-xs font-semibold text-[var(--merchant-success)]">
                            <bdi dir="ltr">{formatMoneyAmount(item.revenue, locale, currencyCode)} {currencyCode}</bdi>
                          </span>
                        </div>
                        <div className="mt-2 h-1 w-full overflow-hidden rounded-full bg-[var(--merchant-surface)]" aria-hidden="true">
                          <div
                            className="h-full rounded-full bg-gradient-to-r from-[var(--merchant-primary-active)] to-[var(--merchant-info)]"
                            style={{ width: `${sharePct}%` }}
                          />
                        </div>
                      </li>
                    );
                  });
                })()}
              </ul>
            ) : (
              <MerchantEmptyState
                icon={Package}
                title={isAr ? 'لا توجد مبيعات مؤكدة في هذه الفترة.' : 'No confirmed product orders in this period.'}
                description={
                  isAr
                    ? 'ستظهر المنتجات الأعلى أداءً عند تأكيد الطلبات ضمن النطاق الزمني.'
                    : 'Top performing products will appear once orders are confirmed in this range.'
                }
              />
            )}
            <Button
              size="sm"
              variant="ghost"
              className="w-full justify-between text-xs text-[var(--merchant-primary-hover)] hover:bg-[var(--merchant-primary-soft)] hover:text-[var(--merchant-primary-hover)]"
              onClick={() => onNavigate(`${base}/products`)}
            >
              <span>{isAr ? 'عرض جميع المنتجات' : 'View all products'}</span>
              <ArrowRight className="size-3.5 rtl:rotate-180" aria-hidden="true" />
            </Button>
          </CardContent>
        </Card>
      </div>

      {/* Reused Order Details Dialog (Direct Detail Access) */}
      <MerchantOrderDetailDialog
        slug={slug}
        isAr={isAr}
        locale={locale}
        detailsOrder={detailsOrder}
        detailsLoading={detailsLoading}
        onClose={() => setDetailsOrder(null)}
        onOrderUpdated={updated => {
          setDetailsOrder(updated);
          refreshAll();
        }}
        onRefreshOrder={orderId => {
          void merchantApi
            .getOrderById(slug, orderId)
            .then(fresh => {
              setDetailsOrder(fresh);
              refreshAll();
            })
            .catch(() => {});
        }}
      />
    </div>
  );
}
