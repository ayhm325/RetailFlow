import type { ReactNode } from 'react';
import { cn } from 'cn';
import { TableScrollContainer } from '@/components/shared/TableScrollContainer';

export interface MerchantDataTableProps {
  /** Desktop/tablet structured `<table>` content rendered inside an isolated scroll container. */
  desktopTable: ReactNode;
  /** Compact mobile card/row list rendered below `md:` (or when `isCompactViewport` is true). */
  mobileCards?: ReactNode;
  /** Optional explicit viewport override (when driven by a viewport hook instead of CSS breakpoints). */
  isCompactViewport?: boolean;
  /** Optional top selection/bulk-action bar rendered flush above the table. */
  selectionBar?: ReactNode;
  className?: string;
}

const DESKTOP_SCROLL_CLASS =
  '[&_tbody_tr]:min-h-[3.125rem] [&_tbody_tr]:transition-colors [&_tbody_tr:hover]:bg-[var(--merchant-surface-elevated)]/70 [&_td]:tabular-nums';

/**
 * Shared Merchant data-table shell.
 * - Preserves isolated horizontal scroll (`overflow-x-auto`) so page width never overflows.
 * - Shows subtle decorative edge fades only when horizontal overflow actually exists.
 * - Enforces balanced row heights (48–52px), calm hairline dividers, subtle hover, and `tabular-nums`.
 * - Supports an explicit compact mobile presentation below `md:` or via `isCompactViewport`.
 */
export function MerchantDataTable({
  desktopTable,
  mobileCards,
  isCompactViewport,
  selectionBar,
  className,
}: MerchantDataTableProps) {
  const showControlledMode = typeof isCompactViewport === 'boolean' && mobileCards !== undefined;

  return (
    <div
      data-slot="merchant-data-table"
      className={cn('min-w-0 space-y-3', className)}
    >
      {selectionBar}

      {showControlledMode ? (
        isCompactViewport ? (
          <div className="min-w-0">{mobileCards}</div>
        ) : (
          <TableScrollContainer
            scrollDataSlot="merchant-table-scroll"
            scrollClassName={DESKTOP_SCROLL_CLASS}
          >
            {desktopTable}
          </TableScrollContainer>
        )
      ) : (
        <>
          <TableScrollContainer
            className={mobileCards ? 'hidden md:block' : undefined}
            scrollDataSlot="merchant-table-scroll"
            scrollClassName={DESKTOP_SCROLL_CLASS}
          >
            {desktopTable}
          </TableScrollContainer>
          {mobileCards && <div className="min-w-0 md:hidden">{mobileCards}</div>}
        </>
      )}
    </div>
  );
}
