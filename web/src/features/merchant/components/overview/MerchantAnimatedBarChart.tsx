import { useMemo, useState } from 'react';
import { motion, useReducedMotion } from 'motion/react';
import type { DailySalesPointDto } from '@/api/contracts';
import { formatMoneyAmount, formatNumber } from '@/lib/format';
import type { SalesChartMetric } from './MerchantSalesAreaChart';

export interface MerchantAnimatedBarChartProps {
  data: DailySalesPointDto[];
  currencyCode: string;
  locale: string;
  isAr: boolean;
  metric: SalesChartMetric;
  chartInterval?: string;
  compact?: boolean;
}

export function MerchantAnimatedBarChart({
  data,
  currencyCode,
  locale,
  isAr,
  metric,
  chartInterval = 'daily',
  compact = false,
}: MerchantAnimatedBarChartProps) {
  const prefersReduced = useReducedMotion();
  const [selectedIdx, setSelectedIdx] = useState<number | null>(null);

  const points = useMemo(() => {
    const slice = compact ? data.slice(-10) : data;
    return slice.map(pt => {
      const val = Math.max(0, metric === 'orders' ? pt.ordersCount : pt.salesAmount);
      return { raw: pt, value: val };
    });
  }, [data, compact, metric]);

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
      return new Intl.DateTimeFormat(locale, {
        year: 'numeric',
        month: 'short',
        timeZone: 'UTC',
      }).format(d);
    }
    return new Intl.DateTimeFormat(locale, {
      month: 'short',
      day: 'numeric',
      timeZone: 'UTC',
    }).format(d);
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
    <div
      className={`flex flex-col justify-between rounded-xl border border-border/80 bg-[var(--merchant-background)]/75 ${
        compact ? 'gap-2.5 p-3' : 'h-full gap-3 p-4'
      }`}
    >
      {/* Animated Live Readout + Peak Pill */}
      <div className="flex flex-wrap items-center justify-between gap-2">
        <div className="flex items-baseline gap-2">
          <motion.span
            key={`${activeIdx}-${activePoint?.value ?? 0}`}
            initial={prefersReduced ? false : { opacity: 0.4, y: 4 }}
            animate={{ opacity: 1, y: 0 }}
            transition={{ duration: 0.2 }}
            className={`${
              compact ? 'text-base' : 'text-xl'
            } font-bold tracking-tight text-foreground tabular-nums`}
          >
            <bdi dir="ltr">{activePoint ? formatVal(activePoint.value) : '—'}</bdi>
          </motion.span>
          {activePoint && (
            <span className="rounded-full border border-[var(--merchant-primary)]/35 bg-[var(--merchant-primary-soft)] px-2 py-0.5 text-[11px] font-semibold text-[var(--merchant-primary-hover)]">
              {formatBucketDate(activePoint.raw.date)}
            </span>
          )}
        </div>

        {!compact && peakPoint && peakPoint.value > 0 && (
          <span className="inline-flex items-center gap-1.5 rounded-full border border-border bg-[var(--merchant-surface)] px-2.5 py-0.5 text-[11px] text-[var(--merchant-text-secondary)]">
            <span className="size-1.5 rounded-full bg-[var(--merchant-accent-gold)]" aria-hidden="true" />
            <span>{isAr ? 'الذروة:' : 'Peak:'}</span>
            <bdi dir="ltr" className="font-semibold text-foreground tabular-nums">
              {formatVal(peakPoint.value)}
            </bdi>
          </span>
        )}
      </div>

      {/* Glowing Capsule Column-Track Visualizer */}
      <div
        role="listbox"
        aria-label={
          metric === 'orders'
            ? (isAr ? 'مخطط أعمدة الطلبات اليومية' : 'Daily orders column chart')
            : (isAr ? 'مخطط أعمدة المبيعات اليومية' : 'Daily sales column chart')
        }
        className={`relative flex items-end gap-1.5 px-1 ${
          compact ? 'h-16' : 'h-36'
        }`}
      >
        {points.map((pt, idx) => {
          const pct = pt.value > 0 ? Math.max(12, Math.round((pt.value / maxVal) * 100)) : 5;
          const isActive = idx === activeIdx;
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
              onMouseEnter={() => setSelectedIdx(idx)}
              onFocus={() => setSelectedIdx(idx)}
              onClick={() => setSelectedIdx(idx)}
              className="group relative flex h-full max-w-[28px] min-w-[8px] flex-1 items-end justify-center overflow-hidden rounded-lg border-0 bg-[#141B17]/90 p-0 shadow-[inset_0_0_0_1px_rgba(48,62,53,0.45)] focus-visible:outline-2 focus-visible:outline-offset-2 focus-visible:outline-[var(--merchant-primary)]"
            >
              {/* Animated Rising Column Fill */}
              <motion.span
                initial={prefersReduced ? false : { height: '0%', opacity: 0.35 }}
                animate={{
                  height: `${pct}%`,
                  opacity: 1,
                }}
                whileHover={prefersReduced ? undefined : { scaleY: 1.04 }}
                transition={{
                  type: 'spring',
                  stiffness: 230,
                  damping: 20,
                  delay: prefersReduced ? 0 : Math.min(idx * 0.025, 0.38),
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

      {/* X-axis start/mid/end labels */}
      {!compact && points.length > 1 && (
        <div className="flex items-center justify-between text-[11px] text-[var(--merchant-text-muted)]">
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
