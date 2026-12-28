import { useEffect, useState } from 'react';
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
import { formatDateTime, formatMoneyAmount, formatNumber } from '@/lib/format';
import { useMerchantOverviewData } from '../../hooks/useMerchantOverviewData';
import { getFulfillmentModeLabel } from '../merchant-labels';
import { MerchantOrderDetailDialog } from '../orders/MerchantOrderDetailDialog';
import { MerchantOrderPipelineCard } from './MerchantOrderPipelineCard';
import { MerchantOverviewBento } from './MerchantOverviewBento';
import { type SalesChartMetric } from './MerchantSalesAreaChart';
import { MerchantEmptyState } from '../shared/MerchantEmptyState';
import { MerchantStatusBadge } from '../shared/MerchantStatusBadge';
import { SectionErrorState } from '../MerchantFeedbackBanners';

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
      {/* 1. Stage 01 — Calm Executive Page Header (Polaris Hierarchy: Title -> Inline Meta -> Actions) */}
      <section data-slot="merchant-page-header" className="border-b border-border/80 pb-3.5">
        <div className="flex flex-col gap-3 sm:flex-row sm:items-center sm:justify-between">
          <div className="min-w-0 space-y-1">
            <h1 className="truncate text-[1.35rem] font-bold leading-tight tracking-tight text-foreground sm:text-[1.6rem]">
              {isAr ? `مرحباً، ${store?.storeName ?? slug}` : `Welcome, ${store?.storeName ?? slug}`}
            </h1>
            <div className="flex flex-wrap items-center gap-x-2.5 gap-y-1 text-[12px] text-[var(--merchant-text-secondary)]">
              <span className="inline-flex items-center gap-1 font-medium text-[var(--merchant-accent-gold)]">
                <TrendingUp className="size-3.5 shrink-0" aria-hidden="true" />
                {isAr ? 'مركز قيادة التاجر' : 'Merchant Command Center'}
              </span>
              {store && (
                <>
                  <span aria-hidden="true" className="text-[var(--merchant-border-strong)]">·</span>
                  <span>
                    {store.storeType === StoreType.Physical
                      ? isAr
                        ? 'متجر فعلي وإلكتروني'
                        : 'Physical & Online'
                      : isAr
                        ? 'متجر إلكتروني فقط'
                        : 'Online-Only'}
                  </span>
                  <span aria-hidden="true" className="text-[var(--merchant-border-strong)]">·</span>
                  <span className="inline-flex items-center gap-1.5">
                    <span
                      aria-hidden="true"
                      className={`size-1.5 rounded-full ${store.deliveryEnabled ? 'bg-[var(--merchant-success)]' : 'bg-[var(--merchant-text-muted)]/60'}`}
                    />
                    <span className={store.deliveryEnabled ? 'font-medium text-[var(--merchant-success)]' : 'text-muted-foreground'}>
                      {store.deliveryEnabled
                        ? isAr ? 'التوصيل مفعّل' : 'Delivery On'
                        : isAr ? 'التوصيل معطّل' : 'Delivery Off'}
                    </span>
                  </span>
                  <span aria-hidden="true" className="text-[var(--merchant-border-strong)]">·</span>
                  <span className="inline-flex items-center gap-1.5">
                    <span
                      aria-hidden="true"
                      className={`size-1.5 rounded-full ${store.pickupEnabled ? 'bg-[var(--merchant-success)]' : 'bg-[var(--merchant-text-muted)]/60'}`}
                    />
                    <span className={store.pickupEnabled ? 'font-medium text-[var(--merchant-success)]' : 'text-muted-foreground'}>
                      {store.pickupEnabled
                        ? isAr ? 'الاستلام مفعّل' : 'Pickup On'
                        : isAr ? 'الاستلام معطّل' : 'Pickup Off'}
                    </span>
                  </span>
                </>
              )}
            </div>
          </div>

          <div className="flex shrink-0 flex-wrap items-center gap-2 sm:justify-end">
            <Button
              size="sm"
              className="min-h-11 sm:min-h-[2.375rem]"
              onClick={() => onNavigate(`${base}/products`)}
            >
              <Package className="size-3.5" aria-hidden="true" />
              <span>{isAr ? 'المنتجات' : 'Products'}</span>
            </Button>
            <Button
              size="sm"
              variant="outline"
              className="min-h-11 sm:min-h-[2.375rem]"
              onClick={() => onNavigate(`${base}/orders`)}
            >
              <ShoppingCart className="size-3.5" aria-hidden="true" />
              <span>{isAr ? 'الطلبات' : 'Orders'}</span>
            </Button>
            <Button
              size="sm"
              variant="outline"
              className="min-h-11 min-w-11 px-0 sm:min-h-[2.375rem] sm:min-w-0 sm:px-3"
              aria-label={isAr ? 'تحديث' : 'Refresh'}
              onClick={refreshAll}
            >
              <RefreshCw className="size-3.5" aria-hidden="true" />
              <span className="hidden sm:inline">{isAr ? 'تحديث' : 'Refresh'}</span>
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

      {/* 2. Top Row — Period Bar + 4 Sleek KPI Cards (Huephoria / PDF Page 1 Layout) */}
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
        onOpenOrderById={id => void handleOpenOrderById(id)}
        renderTrendBadge={renderTrendBadge}
      />

      {/* Row 3 — Balanced Height 7/5 Operational Row (Zero Empty Void) */}
      <div className="grid grid-cols-1 gap-5 lg:grid-cols-12 lg:items-stretch">
        <div className="min-w-0 lg:col-span-7">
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
                <CardTitle asChild className="text-[15px] font-semibold">
                  <h2>{isAr ? 'مسار الطلبات' : 'Order Pipeline'}</h2>
                </CardTitle>
              </CardHeader>
              <CardContent>
                <Skeleton className="h-48 w-full" />
              </CardContent>
            </Card>
          )}
        </div>

        <div className="min-w-0 lg:col-span-5">
          {summary?.codSnapshot && (() => {
            const collected = summary.codSnapshot.collectedTotal;
            const awaiting = summary.codSnapshot.awaitingCodOrderTotal;
            const exposure = summary.codSnapshot.confirmedUnpaidCodExposure;
            const totalCodVolume = Math.max(0.001, collected + exposure);
            const collectedPct = Math.min(100, Math.round((collected / totalCodVolume) * 100));

            return (
              <Card data-testid="cod-snapshot-card" className="rf-card-default flex h-full flex-col overflow-hidden py-0">
                <CardHeader className="border-b border-border bg-[var(--merchant-card-soft)]/55 px-5 py-4">
                  <div className="flex items-center justify-between gap-2">
                    <CardTitle asChild className="flex items-center gap-2 text-[15px] font-semibold">
                      <h2>
                        <Banknote className="size-4 text-[var(--merchant-accent-gold)]" aria-hidden="true" />
                        <span>{isAr ? 'لقطة الدفع عند الاستلام (COD) — تشغيلي' : 'COD Operational Snapshot'}</span>
                      </h2>
                    </CardTitle>
                    <span className="shrink-0 rounded-full border border-[var(--merchant-success-border)] bg-[var(--merchant-success-soft)] px-2.5 py-0.5 text-[11px] font-semibold text-[var(--merchant-success)] tabular-nums">
                      {formatNumber(collectedPct, locale)}% {isAr ? 'محصّل' : 'Collected'}
                    </span>
                  </div>
                  <CardDescription className="text-[12px]">
                    {isAr
                      ? 'تتبع تشغيلي للذمم والتحصيل عند التسليم (منفصل عن مبيعات المنتجات).'
                      : 'Operational cash-on-delivery tracking (separate from Product Sales).'}
                  </CardDescription>
                </CardHeader>
                <CardContent className="flex flex-1 flex-col divide-y divide-border p-0">
                  {/* Group 1: Primary Period Collection + Collection Ratio Meter */}
                  <div className="space-y-2.5 px-5 py-4">
                    <div className="flex flex-wrap items-baseline justify-between gap-2">
                      <div>
                        <p className="text-[11px] font-semibold uppercase tracking-wide text-muted-foreground">
                          {isAr ? 'خلال الفترة المحددة' : 'Selected Period'}
                        </p>
                        <span className="text-[12px] font-medium text-foreground">
                          {isAr
                            ? `COD محصّل (${formatNumber(summary.codSnapshot.periodCollectedOrderCount ?? 0, locale)} طلب)`
                            : `COD Collected (${formatNumber(summary.codSnapshot.periodCollectedOrderCount ?? 0, locale)})`}
                        </span>
                      </div>
                      <span
                        data-testid="cod-period-collected"
                        className="text-xl font-bold tracking-tight text-[var(--merchant-success)] tabular-nums"
                      >
                        <bdi dir="ltr">
                          {formatMoneyAmount(summary.codSnapshot.periodCollectedTotal ?? 0, locale, currencyCode)} {currencyCode}
                        </bdi>
                      </span>
                    </div>
                    <div
                      role="img"
                      aria-label={
                        isAr
                          ? `نسبة تحصيل COD التراكمي: ${formatNumber(collectedPct, locale)}%`
                          : `Cumulative COD collection ratio: ${formatNumber(collectedPct, locale)}%`
                      }
                      className="h-2 w-full overflow-hidden rounded-full bg-[var(--merchant-surface-active)]"
                    >
                      <div
                        className="h-full w-full origin-left rounded-full bg-[var(--merchant-accent-amber)] transition-transform duration-500 rtl:origin-right"
                        style={{ transform: `scaleX(${collectedPct / 100})` }}
                      />
                    </div>
                  </div>

                  <div className="flex items-center justify-between gap-2 px-5 py-3.5">
                    <span className="text-[12px] text-muted-foreground">
                      {isAr ? 'ذمم COD للطلبات المؤكدة غير المحصلة' : 'Confirmed Unpaid COD Exposure'}
                    </span>
                    <span className="text-sm font-bold text-[var(--merchant-accent-gold)] tabular-nums">
                      <bdi dir="ltr">{formatMoneyAmount(exposure, locale, currencyCode)} {currencyCode}</bdi>
                    </span>
                  </div>

                  {/* Group 3: Cumulative Snapshot Totals */}
                  <div className="mt-auto bg-[var(--merchant-surface-secondary)]/45">
                    <p className="border-b border-border/60 px-5 py-1.5 text-[10.5px] font-semibold text-muted-foreground">
                      {isAr ? 'اللقطة التراكمية للمتجر' : 'Cumulative Store Snapshot'}
                    </p>
                    <div className="grid grid-cols-2 divide-x divide-border rtl:divide-x-reverse">
                      <div className="px-5 py-3.5">
                        <p className="text-[11px] font-medium text-muted-foreground">
                          {isAr
                            ? `بانتظار التحصيل (${formatNumber(summary.codSnapshot.awaitingCodOrderCount, locale)})`
                            : `Awaiting COD (${formatNumber(summary.codSnapshot.awaitingCodOrderCount, locale)})`}
                        </p>
                        <p className="mt-1 text-base font-bold text-[var(--merchant-warning)] tabular-nums">
                          <bdi dir="ltr">{formatMoneyAmount(awaiting, locale, currencyCode)} {currencyCode}</bdi>
                        </p>
                      </div>
                      <div className="px-5 py-3.5">
                        <p className="text-[11px] font-medium text-muted-foreground">
                          {isAr
                            ? `COD محصّل (${formatNumber(summary.codSnapshot.collectedOrderCount, locale)} طلب)`
                            : `COD Collected (${formatNumber(summary.codSnapshot.collectedOrderCount, locale)})`}
                        </p>
                        <p className="mt-1 text-base font-bold text-[var(--merchant-success)] tabular-nums">
                          <bdi dir="ltr">{formatMoneyAmount(collected, locale, currencyCode)} {currencyCode}</bdi>
                        </p>
                      </div>
                    </div>
                  </div>
                </CardContent>
              </Card>
            );
          })()}
        </div>
      </div>

      {/* Row 4 — Matched-Height Recent Orders (7) & Top Products (5) */}
      <div className="grid grid-cols-1 gap-5 lg:grid-cols-12 lg:items-stretch">
        <Card className="rf-card-default flex h-full flex-col overflow-hidden !pb-0 lg:col-span-7" data-testid="recent-orders-card">
          <CardHeader className="pb-3">
            <CardTitle asChild className="flex items-center gap-2 text-[15px] font-semibold">
              <h2>
                <ShoppingCart className="size-4 text-[var(--merchant-primary)]" aria-hidden="true" />
                <span>{isAr ? 'أحدث الطلبات' : 'Recent Orders'}</span>
              </h2>
            </CardTitle>
            <CardDescription className="text-xs">
              {isAr
                ? 'اضغط على أي طلب لفتح تفاصيله وإجراءاته مباشرة. يشمل الإجمالي رسوم التوصيل.'
                : 'Click any order to open its details directly. Order Total includes delivery fees.'}
            </CardDescription>
          </CardHeader>
          <CardContent className="flex flex-1 flex-col space-y-0 px-0 pb-0">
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
              <>
                {/* Desktop & Tablet structured data table (md+) */}
                <div className="hidden overflow-x-auto md:block">
                  <Table>
                    <TableHeader>
                      <TableRow>
                        <TableHead className="px-4">{isAr ? 'رقم الطلب' : 'Order #'}</TableHead>
                        <TableHead className="px-3">{isAr ? 'التاريخ والعميل' : 'Created & Customer'}</TableHead>
                        <TableHead className="hidden px-3 xl:table-cell">{isAr ? 'التسليم' : 'Mode'}</TableHead>
                        <TableHead className="px-3 text-end">{isAr ? 'الإجمالي' : 'Total'}</TableHead>
                        <TableHead className="px-4">{isAr ? 'الحالات' : 'Statuses'}</TableHead>
                      </TableRow>
                    </TableHeader>
                    <TableBody>
                      {recentOrders.slice(0, 5).map(order => (
                        <TableRow key={order.id} className="transition-colors hover:bg-[var(--merchant-surface-elevated)]/70">
                          <TableCell className="px-4 py-3 text-xs font-semibold text-foreground">
                            <button
                              type="button"
                              onClick={() => void handleOpenOrderDetails(order)}
                              className="text-start text-[var(--merchant-primary-hover)] underline-offset-2 hover:underline focus-visible:outline-2 focus-visible:outline-ring"
                            >
                              <bdi dir="ltr">{order.orderNumber}</bdi>
                            </button>
                          </TableCell>
                          <TableCell className="px-3 py-3 text-xs text-muted-foreground">
                            <div>
                              {formatDateTime(new Date(order.createdAtUtc), locale, {
                                dateStyle: 'short',
                                timeStyle: 'short',
                              })}
                            </div>
                            <div className="text-[11px]">
                              {isAr ? 'عميل' : 'Customer'} #{order.customerId.slice(0, 8)}
                            </div>
                          </TableCell>
                          <TableCell className="hidden px-3 py-3 text-xs text-muted-foreground xl:table-cell">
                            {getFulfillmentModeLabel(order.fulfillmentMode, isAr)}
                          </TableCell>
                          <TableCell className="px-3 py-3 text-end text-xs font-semibold text-foreground tabular-nums">
                            <bdi dir="ltr">
                              {formatMoneyAmount(order.total, locale, order.currencyCode)} {order.currencyCode}
                            </bdi>
                          </TableCell>
                          <TableCell className="px-4 py-3">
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
                </div>

                {/* Mobile compact hairline-divided order rows (< md) */}
                <ul className="divide-y divide-border border-t border-border md:hidden" aria-label={isAr ? 'أحدث الطلبات' : 'Recent Orders'}>
                  {recentOrders.slice(0, 5).map(order => (
                    <li key={order.id} className="space-y-2 px-4 py-3 text-xs">
                      <div className="flex items-center justify-between gap-2">
                        <button
                          type="button"
                          onClick={() => void handleOpenOrderDetails(order)}
                          className="inline-flex min-h-9 items-center text-start font-semibold text-[var(--merchant-primary-hover)] underline-offset-2 hover:underline focus-visible:outline-2 focus-visible:outline-ring"
                        >
                          <bdi dir="ltr">{order.orderNumber}</bdi>
                        </button>
                        <span className="shrink-0 font-bold text-foreground tabular-nums">
                          <bdi dir="ltr">
                            {formatMoneyAmount(order.total, locale, order.currencyCode)} {order.currencyCode}
                          </bdi>
                        </span>
                      </div>
                      <div className="flex flex-wrap items-center gap-x-2 gap-y-0.5 text-[11px] text-muted-foreground">
                        <span>
                          {formatDateTime(new Date(order.createdAtUtc), locale, {
                            dateStyle: 'short',
                            timeStyle: 'short',
                          })}
                        </span>
                        <span aria-hidden="true">·</span>
                        <span>
                          {isAr ? 'عميل' : 'Customer'} #{order.customerId.slice(0, 8)}
                        </span>
                        <span aria-hidden="true">·</span>
                        <span>{getFulfillmentModeLabel(order.fulfillmentMode, isAr)}</span>
                      </div>
                      <div className="flex flex-wrap items-center gap-1.5">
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
                    </li>
                  ))}
                </ul>
              </>
            )}
            <div className="mt-auto border-t border-border bg-[var(--merchant-surface-secondary)]/35 px-4 py-2.5">
              <Button
                size="sm"
                variant="ghost"
                className="min-h-11 w-full justify-center gap-1.5 text-xs text-[var(--merchant-primary)] sm:min-h-[2.375rem]"
                onClick={() => onNavigate(`${base}/orders`)}
              >
                <span>{isAr ? 'عرض جميع الطلبات' : 'View all orders'}</span>
                <ArrowRight className="size-3.5 rtl:rotate-180" aria-hidden="true" />
              </Button>
            </div>
          </CardContent>
        </Card>

        <Card className="rf-card-default flex h-full flex-col overflow-hidden pb-0 lg:col-span-5" data-testid="top-products-card">
          <CardHeader className="pb-3">
            <div className="flex flex-wrap items-center justify-between gap-2">
              <CardTitle className="flex items-center gap-2 text-[15px] font-semibold">
                <Trophy className="size-4 text-[var(--merchant-accent-gold)]" aria-hidden="true" />
                <span>{isAr ? 'المنتجات الأفضل أداءً' : 'Top Performing Products'}</span>
              </CardTitle>
              <div
                role="group"
                aria-label={isAr ? 'ترتيب المنتجات' : 'Rank products by'}
                className="rf-bento-segment"
              >
                <button
                  type="button"
                  onClick={() => setTopProductsSort('units')}
                  aria-pressed={topProductsSort === 'units'}
                  className="rf-bento-segment__btn min-h-9 sm:min-h-0"
                >
                  {isAr ? 'حسب الوحدات' : 'By Units'}
                </button>
                <button
                  type="button"
                  onClick={() => setTopProductsSort('value')}
                  aria-pressed={topProductsSort === 'value'}
                  className="rf-bento-segment__btn min-h-9 sm:min-h-0"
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
          <CardContent className="flex flex-1 flex-col space-y-0 px-0 pb-0">
            {summarySlice.loading && !summary && productsSlice.loading ? (
              <div className="px-5 pb-4">
                <Skeleton className="h-40 w-full" />
              </div>
            ) : (summary?.topProducts.length ?? 0) > 0 ? (
              <ul className="divide-y divide-border border-t border-border text-sm">
                {(() => {
                  const maxProdVal = Math.max(
                    1,
                    ...summary!.topProducts.map(p => (topProductsSort === 'units' ? p.unitsSold : p.revenue))
                  );
                  return summary!.topProducts.map((item, idx) => {
                    const currentMetric = topProductsSort === 'units' ? item.unitsSold : item.revenue;
                    const relativeToTopRatio = Math.max(0.08, Math.min(1, currentMetric / maxProdVal));
                    return (
                      <li
                        key={`${item.productId}-${item.sku ?? ''}`}
                        className="px-5 py-3 transition-colors hover:bg-[var(--merchant-surface-elevated)]"
                      >
                        <div className="flex items-center justify-between gap-3">
                          <div className="flex min-w-0 items-center gap-3">
                            <span
                              className={`inline-flex size-6 shrink-0 items-center justify-center rounded-full text-[11px] font-semibold ${
                                idx === 0
                                  ? 'bg-[var(--merchant-warning-soft)] text-[var(--merchant-warning)]'
                                  : 'bg-[var(--merchant-surface-secondary)] text-muted-foreground'
                              }`}
                            >
                              #{idx + 1}
                            </span>
                            {item.primaryImageUrl ? (
                              <span className="inline-flex size-11 shrink-0 items-center justify-center overflow-hidden rounded-xl border border-[var(--merchant-border)] bg-white p-0.5">
                                <img
                                  src={item.primaryImageUrl}
                                  alt={item.productName}
                                  loading="lazy"
                                  decoding="async"
                                  className="max-h-full max-w-full object-contain"
                                />
                              </span>
                            ) : (
                              <span className="inline-flex size-11 shrink-0 items-center justify-center rounded-xl border border-[var(--merchant-border)] bg-well text-muted-foreground">
                                <Package className="size-4" aria-hidden="true" />
                              </span>
                            )}
                            <div className="min-w-0">
                              <div className="flex flex-wrap items-center gap-1.5">
                                <button
                                  type="button"
                                  dir="auto"
                                  onClick={() =>
                                    onNavigate(
                                      `${base}/products?q=${encodeURIComponent(item.sku || item.productName)}`
                                    )
                                  }
                                  className="line-clamp-2 text-start text-[13px] font-semibold leading-snug text-foreground underline-offset-2 hover:text-[var(--merchant-primary)] hover:underline focus-visible:outline-2 focus-visible:outline-ring"
                                >
                                  {item.productName}
                                </button>
                                {item.isArchived && (
                                  <Badge variant="neutral">{isAr ? 'مؤرشف' : 'Archived'}</Badge>
                                )}
                              </div>
                              <p className="text-[11px] text-muted-foreground">
                                {item.sku ? <><bdi dir="ltr">{item.sku}</bdi> • </> : null}
                                {formatNumber(item.unitsSold, locale)} {isAr ? 'وحدة مؤكدة' : 'units'}
                                {' • '}
                                {isAr ? 'المتاح:' : 'Avail:'} {formatNumber(item.availableStock ?? 0, locale)}
                              </p>
                            </div>
                          </div>
                          <span className="shrink-0 text-xs font-semibold text-foreground tabular-nums">
                            <bdi dir="ltr">{formatMoneyAmount(item.revenue, locale, currencyCode)} {currencyCode}</bdi>
                          </span>
                        </div>
                        <div
                          role="img"
                          aria-label={
                            isAr
                              ? `أداء نسبي مقارنة بالمنتج الأول: ${formatNumber(Math.round(relativeToTopRatio * 100), locale)}%`
                              : `Relative to top-ranked product: ${formatNumber(Math.round(relativeToTopRatio * 100), locale)}%`
                          }
                          className="mt-2 h-1.5 w-full overflow-hidden rounded-full bg-[var(--merchant-surface-active)]"
                        >
                          <div
                            className={`h-full w-full origin-left rounded-full transition-transform duration-500 rtl:origin-right ${idx === 0 ? 'bg-[var(--merchant-accent-amber)]' : 'bg-[var(--merchant-primary)]'}`}
                            style={{ transform: `scaleX(${relativeToTopRatio})` }}
                          />
                        </div>
                      </li>
                    );
                  });
                })()}
              </ul>
            ) : (
              <div className="px-5 pb-4">
                <MerchantEmptyState
                  icon={Package}
                  title={isAr ? 'لا توجد مبيعات مؤكدة في هذه الفترة.' : 'No confirmed product orders in this period.'}
                  description={
                    isAr
                      ? 'ستظهر المنتجات الأعلى أداءً عند تأكيد الطلبات ضمن النطاق الزمني.'
                      : 'Top performing products will appear once orders are confirmed in this range.'
                  }
                />
              </div>
            )}
            <div className="mt-auto border-t border-border bg-[var(--merchant-surface-secondary)]/35 px-4 py-2.5">
              <Button
                size="sm"
                variant="ghost"
                className="min-h-11 w-full justify-center gap-1.5 text-xs text-[var(--merchant-primary)] sm:min-h-[2.375rem]"
                onClick={() => onNavigate(`${base}/products`)}
              >
                <span>{isAr ? 'عرض جميع المنتجات' : 'View all products'}</span>
                <ArrowRight className="size-3.5 rtl:rotate-180" aria-hidden="true" />
              </Button>
            </div>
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
