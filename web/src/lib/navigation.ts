import type { MouseEvent as ReactMouseEvent } from 'react';

/** Returns true only for in-app absolute paths (never protocol-relative URLs). */
export function isSafeLocalPath(target: string): boolean {
  return target.startsWith('/') && !target.startsWith('//');
}

/** Determines whether an anchor click can be intercepted by the SPA router. */
export function shouldHandleSpaNavigation(event: ReactMouseEvent<HTMLElement>): boolean {
  if (
    event.defaultPrevented ||
    event.button !== 0 ||
    event.metaKey ||
    event.ctrlKey ||
    event.shiftKey ||
    event.altKey
  ) {
    return false;
  }

  const anchor =
    event.currentTarget instanceof HTMLAnchorElement
      ? event.currentTarget
      : event.currentTarget.closest('a');

  if (anchor) {
    const target = anchor.getAttribute('target');
    if (target && target.toLowerCase() !== '_self') return false;
    if (anchor.hasAttribute('download')) return false;
  }

  return true;
}
