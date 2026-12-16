import { useState } from 'react';
import {
  ArrowRight,
  Banknote,
  Calendar,
  Info,
  Package,
  RefreshCw,
  ShoppingBag,
  ShoppingCart,
  TrendingDown,
  TrendingUp,
  Trophy,
  Wallet,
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
import { Input } from '@/components/ui/input';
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
import { useMerchantOverviewData } from '../hooks/useMerchantOverviewData';
import { getFulfillmentModeLabel } from './merchant-labels';
import { MerchantOrderDetailDialog } from './orders/MerchantOrderDetailDialog';
import { MerchantActionCenterCard } from './overview/MerchantActionCenterCard';
import { MerchantInventoryAndMovementsCards } from './overview/MerchantInventoryAndMovementsCards';
import { MerchantOrderPipelineCard } from './overview/MerchantOrderPipelineCard';
import {
  MerchantSalesAreaChart,
  type SalesChartMetric,
} from './overview/MerchantSalesAreaChart';
import { MerchantEmptyState } from './shared/MerchantEmptyState';
import { MerchantStatusBadge } from './shared/MerchantStatusBadge';
import { SectionErrorState } from './MerchantFeedbackBanners';

export function MerchantOverviewSection({
  slug,
  store,
  onNavigate,
}: {
  slug: string;
  store?: PublicStoreIdentityDto | null;
  onNavigate: (to: string) => void;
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

  const [draftFrom, setDraftFrom] = useState(customFromDate);
  const [draftTo, setDraftTo] = useState(customToDate);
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
  const kpis = summary?.salesKpis ?? null;

  const recentOrders = summary?.recentOrders ?? ordersSlice.data?.items ?? [];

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

  const presets: Array<{ id: typeof preset; label: string }> = [
    { id: 'today', label: isAr ? 'اليوم' : 'Today' },
    { id: 'yesterday', label: isAr ? 'أمس' : 'Yesterday' },
    { id: 'last7', label: isAr ? '7 أيام' : '7d' },
    { id: 'last30', label: isAr ? '30 يوماً' : '30d' },
    { id: 'last90', label: isAr ? '90 يوماً' : '90d' },
    { id: 'custom', label: isAr ? 'مخصص' : 'Custom' },
  ];

  const periodRangeText = summary?.periodMetadata
    ? `${summary.periodMetadata.fromDate} → ${summary.periodMetadata.toDate}`
    : null;

  return (
    <div className="space-y-4">
      {/* 1. Page Header & Date Controls */}
      <section data-slot="merchant-page-header" className="rf-merchant-hero p-4 sm:p-5">
        <div className="relative z-10 flex flex-col gap-4">
          <div className="flex flex-col gap-3 lg:flex-row lg:items-start lg:justify-between">
            <div className="space-y-1.5">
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

              <h1 className="text-[1.75rem] font-extrabold leading-tight tracking-tight text-foreground">
                {isAr ? `مرحباً، ${store?.storeName ?? slug}` : `Welcome, ${store?.storeName ?? slug}`}
              </h1>
              <div className="flex flex-wrap items-center gap-x-3 gap-y-1 text-xs text-muted-foreground">
                {periodRangeText && (
                  <span className="inline-flex items-center gap-1">
                    <Calendar className="size-3.5" aria-hidden="true" />
                    <bdi dir="ltr">{periodRangeText}</bdi>
                    <span>({summary?.timeZoneId})</span>
                  </span>
                )}
                {summary?.generatedAtUtc && (
                  <span>
                    {isAr ? 'آخر تحديث من الخادم:' : 'Last updated:'}{' '}
                    {formatDateTime(new Date(summary.generatedAtUtc), locale, {
                      dateStyle: 'short',
                      timeStyle: 'short',
                    })}
                  </span>
                )}
              </div>
            </div>

            <div className="flex flex-wrap items-center gap-2">
              <div
                role="group"
                aria-label={isAr ? 'المقارنة' : 'Comparison'}
                className="inline-flex rounded-[var(--radius-control)] border border-border bg-background p-1"
              >
                <button
                  type="button"
                  onClick={() => setCompareMode('previous_period')}
                  aria-pressed={compareMode === 'previous_period'}
                  className={`rounded-md px-2.5 py-1 text-xs font-semibold transition-colors ${
                    compareMode === 'previous_period'
                      ? 'bg-secondary text-secondary-foreground'
                      : 'text-muted-foreground hover:text-foreground'
                  }`}
                >
                  {isAr ? 'مقارنة بالفترة السابقة' : 'Compare Previous'}
                </button>
                <button
                  type="button"
                  onClick={() => setCompareMode('none')}
                  aria-pressed={compareMode === 'none'}
                  className={`rounded-md px-2.5 py-1 text-xs font-semibold transition-colors ${
                    compareMode === 'none'
                      ? 'bg-secondary text-secondary-foreground'
                      : 'text-muted-foreground hover:text-foreground'
                  }`}
                >
                  {isAr ? 'بدون مقارنة' : 'No Comparison'}
                </button>
              </div>

              <Button size="sm" variant="outline" onClick={refreshAll}>
                <RefreshCw className="size-3.5" aria-hidden="true" />
                <span>{isAr ? 'تحديث' : 'Refresh'}</span>
              </Button>
            </div>
          </div>

          <div className="flex flex-wrap items-center gap-2">
            <div
              role="group"
              aria-label={isAr ? 'الفترة الزمنية' : 'Date range preset'}
              className="inline-flex flex-wrap rounded-[var(--radius-control)] border border-border bg-background p-1"
            >
              {presets.map(item => {
                const active = preset === item.id;
                return (
                  <button
                    key={item.id}
                    type="button"
                    onClick={() => setPreset(item.id)}
                    aria-pressed={active}
                    className={`rounded-md px-3 py-1.5 text-xs font-semibold transition-colors ${
                      active
                        ? 'bg-primary text-primary-foreground'
                        : 'text-muted-foreground hover:text-foreground'
                    }`}
                  >
                    {item.label}
                  </button>
                );
              })}
            </div>

            {preset === 'custom' && (
              <form
                onSubmit={e => {
                  e.preventDefault();
                  if (draftFrom && draftTo) {
                    setCustomRange(draftFrom, draftTo);
                  }
                }}
                className="flex flex-wrap items-center gap-2"
              >
                <Input
                  type="date"
                  aria-label={isAr ? 'من تاريخ' : 'From date'}
                  value={draftFrom}
                  onChange={e => setDraftFrom(e.target.value)}
                  className="h-8 w-auto text-xs"
                />
                <span className="text-xs text-muted-foreground">→</span>
                <Input
                  type="date"
                  aria-label={isAr ? 'إلى تاريخ' : 'To date'}
                  value={draftTo}
                  onChange={e => setDraftTo(e.target.value)}
                  className="h-8 w-auto text-xs"
                />
                <Button type="submit" size="sm" variant="secondary" className="h-8 text-xs">
                  {isAr ? 'تطبيق' : 'Apply'}
                </Button>
              </form>
            )}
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

      {/* 2. Four Primary Sales KPI Cards */}
      <div className="grid grid-cols-1 gap-4 sm:grid-cols-2 xl:grid-cols-4">
        {/* KPI 1: Confirmed Product Sales */}
        <Card className="rf-kpi-card rf-kpi-card--featured" data-testid="kpi-sales-card">
          <CardContent className="flex items-start justify-between gap-3 p-5">
            <div className="space-y-2">
              <div className="flex items-center gap-1.5">
                <p className="text-sm font-medium text-muted-foreground">
                  {isAr ? 'مبيعات المنتجات المؤكدة' : 'Confirmed Product Sales'}
                </p>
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
              {summarySlice.loading && !summary ? (
                <Skeleton className="h-8 w-28" />
              ) : summarySlice.error && !summary ? (
                <p className="text-[1.75rem] font-extrabold leading-tight tracking-tight text-muted-foreground tabular-nums">
                  —
                </p>
              ) : (
                <p className="text-[1.75rem] font-extrabold leading-tight tracking-tight text-foreground tabular-nums">
                  <bdi dir="ltr">
                    {formatMoneyAmount(
                      kpis?.confirmedProductSales ?? summary?.periodMetrics.periodSalesAmount ?? 0,
                      locale,
                      currencyCode
                    )}{' '}
                    <span className="text-sm font-semibold text-muted-foreground">{currencyCode}</span>
                  </bdi>
                </p>
              )}
              <div className="flex items-center gap-2">
                {renderTrendBadge(
                  kpis?.confirmedProductSalesTrendPercent ?? summary?.periodMetrics.salesTrendPercent,
                  kpis?.hasProductSalesBaseline ?? ((summary?.periodMetrics.previousPeriodSalesAmount ?? 0) > 0)
                )}
              </div>
            </div>
            <span className="inline-flex size-10 shrink-0 items-center justify-center rounded-[var(--radius-control)] border border-[var(--merchant-primary-active)] bg-[var(--merchant-primary-soft)] text-[var(--merchant-primary-hover)]">
              <Wallet className="size-5" aria-hidden="true" />
            </span>
          </CardContent>
        </Card>

        {/* KPI 2: Confirmed Orders */}
        <Card data-testid="kpi-orders-card" className="rf-kpi-card">
          <CardContent className="flex items-start justify-between gap-3 p-5">
            <div className="space-y-2">
              <div className="flex items-center gap-1.5">
                <p className="text-sm font-medium text-muted-foreground">
                  {isAr ? 'الطلبات المؤكدة (الفترة)' : 'Confirmed Orders'}
                </p>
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
              {summarySlice.loading && !summary ? (
                <Skeleton className="h-8 w-20" />
              ) : summarySlice.error && !summary ? (
                <p data-testid="kpi-orders-value" className="text-[1.75rem] font-extrabold leading-tight tracking-tight text-muted-foreground tabular-nums">
                  —
                </p>
              ) : (
                <p data-testid="kpi-orders-value" className="text-[1.75rem] font-extrabold leading-tight tracking-tight text-foreground tabular-nums">
                  {formatNumber(kpis?.confirmedOrders ?? summary?.periodMetrics.periodOrdersCount ?? 0, locale)}
                </p>
              )}
              <div className="flex items-center gap-2">
                {renderTrendBadge(
                  kpis?.confirmedOrdersTrendPercent ?? summary?.periodMetrics.ordersTrendPercent,
                  kpis?.hasOrdersBaseline ?? ((summary?.periodMetrics.previousPeriodOrdersCount ?? 0) > 0)
                )}
              </div>
            </div>
            <span className="inline-flex size-10 shrink-0 items-center justify-center rounded-[var(--radius-control)] border border-border bg-secondary text-primary">
              <ShoppingCart className="size-5" aria-hidden="true" />
            </span>
          </CardContent>
        </Card>

        {/* KPI 3: Average Order Value */}
        <Card data-testid="kpi-aov-card" className="rf-kpi-card">
          <CardContent className="flex items-start justify-between gap-3 p-5">
            <div className="space-y-2">
              <div className="flex items-center gap-1.5">
                <p className="text-sm font-medium text-muted-foreground">
                  {isAr ? 'متوسط قيمة الطلب (AOV)' : 'Average Order Value'}
                </p>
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
              {summarySlice.loading && !summary ? (
                <Skeleton className="h-8 w-24" />
              ) : (summarySlice.error && !summary) || (kpis?.confirmedOrders ?? summary?.periodMetrics.periodOrdersCount ?? 0) === 0 ? (
                <p className="text-[1.75rem] font-extrabold leading-tight tracking-tight text-muted-foreground tabular-nums">
                  —
                </p>
              ) : (
                <p className="text-[1.75rem] font-extrabold leading-tight tracking-tight text-foreground tabular-nums">
                  <bdi dir="ltr">
                    {formatMoneyAmount(kpis?.averageOrderValue ?? 0, locale, currencyCode)}{' '}
                    <span className="text-sm font-semibold text-muted-foreground">{currencyCode}</span>
                  </bdi>
                </p>
              )}
              <div className="flex items-center gap-2">
                {renderTrendBadge(kpis?.averageOrderValueTrendPercent, kpis?.hasAovBaseline)}
              </div>
            </div>
            <span className="inline-flex size-10 shrink-0 items-center justify-center rounded-[var(--radius-control)] border border-border bg-secondary text-[var(--merchant-accent-gold)]">
              <ShoppingBag className="size-5" aria-hidden="true" />
            </span>
          </CardContent>
        </Card>

        {/* KPI 4: Units in Confirmed Orders */}
        <Card data-testid="kpi-units-card" className="rf-kpi-card">
          <CardContent className="flex items-start justify-between gap-3 p-5">
            <div className="space-y-2">
              <div className="flex items-center gap-1.5">
                <p className="text-sm font-medium text-muted-foreground">
                  {isAr ? 'الوحدات في الطلبات المؤكدة' : 'Units in Confirmed Orders'}
                </p>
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
              {summarySlice.loading && !summary ? (
                <Skeleton className="h-8 w-20" />
              ) : summarySlice.error && !summary ? (
                <p className="text-[1.75rem] font-extrabold leading-tight tracking-tight text-muted-foreground tabular-nums">
                  —
                </p>
              ) : (
                <p className="text-[1.75rem] font-extrabold leading-tight tracking-tight text-foreground tabular-nums">
                  {formatNumber(kpis?.unitsInConfirmedOrders ?? 0, locale)}
                </p>
              )}
              <div className="flex items-center gap-2">
                {renderTrendBadge(kpis?.unitsTrendPercent, kpis?.hasUnitsBaseline)}
              </div>
            </div>
            <span className="inline-flex size-10 shrink-0 items-center justify-center rounded-[var(--radius-control)] border border-border bg-secondary text-[var(--merchant-info)]">
              <Package className="size-5" aria-hidden="true" />
            </span>
          </CardContent>
        </Card>
      </div>

      {/* 3. Action Center */}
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

      {/* 4. Sales Performance Chart + 5. 3D Order Pipeline */}
      <div className="grid grid-cols-1 gap-4 lg:grid-cols-12">
        <Card className="lg:col-span-7">
          <CardHeader className="pb-2">
            <CardTitle className="flex items-center gap-2 text-lg">
              <TrendingUp className="size-4 text-[var(--merchant-success)]" aria-hidden="true" />
              <span>{isAr ? 'أداء المبيعات والطلبات' : 'Sales Performance'}</span>
            </CardTitle>
            <CardDescription className="text-[13px]">
              {isAr
                ? 'مبيعات المنتجات المؤكدة والمكتملة حسب توقيت المتجر (بدون رسوم التوصيل).'
                : 'Confirmed & completed product sales in store timezone (excludes delivery fees).'}
            </CardDescription>
          </CardHeader>
          <CardContent>
            {summarySlice.loading && !summary ? (
              <Skeleton className="h-56 w-full" />
            ) : summarySlice.error && !summary ? (
              <div className="flex flex-col items-start gap-2 rounded-xl border border-destructive/30 bg-destructive/10 p-4 text-xs" role="alert">
                <p className="text-destructive">{summarySlice.error.message}</p>
                <Button size="sm" variant="outline" onClick={retrySummary}>
                  {isAr ? 'إعادة المحاولة' : 'Retry'}
                </Button>
              </div>
            ) : (
              <MerchantSalesAreaChart
                data={summary?.salesSeries ?? []}
                previousData={compareMode === 'previous_period' ? summary?.previousSalesSeries : null}
                currencyCode={currencyCode}
                locale={locale}
                isAr={isAr}
                metric={chartMetric}
                onMetricChange={setChartMetric}
                chartInterval={summary?.periodMetadata?.chartInterval ?? 'daily'}
              />
            )}
          </CardContent>
        </Card>

        {summary?.orderPipeline ? (
          <MerchantOrderPipelineCard
            pipeline={summary.orderPipeline}
            basePath={base}
            locale={locale}
            isAr={isAr}
            onNavigate={onNavigate}
          />
        ) : (
          <Card className="lg:col-span-5">
            <CardHeader>
              <CardTitle className="text-lg">{isAr ? 'مسار الطلبات' : 'Order Pipeline'}</CardTitle>
            </CardHeader>
            <CardContent>
              <Skeleton className="h-56 w-full" />
            </CardContent>
          </Card>
        )}
      </div>

      {/* 6. COD Operational Snapshot (clearly separated from Product Sales) */}
      {summary?.codSnapshot && (
        <Card data-testid="cod-snapshot-card">
          <CardHeader className="pb-2">
            <CardTitle className="flex items-center gap-2 text-base">
              <Banknote className="size-4 text-[var(--merchant-accent-gold)]" aria-hidden="true" />
              <span>{isAr ? 'لقطة الدفع عند الاستلام (COD) — تشغيلي' : 'COD Operational Snapshot'}</span>
            </CardTitle>
            <CardDescription className="text-xs">
              {isAr
                ? 'تتبع تشغيلي للذمم والتحصيل عند التسليم (منفصل عن مبيعات المنتجات ولا يمثل تسوية مالية).'
                : 'Operational cash-on-delivery tracking (separate from Product Sales; not accounting settlement).'}
            </CardDescription>
          </CardHeader>
          <CardContent className="grid grid-cols-1 gap-3 sm:grid-cols-3">
            <div className="rounded-[var(--radius-control)] border border-border bg-well/50 p-3">
              <p className="text-[11px] text-muted-foreground">
                {isAr ? 'ذمم COD للطلبات المؤكدة غير المحصلة' : 'Confirmed Unpaid COD Exposure'}
              </p>
              <p className="mt-1 text-base font-bold text-[var(--merchant-accent-gold)] tabular-nums">
                <bdi dir="ltr">{formatMoneyAmount(summary.codSnapshot.confirmedUnpaidCodExposure, locale, currencyCode)} {currencyCode}</bdi>
              </p>
            </div>
            <div className="rounded-[var(--radius-control)] border border-border bg-well/50 p-3">
              <p className="text-[11px] text-muted-foreground">
                {isAr
                  ? `مسلّم/مستلم بانتظار التحصيل (${formatNumber(summary.codSnapshot.awaitingCodOrderCount, locale)})`
                  : `Delivered/Picked Up Awaiting COD (${formatNumber(summary.codSnapshot.awaitingCodOrderCount, locale)})`}
              </p>
              <p className="mt-1 text-base font-bold text-[var(--merchant-warning)] tabular-nums">
                <bdi dir="ltr">{formatMoneyAmount(summary.codSnapshot.awaitingCodOrderTotal, locale, currencyCode)} {currencyCode}</bdi>
              </p>
            </div>
            <div className="rounded-[var(--radius-control)] border border-border bg-well/50 p-3">
              <p className="text-[11px] text-muted-foreground">
                {isAr
                  ? `COD محصّل (${formatNumber(summary.codSnapshot.collectedOrderCount, locale)} طلب)`
                  : `COD Collected (${formatNumber(summary.codSnapshot.collectedOrderCount, locale)} orders)`}
              </p>
              <p className="mt-1 text-base font-bold text-[var(--merchant-success)] tabular-nums">
                <bdi dir="ltr">{formatMoneyAmount(summary.codSnapshot.collectedTotal, locale, currencyCode)} {currencyCode}</bdi>
              </p>
            </div>
          </CardContent>
        </Card>
      )}

      {/* 7. Inventory Snapshot & 10. Recent Stock Movements */}
      {summary && (
        <MerchantInventoryAndMovementsCards
          inventory={summary.inventory}
          movements={summary.recentStockMovements ?? []}
          basePath={base}
          locale={locale}
          isAr={isAr}
          onNavigate={onNavigate}
        />
      )}

      {/* 6. Recent Orders & Top Performing Products */}
      <div className="grid grid-cols-1 gap-4 lg:grid-cols-12">
        <Card className="lg:col-span-7" data-testid="recent-orders-card">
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

        <Card className="lg:col-span-5" data-testid="top-products-card">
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
              <ul className="divide-y divide-border text-sm">
                {summary!.topProducts.map(item => (
                  <li
                    key={`${item.productId}-${item.sku ?? ''}`}
                    className="flex items-center justify-between gap-3 py-2.5 first:pt-0 last:pb-0"
                  >
                    <div className="flex min-w-0 items-center gap-3">
                      {item.primaryImageUrl ? (
                        <img
                          src={item.primaryImageUrl}
                          alt={item.productName}
                          className="size-10 shrink-0 rounded-lg border border-border object-cover"
                        />
                      ) : (
                        <span className="inline-flex size-10 shrink-0 items-center justify-center rounded-lg border border-border bg-well text-muted-foreground">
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
                            className="truncate text-start font-semibold text-foreground underline-offset-2 hover:text-[var(--merchant-primary-hover)] hover:underline focus-visible:outline-2 focus-visible:outline-ring"
                          >
                            <bdi dir="auto">{item.productName}</bdi>
                          </button>
                          {item.isArchived && (
                            <Badge variant="neutral">{isAr ? 'مؤرشف' : 'Archived'}</Badge>
                          )}
                        </div>
                        <p className="text-[11px] text-muted-foreground">
                          {item.sku ? <><bdi dir="ltr" className="font-mono">{item.sku}</bdi> • </> : null}
                          {formatNumber(item.unitsSold, locale)} {isAr ? 'وحدة مؤكدة' : 'units in confirmed orders'}
                          {' • '}
                          {isAr ? 'المتاح:' : 'Avail:'} {formatNumber(item.availableStock ?? 0, locale)}
                        </p>
                      </div>
                    </div>
                    <span className="shrink-0 font-mono text-xs font-semibold text-[var(--merchant-success)]">
                      <bdi dir="ltr">{formatMoneyAmount(item.revenue, locale, currencyCode)} {currencyCode}</bdi>
                    </span>
                  </li>
                ))}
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
