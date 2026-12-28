import type { CSSProperties, ReactNode } from 'react';
import { cn } from 'cn';

export type MerchantChartMarkerShape = 'dot' | 'square' | 'dash';

export interface MerchantChartMarkerProps {
  color: string;
  shape?: MerchantChartMarkerShape;
  className?: string;
}

/**
 * Unified chart series marker shared across legends and tooltips.
 * Adapted for RetailFlow RTL/LTR and existing semantic color tokens.
 */
export function MerchantChartMarker({
  color,
  shape = 'dot',
  className,
}: MerchantChartMarkerProps) {
  if (shape === 'dash') {
    return (
      <span
        aria-hidden="true"
        className={cn('h-0.5 w-3 shrink-0 border-t border-dashed', className)}
        style={{ borderColor: color }}
      />
    );
  }

  return (
    <span
      aria-hidden="true"
      className={cn(
        'size-2 shrink-0',
        shape === 'square' ? 'rounded-[3px]' : 'rounded-full',
        className
      )}
      style={{ backgroundColor: color }}
    />
  );
}

export interface MerchantChartLegendItem {
  key: string;
  label: string;
  color: string;
  shape?: MerchantChartMarkerShape;
  value?: ReactNode;
}

export interface MerchantChartLegendProps {
  items: MerchantChartLegendItem[];
  className?: string;
}

export function MerchantChartLegend({ items, className }: MerchantChartLegendProps) {
  if (items.length === 0) return null;

  return (
    <ul
      className={cn(
        'flex flex-wrap items-center gap-x-4 gap-y-1.5 text-[11px] text-[var(--merchant-text-muted)]',
        className
      )}
    >
      {items.map(item => (
        <li key={item.key} className="inline-flex min-w-0 items-center gap-1.5">
          <MerchantChartMarker color={item.color} shape={item.shape} />
          <span className="truncate">{item.label}</span>
          {item.value !== undefined && (
            <bdi dir="ltr" className="shrink-0 font-semibold text-foreground tabular-nums">
              {item.value}
            </bdi>
          )}
        </li>
      ))}
    </ul>
  );
}

export type MerchantDetailTagTone = 'primary' | 'success' | 'warning' | 'neutral';

export interface MerchantDetailTagProps {
  children: ReactNode;
  tone?: MerchantDetailTagTone;
  color?: string;
  className?: string;
}

/**
 * Contextual pill tag using CSS color-mix against RetailFlow semantic tokens.
 */
export function MerchantDetailTag({
  children,
  tone = 'primary',
  color,
  className,
}: MerchantDetailTagProps) {
  const style = color
    ? ({ '--tag-color': color } as CSSProperties)
    : undefined;

  return (
    <span
      data-tone={tone}
      style={style}
      className={cn('rf-detail-tag', className)}
    >
      {children}
    </span>
  );
}
