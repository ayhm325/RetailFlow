import { useCallback, useSyncExternalStore } from 'react';

function getServerSnapshot(): boolean {
  return false;
}

/**
 * Subscribes to `(max-width: ${maxWidthPx}px)` via `useSyncExternalStore` so
 * mobile/tablet-only layouts mount only on compact viewports without duplicate
 * controls in the DOM. Defaults to `767px` (below Tailwind `md`).
 */
export function useCompactViewport(maxWidthPx = 767): boolean {
  const query = `(max-width: ${maxWidthPx}px)`;

  const subscribe = useCallback(
    (callback: () => void): (() => void) => {
      if (typeof window === 'undefined' || typeof window.matchMedia !== 'function') {
        return () => {};
      }
      const mql = window.matchMedia(query);
      mql.addEventListener('change', callback);
      return () => mql.removeEventListener('change', callback);
    },
    [query]
  );

  const getSnapshot = useCallback((): boolean => {
    if (typeof window === 'undefined' || typeof window.matchMedia !== 'function') {
      return false;
    }
    return window.matchMedia(query).matches;
  }, [query]);

  return useSyncExternalStore(subscribe, getSnapshot, getServerSnapshot);
}
