import { describe, expect, it } from 'vitest';
import { getHeaderCategoryName, getStorefrontNavigationFallback } from './header-navigation';

describe('header navigation view model', () => {
  it('exposes a stable fallback hierarchy with every child linked to a root category', () => {
    const fallback = getStorefrontNavigationFallback();
    const rootIds = new Set(fallback.rootCategories.map(category => category.id));
    expect(fallback.rootCategories.length).toBeGreaterThan(10);
    expect(fallback.allCategories.length).toBeGreaterThan(fallback.rootCategories.length);
    expect(
      fallback.allCategories
        .filter(category => category.parentCategoryId !== null)
        .every(category => rootIds.has(category.parentCategoryId!)),
    ).toBe(true);
  });

  it('uses localized category names when Arabic is active and falls back to the base name', () => {
    expect(getHeaderCategoryName({ id: 'c1', slug: 'c1', name: 'Storage', nameAr: 'التخزين' } as never, true)).toBe('التخزين');
    expect(getHeaderCategoryName({ id: 'c1', slug: 'c1', name: 'Storage', nameAr: ' ' } as never, true)).toBe('Storage');
    expect(getHeaderCategoryName({ id: 'c1', slug: 'c1', name: 'Storage' } as never, false)).toBe('Storage');
  });
});
