import { formatNumber } from '@/lib/format';

export interface OrderDistributionSegment {
  key: string;
  label: string;
  count: number;
  color: string;
  href?: string;
}

interface MerchantOrderDonutChartProps {
  segments: OrderDistributionSegment[];
  totalOrders: number;
  locale: string;
  isAr: boolean;
  onSelectSegment?: (segment: OrderDistributionSegment) => void;
}

const SIZE = 168;
const STROKE = 20;
const RADIUS = (SIZE - STROKE) / 2;
const CIRCUMFERENCE = 2 * Math.PI * RADIUS;

export function MerchantOrderDonutChart({
  segments,
  totalOrders,
  locale,
  isAr,
  onSelectSegment,
}: MerchantOrderDonutChartProps) {
  const activeSegments = segments.filter(s => s.count > 0);
  const denom = activeSegments.reduce((acc, s) => acc + s.count, 0);

  let cumulativePercent = 0;

  return (
    <div className="flex flex-col items-center gap-5 sm:flex-row sm:items-center sm:justify-between">
      <div className="relative shrink-0">
        <svg
          width={SIZE}
          height={SIZE}
          viewBox={`0 0 ${SIZE} ${SIZE}`}
          className="-rotate-90"
          role="img"
          aria-label={isAr ? 'توزيع الطلبات حسب الحالة' : 'Order status distribution'}
        >
          <circle
            cx={SIZE / 2}
            cy={SIZE / 2}
            r={RADIUS}
            fill="transparent"
            stroke="var(--merchant-border)"
            strokeOpacity="0.55"
            strokeWidth={STROKE}
          />
          {denom > 0 &&
            activeSegments.map(seg => {
              const fraction = seg.count / denom;
              const dashLength = Math.max(0, fraction * CIRCUMFERENCE - 2);
              const dashOffset = -cumulativePercent * CIRCUMFERENCE;
              cumulativePercent += fraction;
              return (
                <circle
                  key={seg.key}
                  cx={SIZE / 2}
                  cy={SIZE / 2}
                  r={RADIUS}
                  fill="transparent"
                  stroke={seg.color}
                  strokeWidth={STROKE}
                  strokeDasharray={`${dashLength} ${CIRCUMFERENCE}`}
                  strokeDashoffset={dashOffset}
                  strokeLinecap="butt"
                  className={onSelectSegment ? 'cursor-pointer transition-opacity hover:opacity-80' : undefined}
                  onClick={() => onSelectSegment?.(seg)}
                />
              );
            })}
        </svg>

        <div className="pointer-events-none absolute inset-0 flex flex-col items-center justify-center text-center">
          <span className="text-2xl font-extrabold tracking-tight text-foreground">
            {formatNumber(totalOrders, locale)}
          </span>
          <span className="text-xs font-medium text-muted-foreground">
            {isAr ? 'إجمالي الطلبات' : 'Total Orders'}
          </span>
        </div>
      </div>

      <ul className="w-full min-w-0 flex-1 space-y-2 text-sm">
        {segments.map(seg => {
          const pct = denom > 0 ? Math.round((seg.count / denom) * 100) : 0;
          return (
            <li key={seg.key}>
              <button
                type="button"
                onClick={() => onSelectSegment?.(seg)}
                className="flex w-full items-center justify-between gap-2 rounded-lg px-2.5 py-1.5 text-start transition-colors hover:bg-accent/10"
              >
                <span className="flex min-w-0 items-center gap-2">
                  <span
                    className="size-2.5 shrink-0 rounded-full"
                    style={{ backgroundColor: seg.color }}
                    aria-hidden="true"
                  />
                  <span className="truncate font-medium text-foreground">{seg.label}</span>
                </span>
                <span className="shrink-0 font-mono text-muted-foreground">
                  {pct}% ({formatNumber(seg.count, locale)})
                </span>
              </button>
            </li>
          );
        })}
      </ul>
    </div>
  );
}
