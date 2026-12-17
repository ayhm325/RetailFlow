import { useState } from 'react';
import { Calendar, Clock, GitCompareArrows } from 'lucide-react';
import { Button } from '@/components/ui/button';
import { Input } from '@/components/ui/input';
import { formatDateTime } from '@/lib/format';
import type { OverviewCompareMode, OverviewDatePreset } from '@/api/contracts';

export interface MerchantOverviewPeriodControlsProps {
  preset: OverviewDatePreset;
  onPresetChange: (preset: OverviewDatePreset) => void;
  customFromDate: string;
  customToDate: string;
  onCustomRangeApply: (fromDate: string, toDate: string) => void;
  compareMode: OverviewCompareMode;
  onCompareModeChange: (mode: OverviewCompareMode) => void;
  fromDate?: string | null;
  toDate?: string | null;
  timeZoneId?: string | null;
  generatedAtUtc?: string | null;
  isAr: boolean;
  locale: string;
}

export function MerchantOverviewPeriodControls({
  preset,
  onPresetChange,
  customFromDate,
  customToDate,
  onCustomRangeApply,
  compareMode,
  onCompareModeChange,
  fromDate,
  toDate,
  timeZoneId,
  generatedAtUtc,
  isAr,
  locale,
}: MerchantOverviewPeriodControlsProps) {
  const [draftFrom, setDraftFrom] = useState(customFromDate);
  const [draftTo, setDraftTo] = useState(customToDate);

  const presets: Array<{ id: OverviewDatePreset; label: string }> = [
    { id: 'today', label: isAr ? 'اليوم' : 'Today' },
    { id: 'yesterday', label: isAr ? 'أمس' : 'Yesterday' },
    { id: 'last7', label: isAr ? '7 أيام' : '7 Days' },
    { id: 'last30', label: isAr ? '30 يوماً' : '30 Days' },
    { id: 'last90', label: isAr ? '90 يوماً' : '90 Days' },
    { id: 'custom', label: isAr ? 'مخصص' : 'Custom' },
  ];

  const hasDateRange = Boolean(fromDate && toDate);

  return (
    <div
      data-testid="overview-period-controls"
      className="flex flex-col gap-2.5 rounded-xl border border-border/80 bg-[var(--merchant-background)]/75 p-3"
    >
      {/* Top Row: Date Presets */}
      <div className="flex flex-wrap items-center justify-between gap-2">
        <div
          role="group"
          aria-label={isAr ? 'الفترة الزمنية' : 'Date range preset'}
          className="inline-flex flex-wrap items-center gap-1 rounded-[var(--radius-control)] border border-border bg-[var(--merchant-surface)]/80 p-1"
        >
          {presets.map(item => {
            const active = preset === item.id;
            return (
              <button
                key={item.id}
                type="button"
                onClick={() => onPresetChange(item.id)}
                aria-pressed={active}
                className={`rounded-md px-2 py-1 text-[11px] font-semibold transition-colors ${
                  active
                    ? 'bg-primary text-primary-foreground shadow-xs'
                    : 'text-muted-foreground hover:bg-secondary/60 hover:text-foreground'
                }`}
              >
                {item.label}
              </button>
            );
          })}
        </div>

        {/* Comparison Mode */}
        <div
          role="group"
          aria-label={isAr ? 'المقارنة' : 'Comparison'}
          className="inline-flex items-center gap-1 rounded-[var(--radius-control)] border border-border bg-[var(--merchant-surface)]/80 p-1"
        >
          <GitCompareArrows
            className="ms-1 size-3.5 shrink-0 text-[var(--merchant-text-muted)]"
            aria-hidden="true"
          />
          <button
            type="button"
            onClick={() => onCompareModeChange('previous_period')}
            aria-pressed={compareMode === 'previous_period'}
            className={`rounded-md px-2 py-1 text-[11px] font-semibold transition-colors ${
              compareMode === 'previous_period'
                ? 'bg-secondary text-secondary-foreground'
                : 'text-muted-foreground hover:text-foreground'
            }`}
          >
            {isAr ? 'الفترة السابقة' : 'Previous Period'}
          </button>
          <button
            type="button"
            onClick={() => onCompareModeChange('none')}
            aria-pressed={compareMode === 'none'}
            className={`rounded-md px-2 py-1 text-[11px] font-semibold transition-colors ${
              compareMode === 'none'
                ? 'bg-secondary text-secondary-foreground'
                : 'text-muted-foreground hover:text-foreground'
            }`}
          >
            {isAr ? 'بدون مقارنة' : 'No Comparison'}
          </button>
        </div>
      </div>

      {/* Custom Range Picker (only when Custom Range is selected) */}
      {preset === 'custom' && (
        <form
          onSubmit={e => {
            e.preventDefault();
            if (draftFrom && draftTo) {
              onCustomRangeApply(draftFrom, draftTo);
            }
          }}
          className="flex flex-wrap items-center gap-2 rounded-lg border border-border/70 bg-[var(--merchant-surface)]/60 px-2.5 py-2"
        >
          <Input
            type="date"
            aria-label={isAr ? 'من تاريخ' : 'From date'}
            value={draftFrom}
            onChange={e => setDraftFrom(e.target.value)}
            className="h-7 w-auto min-w-[125px] text-xs"
          />
          <span className="text-xs text-muted-foreground">→</span>
          <Input
            type="date"
            aria-label={isAr ? 'إلى تاريخ' : 'To date'}
            value={draftTo}
            onChange={e => setDraftTo(e.target.value)}
            className="h-7 w-auto min-w-[125px] text-xs"
          />
          <Button
            type="submit"
            size="sm"
            variant="secondary"
            disabled={!draftFrom || !draftTo}
            className="h-7 px-2.5 text-xs"
          >
            {isAr ? 'تطبيق' : 'Apply'}
          </Button>
        </form>
      )}

      {/* Date Context Footer */}
      {(hasDateRange || timeZoneId || generatedAtUtc) && (
        <div className="flex flex-wrap items-center justify-between gap-x-3 gap-y-1 border-t border-border/50 pt-2 text-[11px] text-[var(--merchant-text-muted)]">
          <div className="flex flex-wrap items-center gap-x-2.5 gap-y-1">
            {hasDateRange && (
              <span className="inline-flex items-center gap-1 text-[var(--merchant-text-secondary)]">
                <Calendar className="size-3 text-[var(--merchant-primary)]" aria-hidden="true" />
                <bdi dir="ltr" className="font-mono">
                  {fromDate} → {toDate}
                </bdi>
              </span>
            )}
            {timeZoneId && (
              <span className="font-mono text-[10.5px]">({timeZoneId})</span>
            )}
          </div>

          {generatedAtUtc && (
            <span className="inline-flex items-center gap-1">
              <Clock className="size-3" aria-hidden="true" />
              <span>
                {isAr ? 'آخر تحديث:' : 'Updated:'}{' '}
                {formatDateTime(new Date(generatedAtUtc), locale, {
                  dateStyle: 'short',
                  timeStyle: 'short',
                })}
              </span>
            </span>
          )}
        </div>
      )}
    </div>
  );
}
