import { useEffect, useRef, useState, type ReactNode } from 'react';
import { cn } from 'cn';

export interface TableScrollContainerProps {
  children: ReactNode;
  className?: string;
  /** Additional classes applied to the inner horizontal scroll element. */
  scrollClassName?: string;
  /** Optional data-slot override for the inner scroll element. */
  scrollDataSlot?: string;
}

/**
 * Neutral shared horizontal scroll container for wide desktop data tables.
 * - Shows subtle decorative edge fades only when actual horizontal overflow exists.
 * - Updates dynamically via ResizeObserver on both container and table content.
 * - Makes the scroll container keyboard-focusable (`tabIndex={0}`) only while overflowing.
 * - Uses logical edge positions (`start-0` / `end-0`) for reliable LTR and RTL rendering.
 */
export function TableScrollContainer({
  children,
  className,
  scrollClassName,
  scrollDataSlot = 'table-scroll-container',
}: TableScrollContainerProps) {
  const scrollRef = useRef<HTMLDivElement>(null);
  const [hasOverflow, setHasOverflow] = useState(false);

  useEffect(() => {
    const el = scrollRef.current;
    if (!el) return;

    const measure = () => {
      const next = el.scrollWidth - el.clientWidth > 1;
      setHasOverflow(prev => (prev === next ? prev : next));
    };

    measure();

    if (typeof ResizeObserver === 'undefined') {
      return undefined;
    }

    const observer = new ResizeObserver(measure);
    observer.observe(el);
    if (el.firstElementChild) {
      observer.observe(el.firstElementChild);
    }

    return () => observer.disconnect();
  }, [children]);

  return (
    <div className={cn('relative min-w-0', className)}>
      <div
        ref={scrollRef}
        tabIndex={hasOverflow ? 0 : undefined}
        data-slot={scrollDataSlot}
        data-scroll-overflow={hasOverflow ? 'true' : 'false'}
        className={cn(
          'overflow-x-auto',
          hasOverflow &&
            'focus-visible:outline-2 focus-visible:outline-ring focus-visible:outline-offset-2',
          scrollClassName
        )}
      >
        {children}
      </div>
      {hasOverflow && (
        <>
          <div
            aria-hidden="true"
            data-slot="table-scroll-fade-start"
            className="pointer-events-none absolute inset-y-0 start-0 w-5 bg-gradient-to-r from-[var(--merchant-card-default,var(--card))]/90 to-transparent rtl:bg-gradient-to-l"
          />
          <div
            aria-hidden="true"
            data-slot="table-scroll-fade-end"
            className="pointer-events-none absolute inset-y-0 end-0 w-5 bg-gradient-to-l from-[var(--merchant-card-default,var(--card))]/90 to-transparent rtl:bg-gradient-to-r"
          />
        </>
      )}
    </div>
  );
}
