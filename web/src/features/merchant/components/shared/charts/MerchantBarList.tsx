import type { ReactNode } from 'react';
import { cn } from 'cn';

export interface MerchantBarListItem {
  key: string;
  label: ReactNode;
  sublabel?: ReactNode;
  value: number;
  formattedValue: string;
  barColor?: string;
  barTrackClassName?: string;
  onClick?: () => void;
}

export interface MerchantBarListProps {
  items: MerchantBarListItem[];
  emptyMessage?: ReactNode;
  ariaLabel?: string;
  className?: string;
  maxItems?: number;
  showValue?: boolean;
  tone?: 'warm' | 'emerald' | 'neutral';
}

const TONE_FILL: Record<'warm' | 'emerald' | 'neutral', string> = {
  warm: 'rgba(184, 107, 53, 0.14)',
  emerald: 'rgba(44, 122, 86, 0.14)',
  neutral: 'rgba(34, 32, 29, 0.08)',
};

const TONE_ACCENT: Record<'warm' | 'emerald' | 'neutral', string> = {
  warm: 'var(--merchant-accent-amber)',
  emerald: '#2C7A56',
  neutral: 'var(--merchant-primary)',
};

/**
 * Tremor BarList-inspired horizontal ranked list with soft proportional fills
 * and right/end-aligned tabular-nums values. Full RTL & reduced-motion support.
 */
export function MerchantBarList({
  items,
  emptyMessage,
  ariaLabel,
  className,
  maxItems,
  showValue = true,
  tone = 'warm',
}: MerchantBarListProps) {
  const visibleItems = maxItems ? items.slice(0, maxItems) : items;

  if (visibleItems.length === 0) {
    return emptyMessage ? (
      <div className="py-6 text-center text-xs text-[var(--merchant-text-muted)]">
        {emptyMessage}
      </div>
    ) : null;
  }

  const maxValue = Math.max(0.0001, ...visibleItems.map(item => Math.max(0, item.value)));

  return (
    <ul
      aria-label={ariaLabel}
      className={cn('space-y-1.5', className)}
    >
      {visibleItems.map((item, idx) => {
        const ratio = Math.max(0.04, Math.min(1, Math.max(0, item.value) / maxValue));
        const fillStyle = item.barColor ?? (idx === 0 ? TONE_FILL[tone] : TONE_FILL.neutral);
        const accentColor = idx === 0 ? TONE_ACCENT[tone] : 'var(--merchant-border-strong)';

        const content = (
          <div className="relative flex min-h-9 w-full items-center justify-between gap-3 overflow-hidden rounded-lg px-2.5 py-2">
            {/* Soft background bar — origin flips automatically in RTL */}
            <span
              aria-hidden="true"
              className={cn(
                'pointer-events-none absolute inset-y-0 start-0 w-full origin-left rounded-lg transition-transform duration-500 motion-reduce:transition-none rtl:origin-right',
                item.barTrackClassName
              )}
              style={{
                backgroundColor: fillStyle,
                transform: `scaleX(${ratio})`,
              }}
            />
            <span
              aria-hidden="true"
              className="relative z-10 h-3.5 w-0.5 shrink-0 rounded-full"
              style={{ backgroundColor: accentColor }}
            />
            <div className="relative z-10 min-w-0 flex-1 text-start">
              <div className="truncate text-[12.5px] font-medium text-foreground">
                {item.label}
              </div>
              {item.sublabel && (
                <div className="truncate text-[11px] text-[var(--merchant-text-muted)] tabular-nums">
                  {item.sublabel}
                </div>
              )}
            </div>
            {showValue && (
              <bdi
                dir="ltr"
                className="relative z-10 shrink-0 text-[12.5px] font-semibold text-foreground tabular-nums"
              >
                {item.formattedValue}
              </bdi>
            )}
          </div>
        );

        return (
          <li key={item.key}>
            {item.onClick ? (
              <button
                type="button"
                onClick={item.onClick}
                className="block w-full rounded-lg text-start transition-colors hover:brightness-[0.97] focus-visible:outline-2 focus-visible:outline-ring"
              >
                {content}
              </button>
            ) : (
              content
            )}
          </li>
        );
      })}
    </ul>
  );
}
