import { useState } from 'react';
import { X } from 'lucide-react';
import { Button } from '@/components/ui/button';
import { useAppPreferences } from '@/lib/app-preferences';

export interface ActiveFilterChip {
  key: string;
  label: string;
  value: string;
  onRemove: () => void;
}

export interface MerchantActiveFilterChipsProps {
  chips: ActiveFilterChip[];
  onClearAll?: () => void;
  className?: string;
}

/**
 * Shared active filter chips bar with per-filter removal, WCAG 2.2 AA target sizes,
 * polite live announcements, and Clear All action.
 */
export function MerchantActiveFilterChips({
  chips,
  onClearAll,
  className = '',
}: MerchantActiveFilterChipsProps) {
  const { isAr } = useAppPreferences();
  const [announcement, setAnnouncement] = useState('');

  if (chips.length === 0 && !announcement) return null;

  return (
    <>
      <span
        role="status"
        aria-live="polite"
        aria-atomic="true"
        className="sr-only"
      >
        {announcement}
      </span>

      {chips.length > 0 && (
        <div
          data-slot="merchant-filter-chips"
          className={`flex flex-wrap items-center gap-1.5 text-xs ${className}`.trim()}
          role="region"
          aria-label={isAr ? 'الفلاتر النشطة' : 'Active filters'}
        >
          <span className="text-[11px] font-medium text-muted-foreground">
            {isAr ? 'الفلاتر النشطة:' : 'Active filters:'}
          </span>
          {chips.map(chip => (
            <span
              key={chip.key}
              className="inline-flex items-center gap-1 rounded-full border border-border bg-secondary py-0.5 ps-2.5 pe-0.5 text-[11px] text-foreground"
            >
              <span className="text-muted-foreground">{chip.label}:</span>
              <bdi dir="auto" className="font-semibold">
                {chip.value}
              </bdi>
              <button
                type="button"
                onClick={() => {
                  setAnnouncement(
                    isAr
                      ? `تمت إزالة فلتر ${chip.label}: ${chip.value}`
                      : `Removed filter ${chip.label}: ${chip.value}`
                  );
                  chip.onRemove();
                }}
                aria-label={
                  isAr
                    ? `إزالة فلتر ${chip.label}: ${chip.value}`
                    : `Remove filter ${chip.label}: ${chip.value}`
                }
                className="inline-flex size-6 shrink-0 cursor-pointer items-center justify-center rounded-full text-muted-foreground transition-colors hover:bg-background hover:text-foreground focus-visible:outline-2 focus-visible:outline-ring"
              >
                <X className="size-3" aria-hidden="true" />
              </button>
            </span>
          ))}
          {onClearAll && chips.length > 1 && (
            <Button
              type="button"
              size="sm"
              variant="ghost"
              onClick={() => {
                setAnnouncement(
                  isAr ? 'تم مسح جميع الفلاتر' : 'All filters cleared'
                );
                onClearAll();
              }}
              className="min-h-8 px-2.5 text-[11px] text-muted-foreground hover:text-foreground sm:min-h-6 sm:px-2"
            >
              {isAr ? 'مسح الكل' : 'Clear all'}
            </Button>
          )}
        </div>
      )}
    </>
  );
}
