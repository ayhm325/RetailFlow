import { useId, useMemo } from 'react';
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
import { formatMoneyAmount, formatNumber } from '@/lib/format';
import {
  MerchantChartTooltip,
  RETAILFLOW_CHART_COLORS,
  computeSeriesAverage,
  createCompactNumberFormatter,
  formatChartDateLabel,
  usePrefersReducedMotion,
} from '../shared/charts';
import type { SalesChartMetric } from './MerchantSalesAreaChart';

export interface MerchantAnimatedBarChartProps {
  data: DailySalesPointDto[];
  previousData?: DailySalesPointDto[] | null;
  currencyCode: string;
  locale: string;
  isAr: boolean;
  metric: SalesChartMetric;
  chartInterval?: string;
}

interface ChartDatum {
  date: string;
  label: string;
  fullDate: string;
  value: number;
  prevValue: number | null;
}

/**
 * Tremor-inspired responsive Recharts AreaChart for Merchant sales & orders trends.
 * Warm Editorial palette, zero chart junk, horizontal-only dashed grid, average
 * reference line, compact Y-axis ticks, and RTL-safe custom tooltip.
 */
export function MerchantAnimatedBarChart({
  data,
  previousData,
  currencyCode,
  locale,
  isAr,
  metric,
  chartInterval = 'daily',
}: MerchantAnimatedBarChartProps) {
  const gradientId = useId();
  const prefersReducedMotion = usePrefersReducedMotion();
  const compact = useMemo(() => createCompactNumberFormatter(locale), [locale]);

  const chartData: ChartDatum[] = useMemo(() => {
    return data
      .map((pt, idx) => {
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
          prevValue,
        };
      })
      .filter(item => Number.isFinite(item.value));
  }, [data, previousData, metric, chartInterval, locale]);

  const peakPoint = useMemo(() => {
    if (chartData.length === 0) return null;
    return chartData.reduce((best, cur) => (cur.value > best.value ? cur : best), chartData[0]);
  }, [chartData]);

  const totalValue = useMemo(
    () => chartData.reduce((sum, pt) => sum + pt.value, 0),
    [chartData]
  );

  const avgValue = useMemo(
    () => computeSeriesAverage(chartData.map(pt => pt.value)),
    [chartData]
  );

  const hasPrevious = chartData.some(pt => pt.prevValue !== null);
  const strokeColor =
    metric === 'orders' ? RETAILFLOW_CHART_COLORS.info : RETAILFLOW_CHART_COLORS.warm;

  const formatVal = (val: number) =>
    metric === 'orders'
      ? `${formatNumber(val, locale)} ${isAr ? 'طلب' : 'orders'}`
      : `${formatMoneyAmount(val, locale, currencyCode)} ${currencyCode}`;

  if (chartData.length === 0) {
    return (
      <div className="flex h-[240px] items-center justify-center rounded-xl border border-border bg-[var(--merchant-surface-secondary)] p-4 text-xs text-muted-foreground">
        {isAr ? 'لا توجد نقاط زمنية في هذه الفترة' : 'No time-series points in this range'}
      </div>
    );
  }

  return (
    <div
      role="img"
      aria-label={
        metric === 'orders'
          ? isAr ? 'مخطط مساحي للطلبات المؤكدة' : 'Confirmed orders area chart'
          : isAr ? 'مخطط مساحي لمبيعات المنتجات المؤكدة' : 'Confirmed product sales area chart'
      }
      className="flex h-full min-w-0 flex-col gap-3"
    >
      {/* Header readout: Period Total + Average & Peak Badges */}
      <div className="flex flex-wrap items-center justify-between gap-2">
        <div className="flex flex-wrap items-baseline gap-2.5">
          <span className="text-xl font-bold tracking-tight text-foreground tabular-nums">
            <bdi dir="ltr">{formatVal(totalValue)}</bdi>
          </span>
          <span className="rounded-full border border-[var(--merchant-success-border)] bg-[var(--merchant-success-soft)] px-2 py-0.5 text-[11px] font-semibold text-[var(--merchant-success)]">
            {isAr ? 'إجمالي الفترة' : 'Period total'}
          </span>
        </div>

        <div className="flex flex-wrap items-center gap-1.5">
          {avgValue !== null && (
            <span className="inline-flex items-center gap-1.5 rounded-full border border-border bg-[var(--merchant-surface-secondary)] px-2.5 py-0.5 text-[11px] text-muted-foreground">
              <span
                className="h-0.5 w-2.5 border-t border-dashed border-[var(--merchant-text-muted)]"
                aria-hidden="true"
              />
              <span>{isAr ? 'المتوسط:' : 'Avg:'}</span>
              <bdi dir="ltr" className="font-semibold text-foreground tabular-nums">
                {compact.format(avgValue)}
              </bdi>
            </span>
          )}
          {peakPoint && peakPoint.value > 0 && (
            <span className="inline-flex items-center gap-1.5 rounded-full border border-border bg-[var(--merchant-surface-secondary)] px-2.5 py-0.5 text-[11px] text-muted-foreground">
              <span
                className="size-1.5 rounded-full"
                style={{ backgroundColor: strokeColor }}
                aria-hidden="true"
              />
              <span>{isAr ? `الذروة (${peakPoint.label}):` : `Peak (${peakPoint.label}):`}</span>
              <bdi dir="ltr" className="font-semibold text-foreground tabular-nums">
                {formatVal(peakPoint.value)}
              </bdi>
            </span>
          )}
        </div>
      </div>

      {/* Responsive Recharts AreaChart — Tremor-style clean editorial */}
      <div className="h-[240px] w-full min-w-0" dir="ltr">
        <ResponsiveContainer width="100%" height="100%">
          <AreaChart data={chartData} margin={{ top: 10, right: 12, left: 0, bottom: 2 }}>
            <defs>
              <linearGradient id={gradientId} x1="0" y1="0" x2="0" y2="1">
                <stop offset="0%" stopColor={strokeColor} stopOpacity={0.26} />
                <stop offset="100%" stopColor={strokeColor} stopOpacity={0} />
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
                stroke: strokeColor,
                strokeWidth: 1,
                strokeDasharray: '4 4',
                strokeOpacity: 0.7,
              }}
              content={({ active, payload }) => {
                if (!active || !payload?.length) return null;
                const datum = payload[0]?.payload as ChartDatum | undefined;
                if (!datum) return null;
                const entries = [
                  {
                    key: 'current',
                    label: isAr ? 'الفترة الحالية' : 'Current',
                    value: datum.value,
                    formattedValue: formatVal(datum.value),
                    color: strokeColor,
                  },
                  ...(datum.prevValue !== null
                    ? [
                        {
                          key: 'previous',
                          label: isAr ? 'الفترة السابقة' : 'Previous',
                          value: datum.prevValue,
                          formattedValue: formatVal(datum.prevValue),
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
            {hasPrevious && (
              <Area
                type="monotone"
                dataKey="prevValue"
                stroke={RETAILFLOW_CHART_COLORS.compare}
                strokeWidth={1.5}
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
              stroke={strokeColor}
              strokeWidth={2}
              fill={`url(#${gradientId})`}
              dot={false}
              activeDot={{
                r: 4.5,
                fill: strokeColor,
                stroke: RETAILFLOW_CHART_COLORS.surface,
                strokeWidth: 2,
              }}
              isAnimationActive={!prefersReducedMotion}
              animationDuration={450}
            />
          </AreaChart>
        </ResponsiveContainer>
      </div>

      {/* Compact legend with explicit unit */}
      <div className="flex flex-wrap items-center justify-between gap-x-4 gap-y-1.5 text-[11px] text-[var(--merchant-text-muted)]">
        <div className="flex flex-wrap items-center gap-4">
          <span className="inline-flex items-center gap-1.5">
            <span
              className="size-2 rounded-full"
              style={{ backgroundColor: strokeColor }}
              aria-hidden="true"
            />
            <span>{isAr ? 'الفترة الحالية' : 'Current period'}</span>
          </span>
          {hasPrevious && (
            <span className="inline-flex items-center gap-1.5">
              <span
                className="h-0.5 w-3 border-t border-dashed border-[var(--merchant-chart-compare)]"
                aria-hidden="true"
              />
              <span>{isAr ? 'الفترة السابقة' : 'Previous period'}</span>
            </span>
          )}
          {avgValue !== null && (
            <span className="inline-flex items-center gap-1.5">
              <span
                className="h-0.5 w-3 border-t border-dashed border-[var(--merchant-text-muted)]/70"
                aria-hidden="true"
              />
              <span>{isAr ? 'المتوسط' : 'Average'}</span>
            </span>
          )}
        </div>
        <span className="font-medium tabular-nums">
          {metric === 'orders'
            ? (isAr ? 'الوحدة: عدد الطلبات' : 'Unit: orders')
            : (isAr ? `الوحدة: ${currencyCode}` : `Unit: ${currencyCode}`)}
        </span>
      </div>
    </div>
  );
}
