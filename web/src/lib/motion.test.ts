import { afterEach, describe, expect, it, vi } from 'vitest';
import { getMotionSafeScrollBehavior } from './motion';

describe('getMotionSafeScrollBehavior', () => {
  const originalMatchMedia = window.matchMedia;

  afterEach(() => {
    if (originalMatchMedia) {
      Object.defineProperty(window, 'matchMedia', { configurable: true, writable: true, value: originalMatchMedia });
    } else {
      Reflect.deleteProperty(window, 'matchMedia');
    }
    vi.restoreAllMocks();
  });

  it('uses instant scrolling when reduced motion is requested', () => {
    Object.defineProperty(window, 'matchMedia', {
      configurable: true,
      writable: true,
      value: vi.fn().mockReturnValue({ matches: true }),
    });

    expect(getMotionSafeScrollBehavior()).toBe('auto');
  });

  it('uses smooth scrolling when reduced motion is not requested', () => {
    Object.defineProperty(window, 'matchMedia', {
      configurable: true,
      writable: true,
      value: vi.fn().mockReturnValue({ matches: false }),
    });

    expect(getMotionSafeScrollBehavior()).toBe('smooth');
  });

  it('falls back to instant scrolling when matchMedia is unavailable', () => {
    Reflect.deleteProperty(window, 'matchMedia');

    expect(getMotionSafeScrollBehavior()).toBe('auto');
  });
});
