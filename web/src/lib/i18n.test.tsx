// @vitest-environment jsdom
import { render, screen, fireEvent, cleanup } from '@testing-library/react';
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';
import { AppPreferencesProvider } from './i18n';
import { LANG_STORAGE_KEY, readPersistedLang, useAppPreferences } from './app-preferences';

function LangProbe() {
  const { lang, isAr, locale, toggleLang } = useAppPreferences();
  return (
    <div>
      <span data-testid="lang">{lang}</span>
      <span data-testid="dir">{isAr ? 'rtl' : 'ltr'}</span>
      <span data-testid="locale">{locale}</span>
      <button type="button" onClick={toggleLang}>
        Toggle
      </button>
    </div>
  );
}

describe('AppPreferencesProvider language persistence', () => {
  beforeEach(() => {
    window.localStorage.clear();
    document.documentElement.lang = '';
    document.documentElement.dir = '';
  });

  afterEach(() => {
    cleanup();
    vi.restoreAllMocks();
  });

  it('defaults to Arabic (ar / rtl) when no preference is stored and ignores invalid values', () => {
    expect(readPersistedLang()).toBe('ar');
    window.localStorage.setItem(LANG_STORAGE_KEY, 'fr');
    expect(readPersistedLang()).toBe('ar');

    render(
      <AppPreferencesProvider>
        <LangProbe />
      </AppPreferencesProvider>,
    );

    expect(screen.getByTestId('lang').textContent).toBe('ar');
    expect(document.documentElement.lang).toBe('ar');
    expect(document.documentElement.dir).toBe('rtl');
  });

  it('persists toggled language across remounts without storing non-UI data', () => {
    const { unmount } = render(
      <AppPreferencesProvider>
        <LangProbe />
      </AppPreferencesProvider>,
    );

    fireEvent.click(screen.getByRole('button', { name: 'Toggle' }));
    expect(screen.getByTestId('lang').textContent).toBe('en');
    expect(document.documentElement.lang).toBe('en');
    expect(document.documentElement.dir).toBe('ltr');
    expect(window.localStorage.getItem(LANG_STORAGE_KEY)).toBe('en');
    expect(Object.keys(window.localStorage)).toEqual([LANG_STORAGE_KEY]);

    unmount();

    render(
      <AppPreferencesProvider>
        <LangProbe />
      </AppPreferencesProvider>,
    );

    expect(screen.getByTestId('lang').textContent).toBe('en');
    expect(screen.getByTestId('locale').textContent).toBe('en-US');
    expect(document.documentElement.dir).toBe('ltr');
  });

  it('falls back safely to ar when localStorage throws', () => {
    vi.spyOn(Storage.prototype, 'getItem').mockImplementation(() => {
      throw new DOMException('Blocked', 'SecurityError');
    });
    vi.spyOn(Storage.prototype, 'setItem').mockImplementation(() => {
      throw new DOMException('Blocked', 'SecurityError');
    });

    expect(readPersistedLang()).toBe('ar');

    render(
      <AppPreferencesProvider>
        <LangProbe />
      </AppPreferencesProvider>,
    );

    expect(screen.getByTestId('lang').textContent).toBe('ar');
    fireEvent.click(screen.getByRole('button', { name: 'Toggle' }));
    expect(screen.getByTestId('lang').textContent).toBe('en');
  });
});
