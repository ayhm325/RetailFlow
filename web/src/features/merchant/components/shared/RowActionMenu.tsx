import type { LucideIcon } from 'lucide-react';
import { MoreHorizontal } from 'lucide-react';
import { Button } from '@/components/ui/button';
import {
  DropdownMenu,
  DropdownMenuContent,
  DropdownMenuItem,
  DropdownMenuSeparator,
  DropdownMenuTrigger,
} from '@/components/ui/dropdown-menu';

export interface RowActionItem {
  id: string;
  label: string;
  icon?: LucideIcon;
  variant?: 'default' | 'destructive';
  disabled?: boolean;
  onSelect: () => void;
  /** Optional divider rendered before this item. */
  separatorBefore?: boolean;
}

export interface RowActionMenuProps {
  /** Single primary inline button always visible on the row. */
  primaryAction?: {
    label: string;
    icon?: LucideIcon;
    variant?: 'default' | 'secondary' | 'outline' | 'ghost';
    disabled?: boolean;
    ariaLabel?: string;
    onClick: () => void;
  };
  /** Secondary actions organized inside the Radix DropdownMenu. */
  items: RowActionItem[];
  /** Accessible name for the overflow menu trigger button. */
  menuAriaLabel: string;
}

/**
 * Unified table row action menu backed by Radix DropdownMenu.
 * Shows at most one primary button alongside an accessible overflow menu (44x44px touch target on mobile).
 */
export function RowActionMenu({
  primaryAction,
  items,
  menuAriaLabel,
}: RowActionMenuProps) {
  const PrimaryIcon = primaryAction?.icon;

  return (
    <div data-slot="row-action-menu" className="inline-flex items-center gap-1.5">
      {primaryAction && (
        <Button
          type="button"
          size="sm"
          variant={primaryAction.variant ?? 'outline'}
          disabled={primaryAction.disabled}
          aria-label={primaryAction.ariaLabel}
          onClick={primaryAction.onClick}
          className="min-h-11 px-3 text-xs sm:min-h-8 sm:px-2.5"
        >
          {PrimaryIcon && <PrimaryIcon className="size-3.5" aria-hidden="true" />}
          <span>{primaryAction.label}</span>
        </Button>
      )}

      {items.length > 0 && (
        <DropdownMenu>
          <DropdownMenuTrigger asChild>
            <Button
              type="button"
              size="sm"
              variant="ghost"
              aria-label={menuAriaLabel}
              className="min-h-11 min-w-11 p-0 sm:min-h-8 sm:min-w-8"
            >
              <MoreHorizontal className="size-4" aria-hidden="true" />
            </Button>
          </DropdownMenuTrigger>
          <DropdownMenuContent align="end">
            {items.map(item => {
              const Icon = item.icon;
              return (
                <div key={item.id}>
                  {item.separatorBefore && <DropdownMenuSeparator />}
                  <DropdownMenuItem
                    variant={item.variant}
                    disabled={item.disabled}
                    onSelect={item.onSelect}
                  >
                    {Icon && <Icon className="size-3.5" aria-hidden="true" />}
                    <span>{item.label}</span>
                  </DropdownMenuItem>
                </div>
              );
            })}
          </DropdownMenuContent>
        </DropdownMenu>
      )}
    </div>
  );
}
