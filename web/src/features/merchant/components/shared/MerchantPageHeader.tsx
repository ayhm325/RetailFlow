import type { ReactNode } from 'react';
import { cn } from 'cn';
import { useAppPreferences } from '@/lib/app-preferences';

export interface MerchantPageHeaderProps {
  title: string;
  eyebrow?: string;
  description?: string;
  breadcrumb?: ReactNode;
  leading?: ReactNode;
  actions?: ReactNode;
  className?: string;
}

/**
 * Canonical page header for Merchant workspace sections.
 * Enforces a single primary `<h1>`, logical RTL/LTR alignment, and responsive action wrapping.
 */
export function MerchantPageHeader({
  title,
  eyebrow,
  description,
  breadcrumb,
  leading,
  actions,
  className,
}: MerchantPageHeaderProps) {
  const { isAr } = useAppPreferences();

  return (
    <header
      data-slot="merchant-page-header"
      className={cn(
        'flex flex-col gap-3 border-b border-border pb-4 text-start sm:flex-row sm:items-end sm:justify-between',
        className
      )}
    >
      <div className="min-w-0 flex-1 space-y-1.5">
        {breadcrumb && <div className="mb-1">{breadcrumb}</div>}
        <div className="flex items-start gap-3">
          {leading && <div className="mt-0.5 shrink-0">{leading}</div>}
          <div className="min-w-0 flex-1 space-y-1">
            {eyebrow && (
              <p
                className={cn(
                  'text-xs font-semibold text-[var(--accent-ink)]',
                  !isAr && 'tracking-wider uppercase'
                )}
              >
                {eyebrow}
              </p>
            )}
            <h1
              className={cn(
                'text-[1.5rem] leading-[1.2] font-bold text-foreground sm:text-[1.75rem]',
                !isAr && 'tracking-tight'
              )}
            >
              {title}
            </h1>
            {description && (
              <p className="max-w-2xl text-[13px] leading-relaxed text-muted-foreground sm:text-sm">
                {description}
              </p>
            )}
          </div>
        </div>
      </div>

      {actions && (
        <div className="flex min-w-0 max-w-full flex-wrap items-center gap-2 sm:justify-end">
          {actions}
        </div>
      )}
    </header>
  );
}
