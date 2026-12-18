import { useEffect, useState } from 'react';

type IdleSchedulerWindow = Window & {
  requestIdleCallback?: (callback: () => void, options?: { timeout: number }) => number;
  cancelIdleCallback?: (handle: number) => void;
};

export function useDeferredVisualEffects(enabled = true): boolean {
  const [ready, setReady] = useState(false);

  useEffect(() => {
    if (!enabled) {
      setReady(false);
      return;
    }

    let idleHandle: number | undefined;
    let timeoutHandle: number | undefined;
    const activate = () => setReady(true);
    const idleWindow = window as IdleSchedulerWindow;

    if (typeof idleWindow.requestIdleCallback === 'function') {
      idleHandle = idleWindow.requestIdleCallback(activate, { timeout: 1200 });
    } else {
      // Safari and older browsers do not expose requestIdleCallback. Defer until
      // after the first paint rather than mounting WebGL canvases during hydration.
      timeoutHandle = window.setTimeout(activate, 250);
    }

    return () => {
      if (idleHandle !== undefined) {
        idleWindow.cancelIdleCallback?.(idleHandle);
      }
      if (timeoutHandle !== undefined) {
        window.clearTimeout(timeoutHandle);
      }
    };
  }, [enabled]);

  return enabled && ready;
}
