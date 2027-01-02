import type { ReactNode } from 'react';
import { cn } from 'cn';

export interface ConsolePanelProps {
  title: string;
  description?: string;
  actions?: ReactNode;
  children: ReactNode;
  className?: string;
  /** Removes inner padding so tables/lists can run edge-to-edge. */
  flush?: boolean;
  headingLevel?: 'h2' | 'h3';
}

/** Titled surface used for every console section (lists, forms, summaries). */
export function ConsolePanel({
  title,
  description,
  actions,
  children,
  className,
  flush = false,
  headingLevel = 'h2',
}: ConsolePanelProps) {
  const Heading = headingLevel;
  return (
    <section
      data-slot="console-panel"
      className={cn(
        'min-w-0 overflow-hidden rounded-[var(--radius-card)] border border-border bg-card shadow-[var(--shadow-ambient)]',
        className
      )}
    >
      <div className="flex flex-wrap items-start justify-between gap-3 border-b border-border px-5 py-4">
        <div className="min-w-0 space-y-0.5">
          <Heading className="text-sm font-semibold text-foreground">{title}</Heading>
          {description ? <p className="text-xs text-muted-foreground">{description}</p> : null}
        </div>
        {actions ? <div className="flex max-w-full min-w-0 flex-wrap items-center gap-2">{actions}</div> : null}
      </div>
      <div className={flush ? undefined : 'p-5'}>{children}</div>
    </section>
  );
}
