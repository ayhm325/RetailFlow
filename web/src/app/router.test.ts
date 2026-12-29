import { act, renderHook } from '@testing-library/react';
import { describe, expect, it, vi } from 'vitest';
import { isSafeLocalPath } from '@/lib/navigation';
import { useSpaRouter } from './router';

describe('useSpaRouter', () => {
  it('accepts only paths that normalize to the application origin', () => {
    expect(isSafeLocalPath('/s/cedar')).toBe(true);
    expect(isSafeLocalPath('/s/cedar?search=ssd')).toBe(true);
    expect(isSafeLocalPath('/s/cedar#catalog')).toBe(true);
    expect(isSafeLocalPath('https://evil.example/path')).toBe(false);
    expect(isSafeLocalPath('//evil.example/path')).toBe(false);
    expect(isSafeLocalPath('/\\evil.example/path')).toBe(false);
  });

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
      result.current.navigate('/s/Storefront?category=storage');
    });
    scrollSpy.mockClear();

    act(() => {
      result.current.navigate('/s/Storefront');
    });
    expect(result.current.pathname).toBe('/s/Storefront');
    expect(result.current.search).toBe('');
    expect(scrollSpy).toHaveBeenCalledWith({ top: 0, behavior: 'auto' });

    scrollSpy.mockRestore();
  });
});
