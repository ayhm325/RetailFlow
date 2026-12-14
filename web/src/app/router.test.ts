import { act, renderHook } from '@testing-library/react';
import { describe, expect, it, vi } from 'vitest';
import { useSpaRouter } from './router';

describe('useSpaRouter', () => {
  it('scrolls to top on pathname change without hash, and skips scroll on hash navigation', () => {
    const scrollSpy = vi.spyOn(window, 'scrollTo').mockImplementation(() => {});
    window.history.replaceState(null, '', '/s/cedar');

    const { result } = renderHook(() => useSpaRouter());

    act(() => {
      result.current.navigate('/s/cedar/shop');
    });
    expect(scrollSpy).toHaveBeenCalledWith({ top: 0, behavior: 'auto' });

    scrollSpy.mockClear();

    act(() => {
      result.current.navigate('/s/cedar/about#shipping');
    });
    expect(scrollSpy).not.toHaveBeenCalled();

    act(() => {
      result.current.navigate('/s/nexacore?category=storage');
    });
    scrollSpy.mockClear();

    act(() => {
      result.current.navigate('/s/nexacore');
    });
    expect(result.current.pathname).toBe('/s/nexacore');
    expect(result.current.search).toBe('');
    expect(scrollSpy).toHaveBeenCalledWith({ top: 0, behavior: 'auto' });

    scrollSpy.mockRestore();
  });
});
