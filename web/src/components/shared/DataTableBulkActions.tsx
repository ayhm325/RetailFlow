import type { ReactNode } from 'react';
import { X } from 'lucide-react';
import { cn } from 'cn';
import { Button } from '@/components/ui/button';

export interface DataTableBulkActionsProps {
  /** Number of selected records on the current page. Returns null when 0. */
  selectedCount: number;
  /** Accessible name for the bulk-action region landmark. */
  ariaLabel: string;
  /** Concise localized count label (e.g., "2 selected"). */
  selectedLabel: string;
  /** Optional explicit page-scope hint (e.g., "on this page"). */
  scopeHint?: string;
  /** Localized label for the clear-selection action button. */
  clearLabel: string;
  onClearSelection: () => void;
  /** Feature-supplied batch action buttons. */
  children?: ReactNode;
  /** Disables the clear action while a batch operation is pending. */
  busy?: boolean;
  className?: string;
}

/**
 * Shared presentation-only bulk-action toolbar for page-scoped table selection.
 * Features retain full ownership of action eligibility, permissions, confirmations,
 * and mutation execution.
 */
export function DataTableBulkActions({
  selectedCount,
  ariaLabel,
  selectedLabel,
  scopeHint,
  clearLabel,
  onClearSelection,
  children,
  busy = false,
  className,
}: DataTableBulkActionsProps) {
  if (selectedCount <= 0) return null;

  return (
    <div
      role="region"
      aria-label={ariaLabel}
      data-slot="data-table-bulk-actions"
      className={cn(
        'flex flex-wrap items-center justify-between gap-2 rounded-[var(--radius-control)] border border-primary/30 bg-primary/10 px-3.5 py-2 text-xs',
        className
      )}
    >
      <div className="flex flex-wrap items-center gap-1.5">
        <span
          aria-live="polite"
          aria-atomic="true"
          className="font-semibold text-foreground tabular-nums"
        >
          {selectedLabel}
        </span>
        {scopeHint && (
          <span className="text-muted-foreground">({scopeHint})</span>
        )}
      </div>

      <div className="flex flex-wrap items-center gap-1.5">
        {children}
        <Button
          type="button"
          size="sm"
          variant="ghost"
          disabled={busy}
          onClick={onClearSelection}
        >
          <X className="size-3.5" aria-hidden="true" />
          <span>{clearLabel}</span>
        </Button>
      </div>
    </div>
  );
}
