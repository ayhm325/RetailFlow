import { useEffect, useState } from 'react';
import { formatDateTime, formatNumber } from '@/lib/format';
import { MERCHANT_THEME_COLORS } from '../merchant-theme-colors';

/**
 * Semantic RetailFlow Warm Editorial + Emerald series palette for Recharts &
 * Tremor-style primitives. Uses high-contrast tokens aligned with
 * merchant-workspace.css (zero default blue Tremor palette).
 */
export const RETAILFLOW_CHART_COLORS = {
  warm: MERCHANT_THEME_COLORS.chartWarm,
  emerald: '#2C7A56',
  emeraldInk: '#165238',
  charcoal: MERCHANT_THEME_COLORS.chartAccent,
  gold: '#9E6A1A',
  goldLight: '#E8C98A',
  info: '#1C4E6B',
  danger: '#B83A2D',
  compare: MERCHANT_THEME_COLORS.chartCompare,
  grid: MERCHANT_THEME_COLORS.chartGrid,
  textMuted: MERCHANT_THEME_COLORS.textMuted,
  surface: MERCHANT_THEME_COLORS.surface,
  neutral: '#7C7062',
} as const;

export function createCompactNumberFormatter(locale: string): Intl.NumberFormat {
  const numberLocale = locale.includes('-u-') ? locale : `${locale}-u-nu-latn`;
  return new Intl.NumberFormat(numberLocale, {
    notation: 'compact',
    maximumFractionDigits: 1,
  });
}

export function formatChartDateLabel(
  isoDate: string,
  locale: string,
  interval: string = 'daily',
  includeYear: boolean = false
): string {
  if (!isoDate) return '';
  const d = new Date(isoDate.includes('T') ? isoDate : `${isoDate}T00:00:00Z`);
  if (Number.isNaN(d.getTime())) return isoDate;

  if (interval === 'monthly') {
    return formatDateTime(d, locale, {
      month: 'short',
      ...(includeYear ? { year: 'numeric' } : {}),
      timeZone: 'UTC',
    });
  }

  return formatDateTime(d, locale, {
    day: 'numeric',
    month: 'short',
    ...(includeYear ? { year: 'numeric' } : {}),
    timeZone: 'UTC',
  });
}

export function computeSeriesAverage(values: number[]): number | null {
  const finite = values.filter(v => Number.isFinite(v));
  if (finite.length < 2) return null;
  const sum = finite.reduce((acc, v) => acc + v, 0);
  const avg = sum / finite.length;
  return avg > 0 ? avg : null;
}

export function formatDeltaPercent(
  current: number,
  previous: number | null | undefined,
  locale: string
): { percent: number; text: string; tone: 'positive' | 'negative' | 'neutral' } | null {
  if (previous === null || previous === undefined || previous === 0) return null;
  const pct = ((current - previous) / Math.abs(previous)) * 100;
  const rounded = Math.round(pct * 10) / 10;
  const tone = rounded > 0 ? 'positive' : rounded < 0 ? 'negative' : 'neutral';
  return {
    percent: rounded,
    text: `${rounded > 0 ? '+' : ''}${formatNumber(rounded, locale)}%`,
    tone,
  };
}

export function usePrefersReducedMotion(): boolean {
  const [reduced, setReduced] = useState(false);

  useEffect(() => {
    if (typeof window === 'undefined' || typeof window.matchMedia !== 'function') return;
    const mq = window.matchMedia('(prefers-reduced-motion: reduce)');
    const update = () => setReduced(mq.matches);
    update();
    mq.addEventListener?.('change', update);
    return () => mq.removeEventListener?.('change', update);
  }, []);

  return reduced;
}
