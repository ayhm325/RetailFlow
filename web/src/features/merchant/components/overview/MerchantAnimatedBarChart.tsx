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
  const [hoveredIdx, setHoveredIdx] = useState<number | null>(null);
  const dataKey = `${data.length}:${data[0]?.date ?? ''}:${data[data.length - 1]?.date ?? ''}:${metric}`;
  const selectedIdx = selection.key === dataKey ? selection.idx : null;
  const setSelectedIdx = (idx: number) => setSelection({ key: dataKey, idx });

  const points = useMemo(() => {
    return data.map((pt, idx) => {
      const val = Math.max(0, metric === 'orders' ? pt.ordersCount : pt.salesAmount);
      const prevRaw = previousData?.[idx] ?? null;
      const prevVal = prevRaw
        ? Math.max(0, metric === 'orders' ? prevRaw.ordersCount : prevRaw.salesAmount)
        : null;
      return { raw: pt, value: val, prevRaw, prevValue: prevVal };
    });
  }, [data, previousData, metric]);

  const maxVal = useMemo(
    () => Math.max(1, ...points.map(p => p.value)),
    [points]
  );

  const peakPoint = useMemo(() => {
    if (points.length === 0) return null;
    return points.reduce((best, cur) => (cur.value > best.value ? cur : best), points[0]);
  }, [points]);

  const activeIdx =
    selectedIdx !== null && selectedIdx < points.length
      ? selectedIdx
      : Math.max(0, points.length - 1);
  const activePoint = points[activeIdx] ?? null;

  const formatBucketDate = (isoDate: string) => {
    if (!isoDate) return '';
    const d = new Date(`${isoDate}T00:00:00Z`);
    if (Number.isNaN(d.getTime())) return isoDate;
    if (chartInterval === 'monthly') {
      return formatDateTime(d, locale, {
        year: 'numeric',
        month: 'short',
        timeZone: 'UTC',
      });
    }
    return formatDateTime(d, locale, {
      month: 'short',
      day: 'numeric',
      timeZone: 'UTC',
    });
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

  return (
    <div className="flex h-full min-w-0 flex-col justify-between gap-3 rounded-xl border border-border/80 bg-[var(--merchant-background)]/75 p-4">
      {/* Animated Live Readout + Comparison + Peak Pill */}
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

      {/* Plot Area with Subtle Horizontal Grid Lines */}
      <div className="relative flex min-h-[156px] min-w-0 flex-1 flex-col justify-end">
        {/* Horizontal reference grid lines */}
        <div
          aria-hidden="true"
          className="pointer-events-none absolute inset-0 flex flex-col justify-between py-1"
        >
          {[1, 0.5, 0].map(ratio => (
            <div key={ratio} className="flex items-center gap-2">
              <span className="w-10 shrink-0 text-end font-mono text-[10px] text-[var(--merchant-text-muted)]/80 tabular-nums">
                {ratio === 0
                  ? '0'
                  : metric === 'orders'
                    ? formatNumber(Math.round(maxVal * ratio), locale)
                    : formatNumber(Math.round(maxVal * ratio), locale)}
              </span>
              <span className="h-px flex-1 border-t border-dashed border-border/45" />
            </div>
          ))}
        </div>

        {/* Glowing Capsule Column-Track Visualizer */}
        <div
          role="listbox"
          aria-label={
            metric === 'orders'
              ? (isAr ? 'مخطط أعمدة الطلبات اليومية' : 'Daily orders column chart')
              : (isAr ? 'مخطط أعمدة المبيعات اليومية' : 'Daily sales column chart')
          }
          className={`relative z-10 flex h-36 w-full min-w-0 items-end ps-12 pe-1 pb-1 ${
            points.length > 45 ? 'gap-[2px] overflow-x-auto pb-2' : 'gap-[3px] sm:gap-1'
          }`}
        >
          {points.map((pt, idx) => {
            const pct = pt.value > 0 ? Math.max(10, Math.round((pt.value / maxVal) * 100)) : 4;
            const isActive = idx === activeIdx;
            const isHovered = idx === hoveredIdx;
            const isLatest = idx === points.length - 1;
            const labelText = `${formatBucketDate(pt.raw.date)}: ${formatVal(pt.value)}`;

            return (
              <button
                key={pt.raw.date || idx}
                type="button"
                role="option"
                aria-selected={isActive}
                aria-label={labelText}
                title={labelText}
                onMouseEnter={() => {
                  setSelectedIdx(idx);
                  setHoveredIdx(idx);
                }}
                onMouseLeave={() => setHoveredIdx(null)}
                onFocus={() => {
                  setSelectedIdx(idx);
                  setHoveredIdx(idx);
                }}
                onBlur={() => setHoveredIdx(null)}
                onClick={() => setSelectedIdx(idx)}
                className={`group relative flex h-full ${
                  points.length > 45 ? 'min-w-[5px] shrink-0' : 'min-w-[3px]'
                } max-w-[36px] flex-1 items-end justify-center overflow-visible rounded-lg border-0 bg-[#141B17]/90 p-0 shadow-[inset_0_0_0_1px_rgba(48,62,53,0.45)] focus-visible:outline-2 focus-visible:outline-offset-2 focus-visible:outline-[var(--merchant-primary)]`}
              >
                {isHovered && (
                  <span
                    role="tooltip"
                    className="pointer-events-none absolute -top-7 z-20 whitespace-nowrap rounded-md border border-border bg-[var(--merchant-surface-elevated)] px-2 py-0.5 text-[10px] font-semibold text-foreground shadow-md"
                  >
                    {formatBucketDate(pt.raw.date)} · <bdi dir="ltr">{formatVal(pt.value)}</bdi>
                  </span>
                )}

                {/* Animated Rising Column Fill */}
                <motion.span
                  initial={prefersReduced ? false : { height: '0%', opacity: 0.35 }}
                  animate={{
                    height: `${pct}%`,
                    opacity: 1,
                  }}
                  whileHover={prefersReduced ? undefined : { scaleY: 1.03 }}
                  transition={{
                    type: 'spring',
                    stiffness: 230,
                    damping: 20,
                    delay: prefersReduced ? 0 : Math.min(idx * 0.02, 0.35),
                  }}
                  style={{ transformOrigin: 'bottom' }}
                  className={`relative w-full rounded-t-lg transition-colors duration-200 ${
                    pt.value === 0
                      ? 'bg-[#303E35]/60 group-hover:bg-[#77857B]/60'
                      : isActive
                        ? 'bg-gradient-to-t from-[#183D2E] via-[#35B985] to-[#72C6B4] shadow-[0_0_16px_rgba(73,204,152,0.45)]'
                        : 'bg-gradient-to-t from-[#183D2E]/90 via-[#2a9c6e] to-[#35B985] opacity-80 group-hover:opacity-100'
                  }`}
                >
                  {/* Luminous top cap */}
                  {pt.value > 0 && (
                    <span
                      aria-hidden="true"
                      className={`absolute inset-x-0 top-0 h-1 rounded-t-lg ${
                        isActive ? 'bg-[#F0F4EF]' : 'bg-[#72C6B4]/90'
                      }`}
                    />
                  )}

                  {/* Pulsing live beacon on the latest non-zero column */}
                  {isLatest && pt.value > 0 && !prefersReduced && (
                    <motion.span
                      aria-hidden="true"
                      animate={{ scale: [1, 1.45, 1], opacity: [0.85, 0.25, 0.85] }}
                      transition={{ duration: 2.2, repeat: Infinity, ease: 'easeInOut' }}
                      className="absolute inset-x-1 top-0.5 h-1 rounded-full bg-[#49CC98]"
                    />
                  )}
                </motion.span>
              </button>
            );
          })}
        </div>
      </div>

      {/* X-axis start/mid/end labels */}
      {points.length > 1 && (
        <div className="flex items-center justify-between ps-12 text-[11px] text-[var(--merchant-text-muted)] tabular-nums">
          <span>{formatBucketDate(points[0].raw.date)}</span>
          {points.length >= 5 && (
            <span>{formatBucketDate(points[Math.floor(points.length / 2)].raw.date)}</span>
          )}
          <span>{formatBucketDate(points[points.length - 1].raw.date)}</span>
        </div>
      )}
    </div>
  );
}
