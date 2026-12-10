import { fireEvent, render, screen, waitFor, within } from '@testing-library/react';
import { afterEach, describe, expect, it, vi } from 'vitest';
import { AppRole, StoreType } from '@/api/contracts';
import { shouldHandleSpaNavigation } from '@/app/router';
import PillNav from '@/components/PillNav';
import { AppPreferencesProvider } from '@/lib/i18n';
import { AppHeader } from './AppHeader';

describe('AppHeader & PillNav hardening', () => {
  afterEach(() => {
    vi.unstubAllGlobals();
    vi.restoreAllMocks();
  });

  const store = {
    storeId: 's1',
    storeName: 'Demo Store',
    slug: 'demo-store',
    storeSlug: 'demo-store',
    storeType: StoreType.OnlineOnly,
    currencyCode: 'USD',
    logoUrl: null,
    primaryColor: null,
    contactEmail: null,
    contactPhone: null,
    deliveryEnabled: true,
    pickupEnabled: false,
    publicAddress: null,
  };

  it('handles ordinary primary click via SPA navigation while preserving browser-native behavior for modified clicks', () => {
    const onNavigate = vi.fn();

    render(
      <AppPreferencesProvider>
        <AppHeader slug="demo-store" store={store} activePath="/s/demo-store" onNavigate={onNavigate} />
      </AppPreferencesProvider>
    );

    const primaryActions = within(document.querySelector('.rf-store-header__actions') as HTMLElement);
    const cartLink = primaryActions.getByRole('link', { name: /السلة/ });
    expect(cartLink.getAttribute('href')).toBe('/s/demo-store/cart');

    const catalogLink = screen.getByRole('link', { name: 'الكتالوج' });
    expect(catalogLink.getAttribute('aria-current')).toBe('page');

    // Modified clicks must NOT trigger SPA navigation or preventDefault
    for (const init of [
      { ctrlKey: true },
      { metaKey: true },
      { shiftKey: true },
      { altKey: true },
      { button: 1 },
    ]) {
      const ev = new MouseEvent('click', { bubbles: true, cancelable: true, ...init });
      cartLink.dispatchEvent(ev);
      expect(ev.defaultPrevented).toBe(false);
    }
    expect(onNavigate).not.toHaveBeenCalled();

    // Ordinary primary click triggers SPA navigation and calls preventDefault
    const normalEv = new MouseEvent('click', { bubbles: true, cancelable: true, button: 0 });
    cartLink.dispatchEvent(normalEv);
    expect(normalEv.defaultPrevented).toBe(true);
    expect(onNavigate).toHaveBeenCalledWith('/s/demo-store/cart');
  });

  it('places the NexaCore language switch immediately after Wishlist and toggles locale', async () => {
    window.localStorage.setItem('retailflow.lang', 'ar');
    const nexaStore = {
      ...store,
      storeName: 'NexaCore',
      slug: 'nexacore',
      storeSlug: 'nexacore',
    };

    render(
      <AppPreferencesProvider>
        <AppHeader slug="nexacore" store={nexaStore} activePath="/s/nexacore" onNavigate={vi.fn()} />
      </AppPreferencesProvider>
    );

    const primaryActions = within(document.querySelector('.rf-store-header__actions') as HTMLElement);
    const wishlistLink = primaryActions.getByRole('link', { name: /المفضلة/ });
    const languageButton = screen.getByRole('button', { name: 'Switch language to English' });
    expect(wishlistLink.nextElementSibling).toBe(languageButton);
    expect(languageButton).toHaveTextContent('AR');
    expect(languageButton.querySelector('.rf-language-switch__current')).toHaveTextContent('AR');
    expect(languageButton.querySelector('.rf-language-switch__target')).toHaveTextContent('EN');
    expect(languageButton.getAttribute('aria-pressed')).toBe('true');

    fireEvent.click(languageButton);
    await waitFor(() => expect(document.documentElement.dir).toBe('ltr'));
    const englishLanguageButton = screen.getByRole('button', { name: 'Switch language to Arabic' });
    expect(englishLanguageButton).toHaveTextContent('EN');
    expect(englishLanguageButton.querySelector('.rf-language-switch__current')).toHaveTextContent('EN');
    expect(englishLanguageButton.querySelector('.rf-language-switch__target')).toHaveTextContent('AR');
    expect(englishLanguageButton.getAttribute('aria-pressed')).toBe('false');
    expect(window.localStorage.getItem('retailflow.lang')).toBe('en');
  });

  it('ignores links targeting another browsing context or download links in shouldHandleSpaNavigation', () => {
    const blankAnchor = document.createElement('a');
    blankAnchor.href = '/s/demo-store/cart';
    blankAnchor.target = '_blank';
    expect(
      shouldHandleSpaNavigation({
        defaultPrevented: false,
        button: 0,
        metaKey: false,
        ctrlKey: false,
        shiftKey: false,
        altKey: false,
        currentTarget: blankAnchor,
      } as unknown as React.MouseEvent<HTMLElement>)
    ).toBe(false);

    const downloadAnchor = document.createElement('a');
    downloadAnchor.href = '/receipt.pdf';
    downloadAnchor.setAttribute('download', '');
    expect(
      shouldHandleSpaNavigation({
        defaultPrevented: false,
        button: 0,
        metaKey: false,
        ctrlKey: false,
        shiftKey: false,
        altKey: false,
        currentTarget: downloadAnchor,
      } as unknown as React.MouseEvent<HTMLElement>)
    ).toBe(false);
  });

  it('renders guest vs MerchantOwner items, renders language toggle as button, and switches RTL/LTR', () => {
    const onNavigate = vi.fn();

    const { rerender } = render(
      <AppPreferencesProvider>
        <AppHeader slug="demo-store" store={store} activePath="/s/demo-store" onNavigate={onNavigate} />
      </AppPreferencesProvider>
    );

    expect(screen.queryByRole('link', { name: 'طلباتي' })).toBeNull();
    expect(screen.queryByRole('link', { name: 'لوحة التاجر' })).toBeNull();

    // Language toggle renders as a genuine button inside #btnLang
    const langBtn = document.querySelector('#btnLang button');
    expect(langBtn).toBeTruthy();
    expect(langBtn?.textContent).toContain('EN');

    // Rerender as MerchantOwner
    rerender(
      <AppPreferencesProvider>
        <AppHeader
          slug="demo-store"
          store={store}
          user={{
            userId: 'u1',
            storeId: 's1',
            email: 'owner@demo.local',
            displayName: 'Owner',
            role: AppRole.MerchantOwner,
          }}
          activePath="/s/demo-store/merchant"
          onNavigate={onNavigate}
        />
      </AppPreferencesProvider>
    );

    expect(screen.queryByRole('link', { name: 'طلباتي' })).toBeNull();
    expect(screen.queryByRole('link', { name: 'السلة' })).toBeNull();
    const merchantLink = screen.getByRole('link', { name: 'لوحة التاجر' });
    expect(merchantLink.getAttribute('aria-current')).toBe('page');

    // Re-query after the header switches from storefront to merchant mode.
    const merchantLangBtn = document.querySelector('#btnLang button');
    expect(merchantLangBtn).toBeTruthy();

    // Toggle to English LTR
    fireEvent.click(merchantLangBtn!);
    expect(document.documentElement.dir).toBe('ltr');
    expect(screen.getByRole('link', { name: 'Catalog' })).toBeTruthy();
    expect(screen.getByRole('link', { name: 'Merchant' })).toBeTruthy();
  });

  it('supports localized disclosure button, aria-expanded/aria-controls, logical alignment, Escape, focus restoration, and reduced-motion', async () => {
    const animateSpy = vi.fn(() => ({ cancel: vi.fn(), onfinish: null }));
    HTMLElement.prototype.animate = animateSpy as unknown as typeof HTMLElement.prototype.animate;
    vi.stubGlobal('matchMedia', vi.fn().mockReturnValue({ matches: true, addEventListener: vi.fn(), removeEventListener: vi.fn() }));

    render(
      <PillNav
        items={[
          { label: 'الكتالوج', href: '/s/demo/catalog' },
          { label: 'السلة', href: '/s/demo/cart' },
        ]}
        activeHref="/s/demo/catalog"
        collapse="always"
        ariaLabel="تنقل المتجر"
        openMenuLabel="فتح قائمة التنقل"
        closeMenuLabel="إغلاق قائمة التنقل"
        textColor="var(--sidebar-fg)"
      />
    );

    const toggleBtn = screen.getByRole('button', { name: 'فتح قائمة التنقل' });
    expect(toggleBtn.getAttribute('aria-expanded')).toBe('false');
    const panelId = toggleBtn.getAttribute('aria-controls');
    expect(panelId).toBeTruthy();

    fireEvent.click(toggleBtn);
    expect(toggleBtn.getAttribute('aria-expanded')).toBe('true');
    expect(toggleBtn.getAttribute('aria-label')).toBe('إغلاق قائمة التنقل');

    const panel = document.getElementById(panelId!);
    expect(panel).toBeTruthy();
    const menuItems = screen.getAllByRole('link', { name: /الكتالوج|السلة/ });
    expect(menuItems[0].className).toContain('text-start');
    expect(menuItems[0].className).not.toContain('text-left');

    // Escape closes and restores focus to toggleBtn
    fireEvent.keyDown(document, { key: 'Escape' });
    await waitFor(() => {
      expect(toggleBtn.getAttribute('aria-expanded')).toBe('false');
    });
    expect(document.activeElement).toBe(toggleBtn);

    // Reduced motion skipped WAAPI animate calls
    expect(animateSpy).not.toHaveBeenCalled();
  });
});
