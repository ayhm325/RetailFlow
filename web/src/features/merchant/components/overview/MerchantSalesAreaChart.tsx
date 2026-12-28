import { useId, useMemo, useState } from 'react';
import { Table as TableIcon } from 'lucide-react';
import {
  Area,
  AreaChart,
  CartesianGrid,
  ReferenceLine,
  ResponsiveContainer,
  Tooltip,
  XAxis,
  YAxis,
} from 'recharts';
import type { DailySalesPointDto } from '@/api/contracts';
import { Button } from '@/components/ui/button';
import {
  Table,
  TableBody,
  TableCell,
  TableHead,
  TableHeader,
  TableRow,
} from '@/components/ui/table';
import { formatMoneyAmount, formatNumber } from '@/lib/format';
import {
  MerchantChartTooltip,
  RETAILFLOW_CHART_COLORS,
  computeSeriesAverage,
  createCompactNumberFormatter,
  formatChartDateLabel,
  usePrefersReducedMotion,
} from '../shared/charts';

export type SalesChartMetric = 'sales' | 'orders';

interface MerchantSalesAreaChartProps {
  data: DailySalesPointDto[];
  previousData?: DailySalesPointDto[] | null;
  currencyCode: string;
  locale: string;
  isAr: boolean;
  metric: SalesChartMetric;
  onMetricChange?: (metric: SalesChartMetric) => void;
  chartInterval?: string;
}

interface AreaDatum {
  date: string;
  label: string;
  fullDate: string;
  value: number;
  ordersCount: number;
  salesAmount: number;
  prevValue: number | null;
}

/**
 * Tremor-style comparative Recharts AreaChart with optional accessible data table.
 * Replaces the legacy hand-rolled SVG implementation for consistent RTL tooltips,
 * smooth gradients, horizontal-only dashed grids, and average reference lines.
 */
export function MerchantSalesAreaChart({
  data,
  previousData,
  currencyCode,
  locale,
  isAr,
  metric,
  onMetricChange,
  chartInterval = 'daily',
}: MerchantSalesAreaChartProps) {
  const gradientId = useId();
  const prefersReducedMotion = usePrefersReducedMotion();
  const [showTable, setShowTable] = useState(false);
  const compact = useMemo(() => createCompactNumberFormatter(locale), [locale]);

  const hasPreviousSeries = Boolean(previousData && previousData.length > 0);

  const chartData: AreaDatum[] = useMemo(() => {
    return data.map((pt, idx) => {
      const prevPt = previousData?.[idx];
      const value = metric === 'orders' ? pt.ordersCount : pt.salesAmount;
      const prevValue = prevPt
        ? metric === 'orders'
          ? prevPt.ordersCount
          : prevPt.salesAmount
        : null;
      return {
        date: pt.date,
        label: formatChartDateLabel(pt.date, locale, chartInterval, false),
        fullDate: formatChartDateLabel(pt.date, locale, chartInterval, true),
        value,
        ordersCount: pt.ordersCount,
        salesAmount: pt.salesAmount,
        prevValue,
      };
    });
  }, [data, previousData, metric, chartInterval, locale]);

  const avgValue = useMemo(
    () => computeSeriesAverage(chartData.map(pt => pt.value)),
    [chartData]
  );

  const hasMeaningfulData =
    data.some(p => p.salesAmount > 0 || p.ordersCount > 0) ||
    Boolean(previousData?.some(p => p.salesAmount > 0 || p.ordersCount > 0));

  const formatMetricValue = (val: number) =>
    metric === 'orders'
      ? `${formatNumber(val, locale)} ${isAr ? 'طلب' : 'orders'}`
      : `${formatMoneyAmount(val, locale, currencyCode)} ${currencyCode}`;

  const controlsBar = (
    <div className="mb-2 flex flex-wrap items-center justify-between gap-2">
      <div className="flex flex-wrap items-center gap-2">
        {onMetricChange && (
          <div
            role="group"
            aria-label={isAr ? 'مقياس المخطط' : 'Chart metric'}
            className="inline-flex rounded-[var(--radius-control)] border border-border bg-background p-0.5 text-xs"
          >
            <button
              type="button"
              onClick={() => onMetricChange('sales')}
              aria-pressed={metric === 'sales'}
              className={`rounded-md px-2.5 py-1 font-semibold transition-colors ${
                metric === 'sales'
                  ? 'bg-primary text-primary-foreground'
                  : 'text-muted-foreground hover:text-foreground'
              }`}
            >
              {isAr ? `المبيعات (${currencyCode})` : `Product Sales (${currencyCode})`}
            </button>
            <button
              type="button"
              onClick={() => onMetricChange('orders')}
              aria-pressed={metric === 'orders'}
              className={`rounded-md px-2.5 py-1 font-semibold transition-colors ${
                metric === 'orders'
                  ? 'bg-primary text-primary-foreground'
                  : 'text-muted-foreground hover:text-foreground'
              }`}
            >
              {isAr ? 'الطلبات المؤكدة' : 'Confirmed Orders'}
            </button>
          </div>
        )}

        <div className="flex flex-wrap items-center gap-3 text-[11px] text-muted-foreground">
          <span className="inline-flex items-center gap-1.5">
            <span
              className="size-2 rounded-full"
              style={{ backgroundColor: RETAILFLOW_CHART_COLORS.emerald }}
              aria-hidden="true"
            />
            <span>{isAr ? 'الفترة الحالية' : 'Current period'}</span>
          </span>
          {hasPreviousSeries && (
            <span className="inline-flex items-center gap-1.5">
              <span
                className="inline-block h-0.5 w-3 border-t-2 border-dashed border-[var(--merchant-chart-compare)]"
                aria-hidden="true"
              />
              <span>{isAr ? 'الفترة السابقة' : 'Previous period'}</span>
            </span>
          )}
        </div>
      </div>

      {hasMeaningfulData && (
        <Button
          type="button"
          size="sm"
          variant="ghost"
          className="h-7 px-2 text-xs text-muted-foreground"
          onClick={() => setShowTable(v => !v)}
          aria-expanded={showTable}
        >
          <TableIcon className="size-3.5" aria-hidden="true" />
          <span>{showTable ? (isAr ? 'إخفاء الجدول' : 'Hide table') : (isAr ? 'عرض كجدول' : 'Data table')}</span>
        </Button>
      )}
    </div>
  );

  if (!hasMeaningfulData) {
    return (
      <div className="w-full">
        {controlsBar}
        <div className="flex h-56 items-center justify-center rounded-[var(--radius-control)] border border-border bg-background p-6 text-center text-sm text-muted-foreground">
          {isAr
            ? 'لا توجد بيانات مبيعات أو طلبات مؤكدة خلال هذه الفترة.'
            : 'No confirmed product sales or order activity recorded in this period.'}
        </div>
      </div>
    );
  }

  return (
    <div className="relative flex h-full w-full min-w-0 flex-col">
      {controlsBar}

      <div
        role="img"
        aria-label={
          metric === 'orders'
            ? (isAr ? 'مخطط الطلبات المؤكدة' : 'Confirmed orders trend chart')
            : (isAr ? 'مخطط مبيعات المنتجات المؤكدة' : 'Confirmed product sales trend chart')
        }
        className="h-[220px] w-full min-w-0"
        dir="ltr"
      >
        <ResponsiveContainer width="100%" height="100%">
          <AreaChart data={chartData} margin={{ top: 10, right: 12, left: 0, bottom: 2 }}>
            <defs>
              <linearGradient id={gradientId} x1="0" y1="0" x2="0" y2="1">
                <stop offset="0%" stopColor={RETAILFLOW_CHART_COLORS.emerald} stopOpacity={0.26} />
                <stop offset="100%" stopColor={RETAILFLOW_CHART_COLORS.emerald} stopOpacity={0} />
              </linearGradient>
            </defs>
            <CartesianGrid
              stroke={RETAILFLOW_CHART_COLORS.grid}
              strokeOpacity={0.35}
              strokeDasharray="3 3"
              vertical={false}
            />
            <XAxis
              dataKey="label"
              stroke={RETAILFLOW_CHART_COLORS.textMuted}
              fontSize={11}
              tickLine={false}
              axisLine={false}
              interval="preserveStartEnd"
              minTickGap={28}
              tickMargin={8}
            />
            <YAxis
              stroke={RETAILFLOW_CHART_COLORS.textMuted}
              fontSize={11}
              width={56}
              tickMargin={8}
              tickLine={false}
              axisLine={false}
              tickFormatter={v => compact.format(Number(v))}
            />
            {avgValue !== null && (
              <ReferenceLine
                y={avgValue}
                stroke={RETAILFLOW_CHART_COLORS.compare}
                strokeDasharray="4 4"
                strokeOpacity={0.7}
              />
            )}
            <Tooltip
              allowEscapeViewBox={{ x: false, y: false }}
              cursor={{
                stroke: RETAILFLOW_CHART_COLORS.emerald,
                strokeWidth: 1,
                strokeDasharray: '4 4',
                strokeOpacity: 0.7,
              }}
              content={({ active, payload }) => {
                if (!active || !payload?.length) return null;
                const datum = payload[0]?.payload as AreaDatum | undefined;
                if (!datum) return null;
                const entries = [
                  {
                    key: 'current',
                    label:
                      metric === 'orders'
                        ? (isAr ? 'الطلبات المؤكدة' : 'Confirmed orders')
                        : (isAr ? 'المبيعات المؤكدة' : 'Confirmed sales'),
                    value: datum.value,
                    formattedValue: formatMetricValue(datum.value),
                    color: RETAILFLOW_CHART_COLORS.emerald,
                  },
                  ...(datum.prevValue !== null
                    ? [
                        {
                          key: 'previous',
                          label: isAr ? 'الفترة السابقة' : 'Previous period',
                          value: datum.prevValue,
                          formattedValue: formatMetricValue(datum.prevValue),
                          color: RETAILFLOW_CHART_COLORS.compare,
                          dashed: true,
                        },
                      ]
                    : []),
                ];
                return (
                  <MerchantChartTooltip
                    title={datum.fullDate}
                    entries={entries}
                    isAr={isAr}
                    locale={locale}
                    delta={
                      datum.prevValue !== null
                        ? { current: datum.value, previous: datum.prevValue }
                        : undefined
                    }
                  />
                );
              }}
            />
            {hasPreviousSeries && (
              <Area
                type="monotone"
                dataKey="prevValue"
                stroke={RETAILFLOW_CHART_COLORS.compare}
                strokeWidth={1.6}
                strokeDasharray="4 4"
                fill="none"
                dot={false}
                activeDot={{
                  r: 3.5,
                  fill: RETAILFLOW_CHART_COLORS.compare,
                  stroke: RETAILFLOW_CHART_COLORS.surface,
                  strokeWidth: 2,
                }}
                isAnimationActive={false}
              />
            )}
            <Area
              type="monotone"
              dataKey="value"
              stroke={RETAILFLOW_CHART_COLORS.emerald}
              strokeWidth={2}
              fill={`url(#${gradientId})`}
              dot={false}
              activeDot={{
                r: 4.5,
                fill: RETAILFLOW_CHART_COLORS.emerald,
                stroke: RETAILFLOW_CHART_COLORS.surface,
                strokeWidth: 2,
              }}
              isAnimationActive={!prefersReducedMotion}
              animationDuration={450}
            />
          </AreaChart>
        </ResponsiveContainer>
      </div>

      {showTable && (
        <div className="mt-4 max-h-60 overflow-y-auto rounded-[var(--radius-control)] border border-border">
          <Table>
            <TableHeader>
              <TableRow>
                <TableHead>{isAr ? 'التاريخ' : 'Period'}</TableHead>
                <TableHead>{isAr ? 'مبيعات المنتجات' : 'Product Sales'}</TableHead>
                <TableHead>{isAr ? 'الطلبات المؤكدة' : 'Confirmed Orders'}</TableHead>
                {hasPreviousSeries && (
                  <TableHead>{isAr ? 'الفترة السابقة' : 'Previous Period'}</TableHead>
                )}
              </TableRow>
            </TableHeader>
            <TableBody>
              {data.map((p, idx) => {
                const prev = previousData?.[idx];
                return (
                  <TableRow key={p.date || idx}>
                    <TableCell className="text-xs">
                      {formatChartDateLabel(p.date, locale, chartInterval, false)}
                    </TableCell>
                    <TableCell className="text-xs tabular-nums">
                      <bdi dir="ltr">{formatMoneyAmount(p.salesAmount, locale, currencyCode)} {currencyCode}</bdi>
                    </TableCell>
                    <TableCell className="text-xs tabular-nums">{formatNumber(p.ordersCount, locale)}</TableCell>
                    {hasPreviousSeries && (
                      <TableCell className="text-xs text-muted-foreground tabular-nums">
                        {prev ? (
                          <bdi dir="ltr">
                            {metric === 'orders'
                              ? formatNumber(prev.ordersCount, locale)
                              : `${formatMoneyAmount(prev.salesAmount, locale, currencyCode)} ${currencyCode}`}
                          </bdi>
                        ) : '—'}
                      </TableCell>
                    )}
                  </TableRow>
                );
              })}
            </TableBody>
          </Table>
        </div>
      )}
    </div>
  );
}
