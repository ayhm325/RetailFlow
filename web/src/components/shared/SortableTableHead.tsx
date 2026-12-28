import type { ReactNode } from 'react';
import { ArrowDown, ArrowUp, ArrowUpDown } from 'lucide-react';
import { cn } from 'cn';
import { TableHead } from '@/components/ui/table';

export type SortDirection = 'asc' | 'desc';

export interface SortableTableHeadProps {
  children: ReactNode;
  /** When omitted or undefined, renders a standard non-sortable header cell. */
  sortDirection?: SortDirection | null;
  /** Called when the user activates the sortable column header button. */
  onSort?: () => void;
  align?: 'start' | 'end' | 'center';
  className?: string;
}

/**
 * Reusable presentation-only sortable table header (`<th>`) following the
 * WAI-ARIA Sortable Table pattern (`aria-sort` placed on the `<th>`, decorative
 * sort indicator icons with `aria-hidden="true"`).
 */
export function SortableTableHead({
  children,
  sortDirection = null,
  onSort,
  align = 'start',
  className,
}: SortableTableHeadProps) {
  const alignClass =
    align === 'end' ? 'text-end' : align === 'center' ? 'text-center' : 'text-start';

  if (!onSort) {
    return (
      <TableHead className={cn(alignClass, className)}>
        {children}
      </TableHead>
    );
  }

  const ariaSort =
    sortDirection === 'asc'
      ? 'ascending'
      : sortDirection === 'desc'
        ? 'descending'
        : 'none';

  const Icon =
    sortDirection === 'asc'
      ? ArrowUp
      : sortDirection === 'desc'
        ? ArrowDown
        : ArrowUpDown;

  return (
    <TableHead aria-sort={ariaSort} className={cn(alignClass, className)}>
      <button
        type="button"
        onClick={onSort}
        className={cn(
          'inline-flex cursor-pointer items-center gap-1.5 rounded-sm font-inherit transition-colors outline-none hover:text-foreground focus-visible:ring-[3px] focus-visible:ring-ring/50',
          align === 'end' && 'ms-auto flex-row-reverse'
        )}
      >
        <span>{children}</span>
        <Icon className="size-3.5 shrink-0 opacity-70" aria-hidden="true" />
      </button>
    </TableHead>
  );
}
