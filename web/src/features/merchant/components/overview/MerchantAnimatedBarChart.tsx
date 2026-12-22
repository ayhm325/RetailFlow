import { useMemo, useState } from 'react';
import { motion, useReducedMotion } from 'motion/react';
import type { DailySalesPointDto } from '@/api/contracts';
import { formatDateTime, formatMoneyAmount, formatNumber } from '@/lib/format';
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

/** Columns with direct value labels and previous-period ghost bars; no axes or gridlines. */
export function MerchantAnimatedBarChart({
  data,
  previousData,
  currencyCode,
  locale,
  isAr,
  metric,
  chartInterval = 'daily',
}: MerchantAnimatedBarChartProps) {
  const prefersReduced = useReducedMotion();
  const [selection, setSelection] = useState<{ key: string; idx: number | null }>({ key: '', idx: null });
  const dataKey = `${data.length}:${data[0]?.date ?? ''}:${data[data.length - 1]?.date ?? ''}:${metric}`;
  const selectedIdx = selection.key === dataKey ? selection.idx : null;
  const setSelectedIdx = (idx: number) => setSelection({ key: dataKey, idx });

  const points = useMemo(() => {
    return data
      .map((pt, idx) => {
        const val = Math.max(0, metric === 'orders' ? pt.ordersCount : pt.salesAmount);
        const prevRaw = previousData?.[idx] ?? null;
        const prevVal = prevRaw
          ? Math.max(0, metric === 'orders' ? prevRaw.ordersCount : prevRaw.salesAmount)
          : null;
        return { raw: pt, value: val, prevRaw, prevValue: prevVal };
      })
      .reverse();
  }, [data, previousData, metric]);

  const hasPrevious = points.some(p => p.prevValue !== null);
  const maxVal = useMemo(
    () => Math.max(1, ...points.map(p => Math.max(p.value, p.prevValue ?? 0))),
    [points]
  );

  const peakPoint = useMemo(() => {
    if (points.length === 0) return null;
    return points.reduce((best, cur) => (cur.value > best.value ? cur : best), points[0]);
  }, [points]);

  const activeIdx =
    selectedIdx !== null && selectedIdx < points.length
      ? selectedIdx
      : 0;
  const activePoint = points[activeIdx] ?? null;

  const numberLocale = locale.includes('-u-') ? locale : `${locale}-u-nu-latn`;
  const compact = useMemo(
    () => new Intl.NumberFormat(numberLocale, { notation: 'compact', maximumFractionDigits: 1 }),
    [numberLocale]
  );

  const toDate = (isoDate: string) => {
    const d = new Date(`${isoDate}T00:00:00Z`);
    return Number.isNaN(d.getTime()) ? null : d;
  };

  const formatBucketDate = (isoDate: string) => {
    if (!isoDate) return '';
    const d = toDate(isoDate);
    if (!d) return isoDate;
    if (chartInterval === 'monthly') {
      return formatDateTime(d, locale, { year: 'numeric', month: 'short', timeZone: 'UTC' });
    }
    return formatDateTime(d, locale, { month: 'short', day: 'numeric', timeZone: 'UTC' });
  };

  const formatTick = (isoDate: string) => {
    const d = toDate(isoDate);
    if (!d) return { top: isoDate, bottom: '' };
    if (chartInterval === 'monthly') {
      return {
        top: formatDateTime(d, locale, { month: 'short', timeZone: 'UTC' }),
        bottom: formatDateTime(d, locale, { year: '2-digit', timeZone: 'UTC' }),
      };
    }
    if (chartInterval === 'weekly') {
      return {
        top: formatDateTime(d, locale, { day: 'numeric', timeZone: 'UTC' }),
        bottom: formatDateTime(d, locale, { month: 'short', timeZone: 'UTC' }),
      };
    }
    return {
      top: formatDateTime(d, locale, { weekday: 'short', timeZone: 'UTC' }),
      bottom: formatDateTime(d, locale, { day: 'numeric', timeZone: 'UTC' }),
    };
  };

  const formatVal = (val: number) =>
    metric === 'orders'
      ? `${formatNumber(val, locale)} ${isAr ? 'طلب' : 'orders'}`
      : `${formatMoneyAmount(val, locale, currencyCode)} ${currencyCode}`;

  if (points.length === 0) {
    return (
      <div className="flex h-full items-center justify-center rounded-xl border border-border/80 bg-[var(--merchant-background)]/60 p-4 text-xs text-muted-foreground">
        {isAr ? 'لا توجد نقاط زمنية في هذه الفترة' : 'No time-series points in this range'}
      </div>
    );
  }

  const dense = points.length > 14;
  const tickStep = dense ? Math.ceil(points.length / 7) : 1;
  const showAllValues = points.length <= 10;

  return (
    <div className="rf-colchart flex h-full min-w-0 flex-col gap-3 rounded-xl p-4">
      {/* Live readout + comparison + peak */}
      <div className="flex flex-wrap items-center justify-between gap-2">
        <div className="flex flex-wrap items-baseline gap-2">
          <motion.span
            key={`${activeIdx}-${activePoint?.value ?? 0}`}
            initial={prefersReduced ? false : { opacity: 0.4, y: 4 }}
            animate={{ opacity: 1, y: 0 }}
            transition={{ duration: 0.2 }}
            className="text-xl font-bold tracking-tight text-foreground tabular-nums"
          >
            <bdi dir="ltr">{activePoint ? formatVal(activePoint.value) : '—'}</bdi>
          </motion.span>
          {activePoint && (
            <span className="rounded-full border border-[var(--merchant-primary)]/35 bg-[var(--merchant-primary-soft)] px-2 py-0.5 text-[11px] font-semibold text-[var(--merchant-primary-hover)]">
              {formatBucketDate(activePoint.raw.date)}
            </span>
          )}
          {activePoint && activePoint.prevValue !== null && (
            <span className="text-[11px] text-[var(--merchant-text-muted)] tabular-nums">
              {isAr ? 'السابق:' : 'Prev:'}{' '}
              <bdi dir="ltr" className="font-medium text-[var(--merchant-text-secondary)]">
                {formatVal(activePoint.prevValue)}
              </bdi>
            </span>
          )}
        </div>

        {peakPoint && peakPoint.value > 0 && (
          <span className="inline-flex items-center gap-1.5 rounded-full border border-border bg-[var(--merchant-surface)] px-2.5 py-0.5 text-[11px] text-[var(--merchant-text-secondary)]">
            <span className="size-1.5 rounded-full bg-[var(--merchant-accent-gold)]" aria-hidden="true" />
            <span>{isAr ? 'الذروة:' : 'Peak:'}</span>
            <bdi dir="ltr" className="font-semibold text-foreground tabular-nums">
              {formatVal(peakPoint.value)}
            </bdi>
          </span>
        )}
      </div>

      {/* Columns */}
      <div
        role="listbox"
        aria-label={
          metric === 'orders'
            ? (isAr ? 'مخطط أعمدة الطلبات اليومية' : 'Daily orders column chart')
            : (isAr ? 'مخطط أعمدة المبيعات اليومية' : 'Daily sales column chart')
        }
        className={`rf-colchart__plot flex min-h-[170px] w-full min-w-0 flex-1 items-stretch overflow-x-auto ${
          dense ? 'gap-1' : 'gap-2 sm:gap-3'
        }`}
      >
        {points.map((pt, idx) => {
          const pct = pt.value > 0 ? Math.max(6, (pt.value / maxVal) * 100) : 0;
          const prevPct =
            pt.prevValue !== null && pt.prevValue > 0 ? Math.max(4, (pt.prevValue / maxVal) * 100) : 0;
          const isActive = idx === activeIdx;
          const isPeak = peakPoint === pt && pt.value > 0;
          const showValue = pt.value > 0 && (showAllValues || isActive || isPeak);
          const showTick = idx % tickStep === 0 || idx === points.length - 1;
          const tick = formatTick(pt.raw.date);
          const formattedDate = formatBucketDate(pt.raw.date);
          const formattedVal = formatVal(pt.value);
          const compactVal = showValue ? compact.format(pt.value) : '';
          const tickLabel = showTick ? `${tick.top} ${tick.bottom}` : '';
          const datePart = tickLabel
            ? tickLabel === formattedDate
              ? tickLabel
              : `${tickLabel} (${formattedDate})`
            : formattedDate;
          const valSuffix =
            compactVal && !formattedVal.includes(compactVal)
              ? `${formattedVal} ${compactVal}`
              : formattedVal;
          const labelText = `${datePart}: ${valSuffix}`;

          return (
            <button
              key={pt.raw.date || idx}
              type="button"
              role="option"
              aria-selected={isActive}
              aria-label={labelText}
              title={labelText}
              onMouseEnter={() => setSelectedIdx(idx)}
              onFocus={() => setSelectedIdx(idx)}
              onClick={() => setSelectedIdx(idx)}
              data-active={isActive ? '' : undefined}
              className={`rf-colchart__col group flex h-full flex-1 flex-col items-center gap-1.5 ${
                dense ? 'min-w-[24px]' : 'min-w-[30px]'
              }`}
            >
              <span className="relative w-full flex-1">
                {/* Previous-period ghost */}
                {prevPct > 0 && (
                  <span
                    aria-hidden="true"
                    className="rf-colchart__ghost absolute inset-x-[8%] bottom-0"
                    style={{ height: `${prevPct}%` }}
                  />
                )}

                {/* Current value bar */}
                {pt.value > 0 ? (
                  <motion.span
                    aria-hidden="true"
                    initial={prefersReduced ? false : { height: '0%' }}
                    animate={{ height: `${pct}%` }}
                    transition={{
                      type: 'spring',
                      stiffness: 200,
                      damping: 22,
                      delay: prefersReduced ? 0 : Math.min(idx * 0.03, 0.4),
                    }}
                    className={`rf-colchart__bar absolute bottom-0 ${dense ? 'inset-x-0' : 'inset-x-[18%]'}`}
                    data-peak={isPeak ? '' : undefined}
                  />
                ) : (
                  <span aria-hidden="true" className="rf-colchart__empty absolute bottom-0 start-1/2 -translate-x-1/2 rtl:translate-x-1/2" />
                )}

                {/* Direct value label */}
                {showValue && (
                  <span
                    aria-hidden="true"
                    className="rf-colchart__value absolute inset-x-0 text-center"
                    style={{ bottom: `calc(${pct}% + 6px)` }}
                  >
                    <bdi dir="ltr">{compact.format(pt.value)}</bdi>
                  </span>
                )}
              </span>{' '}

              <span
                aria-hidden="true"
                className={`rf-colchart__tick flex h-7 flex-col items-center leading-tight ${showTick ? '' : 'invisible'}`}
              >
                <span className="text-[10px]">{tick.top}</span>{' '}
                <span className="text-[11px] font-semibold">{tick.bottom}</span>
              </span>
            </button>
          );
        })}
      </div>

      {hasPrevious && (
        <div className="flex flex-wrap items-center gap-4 text-[11px] text-[var(--merchant-text-muted)]">
          <span className="inline-flex items-center gap-1.5">
            <span className="rf-colchart__swatch" data-kind="current" aria-hidden="true" />
            {isAr ? 'الفترة الحالية' : 'Current period'}
          </span>
          <span className="inline-flex items-center gap-1.5">
            <span className="rf-colchart__swatch" data-kind="previous" aria-hidden="true" />
            {isAr ? 'الفترة السابقة' : 'Previous period'}
          </span>
        </div>
      )}
    </div>
  );
}
