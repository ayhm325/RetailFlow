import { fireEvent, render, screen, waitFor, within } from '@testing-library/react';
import { afterEach, describe, expect, it, vi } from 'vitest';
import { AppRole, StoreType } from '@/api/contracts';
import { shouldHandleSpaNavigation } from '@/lib/navigation';
import PillNav from '@/components/effects/PillNav';
import { AppPreferencesProvider } from '@/lib/i18n';
import { AppHeader } from './AppHeader';

vi.mock('@/components/effects/Silk', () => ({
  default: () => <div data-testid="merchant-silk-webgl" aria-hidden="true" />,
}));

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

  it('uses crisp light header without Silk WebGL backdrop when the MerchantOwner header is rendered', () => {
    const onNavigate = vi.fn();
    const { rerender } = render(
      <AppPreferencesProvider>
        <AppHeader slug="demo-store" store={store} activePath="/s/demo-store" onNavigate={onNavigate} />
      </AppPreferencesProvider>
    );

    expect(screen.queryByTestId('merchant-silk-webgl')).toBeNull();
    expect(document.querySelector('.rf-app-header--merchant')).toBeNull();

    rerender(
      <AppPreferencesProvider>
        <AppHeader
          slug="demo-store"
          store={store}
          user={{
            userId: 'merchant-user',
            storeId: 'merchant-store',
            email: 'owner@example.test',
            displayName: 'Merchant Owner',
            role: AppRole.MerchantOwner,
          }}
          activePath="/s/demo-store/merchant"
          onNavigate={onNavigate}
        />
      </AppPreferencesProvider>
    );

    const merchantHeader = document.querySelector('.rf-app-header--merchant');
    expect(merchantHeader).toBeInTheDocument();
    expect(merchantHeader).toHaveClass('bg-white');
    expect(screen.queryByTestId('merchant-silk-webgl')).toBeNull();
  });

  it('shows the live guest cart quantity and formatted subtotal in the NexaCore header', () => {
    window.localStorage.setItem('retailflow.lang', 'en');
    window.localStorage.setItem('retailflow.guest-cart.v1:nexacore', JSON.stringify({
      storeId: 'guest:nexacore',
      customerId: 'guest',
      currencyCode: 'JOD',
      subtotal: 37.99,
      items: [
        { productId: 'p1', productName: 'Keyboard', sku: null, unitPrice: 12.5, quantity: 1, lineTotal: 12.5, isAvailable: true },
        { productId: 'p2', productName: 'Mouse', sku: null, unitPrice: 12.745, quantity: 2, lineTotal: 25.49, isAvailable: true },
      ],
    }));
    const nexaStore = { ...store, storeName: 'NexaCore', slug: 'nexacore', storeSlug: 'nexacore', currencyCode: 'JOD' };

    render(
      <AppPreferencesProvider>
        <AppHeader slug="nexacore" store={nexaStore} activePath="/s/nexacore" onNavigate={vi.fn()} />
      </AppPreferencesProvider>
    );

    const cartLink = screen.getByRole('link', { name: /Cart, 3 items, total 37\.990 JOD/i });
    expect(cartLink).toHaveClass('rf-header-action--cart');
    expect(cartLink.querySelector('.rf-header-count')).toHaveTextContent('3');
    expect(cartLink.querySelector('.rf-header-action__cart-label')).toHaveTextContent('Cart');
    expect(cartLink.querySelector('.rf-header-action__cart-label')).toHaveTextContent('37.990 JOD');

    window.localStorage.removeItem('retailflow.guest-cart.v1:nexacore');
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
    const languageButton = screen.getByRole('button', { name: 'AR — Switch language to English' });
    expect(wishlistLink.nextElementSibling).toBe(languageButton);
    expect(languageButton).toHaveClass('rf-language-toggle');
    expect(languageButton).toHaveTextContent(/^AR$/);
    expect(languageButton.querySelector('.rf-language-switch__current')).toBeNull();
    expect(languageButton.querySelector('.rf-language-switch__target')).toBeNull();
    expect(languageButton.getAttribute('aria-pressed')).toBe('true');

    fireEvent.click(languageButton);
    await waitFor(() => expect(document.documentElement.dir).toBe('ltr'));
    const englishLanguageButton = screen.getByRole('button', { name: 'EN — Switch language to Arabic' });
    expect(englishLanguageButton).toHaveClass('rf-language-toggle');
    expect(englishLanguageButton).toHaveTextContent(/^EN$/);
    expect(englishLanguageButton.querySelector('.rf-language-switch__current')).toBeNull();
    expect(englishLanguageButton.querySelector('.rf-language-switch__target')).toBeNull();
    expect(englishLanguageButton.getAttribute('aria-pressed')).toBe('false');
    expect(window.localStorage.getItem('retailflow.lang')).toBe('en');
  });

  it('marks the exact NexaCore category route as the current page', () => {
    const nexaStore = {
      ...store,
      storeName: 'NexaCore',
      slug: 'nexacore',
      storeSlug: 'nexacore',
    };

    render(
      <AppPreferencesProvider>
        <AppHeader
          slug="nexacore"
          store={nexaStore}
          activePath="/s/nexacore/category/gaming-pcs"
          onNavigate={vi.fn()}
        />
      </AppPreferencesProvider>
    );

    const categoryLink = screen.getByRole('link', { name: 'Gaming PCs' });
    expect(categoryLink).toHaveAttribute('href', '/s/nexacore/category/gaming-pcs');
    expect(categoryLink).toHaveAttribute('aria-current', 'page');
    expect(categoryLink).toHaveClass('is-active');
  });

  it('renders a seamless category marquee with a non-focusable visual duplicate and pauses on hover', () => {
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

    const railShell = document.querySelector('.rf-nexa-nav__rail-shell') as HTMLElement;
    const groups = railShell.querySelectorAll('.rf-nexa-nav__marquee-group');
    expect(groups).toHaveLength(2);
    expect(within(groups[0] as HTMLElement).getByRole('link', { name: 'Gaming PCs' })).toBeInTheDocument();
    expect(groups[1]).toHaveAttribute('aria-hidden', 'true');
    expect(groups[1].querySelector('a')).toHaveAttribute('tabindex', '-1');

    fireEvent.mouseEnter(railShell);
    expect(railShell).toHaveClass('is-paused');
    fireEvent.mouseLeave(railShell);
    expect(railShell).not.toHaveClass('is-paused');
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

    // Language toggle renders as a single genuine button with id #btnLang
    expect(document.querySelectorAll('#btnLang')).toHaveLength(1);
    expect(document.querySelectorAll('.rf-language-toggle')).toHaveLength(1);
    const langBtn = document.querySelector('#btnLang');
    expect(langBtn?.tagName).toBe('BUTTON');
    expect(langBtn?.textContent).toContain('AR');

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
    const merchantLangBtn = document.querySelector('#btnLang');
    expect(merchantLangBtn?.tagName).toBe('BUTTON');
    expect(merchantLangBtn).toHaveClass('rf-language-toggle');

    // Toggle to English LTR
    fireEvent.click(merchantLangBtn!);
    expect(document.documentElement.dir).toBe('ltr');
    expect(screen.getByRole('link', { name: 'Catalog' })).toBeTruthy();
    expect(screen.getByRole('link', { name: 'Merchant' })).toBeTruthy();
  });

  it('keeps NexaCore merchant navigation and sign-out readable on the white merchant header', () => {
    window.localStorage.setItem('retailflow.lang', 'en');
    const onNavigate = vi.fn();
    const onLogout = vi.fn();
    const nexaStore = {
      ...store,
      storeName: 'NexaCore',
      slug: 'nexacore',
      storeSlug: 'nexacore',
      currencyCode: 'JOD',
    };
    const merchantUser = {
      userId: 'u-owner',
      storeId: 's-nexa',
      email: 'owner@nexacore.example',
      displayName: 'Store Owner',
      role: AppRole.MerchantOwner,
    };

    const { rerender } = render(
      <AppPreferencesProvider>
        <AppHeader
          slug="nexacore"
          store={nexaStore}
          user={merchantUser}
          activePath="/s/nexacore/merchant"
          onNavigate={onNavigate}
          onLogout={onLogout}
        />
      </AppPreferencesProvider>
    );

    const header = document.querySelector('.rf-app-header--merchant');
    expect(header).toHaveClass('rf-app-header--merchant');
    expect(screen.getByRole('link', { name: 'Catalog' })).toHaveClass('rf-merchant-topbar__link');
    expect(screen.getByRole('link', { name: 'Merchant' })).toHaveClass('rf-merchant-topbar__link', 'is-active');
    expect(screen.getByRole('link', { name: 'Merchant' })).toHaveAttribute('aria-current', 'page');
    expect(screen.getByRole('button', { name: 'Sign out' })).toHaveClass('rf-merchant-topbar__logout');
    expect(screen.getByRole('button', { name: 'EN — Switch language to Arabic' })).toHaveClass('rf-language-toggle--merchant');

    fireEvent.click(screen.getByRole('button', { name: 'Sign out' }));
    expect(onLogout).toHaveBeenCalledTimes(1);

    rerender(
      <AppPreferencesProvider>
        <AppHeader
          slug="nexacore"
          store={nexaStore}
          user={merchantUser}
          activePath="/s/nexacore"
          onNavigate={onNavigate}
          onLogout={onLogout}
        />
      </AppPreferencesProvider>
    );

    expect(document.querySelector('.rf-store-header--nexacore')).toBeInTheDocument();
    expect(document.querySelector('.rf-app-header--merchant')).toBeNull();
    window.localStorage.removeItem('retailflow.lang');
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
