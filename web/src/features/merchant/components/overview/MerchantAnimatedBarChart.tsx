import { useMemo } from 'react';
import {
  Area,
  AreaChart,
  CartesianGrid,
  ResponsiveContainer,
  Tooltip,
  XAxis,
  YAxis,
} from 'recharts';
import type { DailySalesPointDto } from '@/api/contracts';
import { formatDateTime, formatMoneyAmount, formatNumber } from '@/lib/format';
import { MERCHANT_THEME_COLORS } from '../shared/merchant-theme-colors';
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
 * Modern responsive Recharts AreaChart for Merchant sales & orders trends.
 * Styled in Forest Graphite + Emerald with zero horizontal scrollbars.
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
  const numberLocale = locale.includes('-u-') ? locale : `${locale}-u-nu-latn`;
  const compact = useMemo(
    () => new Intl.NumberFormat(numberLocale, { notation: 'compact', maximumFractionDigits: 1 }),
    [numberLocale]
  );

  const chartData: ChartDatum[] = useMemo(() => {
    const toDate = (iso: string) => {
      const d = new Date(iso.includes('T') ? iso : `${iso}T00:00:00Z`);
      return Number.isNaN(d.getTime()) ? null : d;
    };

    return data
      .map((pt, idx) => {
        const prevPt = previousData?.[idx];
        const value = metric === 'orders' ? pt.ordersCount : pt.salesAmount;
        const prevValue = prevPt
          ? metric === 'orders'
            ? prevPt.ordersCount
            : prevPt.salesAmount
          : null;
        const d = toDate(pt.date);
        const label = d
          ? chartInterval === 'monthly'
            ? formatDateTime(d, locale, { month: 'short', timeZone: 'UTC' })
            : formatDateTime(d, locale, { day: 'numeric', month: 'short', timeZone: 'UTC' })
          : pt.date;
        const fullDate = d
          ? formatDateTime(d, locale, { day: 'numeric', month: 'short', year: 'numeric', timeZone: 'UTC' })
          : pt.date;
        return {
          date: pt.date,
          label,
          fullDate,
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

  const hasPrevious = chartData.some(pt => pt.prevValue !== null);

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
          ? isAr ? 'مخطط الطلبات اليومية' : 'Daily orders column chart'
          : isAr ? 'مخطط المبيعات اليومية' : 'Daily sales column chart'
      }
      className="flex h-full min-w-0 flex-col gap-3"
    >
      {/* Header readout: Period Total + Peak Badge */}
      <div className="flex flex-wrap items-center justify-between gap-2">
        <div className="flex flex-wrap items-baseline gap-2.5">
          <span className="text-xl font-bold tracking-tight text-foreground tabular-nums">
            <bdi dir="ltr">{formatVal(totalValue)}</bdi>
          </span>
          <span className="rounded-full border border-[var(--merchant-success-border)] bg-[var(--merchant-success-soft)] px-2 py-0.5 text-[11px] font-semibold text-[var(--merchant-success)]">
            {isAr ? 'إجمالي الفترة' : 'Period total'}
          </span>
        </div>

        {peakPoint && peakPoint.value > 0 && (
          <span className="inline-flex items-center gap-1.5 rounded-full border border-border bg-[var(--merchant-surface-secondary)] px-2.5 py-0.5 text-[11px] text-muted-foreground">
            <span className="size-1.5 rounded-full bg-[var(--merchant-accent-amber)]" aria-hidden="true" />
            <span>{isAr ? `الذروة (${peakPoint.label}):` : `Peak (${peakPoint.label}):`}</span>
            <bdi dir="ltr" className="font-semibold text-foreground tabular-nums">
              {formatVal(peakPoint.value)}
            </bdi>
          </span>
        )}
      </div>

      {/* Responsive Recharts AreaChart — Warm Editorial */}
      <div className="h-[230px] w-full min-w-0" dir="ltr">
        <ResponsiveContainer width="100%" height="100%">
          <AreaChart data={chartData} margin={{ top: 8, right: 8, left: -12, bottom: 0 }}>
            <defs>
              <linearGradient id="rfWarmArea" x1="0" y1="0" x2="0" y2="1">
                <stop offset="5%" stopColor={MERCHANT_THEME_COLORS.chartWarm} stopOpacity={0.28} />
                <stop offset="95%" stopColor={MERCHANT_THEME_COLORS.chartWarm} stopOpacity={0.02} />
              </linearGradient>
            </defs>
            <CartesianGrid stroke={MERCHANT_THEME_COLORS.chartGrid} strokeOpacity={0.55} strokeDasharray="3 3" vertical={false} />
            <XAxis
              dataKey="label"
              stroke={MERCHANT_THEME_COLORS.textMuted}
              fontSize={11}
              tickLine={false}
              axisLine={false}
              interval="preserveStartEnd"
              minTickGap={24}
              tickMargin={6}
            />
            <YAxis
              stroke={MERCHANT_THEME_COLORS.textMuted}
              fontSize={11}
              width={48}
              tickMargin={6}
              tickLine={false}
              axisLine={false}
              tickFormatter={v => compact.format(Number(v))}
            />
            <Tooltip
              cursor={{ stroke: MERCHANT_THEME_COLORS.chartWarm, strokeWidth: 1, strokeDasharray: '4 4' }}
              content={({ active, payload }) => {
                if (!active || !payload?.length) return null;
                const datum = payload[0]?.payload as ChartDatum | undefined;
                if (!datum) return null;
                return (
                  <div
                    dir={isAr ? 'rtl' : 'ltr'}
                    className="rounded-lg border border-[var(--merchant-border-strong)] bg-[var(--merchant-surface-elevated)] px-3 py-2 text-xs shadow-md"
                  >
                    <p className="mb-1 font-semibold text-[var(--merchant-text-primary)]">{datum.fullDate}</p>
                    <p className="flex items-center justify-between gap-4 text-[var(--merchant-text-secondary)]">
                      <span className="inline-flex items-center gap-1.5">
                        <span className="size-2 rounded-full bg-[var(--merchant-accent-amber)]" aria-hidden="true" />
                        <span>{isAr ? 'الفترة الحالية' : 'Current'}</span>
                      </span>
                      <bdi dir="ltr" className="font-semibold text-[var(--merchant-text-primary)] tabular-nums">
                        {formatVal(datum.value)}
                      </bdi>
                    </p>
                    {datum.prevValue !== null && (
                      <p className="mt-0.5 flex items-center justify-between gap-4 text-[var(--merchant-text-secondary)]">
                        <span className="inline-flex items-center gap-1.5">
                          <span className="size-2 rounded-full bg-[var(--merchant-chart-compare)]" aria-hidden="true" />
                          <span>{isAr ? 'الفترة السابقة' : 'Previous'}</span>
                        </span>
                        <bdi dir="ltr" className="font-medium text-[var(--merchant-text-muted)] tabular-nums">
                          {formatVal(datum.prevValue)}
                        </bdi>
                      </p>
                    )}
                  </div>
                );
              }}
            />
            {hasPrevious && (
              <Area
                type="monotone"
                dataKey="prevValue"
                stroke={MERCHANT_THEME_COLORS.chartCompare}
                strokeWidth={1.5}
                strokeDasharray="4 4"
                fill="none"
                dot={false}
                activeDot={{ r: 3, fill: MERCHANT_THEME_COLORS.chartCompare, stroke: MERCHANT_THEME_COLORS.surface, strokeWidth: 1.5 }}
                isAnimationActive={false}
              />
            )}
            <Area
              type="monotone"
              dataKey="value"
              stroke={MERCHANT_THEME_COLORS.chartWarm}
              strokeWidth={2}
              fill="url(#rfWarmArea)"
              dot={false}
              activeDot={{ r: 4, fill: MERCHANT_THEME_COLORS.chartWarm, stroke: MERCHANT_THEME_COLORS.surface, strokeWidth: 2 }}
              isAnimationActive={false}
            />
          </AreaChart>
        </ResponsiveContainer>
      </div>

      {/* Compact legend */}
      <div className="flex flex-wrap items-center gap-4 text-[11px] text-muted-foreground">
        <span className="inline-flex items-center gap-1.5">
          <span className="size-2 rounded-full bg-[var(--merchant-accent-amber)]" aria-hidden="true" />
          <span>{isAr ? 'الفترة الحالية' : 'Current period'}</span>
        </span>
        {hasPrevious && (
          <span className="inline-flex items-center gap-1.5">
            <span className="h-0.5 w-3 border-t border-dashed border-[var(--merchant-chart-compare)]" aria-hidden="true" />
            <span>{isAr ? 'الفترة السابقة' : 'Previous period'}</span>
          </span>
        )}
      </div>
    </div>
  );
}
