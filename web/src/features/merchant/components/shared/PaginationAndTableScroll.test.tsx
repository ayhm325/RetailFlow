import { act, fireEvent, render, screen } from '@testing-library/react';
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';
import { AppPreferencesContext, type AppPreferencesContextValue } from '@/lib/app-preferences';
import { MerchantDataTable } from './MerchantDataTable';
import { MerchantPagination } from './MerchantPagination';

const enPrefs: AppPreferencesContextValue = {
  lang: 'en',
  toggleLang: () => {},
  density: 'sculpted',
  toggleDensity: () => {},
  isAr: false,
  locale: 'en-US',
};

const arPrefs: AppPreferencesContextValue = {
  lang: 'ar',
  toggleLang: () => {},
  density: 'sculpted',
  toggleDensity: () => {},
  isAr: true,
  locale: 'ar-JO',
};

describe('Phase 03.4.2 — MerchantPagination Touch Targets & MerchantDataTable Scroll Affordance', () => {
  const resizeCallbacks: Array<() => void> = [];
  let mockClientWidth = 600;
  let mockScrollWidth = 600;

  beforeEach(() => {
    resizeCallbacks.length = 0;
    mockClientWidth = 600;
    mockScrollWidth = 600;

    class MockResizeObserver {
      constructor(cb: () => void) {
        resizeCallbacks.push(cb);
      }
      observe() {}
      disconnect() {}
      unobserve() {}
    }
    vi.stubGlobal('ResizeObserver', MockResizeObserver);

    Object.defineProperty(HTMLElement.prototype, 'clientWidth', {
      configurable: true,
      get() {
        return mockClientWidth;
      },
    });
    Object.defineProperty(HTMLElement.prototype, 'scrollWidth', {
      configurable: true,
      get() {
        return mockScrollWidth;
      },
    });
  });

  afterEach(() => {
    vi.unstubAllGlobals();
  });

  it('MerchantPagination enforces 44px compact targets (md default and lg override) and preserves disabled/RTL state', () => {
    const onPageChange = vi.fn();
    const { rerender } = render(
      <AppPreferencesContext.Provider value={enPrefs}>
        <MerchantPagination page={1} totalPages={3} totalCount={50} onPageChange={onPageChange} />
      </AppPreferencesContext.Provider>
    );

    const prevBtn = screen.getByRole('button', { name: 'Previous' });
    const nextBtn = screen.getByRole('button', { name: 'Next' });

    expect(prevBtn).toBeDisabled();
    expect(prevBtn).toHaveClass('min-h-11', 'min-w-11', 'md:min-h-9', 'md:min-w-0');
    expect(nextBtn).toHaveClass('min-h-11', 'min-w-11', 'md:min-h-9', 'md:min-w-0');

    fireEvent.click(nextBtn);
    expect(onPageChange).toHaveBeenCalledWith(2);

    rerender(
      <AppPreferencesContext.Provider value={arPrefs}>
        <div dir="rtl" lang="ar">
          <MerchantPagination
            page={2}
            totalPages={3}
            totalCount={50}
            compactBreakpoint="lg"
            onPageChange={onPageChange}
          />
        </div>
      </AppPreferencesContext.Provider>
    );

    const arPrev = screen.getByRole('button', { name: 'السابق' });
    const arNext = screen.getByRole('button', { name: 'التالي' });
    expect(arPrev).toHaveClass('min-h-11', 'min-w-11', 'lg:min-h-9', 'lg:min-w-0');
    expect(arNext).toHaveClass('min-h-11', 'min-w-11', 'lg:min-h-9', 'lg:min-w-0');
    fireEvent.click(arPrev);
    expect(onPageChange).toHaveBeenCalledWith(1);
  });

  it('MerchantDataTable shows edge fade affordances only when horizontal overflow exists and updates via ResizeObserver', () => {
    const { container } = render(
      <div dir="rtl">
        <MerchantDataTable
          isCompactViewport={false}
          desktopTable={
            <table>
              <tbody>
                <tr>
                  <td>Row 1</td>
                </tr>
              </tbody>
            </table>
          }
          mobileCards={<div>Mobile card</div>}
        />
      </div>
    );

    const scrollEl = container.querySelector('[data-slot="merchant-table-scroll"]')!;
    expect(scrollEl).toHaveAttribute('data-scroll-overflow', 'false');
    expect(container.querySelector('[data-slot="table-scroll-fade-start"]')).toBeNull();
    expect(container.querySelector('[data-slot="table-scroll-fade-end"]')).toBeNull();

    // Simulate container narrowing so table overflows horizontally
    mockClientWidth = 400;
    mockScrollWidth = 850;
    act(() => {
      resizeCallbacks.forEach(cb => cb());
    });

    expect(scrollEl).toHaveAttribute('data-scroll-overflow', 'true');
    const fadeStart = container.querySelector('[data-slot="table-scroll-fade-start"]');
    const fadeEnd = container.querySelector('[data-slot="table-scroll-fade-end"]');
    expect(fadeStart).toHaveAttribute('aria-hidden', 'true');
    expect(fadeEnd).toHaveAttribute('aria-hidden', 'true');
    expect(fadeStart).toHaveClass('pointer-events-none');
    expect(fadeEnd).toHaveClass('pointer-events-none');

    // Simulate container widening so overflow resolves
    mockClientWidth = 900;
    mockScrollWidth = 850;
    act(() => {
      resizeCallbacks.forEach(cb => cb());
    });

    expect(scrollEl).toHaveAttribute('data-scroll-overflow', 'false');
    expect(container.querySelector('[data-slot="table-scroll-fade-start"]')).toBeNull();
    expect(container.querySelector('[data-slot="table-scroll-fade-end"]')).toBeNull();
  });

  it('MerchantDataTable does not mount scroll container or fade cues in compact mobile mode', () => {
    mockClientWidth = 360;
    mockScrollWidth = 900;

    const { container } = render(
      <MerchantDataTable
        isCompactViewport={true}
        desktopTable={<table><tbody><tr><td>Desktop</td></tr></tbody></table>}
        mobileCards={<div data-testid="mobile-only-card">Card view</div>}
      />
    );

    expect(screen.getByTestId('mobile-only-card')).toBeInTheDocument();
    expect(container.querySelector('[data-slot="merchant-table-scroll"]')).toBeNull();
    expect(container.querySelector('[data-slot="table-scroll-fade-start"]')).toBeNull();
    expect(container.querySelector('[data-slot="table-scroll-fade-end"]')).toBeNull();
  });
});
