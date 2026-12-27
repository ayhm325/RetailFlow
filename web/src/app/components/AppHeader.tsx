import { lazy, Suspense } from 'react';
import { useReducedMotion } from 'motion/react';
import { Globe, LayoutGrid, LogOut, Menu, ShoppingBag, Store, X } from 'lucide-react';
import type { AuthenticatedUserDto, PublicStoreIdentityDto } from '@/api/contracts';
import { OptionalVisualEffectBoundary } from '@/components/shared/OptionalVisualEffectBoundary';
import { followLocalLink, useAppHeaderData } from '../hooks/useAppHeaderData';
import { parseRoute } from '../router';
import { AppHeaderActions, LanguageToggle } from './header/AppHeaderActions';
import { AppHeaderCategoryNav } from './header/AppHeaderCategoryNav';
import { AppHeaderMobileDrawer } from './header/AppHeaderMobileDrawer';
import { AppHeaderSearch } from './header/AppHeaderSearch';

const Silk = lazy(() => import('@/components/effects/Silk'));

interface AppHeaderProps {
  slug?: string;
  store?: PublicStoreIdentityDto | null;
  user?: AuthenticatedUserDto | null;
  activePath: string;
  minimal?: boolean;
  onNavigate: (to: string) => void;
  onLogout?: () => void;
}

export function AppHeader({
  slug,
  store,
  user,
  activePath,
  minimal = false,
  onNavigate,
  onLogout,
}: AppHeaderProps) {
  const {
    isAr,
    toggleLang,
    locale,
    isMerchant,
    savedCount,
    compareCount,
    cartCount,
    cartFormattedSubtotal,
    cartCurrencyCode,
    cartAccessibleLabel,
    showLogo,
    setFailedLogoUrl,
    isNexaCore,
    basePath,
    savedPath,
    comparePath,
    dealsPath,
    brandsPath,
    cartPath,
    accountPath,
    navigationCategories,
    navigationBrands,
    activeCategory,
    activeSubcategories,
    featuredCategoryProduct,
    getCategoryName,
    setActiveCategorySlug,
    menuOpen,
    profileMenuOpen,
    setProfileMenuOpen,
    mobileSearchOpen,
    setMobileSearchOpen,
    search,
    setSearch,
    suggestions,
    setSuggestions,
    suggestionsOpen,
    setSuggestionsOpen,
    activeSuggestionIndex,
    setActiveSuggestionIndex,
    isCategoryRailPaused,
    setIsCategoryRailPaused,
    menuId,
    searchId,
    searchResultsId,
    searchWrapId,
    headerRef,
    profileMenuRef,
    mobileNavRef,
    searchInputRef,
    mobileSearchButtonRef,
    searchWrapRef,
    menuButtonRef,
    categoryRailRef,
    closeFloatingUi,
    submitSearch,
    goToCategory,
    toggleCategoryMenu,
    scrollCategoryRail,
    toggleMobileSearch,
  } = useAppHeaderData({ slug, store, user, onNavigate });

  const prefersReducedMotion = useReducedMotion();

  if (!slug) {
    const routeKind = parseRoute(activePath).kind;
    const isPlatformConsole = routeKind === 'platform';
    return (
      <header className="rf-app-header rf-app-header--minimal rf-app-header--console sticky top-0 z-40 border-b px-4 py-3 text-[var(--sidebar-fg)] sm:px-6">
        <span className="rf-console-header__aurora" aria-hidden="true" />
        <div className="relative mx-auto flex max-w-7xl items-center justify-between gap-4">
          <a href="/" onClick={event => followLocalLink(event, '/', onNavigate, closeFloatingUi)} className="inline-flex items-center gap-2.5 rounded-xl font-bold tracking-tight">
            <span className="rf-console-header__mark flex size-9 items-center justify-center rounded-xl border border-white/10 bg-white/10 text-[var(--specular-rim)]"><Store className="size-4" /></span>
            RetailFlow
            {isPlatformConsole && (
              <span className="rf-console-header__badge hidden sm:inline-flex">
                <span className="rf-console-header__pulse" aria-hidden="true" />
                {isAr ? 'وحدة تحكم المنصة' : 'Platform Console'}
              </span>
            )}
          </a>
          <div className="flex items-center gap-2">
            <LanguageToggle id="btnLang" isAr={isAr} onToggle={toggleLang} className="rf-language-toggle--dark" />
            <a href="/platform" onClick={event => followLocalLink(event, '/platform', onNavigate, closeFloatingUi)} aria-current={isPlatformConsole ? 'page' : undefined} className="rounded-lg px-3 py-2 text-sm font-semibold hover:bg-white/10">{isAr ? 'بوابة المنصة' : 'Platform portal'}</a>
          </div>
        </div>
      </header>
    );
  }

  if (minimal && slug) {
    const useConsoleChrome = parseRoute(activePath).kind !== 'merchant';
    return (
      <header className={`rf-app-header rf-app-header--minimal sticky top-0 z-40 border-b px-4 py-3 text-[var(--sidebar-fg)] sm:px-6 ${useConsoleChrome ? 'rf-app-header--console' : ''}`}>
        {useConsoleChrome && <span className="rf-console-header__aurora" aria-hidden="true" />}
        <div className="relative mx-auto flex max-w-7xl items-center justify-between gap-4">
          <a href={basePath} onClick={event => followLocalLink(event, basePath, onNavigate, closeFloatingUi)} className="inline-flex items-center gap-2.5 rounded-xl font-bold tracking-tight">
            <span className={`${useConsoleChrome ? 'rf-console-header__mark ' : ''}flex size-9 items-center justify-center rounded-xl border border-white/10 bg-white/10 text-[var(--specular-rim)]`}>
              {showLogo ? <img src={store!.logoUrl!} alt="" className="size-6 rounded object-contain" onError={() => setFailedLogoUrl(store!.logoUrl!)} /> : <Store className="size-4" />}
            </span>
            <span>{store?.storeName ?? slug}</span>
          </a>
          <div className="flex items-center gap-2">
            <LanguageToggle id="btnLang" isAr={isAr} onToggle={toggleLang} className="rf-language-toggle--dark" />
            <a href={basePath} onClick={event => followLocalLink(event, basePath, onNavigate, closeFloatingUi)} className="rounded-lg px-3 py-2 text-sm font-semibold hover:bg-white/10">
              {isAr ? 'العودة إلى المتجر' : 'Back to store'}
            </a>
          </div>
        </div>
      </header>
    );
  }

  if (isMerchant) {
    const catalogIsActive = activePath === basePath;
    const merchantIsActive = activePath.startsWith(`${basePath}/merchant`);

    return (
      <header className="rf-app-header rf-app-header--merchant sticky top-0 z-40 overflow-hidden border-b border-[var(--merchant-border)] bg-[#101512]">
        <div
          aria-hidden="true"
          className="pointer-events-none absolute inset-0 z-0 bg-[radial-gradient(120%_140%_at_80%_0%,rgba(53,185,133,0.18)_0%,transparent_55%),linear-gradient(180deg,#183d2e_0%,#101512_100%)]"
        >
          {!prefersReducedMotion && (
            <OptionalVisualEffectBoundary>
              <Suspense fallback={null}>
                <Silk
                  color="#183D2E"
                  sheenColor="#49CC98"
                  speed={3.2}
                  scale={1.2}
                  rotation={0.18}
                  sheen={0.42}
                  depth={0.55}
                  glow={0.22}
                  noiseIntensity={1.0}
                  mouseInteraction={true}
                  clickRipple={true}
                  intro={false}
                  ripple={1}
                  wave={1}
                  variation={0}
                  interactionStrength={1}
                  fade={0}
                  lightMode={false}
                />
              </Suspense>
            </OptionalVisualEffectBoundary>
          )}
          <div className="absolute inset-0 bg-gradient-to-b from-[#101512]/35 via-[#101512]/50 to-[#101512]/70 backdrop-blur-[1px]" />
        </div>

        <div className="rf-merchant-topbar__inner relative z-10 mx-auto flex max-w-[102rem] items-center justify-between gap-4 px-4 py-2.5 sm:px-6">
          <a
            href={`${basePath}/merchant`}
            onClick={event => followLocalLink(event, `${basePath}/merchant`, onNavigate, closeFloatingUi)}
            className="rf-merchant-topbar__brand group flex min-w-0 items-center gap-3 rounded-2xl py-1 pe-2 transition-opacity hover:opacity-95 focus-visible:outline-none focus-visible:ring-2 focus-visible:ring-[#49CC98]/70"
          >
            <span className="rf-merchant-topbar__store-icon inline-flex size-9 shrink-0 items-center justify-center overflow-hidden rounded-xl transition-transform duration-200 group-hover:scale-105">
              {showLogo ? <img src={store!.logoUrl!} alt="" className="size-full object-cover" onError={() => setFailedLogoUrl(store!.logoUrl!)} /> : <Store className="size-4" aria-hidden="true" />}
            </span>
            <span className="flex min-w-0 flex-col text-start leading-tight">
              <span className="flex items-center gap-2">
                <span className="rf-merchant-topbar__brand-name truncate text-sm font-bold tracking-tight" dir="auto">
                  <bdi dir="auto">{store?.storeName ?? 'RetailFlow'}</bdi>
                </span>
                <span className="rf-merchant-topbar__role hidden items-center gap-1.5 rounded-full px-2 py-0.5 text-[10px] font-semibold tracking-wide sm:inline-flex">
                  <span className="size-1.5 animate-pulse rounded-full bg-[#49CC98]" aria-hidden="true" />
                  {isAr ? 'مساحة التاجر' : 'Merchant'}
                </span>
              </span>
              <span className="text-[11px] font-medium text-[#A5B2A8]/85">
                <bdi dir="ltr">/s/{slug}</bdi>
              </span>
            </span>
            <span className="sr-only">{isAr ? ' — لوحة التاجر' : ' dashboard'}</span>
          </a>

          <div className="rf-merchant-topbar__actions flex items-center gap-3">
            <nav
              className="rf-merchant-topbar__nav"
              aria-label={isAr ? 'التنقل بين المتجر ولوحة التاجر' : 'Store and merchant navigation'}
            >
              <a
                href={basePath}
                onClick={event => followLocalLink(event, basePath, onNavigate, closeFloatingUi)}
                className={`rf-merchant-topbar__link${catalogIsActive ? ' is-active' : ''}`}
                aria-current={catalogIsActive ? 'page' : undefined}
              >
                <ShoppingBag className="size-3.5 shrink-0" aria-hidden="true" />
                <span>{isAr ? 'الكتالوج' : 'Catalog'}</span>
              </a>
              <a
                href={`${basePath}/merchant`}
                onClick={event => followLocalLink(event, `${basePath}/merchant`, onNavigate, closeFloatingUi)}
                className={`rf-merchant-topbar__link${merchantIsActive ? ' is-active' : ''}`}
                aria-current={merchantIsActive ? 'page' : undefined}
              >
                <LayoutGrid className="size-3.5 shrink-0" aria-hidden="true" />
                <span>{isAr ? 'لوحة التاجر' : 'Merchant'}</span>
              </a>
            </nav>

            <div className="rf-merchant-topbar__utilities">
              {user?.email && (
                <>
                  <span
                    className="rf-merchant-topbar__user hidden max-w-[200px] truncate lg:inline-flex"
                    title={user.email}
                  >
                    <span className="size-1.5 shrink-0 rounded-full bg-[#49CC98] shadow-[0_0_8px_#49CC98]" aria-hidden="true" />
                    <bdi dir="ltr" className="truncate">{user.email}</bdi>
                  </span>
                  <span className="hidden h-4 w-px bg-white/12 lg:inline-block" aria-hidden="true" />
                </>
              )}
              <button
                id="btnLang"
                type="button"
                className="rf-language-toggle rf-language-toggle--merchant"
                onClick={toggleLang}
                aria-label={isAr ? 'AR — Switch language to English' : 'EN — Switch language to Arabic'}
                aria-pressed={isAr}
                title={isAr ? 'Switch to English' : 'التبديل إلى العربية'}
              >
                <Globe className="size-3.5 text-[#49CC98]" aria-hidden="true" />
                <span>{isAr ? 'AR' : 'EN'}</span>
              </button>
              {onLogout && (
                <button
                  type="button"
                  className="rf-merchant-topbar__logout"
                  onClick={onLogout}
                >
                  <LogOut className="size-3.5 shrink-0" aria-hidden="true" />
                  <span className="sr-only sm:not-sr-only">{isAr ? 'خروج' : 'Sign out'}</span>
                </button>
              )}
            </div>
          </div>
        </div>
      </header>
    );
  }

  return (
    <>
      <header ref={headerRef} className={`rf-store-header sticky top-0 z-40 ${isNexaCore ? 'rf-store-header--nexacore' : ''}`}>
        <div className="rf-store-header__utility">
          <div className="mx-auto flex max-w-[90rem] items-center justify-between gap-3 px-4 sm:px-6">
            {isNexaCore ? (
              <>
                <div className="rf-nexa-utility-links">
                  {store?.contactPhone && <a href={`tel:${store.contactPhone}`} dir="ltr">{isAr ? 'اتصل بنا' : 'Call us'}</a>}
                  {store?.contactPhone && store?.contactEmail && <i aria-hidden="true" />}
                  {store?.contactEmail && <a href={`mailto:${store.contactEmail}`}>{isAr ? 'راسلنا' : 'Email us'}</a>}
                  {!store?.contactPhone && !store?.contactEmail && <span>{isAr ? 'المتجر الإلكتروني' : 'Online store'}</span>}
                </div>
                <div className="rf-nexa-utility-meta">
                  <span><bdi dir="ltr">{store?.currencyCode ?? 'JOD'}</bdi></span>
                </div>
              </>
            ) : (
              <>
                <p className="truncate">{isAr ? 'أهلاً بك في' : 'Welcome to'} <bdi dir="auto" className="font-semibold">{store?.storeName ?? 'RetailFlow'}</bdi></p>
                <div className="flex items-center gap-4">
                  <div className="hidden items-center gap-4 sm:flex">
                    {store?.contactPhone && <a href={`tel:${store.contactPhone}`} dir="ltr">{store.contactPhone}</a>}
                    {store?.contactEmail && <a href={`mailto:${store.contactEmail}`}>{store.contactEmail}</a>}
                  </div>
                  <LanguageToggle id="btnLang" isAr={isAr} onToggle={toggleLang} className="rf-language-toggle--utility" />
                </div>
              </>
            )}
          </div>
        </div>

        <div className="rf-store-header__main">
          <div className="mx-auto grid max-w-[90rem] grid-cols-[1fr_auto] items-center gap-3 px-4 py-3 sm:px-6 lg:grid-cols-[auto_minmax(14rem,1fr)_auto] lg:gap-6 lg:py-4">
            <div className="flex min-w-0 items-center gap-2.5">
              <button
                type="button"
                className="rf-store-header__mobile-menu lg:hidden"
                aria-label={isAr ? 'فتح التصنيفات' : 'Open categories'}
                aria-expanded={menuOpen}
                aria-controls={menuOpen ? menuId : undefined}
                onClick={event => toggleCategoryMenu(event.currentTarget)}
              >
                {menuOpen ? <X className="size-5" /> : <Menu className="size-5" />}
              </button>
              <a
                href={basePath}
                onClick={event => followLocalLink(event, basePath, onNavigate, closeFloatingUi)}
                className={`rf-store-header__brand ${isNexaCore ? 'rf-store-header__brand--nexa' : ''}`}
                aria-label={isNexaCore ? (store?.storeName ?? 'RetailFlow') : undefined}
              >
                {isNexaCore ? (
                  <img className="rf-store-header__wordmark" src="/brand/nexacore/logo.svg" alt="NexaCore — Your Tech. Our Core." />
                ) : (
                  <>
                    <span className="rf-store-header__brand-mark">
                      {showLogo ? <img src={store!.logoUrl!} alt="" onError={() => setFailedLogoUrl(store!.logoUrl!)} /> : <Store className="size-5" aria-hidden="true" />}
                    </span>
                    <span className="min-w-0"><bdi dir="auto" className="block truncate">{store?.storeName ?? 'RetailFlow'}</bdi><small>{isAr ? 'المتجر الإلكتروني' : 'ONLINE STORE'}</small></span>
                  </>
                )}
              </a>
            </div>

            <AppHeaderSearch
              isAr={isAr}
              isNexaCore={isNexaCore}
              locale={locale}
              basePath={basePath}
              searchWrapId={searchWrapId}
              searchId={searchId}
              searchResultsId={searchResultsId}
              mobileSearchOpen={mobileSearchOpen}
              search={search}
              suggestions={suggestions}
              suggestionsOpen={suggestionsOpen}
              activeSuggestionIndex={activeSuggestionIndex}
              searchWrapRef={searchWrapRef}
              searchInputRef={searchInputRef}
              onNavigate={onNavigate}
              onSubmit={submitSearch}
              onSearchChange={setSearch}
              onSuggestionsClear={() => setSuggestions([])}
              onSuggestionsOpenChange={setSuggestionsOpen}
              onActiveSuggestionIndexChange={setActiveSuggestionIndex}
              onCloseMobileSearch={() => setMobileSearchOpen(false)}
            />

            <AppHeaderActions
              isAr={isAr}
              isNexaCore={isNexaCore}
              user={user}
              activePath={activePath}
              basePath={basePath}
              savedPath={savedPath}
              comparePath={comparePath}
              cartPath={cartPath}
              accountPath={accountPath}
              searchWrapId={searchWrapId}
              savedCount={savedCount}
              compareCount={compareCount}
              cartCount={cartCount}
              cartFormattedSubtotal={cartFormattedSubtotal}
              cartCurrencyCode={cartCurrencyCode}
              cartAccessibleLabel={cartAccessibleLabel}
              mobileSearchOpen={mobileSearchOpen}
              profileMenuOpen={profileMenuOpen}
              mobileSearchButtonRef={mobileSearchButtonRef}
              profileMenuRef={profileMenuRef}
              onToggleLang={toggleLang}
              onToggleMobileSearch={toggleMobileSearch}
              onToggleProfileMenu={() => setProfileMenuOpen(open => !open)}
              onNavigate={onNavigate}
              onCloseFloatingUi={closeFloatingUi}
              onLogout={onLogout}
            />
          </div>
        </div>

        <AppHeaderCategoryNav
          isAr={isAr}
          isNexaCore={isNexaCore}
          store={store}
          user={user}
          activePath={activePath}
          basePath={basePath}
          brandsPath={brandsPath}
          menuId={menuId}
          menuOpen={menuOpen}
          isCategoryRailPaused={isCategoryRailPaused}
          navigationCategories={navigationCategories}
          navigationBrands={navigationBrands}
          activeCategory={activeCategory}
          activeSubcategories={activeSubcategories}
          featuredCategoryProduct={featuredCategoryProduct}
          menuButtonRef={menuButtonRef}
          categoryRailRef={categoryRailRef}
          getCategoryName={getCategoryName}
          onSetActiveCategorySlug={setActiveCategorySlug}
          onSetCategoryRailPaused={setIsCategoryRailPaused}
          onScrollCategoryRail={scrollCategoryRail}
          onToggleCategoryMenu={toggleCategoryMenu}
          onGoToCategory={goToCategory}
          onNavigate={onNavigate}
          onCloseFloatingUi={closeFloatingUi}
        />
      </header>

      <AppHeaderMobileDrawer
        isAr={isAr}
        activePath={activePath}
        basePath={basePath}
        dealsPath={dealsPath}
        savedPath={savedPath}
        comparePath={comparePath}
        cartPath={cartPath}
        savedCount={savedCount}
        compareCount={compareCount}
        cartCount={cartCount}
        mobileNavRef={mobileNavRef}
        onNavigate={onNavigate}
        onCloseFloatingUi={closeFloatingUi}
      />
    </>
  );
}
