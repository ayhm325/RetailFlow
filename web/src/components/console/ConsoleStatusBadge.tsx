import { cn } from 'cn';
import type { ConsoleTone } from './console-types';

const TONE_CLASSES: Record<ConsoleTone, string> = {
  neutral: 'border-border bg-well text-muted-foreground',
  info: 'border-primary/20 bg-primary/8 text-primary',
  success: 'border-ok-ink/20 bg-ok-bg text-ok-ink',
  warning: 'border-warn-ink/20 bg-warn-bg text-warn-ink',
  danger: 'border-destructive/25 bg-destructive/8 text-destructive',
};

const DOT_CLASSES: Record<ConsoleTone, string> = {
  neutral: 'bg-muted-foreground/60',
  info: 'bg-primary',
  success: 'bg-ok-ink',
  warning: 'bg-warn-ink',
  danger: 'bg-destructive',
};

export interface ConsoleStatusBadgeProps {
  tone: ConsoleTone;
  label: string;
  className?: string;
}

/** Compact status pill with a colored dot; color is never the only signal (label is always shown). */
export function ConsoleStatusBadge({ tone, label, className }: ConsoleStatusBadgeProps) {
  return (
    <span
      data-slot="console-status"
      data-tone={tone}
      className={cn(
        'inline-flex w-fit shrink-0 items-center gap-1.5 rounded-full border px-2.5 py-0.5 text-xs font-medium whitespace-nowrap',
        TONE_CLASSES[tone],
        className
      )}
    >
      <span aria-hidden="true" className={cn('size-1.5 rounded-full', DOT_CLASSES[tone])} />
      {label}
    </span>
  );
}
