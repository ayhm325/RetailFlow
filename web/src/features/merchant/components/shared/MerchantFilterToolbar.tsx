import type { ReactNode } from 'react';
import { SlidersHorizontal } from 'lucide-react';
import { cn } from 'cn';
import { Button } from '@/components/ui/button';

export interface MerchantFilterToolbarProps {
  /** Primary search control (always visible on desktop and mobile). */
  search: ReactNode;
  /** Secondary inline filters shown on `md:+` desktop viewports. */
  desktopFilters?: ReactNode;
  /** Optional primary action button placed at the end of the row. */
  primaryAction?: ReactNode;
  /** Count of active secondary filters displayed as a compact badge on the mobile Filter button. */
  activeFilterCount?: number;
  /** Trigger label for mobile filter sheet button. */
  filterLabel?: string;
  /** Called when user clicks the Filter button on mobile (`< md`). */
  onOpenMobileFilters?: () => void;
  className?: string;
}

/**
 * Shared Merchant filter toolbar:
 * - Desktop (`md:+`): single organized row (search + inline filters + primary action).
 * - Mobile (`< md`): compact single-line bar (search + 44px Filter button opening MobileFilterSheet).
 */
export function MerchantFilterToolbar({
  search,
  desktopFilters,
  primaryAction,
  activeFilterCount = 0,
  filterLabel = 'Filters',
  onOpenMobileFilters,
  className,
}: MerchantFilterToolbarProps) {
  return (
    <div
      data-slot="merchant-filter-toolbar"
      className={cn('flex flex-col gap-2.5 sm:gap-3', className)}
    >
      <div className="flex items-center gap-2">
        <div className="min-w-0 flex-1">{search}</div>

        {desktopFilters && (
          <div className="hidden min-w-0 items-center gap-2 md:flex">{desktopFilters}</div>
        )}

        {onOpenMobileFilters && (
          <Button
            type="button"
            variant="outline"
            size="sm"
            onClick={onOpenMobileFilters}
            className="min-h-11 shrink-0 gap-1.5 px-3.5 md:hidden"
          >
            <SlidersHorizontal className="size-4 text-[var(--merchant-accent-gold)]" aria-hidden="true" />
            <span>{filterLabel}</span>
            {activeFilterCount > 0 && (
              <span className="inline-flex min-w-5 items-center justify-center rounded-full bg-[var(--merchant-primary)] px-1.5 text-[11px] font-bold leading-5 text-[var(--merchant-primary-foreground)] tabular-nums">
                {activeFilterCount}
              </span>
            )}
          </Button>
        )}

        {primaryAction && <div className="shrink-0">{primaryAction}</div>}
      </div>
    </div>
  );
}
