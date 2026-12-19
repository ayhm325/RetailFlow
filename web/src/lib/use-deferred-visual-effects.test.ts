import { act, renderHook } from '@testing-library/react';
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';
import { useDeferredVisualEffects } from './use-deferred-visual-effects';

describe('useDeferredVisualEffects', () => {
  const originalIdleCallback = Object.getOwnPropertyDescriptor(window, 'requestIdleCallback');
  const originalCancelIdleCallback = Object.getOwnPropertyDescriptor(window, 'cancelIdleCallback');

  beforeEach(() => {
    vi.useFakeTimers();
    Object.defineProperty(window, 'requestIdleCallback', {
      configurable: true,
      value: undefined,
    });
  });

  afterEach(() => {
    vi.useRealTimers();
    if (originalIdleCallback) {
      Object.defineProperty(window, 'requestIdleCallback', originalIdleCallback);
    } else {
      Reflect.deleteProperty(window, 'requestIdleCallback');
    }
    if (originalCancelIdleCallback) {
      Object.defineProperty(window, 'cancelIdleCallback', originalCancelIdleCallback);
    } else {
      Reflect.deleteProperty(window, 'cancelIdleCallback');
    }
  });

  it('waits until after the initial render before enabling decorative effects', () => {
    const { result, unmount } = renderHook(() => useDeferredVisualEffects());

    expect(result.current).toBe(false);

    act(() => {
      vi.advanceTimersByTime(249);
    });
    expect(result.current).toBe(false);

    act(() => {
      vi.advanceTimersByTime(1);
    });
    expect(result.current).toBe(true);

    unmount();
  });

  it('uses requestIdleCallback when the browser supports it', () => {
    let activate: (() => void) | undefined;
    const cancelIdleCallback = vi.fn();

    Object.defineProperty(window, 'requestIdleCallback', {
      configurable: true,
      value: (callback: () => void) => {
        activate = callback;
        return 42;
      },
    });
    Object.defineProperty(window, 'cancelIdleCallback', {
      configurable: true,
      value: cancelIdleCallback,
    });

    const { result, unmount } = renderHook(() => useDeferredVisualEffects());

    expect(result.current).toBe(false);
    act(() => {
      activate?.();
    });
    expect(result.current).toBe(true);

    unmount();
    expect(cancelIdleCallback).toHaveBeenCalledWith(42);
  });

  it('does not enable or retain effects when disabled before the defer window ends', () => {
    const { result, rerender, unmount } = renderHook(
      ({ enabled }: { enabled: boolean }) => useDeferredVisualEffects(enabled),
      { initialProps: { enabled: false } }
    );

    expect(result.current).toBe(false);

    rerender({ enabled: true });
    expect(result.current).toBe(false);

    rerender({ enabled: false });
    act(() => {
      vi.advanceTimersByTime(250);
    });

    expect(result.current).toBe(false);
    unmount();
  });
});
