import { useId, useMemo } from 'react';
import { Area, AreaChart, ResponsiveContainer } from 'recharts';
import { cn } from 'cn';
import { RETAILFLOW_CHART_COLORS, usePrefersReducedMotion } from './chart-utils';

export type MerchantSparklineTone = 'warm' | 'emerald' | 'info' | 'featured';

export interface MerchantSparklineProps {
  data: number[];
  tone?: MerchantSparklineTone;
  height?: number;
  className?: string;
}

const TONE_COLOR: Record<MerchantSparklineTone, string> = {
  warm: RETAILFLOW_CHART_COLORS.warm,
  emerald: RETAILFLOW_CHART_COLORS.emerald,
  info: RETAILFLOW_CHART_COLORS.info,
  featured: RETAILFLOW_CHART_COLORS.goldLight,
};

/**
 * Tremor SparkAreaChart-inspired minimalist trend sparkline for KPI cards.
 * Decorative companion (aria-hidden) with zero axes/grid and smooth vertical gradient.
 */
export function MerchantSparkline({
  data,
  tone = 'warm',
  height = 38,
  className,
}: MerchantSparklineProps) {
  const gradientId = useId();
  const prefersReducedMotion = usePrefersReducedMotion();
  const color = TONE_COLOR[tone];

  const chartData = useMemo(
    () =>
      data
        .filter(v => Number.isFinite(v))
        .map((value, idx) => ({ idx, value })),
    [data]
  );

  // Need at least 2 points for a meaningful sparkline trend
  if (chartData.length < 2) return null;

  return (
    <div
      aria-hidden="true"
      dir="ltr"
      className={cn('w-full min-w-0 shrink-0 overflow-hidden', className)}
      style={{ height }}
    >
      <ResponsiveContainer width="100%" height="100%">
        <AreaChart
          data={chartData}
          margin={{ top: 3, right: 2, left: 2, bottom: 2 }}
          accessibilityLayer={false}
        >
          <defs>
            <linearGradient id={gradientId} x1="0" y1="0" x2="0" y2="1">
              <stop offset="0%" stopColor={color} stopOpacity={tone === 'featured' ? 0.34 : 0.24} />
              <stop offset="100%" stopColor={color} stopOpacity={0} />
            </linearGradient>
          </defs>
          <Area
            type="monotone"
            dataKey="value"
            stroke={color}
            strokeWidth={1.75}
            fill={`url(#${gradientId})`}
            dot={false}
            activeDot={false}
            isAnimationActive={!prefersReducedMotion}
            animationDuration={450}
          />
        </AreaChart>
      </ResponsiveContainer>
    </div>
  );
}
