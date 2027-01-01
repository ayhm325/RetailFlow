import type { LucideIcon } from 'lucide-react';
import { cn } from 'cn';
import { Skeleton } from '@/components/ui/skeleton';
import type { ConsoleTone } from './console-types';

const ICON_TONE: Record<ConsoleTone, string> = {
  neutral: 'bg-well text-foreground',
  info: 'bg-primary/10 text-primary',
  success: 'bg-ok-bg text-ok-ink',
  warning: 'bg-warn-bg text-warn-ink',
  danger: 'bg-destructive/10 text-destructive',
};

export interface ConsoleKpiCardProps {
  label: string;
  value: number | string;
  icon: LucideIcon;
  tone?: ConsoleTone;
  hint?: string;
  loading?: boolean;
  /** When provided the card becomes a button (e.g. jump to a filtered list). */
  onClick?: () => void;
}

export function ConsoleKpiCard({
  label,
  value,
  icon: Icon,
  tone = 'neutral',
  hint,
  loading = false,
  onClick,
}: ConsoleKpiCardProps) {
  const body = (
    <>
      <div className="flex items-start justify-between gap-3">
        <p className="text-xs font-medium text-muted-foreground">{label}</p>
        <span
          aria-hidden="true"
          className={cn('flex size-8 shrink-0 items-center justify-center rounded-lg', ICON_TONE[tone])}
        >
          <Icon className="size-4" />
        </span>
      </div>
      {loading ? (
        <Skeleton className="mt-2 h-8 w-16" />
      ) : (
        <p className="mt-1 text-2xl font-semibold tracking-tight tabular-nums text-foreground">{value}</p>
      )}
      {hint ? <p className="mt-1 text-xs text-muted-foreground">{hint}</p> : null}
    </>
  );

  const className =
    'rf-console-kpi flex min-w-0 flex-col rounded-[var(--radius-card)] border border-border bg-card p-4 text-start shadow-[var(--shadow-ambient)]';

  if (onClick) {
    return (
      <button
        type="button"
        onClick={onClick}
        className={cn(
          className,
          'cursor-pointer transition-[border-color,box-shadow] hover:border-primary/35 hover:shadow-[var(--shadow-raised)] focus-visible:outline-none focus-visible:ring-[3px] focus-visible:ring-ring/40'
        )}
      >
        {body}
      </button>
    );
  }

  return <div className={className}>{body}</div>;
}
