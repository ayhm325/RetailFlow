import { useState } from 'react';
import { Calendar, ChevronDown, Clock, GitCompareArrows, SlidersHorizontal } from 'lucide-react';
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
  const [mobileOpen, setMobileOpen] = useState(false);

  const presets: Array<{ id: OverviewDatePreset; label: string }> = [
    { id: 'today', label: isAr ? 'اليوم' : 'Today' },
    { id: 'yesterday', label: isAr ? 'أمس' : 'Yesterday' },
    { id: 'last7', label: isAr ? '7 أيام' : '7 Days' },
    { id: 'last30', label: isAr ? '30 يوماً' : '30 Days' },
    { id: 'last90', label: isAr ? '90 يوماً' : '90 Days' },
    { id: 'custom', label: isAr ? 'مخصص' : 'Custom' },
  ];

  const activePresetLabel = presets.find(p => p.id === preset)?.label ?? presets[3].label;
  const hasDateRange = Boolean(fromDate && toDate);

  return (
    <div
      data-testid="overview-period-controls"
      className="rf-bento-period flex flex-col gap-2 rounded-2xl p-2.5 sm:gap-2.5 sm:p-3"
    >
      {/* Mobile Compact Single-Line Toolbar (< md) */}
      <div className="flex items-center justify-between gap-2 md:hidden">
        <div className="flex min-w-0 items-center gap-2">
          <span className="inline-flex shrink-0 items-center gap-1 rounded-full border border-[var(--merchant-border)] bg-[var(--merchant-surface)] px-2.5 py-1 text-xs font-semibold text-foreground">
            <Calendar className="size-3.5 text-[var(--merchant-accent-gold)]" aria-hidden="true" />
            <span>{activePresetLabel}</span>
          </span>
          {hasDateRange && (
            <span className="truncate text-[11px] text-[var(--merchant-text-muted)] tabular-nums">
              <bdi dir="ltr">
                {fromDate!.slice(5)} → {toDate!.slice(5)}
              </bdi>
            </span>
          )}
        </div>
        <button
          type="button"
          onClick={() => setMobileOpen(v => !v)}
          aria-expanded={mobileOpen}
          aria-label={isAr ? 'تصفية الفترة الزمنية والمقارنة' : 'Filter date range and comparison'}
          className="inline-flex min-h-11 shrink-0 items-center gap-1.5 rounded-full border border-[var(--merchant-border-strong)] bg-[var(--merchant-surface)] px-3.5 text-xs font-semibold text-foreground transition-colors active:scale-[0.97] focus-visible:outline-2 focus-visible:outline-offset-2 focus-visible:outline-ring"
        >
          <SlidersHorizontal className="size-3.5 text-[var(--merchant-accent-gold)]" aria-hidden="true" />
          <span>{isAr ? 'الفترة' : 'Filter'}</span>
          <ChevronDown
            className={`size-3.5 transition-transform ${mobileOpen ? 'rotate-180' : ''}`}
            aria-hidden="true"
          />
        </button>
      </div>

      {/* Presets & Comparison Controls (always visible on md+, collapsible on mobile) */}
      <div className={`${mobileOpen ? 'flex' : 'hidden'} flex-wrap items-center justify-between gap-2 md:flex`}>
        <div
          role="group"
          aria-label={isAr ? 'الفترة الزمنية' : 'Date range preset'}
          className="rf-bento-segment flex-wrap"
        >
          {presets.map(item => {
            const active = preset === item.id;
            return (
              <button
                key={item.id}
                type="button"
                onClick={() => {
                  onPresetChange(item.id);
                  if (item.id !== 'custom') setMobileOpen(false);
                }}
                aria-pressed={active}
                className="rf-bento-segment__btn min-h-10 md:min-h-0"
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
          className="rf-bento-segment"
        >
          <GitCompareArrows
            className="ms-1 size-3.5 shrink-0 text-[var(--merchant-text-muted)]"
            aria-hidden="true"
          />
          <button
            type="button"
            onClick={() => onCompareModeChange('previous_period')}
            aria-pressed={compareMode === 'previous_period'}
            className="rf-bento-segment__btn min-h-10 md:min-h-0"
          >
            {isAr ? 'الفترة السابقة' : 'Previous Period'}
          </button>
          <button
            type="button"
            onClick={() => onCompareModeChange('none')}
            aria-pressed={compareMode === 'none'}
            className="rf-bento-segment__btn min-h-10 md:min-h-0"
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
          className="flex flex-wrap items-center gap-2 rounded-xl border border-border/70 bg-[var(--merchant-surface)]/70 px-3 py-2.5"
        >
          <Input
            type="date"
            aria-label={isAr ? 'من تاريخ' : 'From date'}
            value={draftFrom}
            onChange={e => setDraftFrom(e.target.value)}
            className="h-10 min-w-0 flex-1 text-xs sm:h-8 sm:w-auto sm:min-w-[140px] sm:flex-none"
          />
          <span aria-hidden="true" className="shrink-0 text-xs text-muted-foreground">→</span>
          <Input
            type="date"
            aria-label={isAr ? 'إلى تاريخ' : 'To date'}
            value={draftTo}
            onChange={e => setDraftTo(e.target.value)}
            className="h-10 min-w-0 flex-1 text-xs sm:h-8 sm:w-auto sm:min-w-[140px] sm:flex-none"
          />
          <Button
            type="submit"
            size="sm"
            variant="secondary"
            disabled={!draftFrom || !draftTo}
            className="h-10 w-full px-3.5 text-xs sm:h-8 sm:w-auto"
          >
            {isAr ? 'تطبيق' : 'Apply'}
          </Button>
        </form>
      )}

      {/* Date Context Footer (shown on md+ or when mobile panel is expanded) */}
      {(hasDateRange || timeZoneId || generatedAtUtc) && (
        <div className={`${mobileOpen ? 'flex' : 'hidden'} flex-wrap items-center justify-between gap-x-3 gap-y-1.5 border-t border-border/50 pt-2 text-[11px] text-[var(--merchant-text-muted)] md:flex`}>
          <div className="flex flex-wrap items-center">
            {hasDateRange && (
              <span className="inline-flex h-7 items-center gap-1.5 rounded-s-lg border border-border/80 bg-[var(--merchant-surface-secondary)]/55 px-2.5 text-[var(--merchant-text-secondary)]">
                <Calendar className="size-3 text-[var(--merchant-primary)]" aria-hidden="true" />
                <bdi dir="ltr" className="tabular-nums">
                  {fromDate} → {toDate}
                </bdi>
              </span>
            )}
            {timeZoneId && (
              <span
                className={`inline-flex h-7 items-center border border-border/80 bg-[var(--merchant-surface)] px-2 text-[10.5px] font-medium text-[var(--merchant-text-muted)] ${
                  hasDateRange ? 'rounded-e-lg border-s-0' : 'rounded-lg'
                }`}
              >
                {timeZoneId}
              </span>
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
