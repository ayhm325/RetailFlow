import type { LucideIcon } from 'lucide-react';
import { cn } from 'cn';
import { Button } from '@/components/ui/button';

export type EmptyStateVariant = 'no-data' | 'no-results' | 'unavailable';

export interface EmptyStateAction {
  label: string;
  onClick: () => void;
  icon?: LucideIcon;
  disabled?: boolean;
}

export interface EmptyStateProps {
  title: string;
  description?: string;
  icon?: LucideIcon;
  variant?: EmptyStateVariant;
  headingLevel?: 'h2' | 'h3';
  primaryAction?: EmptyStateAction;
  secondaryAction?: EmptyStateAction;
  dataSlot?: string;
  className?: string;
}

const variantClasses: Record<EmptyStateVariant, string> = {
  'no-data': 'border-dashed border-border bg-well/45',
  'no-results': 'border-solid border-border bg-card',
  unavailable: 'border-solid border-border bg-well/65',
};

/**
 * Shared empty-state presentation for Storefront, Platform Admin, and Merchant lists/grids.
 * Distinguishes no-data, filtered no-results, and unavailable states from API error banners.
 */
export function EmptyState({
  title,
  description,
  icon: Icon,
  variant = 'no-data',
  headingLevel = 'h2',
  primaryAction,
  secondaryAction,
  dataSlot = 'empty-state',
  className,
}: EmptyStateProps) {
  const Heading = headingLevel;
  const PrimaryIcon = primaryAction?.icon;
  const SecondaryIcon = secondaryAction?.icon;

  return (
    <div
      data-slot={dataSlot}
      data-variant={variant}
      className={cn(
        'flex flex-col items-center justify-center rounded-[var(--radius-card)] border px-6 py-10 text-center',
        variantClasses[variant],
        className
      )}
    >
      {Icon && (
        <div className="mb-3 flex size-11 items-center justify-center rounded-full border border-border bg-card text-[var(--accent-ink)] shadow-[var(--shadow-ambient)]">
          <Icon className="size-5" aria-hidden="true" />
        </div>
      )}

      <Heading className="text-base font-semibold text-foreground">{title}</Heading>

      {description && (
        <p className="mt-1.5 max-w-md text-sm leading-relaxed text-muted-foreground">
          {description}
        </p>
      )}

      {(primaryAction || secondaryAction) && (
        <div className="mt-5 flex w-full flex-col items-center justify-center gap-2 sm:w-auto sm:flex-row">
          {primaryAction && (
            <Button
              type="button"
              className="w-full sm:w-auto"
              onClick={primaryAction.onClick}
              disabled={primaryAction.disabled}
            >
              {PrimaryIcon && <PrimaryIcon className="size-4" aria-hidden="true" />}
              <span>{primaryAction.label}</span>
            </Button>
          )}
          {secondaryAction && (
            <Button
              type="button"
              variant="outline"
              className="w-full sm:w-auto"
              onClick={secondaryAction.onClick}
              disabled={secondaryAction.disabled}
            >
              {SecondaryIcon && <SecondaryIcon className="size-4" aria-hidden="true" />}
              <span>{secondaryAction.label}</span>
            </Button>
          )}
        </div>
      )}
    </div>
  );
}
