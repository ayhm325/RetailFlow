import { cn } from 'cn';
import { formatDeltaPercent } from './chart-utils';

export interface MerchantChartTooltipEntry {
  key: string;
  label: string;
  value: number;
  formattedValue: string;
  color: string;
  dashed?: boolean;
}

export interface MerchantChartTooltipProps {
  title: string;
  entries: MerchantChartTooltipEntry[];
  isAr: boolean;
  locale: string;
  delta?: { current: number; previous: number | null | undefined };
  className?: string;
}

/**
 * Tremor-inspired elevated custom Recharts tooltip tailored for RetailFlow RTL/LTR.
 * Always renders tabular-nums values wrapped in <bdi dir="ltr"> and stays compact
 * so it never clips off-screen on 360px mobile viewports.
 */
export function MerchantChartTooltip({
  title,
  entries,
  isAr,
  locale,
  delta,
  className,
}: MerchantChartTooltipProps) {
  const deltaInfo = delta ? formatDeltaPercent(delta.current, delta.previous, locale) : null;

  return (
    <div
      dir={isAr ? 'rtl' : 'ltr'}
      className={cn(
        'max-w-[260px] rounded-xl border border-[var(--merchant-border-strong)] bg-[var(--merchant-surface-elevated)] px-3 py-2.5 text-xs shadow-[var(--shadow-raised)]',
        className
      )}
    >
      {title && (
        <p className="mb-1.5 border-b border-border/60 pb-1 text-[11px] font-semibold text-[var(--merchant-text-secondary)]">
          {title}
        </p>
      )}
      <div className="space-y-1">
        {entries.map(entry => (
          <div key={entry.key} className="flex items-center justify-between gap-4">
            <span className="inline-flex min-w-0 items-center gap-1.5 text-[var(--merchant-text-secondary)]">
              <span
                aria-hidden="true"
                className={cn('shrink-0', entry.dashed ? 'h-0.5 w-2.5 border-t-2 border-dashed' : 'size-2 rounded-full')}
                style={entry.dashed ? { borderColor: entry.color } : { backgroundColor: entry.color }}
              />
              <span className="truncate">{entry.label}</span>
            </span>
            <bdi
              dir="ltr"
              className="shrink-0 font-semibold text-[var(--merchant-text-primary)] tabular-nums"
            >
              {entry.formattedValue}
            </bdi>
          </div>
        ))}
      </div>
      {deltaInfo && (
        <div className="mt-1.5 flex items-center justify-between gap-4 border-t border-border/60 pt-1 text-[11px]">
          <span className="text-[var(--merchant-text-muted)]">
            {isAr ? 'التغير عن السابقة' : 'vs previous'}
          </span>
          <bdi
            dir="ltr"
            className={cn(
              'font-bold tabular-nums',
              deltaInfo.tone === 'positive'
                ? 'text-[var(--merchant-success)]'
                : deltaInfo.tone === 'negative'
                  ? 'text-[var(--merchant-danger)]'
                  : 'text-[var(--merchant-text-muted)]'
            )}
          >
            {deltaInfo.text}
          </bdi>
        </div>
      )}
    </div>
  );
}
