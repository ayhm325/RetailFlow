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
 * Shared active filter chips bar with per-filter removal and Clear All action.
 */
export function MerchantActiveFilterChips({
  chips,
  onClearAll,
  className = '',
}: MerchantActiveFilterChipsProps) {
  const { isAr } = useAppPreferences();

  if (chips.length === 0) return null;

  return (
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
          className="inline-flex items-center gap-1 rounded-full border border-border bg-secondary px-2.5 py-0.5 text-[11px] text-foreground"
        >
          <span className="text-muted-foreground">{chip.label}:</span>
          <bdi dir="auto" className="font-semibold">
            {chip.value}
          </bdi>
          <button
            type="button"
            onClick={chip.onRemove}
            aria-label={
              isAr
                ? `إزالة فلتر ${chip.label}: ${chip.value}`
                : `Remove filter ${chip.label}: ${chip.value}`
            }
            className="ms-0.5 inline-flex size-4 items-center justify-center rounded-full text-muted-foreground transition-colors hover:bg-background hover:text-foreground focus-visible:outline-2 focus-visible:outline-ring"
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
          onClick={onClearAll}
          className="h-6 px-2 text-[11px] text-muted-foreground hover:text-foreground"
        >
          {isAr ? 'مسح الكل' : 'Clear all'}
        </Button>
      )}
    </div>
  );
}
