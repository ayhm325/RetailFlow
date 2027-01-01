import type { ReactNode } from 'react';

export interface ConsolePageHeaderProps {
  title: string;
  description?: string;
  eyebrow?: ReactNode;
  actions?: ReactNode;
  /** Use `h1` for the page-level heading (default) or `h2` for nested views. */
  headingLevel?: 'h1' | 'h2';
}

export function ConsolePageHeader({
  title,
  description,
  eyebrow,
  actions,
  headingLevel = 'h1',
}: ConsolePageHeaderProps) {
  const Heading = headingLevel;
  return (
    <header className="flex flex-col gap-4 sm:flex-row sm:items-end sm:justify-between">
      <div className="min-w-0 space-y-1">
        {eyebrow ? <div className="text-xs font-medium text-muted-foreground">{eyebrow}</div> : null}
        <Heading className="truncate text-2xl font-semibold tracking-tight text-foreground">{title}</Heading>
        {description ? <p className="max-w-3xl text-sm text-muted-foreground">{description}</p> : null}
      </div>
      {actions ? <div className="flex shrink-0 flex-wrap items-center gap-2">{actions}</div> : null}
    </header>
  );
}
