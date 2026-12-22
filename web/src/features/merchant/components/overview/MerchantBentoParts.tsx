import { useId, type ReactNode } from 'react';
import { Info } from 'lucide-react';

export type BentoTone = 'primary' | 'gold' | 'info' | 'warning' | 'danger';

export function BentoInfoHint({ title, label }: { title: string; label: string }) {
  return (
    <span role="img" title={title} aria-label={label} className="text-muted-foreground/80">
      <Info className="size-3.5" aria-hidden="true" />
    </span>
  );
}

export function BentoIconOrb({
  icon,
  tone,
  size = 'md',
}: {
  icon: ReactNode;
  tone: BentoTone;
  size?: 'md' | 'lg';
}) {
  return (
    <span className="rf-bento-orb" data-tone={tone} data-size={size}>
      {icon}
    </span>
  );
}

/** Decorative trend line drawn from real series values; hidden from assistive tech. */
export function BentoSparkline({
  values,
  tone = 'primary',
  className,
}: {
  values: number[];
  tone?: BentoTone;
  className?: string;
}) {
  const gradientId = useId();
  if (values.length < 2) return null;

  const width = 100;
  const height = 32;
  const max = Math.max(...values);
  const min = Math.min(...values);
  const range = max - min || 1;
  const points = values.map((v, i) => [
    (i / (values.length - 1)) * width,
    height - 2 - ((v - min) / range) * (height - 4),
  ]);
  const line = points.map(([x, y], i) => `${i === 0 ? 'M' : 'L'}${x.toFixed(2)},${y.toFixed(2)}`).join(' ');
  const area = `${line} L${width},${height} L0,${height} Z`;

  return (
    <svg
      className={`rf-bento-spark ${className ?? ''}`.trim()}
      data-tone={tone}
      viewBox={`0 0 ${width} ${height}`}
      preserveAspectRatio="none"
      aria-hidden="true"
      focusable="false"
    >
      <defs>
        <linearGradient id={gradientId} x1="0" y1="0" x2="0" y2="1">
          <stop offset="0%" stopColor="currentColor" stopOpacity="0.38" />
          <stop offset="100%" stopColor="currentColor" stopOpacity="0" />
        </linearGradient>
      </defs>
      <path d={area} fill={`url(#${gradientId})`} />
      <path className="rf-bento-spark__line" d={line} pathLength={1} />
    </svg>
  );
}

export interface BentoKpiTileProps {
  testId: string;
  title: string;
  hintTitle: string;
  hintLabel: string;
  icon: ReactNode;
  tone: BentoTone;
  value: ReactNode;
  trend: ReactNode;
  spark?: number[];
}

export function BentoKpiTile({
  testId,
  title,
  hintTitle,
  hintLabel,
  icon,
  tone,
  value,
  trend,
  spark,
}: BentoKpiTileProps) {
  return (
    <div
      data-testid={testId}
      data-tone={tone}
      className="rf-bento-kpi flex h-full flex-col justify-between gap-2 text-start"
    >
      <div className="flex items-start justify-between gap-2">
        <div className="flex items-center gap-1.5">
          <span className="rf-bento-eyebrow">{title}</span>
          <BentoInfoHint title={hintTitle} label={hintLabel} />
        </div>
        <BentoIconOrb icon={icon} tone={tone} />
      </div>

      <div className="rf-bento-kpi__value">{value}</div>

      <div className="flex items-end justify-between gap-3">
        <div className="shrink-0">{trend}</div>
        {spark && spark.length > 1 && (
          <BentoSparkline values={spark} tone={tone} className="rf-bento-kpi__spark" />
        )}
      </div>
    </div>
  );
}
