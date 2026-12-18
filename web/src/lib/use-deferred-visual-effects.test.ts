import { act, renderHook } from '@testing-library/react';
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';
import { useDeferredVisualEffects } from './use-deferred-visual-effects';

describe('useDeferredVisualEffects', () => {
  const originalIdleCallback = Object.getOwnPropertyDescriptor(window, 'requestIdleCallback');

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
