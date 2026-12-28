import { cn } from 'cn';
import { formatNumber } from '@/lib/format';
import { MerchantChartMarker } from './MerchantChartParts';

export interface MerchantCategorySegment {
  key: string;
  label: string;
  value: number;
  color: string;
  formattedValue?: string;
}

export interface MerchantCategoryBarProps {
  segments: MerchantCategorySegment[];
  locale: string;
  isAr: boolean;
  ariaLabel?: string;
  showLegend?: boolean;
  compactLegend?: boolean;
  striped?: boolean;
  heightClass?: string;
  className?: string;
}

/**
 * Tremor CategoryBar-inspired segmented distribution bar with compact legend.
 * Clean, high-contrast alternative to crowded pie/donut charts for order states
 * and payment method splits.
 */
export function MerchantCategoryBar({
  segments,
  locale,
  isAr,
  ariaLabel,
  showLegend = true,
  compactLegend = true,
  striped = false,
  heightClass = 'h-2.5',
  className,
}: MerchantCategoryBarProps) {
  const nonNegative = segments.map(s => ({ ...s, value: Math.max(0, s.value) }));
  const total = nonNegative.reduce((sum, s) => sum + s.value, 0);
  const activeSegments = nonNegative.filter(s => s.value > 0);

  const computedAriaLabel =
    ariaLabel ??
    (activeSegments.length > 0
      ? activeSegments
          .map(s => {
            const pct = total > 0 ? Math.round((s.value / total) * 100) : 0;
            return `${s.label}: ${s.formattedValue ?? formatNumber(s.value, locale)} (${formatNumber(pct, locale)}%)`;
          })
          .join(isAr ? '، ' : ', ')
      : isAr
        ? 'لا توجد بيانات للتوزيع'
        : 'No distribution data');

  return (
    <div className={cn('space-y-2.5', className)}>
      <div
        role="img"
        aria-label={computedAriaLabel}
        className={cn(
          'flex w-full gap-0.5 overflow-hidden rounded-full bg-[var(--merchant-surface-active)]/80 p-0.5',
          heightClass
        )}
      >
        {total <= 0 ? (
          <div className="h-full w-full rounded-full bg-border/60" />
        ) : (
          activeSegments.map(segment => (
            <div
              key={segment.key}
              className="h-full origin-left rounded-full transition-transform duration-300 motion-reduce:transition-none first:rounded-s-full last:rounded-e-full rtl:origin-right"
              style={{
                width: `${(segment.value / total) * 100}%`,
                backgroundColor: segment.color,
                backgroundImage: striped
                  ? 'repeating-linear-gradient(135deg, transparent 0 6px, rgba(255, 255, 255, 0.2) 6px 10px)'
                  : undefined,
              }}
              title={`${segment.label}: ${segment.formattedValue ?? formatNumber(segment.value, locale)}`}
            />
          ))
        )}
      </div>

      {showLegend && nonNegative.length > 0 && (
        <ul
          className={cn(
            'flex flex-wrap items-center gap-y-1.5 text-[11px]',
            compactLegend ? 'gap-x-3.5' : 'grid grid-cols-2 gap-x-4 sm:grid-cols-3'
          )}
        >
          {nonNegative.map(segment => {
            const pct = total > 0 ? Math.round((segment.value / total) * 100) : 0;
            return (
              <li key={segment.key} className="inline-flex min-w-0 items-center gap-1.5">
                <MerchantChartMarker color={segment.color} shape={striped ? 'square' : 'dot'} />
                <span className="truncate text-[var(--merchant-text-secondary)]">
                  {segment.label}
                </span>
                <bdi
                  dir="ltr"
                  className="shrink-0 font-semibold text-foreground tabular-nums"
                >
                  {segment.formattedValue ?? formatNumber(segment.value, locale)}
                </bdi>
                <span className="shrink-0 text-[var(--merchant-text-muted)] tabular-nums">
                  ({formatNumber(pct, locale)}%)
                </span>
              </li>
            );
          })}
        </ul>
      )}
    </div>
  );
}
