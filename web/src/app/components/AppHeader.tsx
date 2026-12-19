import { lazy, Suspense, useEffect, useId, useRef, useState, type FormEvent, type MouseEvent as ReactMouseEvent } from 'react';
import { HugeiconsIcon } from '@hugeicons/react';
import {
  ArrowDataTransferHorizontalIcon,
  FavouriteIcon,
  ShoppingCart02Icon,
  UserCircleIcon,
} from '@hugeicons/core-free-icons';
import {
  ArrowLeft,
  ArrowRight,
  ChevronDown,
  CircleUserRound,
  Globe,
  Heart,
  BadgePercent,
  LayoutGrid,
  LogOut,
  Menu,
  Search,
  ShoppingBag,
  Store,
  X,
} from 'lucide-react';
import { AppRole, type AuthenticatedUserDto, type CatalogCategoryDto, type CatalogProductSummaryDto, type PublicStoreIdentityDto, type StoreBrandDto } from '@/api/contracts';
import { shouldHandleSpaNavigation } from '@/lib/navigation';
import { OptionalVisualEffectBoundary } from '@/components/shared/OptionalVisualEffectBoundary';
import { useAppPreferences } from '@/lib/app-preferences';
import { formatMoneyAmount } from '@/lib/format';
import { isNexaCoreStore } from '@/lib/store-brand';
import { storePublicApi } from '@/api/endpoints';
import { useHeaderCommerceSummary } from '../hooks/useHeaderCommerceSummary';
import { getHeaderCategoryName, getNexaCoreNavigationFallback } from '../view-models/header-navigation';
import { getMotionSafeScrollBehavior } from '@/lib/motion';
import { useSpecularRim } from '@/lib/use-specular-rim';
import { parseRoute } from '../router';

const Silk = lazy(() => import('@/components/Silk'));

interface AppHeaderProps {
  slug?: string;
  store?: PublicStoreIdentityDto | null;
  user?: AuthenticatedUserDto | null;
  activePath: string;
  minimal?: boolean;
  onNavigate: (to: string) => void;
  onLogout?: () => void;
}

function LanguageToggle({
  id,
  isAr,
  onToggle,
  className = '',
}: {
  id?: string;
  isAr: boolean;
  onToggle: () => void;
  className?: string;
}) {
  return (
    <button
      id={id}
      type="button"
      className={`rf-language-toggle ${className}`.trim()}
      onClick={onToggle}
      aria-label={isAr ? 'AR — Switch language to English' : 'EN — Switch language to Arabic'}
      aria-pressed={isAr}
      title={isAr ? 'Switch to English' : 'التبديل إلى العربية'}
    >
      {isAr ? 'AR' : 'EN'}
    </button>
  );
}

function followLocalLink(event: ReactMouseEvent<HTMLAnchorElement>, href: string, onNavigate: (to: string) => void, beforeNavigate?: () => void) {
  if (!shouldHandleSpaNavigation(event)) return;
  event.preventDefault();
  beforeNavigate?.();
  onNavigate(href);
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
  const { isAr, toggleLang, locale } = useAppPreferences();
  const isMerchant = user?.role === AppRole.MerchantOwner;
  const { savedCount, compareCount, cartCount, cartSubtotal, cartCurrencyCode } =
    useHeaderCommerceSummary({ slug, user, isMerchant, currencyCode: store?.currencyCode });
  const [failedLogoUrl, setFailedLogoUrl] = useState<string | null>(null);
  const [categories, setCategories] = useState<CatalogCategoryDto[]>([]);
  const [brands, setBrands] = useState<StoreBrandDto[]>([]);
  const [activeCategorySlug, setActiveCategorySlug] = useState<string | null>(null);
  const [featuredCategoryProductState, setFeaturedCategoryProductState] = useState<{ key: string; product: CatalogProductSummaryDto | null } | null>(null);
  const [menuOpen, setMenuOpen] = useState(false);
  const [profileMenuOpen, setProfileMenuOpen] = useState(false);
  const [mobileSearchOpen, setMobileSearchOpen] = useState(false);
  const [search, setSearch] = useState('');
  const [suggestions, setSuggestions] = useState<CatalogProductSummaryDto[]>([]);
  const [suggestionsOpen, setSuggestionsOpen] = useState(false);
  const [activeSuggestionIndex, setActiveSuggestionIndex] = useState(-1);
  const [isCategoryRailPaused, setIsCategoryRailPaused] = useState(false);
  const menuId = useId();
  const searchId = useId();
  const searchResultsId = useId();
  const searchWrapId = useId();
  const headerRef = useRef<HTMLElement | null>(null);
  const profileMenuRef = useRef<HTMLDivElement | null>(null);
  const mobileNavRef = useRef<HTMLElement | null>(null);
  const searchInputRef = useRef<HTMLInputElement | null>(null);
  const mobileSearchButtonRef = useRef<HTMLButtonElement | null>(null);
  const searchWrapRef = useRef<HTMLDivElement | null>(null);
  const menuButtonRef = useRef<HTMLButtonElement | null>(null);
  const categoryRailRef = useRef<HTMLDivElement | null>(null);
  const basePath = slug ? `/s/${encodeURIComponent(slug)}` : '/';
  const savedPath = slug ? `${basePath}/saved` : '/';
  const comparePath = slug ? `${basePath}/compare` : '/';
  const dealsPath = slug ? `${basePath}/deals` : '/';
  const brandsPath = slug ? `${basePath}/brands` : '/';
  const showLogo = Boolean(store?.logoUrl && failedLogoUrl !== store.logoUrl);
  const isNexaCore = isNexaCoreStore(store, slug);
  const rootCategories = categories
    .filter(category => !category.parentCategoryId)
    .sort((a, b) => a.sortOrder - b.sortOrder || a.name.localeCompare(b.name));
  const navigationFallback = getNexaCoreNavigationFallback();
  const navigationCategories: CatalogCategoryDto[] = rootCategories.length > 0
    ? rootCategories
    : (isNexaCore ? navigationFallback.rootCategories : []);
  const navigationAllCategories: CatalogCategoryDto[] = categories.length > 0
    ? categories
    : (isNexaCore ? navigationFallback.allCategories : []);
  const activeCategory = navigationCategories.find(category => category.slug === activeCategorySlug) ?? navigationCategories[0];
  const getCategoryName = (category: CatalogCategoryDto) => getHeaderCategoryName(category, isAr);
  const activeSubcategories = activeCategory
    ? navigationAllCategories.filter(category => category.parentCategoryId === activeCategory.id)
    : [];
  const navigationBrands: StoreBrandDto[] = brands.length > 0
    ? brands
    : (isNexaCore ? navigationFallback.popularBrands : []);
  const activeCategorySlugValue = activeCategory?.slug;
  const activeCategoryImageUrl = activeCategory?.imageUrl;
  const featuredCategoryProductKey = slug && isNexaCore && menuOpen && activeCategorySlugValue && !activeCategoryImageUrl
    ? `${slug}:${activeCategorySlugValue}`
    : null;
  const featuredCategoryProduct = featuredCategoryProductKey && featuredCategoryProductState?.key === featuredCategoryProductKey
    ? featuredCategoryProductState.product
    : null;
  useSpecularRim(headerRef, '.rf-ruby-specular', isNexaCore);
  useEffect(() => {
    const favicon = document.querySelector<HTMLLinkElement>('link[rel="icon"]');
    const themeColor = document.querySelector<HTMLMetaElement>('meta[name="theme-color"]');
    const previousThemeColor = themeColor?.content ?? '#261b1d';
    if (favicon) favicon.href = isNexaCore ? '/brand/nexacore/favicon.svg' : '/favicon.svg';
    if (themeColor) themeColor.content = isNexaCore ? '#ffffff' : previousThemeColor;
    document.title = isNexaCore && store?.storeName
      ? `${store.storeName} | Your Tech. Our Core.`
      : 'RetailFlow — Commerce Workspace';
    return () => {
      if (favicon) favicon.href = '/favicon.svg';
      if (themeColor) themeColor.content = previousThemeColor;
      document.title = 'RetailFlow — Commerce Workspace';
    };
  }, [isNexaCore, store?.storeName]);
  const cartPath = slug ? `${basePath}/cart` : '/';
  const cartFormattedSubtotal = formatMoneyAmount(cartSubtotal, locale, cartCurrencyCode);
  const cartAccessibleLabel = isAr
    ? `السلة، ${cartCount} قطعة، الإجمالي ${cartFormattedSubtotal} ${cartCurrencyCode}`
    : `Cart, ${cartCount} items, total ${cartFormattedSubtotal} ${cartCurrencyCode}`;
  const accountPath = slug ? (user ? `${basePath}/account` : `${basePath}/auth`) : '/platform';
  const closeFloatingUi = () => {
    setMenuOpen(false);
    setProfileMenuOpen(false);
    setSuggestionsOpen(false);
    setActiveSuggestionIndex(-1);
    setMobileSearchOpen(false);
  };

  useEffect(() => {
    if (!slug || isMerchant) return;
    const controller = new AbortController();
    storePublicApi.getCategories(slug, controller.signal)
      .then(response => {
        if (!controller.signal.aborted) {
          setCategories(response.categories);
          setActiveCategorySlug(current => current && response.categories.some(category => category.slug === current)
            ? current
            : response.categories.find(category => !category.parentCategoryId)?.slug ?? null);
        }
      })
      .catch(() => {
        if (!controller.signal.aborted) setCategories([]);
      });
    return () => controller.abort();
  }, [slug, isMerchant]);

  // Smooth, low-cost marquee movement for the NexaCore category rail. The
  // second group is an aria-hidden visual duplicate so the loop has no seam.
  useEffect(() => {
    const rail = categoryRailRef.current;
    if (!isNexaCore || !rail || isCategoryRailPaused) return;

    const reducedMotion = typeof window.matchMedia === 'function'
      ? window.matchMedia('(prefers-reduced-motion: reduce)')
      : null;
    if (reducedMotion?.matches || typeof window.requestAnimationFrame !== 'function') return;

    let frame = 0;
    let previousTime = 0;
    const pixelsPerMillisecond = 0.03;

    const animate = (time: number) => {
      if (previousTime > 0) {
        const elapsed = Math.min(time - previousTime, 48);
        const loopWidth = rail.scrollWidth / 2;

        if (loopWidth > rail.clientWidth) {
          rail.scrollLeft += elapsed * pixelsPerMillisecond;
          if (rail.scrollLeft >= loopWidth) rail.scrollLeft -= loopWidth;
        }
      }

      previousTime = time;
      frame = window.requestAnimationFrame(animate);
    };

    const start = () => {
      if (!frame && document.visibilityState === 'visible') {
        previousTime = 0;
        frame = window.requestAnimationFrame(animate);
      }
    };
    const stop = () => {
      if (frame) window.cancelAnimationFrame(frame);
      frame = 0;
      previousTime = 0;
    };
    const handleVisibilityChange = () => document.visibilityState === 'visible' ? start() : stop();

    start();
    document.addEventListener('visibilitychange', handleVisibilityChange);
    return () => {
      stop();
      document.removeEventListener('visibilitychange', handleVisibilityChange);
    };
  }, [isNexaCore, isCategoryRailPaused, navigationCategories.length]);

  useEffect(() => {
    if (!slug || isMerchant || !isNexaCore) return;
    const controller = new AbortController();
    storePublicApi.getBrands(slug, controller.signal)
      .then(result => {
        if (!controller.signal.aborted) setBrands(result);
      })
      .catch(() => {
        if (!controller.signal.aborted) setBrands([]);
      });
    return () => controller.abort();
  }, [slug, isMerchant, isNexaCore]);

  useEffect(() => {
    if (!slug || !isNexaCore || !menuOpen || !activeCategorySlugValue || activeCategoryImageUrl) return;
    const requestKey = `${slug}:${activeCategorySlugValue}`;
    const controller = new AbortController();
    storePublicApi.getProducts(slug, {
      page: 1,
      pageSize: 1,
      categorySlug: activeCategorySlugValue,
      sort: 'newest',
    }, controller.signal)
      .then(response => {
        if (!controller.signal.aborted) setFeaturedCategoryProductState({ key: requestKey, product: response.items[0] ?? null });
      })
      .catch(() => {
        if (!controller.signal.aborted) setFeaturedCategoryProductState({ key: requestKey, product: null });
      });
    return () => controller.abort();
  }, [slug, isNexaCore, menuOpen, activeCategorySlugValue, activeCategoryImageUrl]);

  useEffect(() => {
    if (!slug || isMerchant || search.trim().length < 2) return;
    const controller = new AbortController();
    const timer = window.setTimeout(() => {
      storePublicApi.getProducts(slug, { page: 1, pageSize: 5, search: search.trim(), sort: 'newest' }, controller.signal)
        .then(response => {
          if (!controller.signal.aborted) {
            setSuggestions(response.items);
            setActiveSuggestionIndex(-1);
            setSuggestionsOpen(true);
          }
        })
        .catch(() => {
          if (!controller.signal.aborted) setSuggestions([]);
        });
    }, 240);
    return () => {
      window.clearTimeout(timer);
      controller.abort();
    };
  }, [slug, search, isMerchant]);

  useEffect(() => {
    const closeOnOutside = (event: PointerEvent) => {
      const target = event.target as Node;
      if (searchWrapRef.current && !searchWrapRef.current.contains(target)) {
        setSuggestionsOpen(false);
        setActiveSuggestionIndex(-1);
      }
      if (profileMenuRef.current && !profileMenuRef.current.contains(target)) {
        setProfileMenuOpen(false);
      }
      const insideHeader = headerRef.current?.contains(target) ?? false;
      const insideMobileNav = mobileNavRef.current?.contains(target) ?? false;
      if (!insideHeader && !insideMobileNav) setMenuOpen(false);
    };
    document.addEventListener('pointerdown', closeOnOutside);
    return () => document.removeEventListener('pointerdown', closeOnOutside);
  }, []);

  useEffect(() => {
    if (mobileSearchOpen) searchInputRef.current?.focus();
  }, [mobileSearchOpen]);


  useEffect(() => {
    const closeOnEscape = (event: KeyboardEvent) => {
      if (event.key !== 'Escape') return;
      setSuggestionsOpen(false);
      setActiveSuggestionIndex(-1);
      if (menuOpen) {
        setMenuOpen(false);
        menuButtonRef.current?.focus();
      }
      if (profileMenuOpen) {
        setProfileMenuOpen(false);
      }
      if (mobileSearchOpen) {
        setMobileSearchOpen(false);
        mobileSearchButtonRef.current?.focus();
      }
    };
    document.addEventListener('keydown', closeOnEscape);
    return () => document.removeEventListener('keydown', closeOnEscape);
  }, [menuOpen, mobileSearchOpen, profileMenuOpen]);

  const submitSearch = (event: FormEvent<HTMLFormElement>) => {
    event.preventDefault();
    if (!slug || !search.trim()) return;
    onNavigate(`${basePath}?search=${encodeURIComponent(search.trim())}`);
    setSuggestionsOpen(false);
    setActiveSuggestionIndex(-1);
    setMobileSearchOpen(false);
    setMenuOpen(false);
    setSearch('');
  };

  const goToCategory = (categorySlug?: string) => {
    if (!slug) return;
    onNavigate(categorySlug ? `${basePath}/category/${encodeURIComponent(categorySlug)}` : `${basePath}/categories`);
    setMenuOpen(false);
  };

  const toggleCategoryMenu = (button: HTMLButtonElement, scrollToTop = false) => {
    menuButtonRef.current = button;
    setMenuOpen(open => {
      const next = !open;
      if (next) {
        setSuggestionsOpen(false);
        setActiveSuggestionIndex(-1);
        setMobileSearchOpen(false);
      }
      return next;
    });
    if (scrollToTop) window.scrollTo({ top: 0, behavior: getMotionSafeScrollBehavior() });
  };

  const scrollCategoryRail = (direction: -1 | 1) => {
    categoryRailRef.current?.scrollBy({ left: direction * 280, behavior: getMotionSafeScrollBehavior() });
  };

  const toggleMobileSearch = () => {
    setMobileSearchOpen(open => {
      const next = !open;
      if (next) {
        setMenuOpen(false);
        setSuggestionsOpen(false);
        setActiveSuggestionIndex(-1);
      }
      return next;
    });
  };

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
        {/* Interactive Silk WebGL Backdrop */}
        <div aria-hidden="true" className="pointer-events-none absolute inset-0 z-0">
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
          <div className="absolute inset-0 bg-gradient-to-b from-[#101512]/35 via-[#101512]/50 to-[#101512]/70 backdrop-blur-[1px]" />
        </div>

        <div className="rf-merchant-topbar__inner relative z-10 mx-auto flex max-w-[102rem] items-center justify-between gap-4 px-4 py-2.5 sm:px-6">
          {/* Architectural Store Identity Lockup (no heavy opaque outer pill) */}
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
                <span className="rf-merchant-topbar__brand-name truncate text-sm font-bold tracking-tight">{store?.storeName ?? 'RetailFlow'}</span>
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
            {/* Frosted-Glass Segmented Mode Switcher */}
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

            {/* Unified Frosted-Glass Utility Dock */}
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
      <header ref={headerRef} className={`rf-store-header sticky top-0 z-40 ${isNexaCore ? "rf-store-header--nexacore" : ""}`}>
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
              <button type="button" className="rf-store-header__mobile-menu lg:hidden" aria-label={isAr ? 'فتح التصنيفات' : 'Open categories'} aria-expanded={menuOpen} aria-controls={menuOpen ? menuId : undefined} onClick={event => toggleCategoryMenu(event.currentTarget)}>
                {menuOpen ? <X className="size-5" /> : <Menu className="size-5" />}
              </button>
              <a href={basePath} onClick={event => followLocalLink(event, basePath, onNavigate, closeFloatingUi)} className={`rf-store-header__brand ${isNexaCore ? 'rf-store-header__brand--nexa' : ''}`} aria-label={isNexaCore ? (store?.storeName ?? 'RetailFlow') : undefined}>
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

            <div id={searchWrapId} className={`rf-store-search-wrap ${mobileSearchOpen ? 'is-mobile-open' : ''}`} ref={searchWrapRef}>
              <form className="rf-store-search" role="search" onSubmit={submitSearch}>
                <Search className="size-4 shrink-0 text-muted-foreground" aria-hidden="true" />
                <label className="sr-only" htmlFor={searchId}>{isAr ? 'البحث في المتجر' : 'Search the store'}</label>
                <input
                  ref={searchInputRef}
                  id={searchId}
                  type="search"
                  dir={isAr ? 'rtl' : 'ltr'}
                  role="combobox"
                  aria-autocomplete="list"
                  aria-expanded={suggestionsOpen && suggestions.length > 0}
                  aria-controls={suggestionsOpen && suggestions.length > 0 ? searchResultsId : undefined}
                  aria-activedescendant={activeSuggestionIndex >= 0 ? `${searchResultsId}-option-${activeSuggestionIndex}` : undefined}
                  value={search}
                  onChange={event => { setSearch(event.target.value); setSuggestions([]); setSuggestionsOpen(false); setActiveSuggestionIndex(-1); }}
                  onFocus={() => suggestions.length > 0 && setSuggestionsOpen(true)}
                  onKeyDown={event => {
                    if (event.key === 'ArrowDown' && suggestions.length > 0) {
                      event.preventDefault();
                      setSuggestionsOpen(true);
                      setActiveSuggestionIndex(current => Math.min(current + 1, suggestions.length - 1));
                    } else if (event.key === 'ArrowUp' && suggestions.length > 0) {
                      event.preventDefault();
                      setActiveSuggestionIndex(current => Math.max(current - 1, 0));
                    } else if (event.key === 'Enter' && activeSuggestionIndex >= 0 && suggestions[activeSuggestionIndex]) {
                      event.preventDefault();
                      const item = suggestions[activeSuggestionIndex];
                      onNavigate(`${basePath}/products/${encodeURIComponent(item.id)}`);
                      setSearch('');
                      setSuggestionsOpen(false);
                      setMobileSearchOpen(false);
                      setActiveSuggestionIndex(-1);
                    } else if (event.key === 'Escape') {
                      setSuggestionsOpen(false);
                      setActiveSuggestionIndex(-1);
                    }
                  }}
                  placeholder={isAr ? (isNexaCore ? 'ابحث عن كروت الشاشة، المعالجات، الشاشات...' : 'ماذا تبحث عنه؟') : (isNexaCore ? 'Search graphics cards, processors, monitors...' : 'What are you looking for?')}
                  autoComplete="off"
                />
                {search && <button type="button" className="rf-store-search__clear" aria-label={isAr ? 'مسح البحث' : 'Clear search'} onClick={() => { setSearch(''); setSuggestions([]); setSuggestionsOpen(false); setActiveSuggestionIndex(-1); }}><X className="size-4" /></button>}
                <button type="submit" className="rf-store-search__submit">
                  {isNexaCore ? <><Search className="size-4" aria-hidden="true" /><span>{isAr ? 'بحث' : 'Search'}</span><ArrowRight className="size-4 rtl:rotate-180" aria-hidden="true" /></> : (isAr ? 'بحث' : 'Search')}
                </button>
              </form>

              {suggestionsOpen && suggestions.length > 0 && (
                <div className="rf-search-suggestions">
                  <div className="rf-search-suggestions__heading">{isAr ? 'منتجات مقترحة' : 'Suggested products'}</div>
                  <div id={searchResultsId} role="listbox" aria-label={isAr ? 'اقتراحات البحث' : 'Search suggestions'}>
                    {suggestions.map((item, index) => (
                      <button
                        key={item.id}
                        id={`${searchResultsId}-option-${index}`}
                        type="button"
                        role="option"
                        aria-selected={activeSuggestionIndex === index}
                        className={`rf-search-suggestion ${activeSuggestionIndex === index ? 'is-active' : ''}`}
                        onMouseEnter={() => setActiveSuggestionIndex(index)}
                        onClick={() => { onNavigate(`${basePath}/products/${encodeURIComponent(item.id)}`); setSearch(''); setSuggestionsOpen(false); setMobileSearchOpen(false); setActiveSuggestionIndex(-1); }}
                      >
                        <span className="rf-search-suggestion__image">{item.primaryImageUrl ? <img src={item.primaryImageUrl} alt="" loading="lazy" /> : <ShoppingBag className="size-4" />}</span>
                        <span className="min-w-0 flex-1 text-start"><span className="block truncate text-sm font-semibold">{item.name}</span><small className="block truncate text-xs text-muted-foreground">{item.categoryName}</small></span>
                        <span className="shrink-0 text-sm font-bold tabular-nums">{formatMoneyAmount(item.price, locale, item.currencyCode)} <bdi dir="ltr" className="text-[10px] text-muted-foreground">{item.currencyCode}</bdi></span>
                      </button>
                    ))}
                  </div>
                  <button type="button" className="rf-search-suggestions__all" onClick={() => { onNavigate(`${basePath}?search=${encodeURIComponent(search.trim())}`); setSuggestionsOpen(false); setSearch(''); setActiveSuggestionIndex(-1); }}>{isAr ? 'عرض جميع النتائج' : 'View all results'} <ArrowLeft className="size-3.5 rtl:rotate-180" /></button>
                </div>
              )}
            </div>

            <div className="rf-store-header__actions">
              <button ref={mobileSearchButtonRef} type="button" onClick={toggleMobileSearch} className="rf-header-icon-button lg:hidden" aria-label={isAr ? 'فتح البحث' : 'Open search'} aria-expanded={mobileSearchOpen} aria-controls={searchWrapId}><Search className="size-5" /></button>
              {isNexaCore ? (
                <>
                  <a href={savedPath} onClick={event => followLocalLink(event, savedPath, onNavigate, closeFloatingUi)} className="rf-header-action rf-header-action--icon-only" aria-label={isAr ? `المفضلة ${savedCount}` : `Wishlist ${savedCount}`}>
                    <span className="rf-header-action__icon rf-ruby-specular"><HugeiconsIcon icon={FavouriteIcon} size={20} strokeWidth={1.85} aria-hidden="true" /><span className="rf-header-count">{savedCount || ''}</span></span>
                  </a>
                  <LanguageToggle
                    isAr={isAr}
                    onToggle={toggleLang}
                    className="rf-header-action rf-header-action--language rf-ruby-specular"
                  />
                  <a href={comparePath} onClick={event => followLocalLink(event, comparePath, onNavigate, closeFloatingUi)} className={`rf-header-action rf-header-action--icon-only ${activePath.endsWith('/compare') ? 'is-active' : ''}`} aria-label={isAr ? `مقارنة ${compareCount}` : `Compare ${compareCount}`}>
                    <span className="rf-header-action__icon rf-ruby-specular"><HugeiconsIcon icon={ArrowDataTransferHorizontalIcon} size={20} strokeWidth={1.85} aria-hidden="true" /><span className="rf-header-count">{compareCount || ''}</span></span>
                  </a>
                  <a href={cartPath} onClick={event => followLocalLink(event, cartPath, onNavigate, closeFloatingUi)} className={`rf-header-action rf-header-action--cart rf-ruby-specular ${activePath.endsWith('/cart') ? 'is-active' : ''}`} aria-label={cartAccessibleLabel}>
                    <span className="rf-header-action__icon"><HugeiconsIcon icon={ShoppingCart02Icon} size={20} strokeWidth={1.85} aria-hidden="true" />{cartCount > 0 && <span className="rf-header-count">{cartCount}</span>}</span>
                    <span className="rf-header-action__cart-label"><b>{isAr ? 'السلة' : 'Cart'}</b><small><bdi dir="ltr">{cartFormattedSubtotal} {cartCurrencyCode}</bdi></small></span>
                  </a>
                  {user ? (
                    <div className="rf-profile-menu-wrap" ref={profileMenuRef}>
                      <button
                        type="button"
                        onClick={() => setProfileMenuOpen(open => !open)}
                        className="rf-header-action rf-header-action--profile rf-ruby-specular"
                        aria-haspopup="menu"
                        aria-expanded={profileMenuOpen}
                        aria-label={isAr ? 'قائمة الحساب' : 'Account menu'}
                      >
                        <span className="rf-header-action__icon">
                          <span className="rf-header-avatar">{(user.displayName?.trim().slice(0, 1) || 'A').toUpperCase()}</span>
                        </span>
                        <span>{user.displayName?.trim() || (isAr ? 'حسابي' : 'Account')}</span>
                      </button>
                      {profileMenuOpen && (
                        <div className="rf-profile-menu" role="menu" aria-label={isAr ? 'خيارات الحساب' : 'Account options'}>
                          <div className="rf-profile-menu__head">
                            <span className="rf-profile-menu__avatar">{(user.displayName?.trim().slice(0, 1) || 'A').toUpperCase()}</span>
                            <div className="min-w-0">
                              <strong className="block truncate">{user.displayName?.trim() || (isAr ? 'حسابي' : 'Account')}</strong>
                              {user.email && <small className="block truncate" dir="ltr">{user.email}</small>}
                            </div>
                          </div>
                          <div className="rf-profile-menu__items">
                            <button type="button" role="menuitem" onClick={() => { closeFloatingUi(); onNavigate(`${basePath}/account`); }}>
                              <CircleUserRound className="size-4" aria-hidden="true" />
                              <span>{isAr ? 'حسابي' : 'Account'}</span>
                            </button>
                            <button type="button" role="menuitem" onClick={() => { closeFloatingUi(); onNavigate(`${basePath}/orders`); }}>
                              <ShoppingBag className="size-4" aria-hidden="true" />
                              <span>{isAr ? 'طلباتي' : 'Orders'}</span>
                            </button>
                            {onLogout && (
                              <button type="button" role="menuitem" className="rf-profile-menu__logout" onClick={() => { closeFloatingUi(); onLogout(); }}>
                                <LogOut className="size-4" aria-hidden="true" />
                                <span>{isAr ? 'تسجيل الخروج' : 'Log out'}</span>
                              </button>
                            )}
                          </div>
                        </div>
                      )}
                    </div>
                  ) : (
                    <a href={accountPath} onClick={event => followLocalLink(event, accountPath, onNavigate, closeFloatingUi)} className="rf-header-action rf-header-action--profile rf-ruby-specular" aria-label={isAr ? 'تسجيل الدخول' : 'Sign in'}>
                      <span className="rf-header-action__icon">
                        <HugeiconsIcon icon={UserCircleIcon} size={20} strokeWidth={1.85} aria-hidden="true" />
                      </span>
                      <span>{isAr ? 'تسجيل الدخول' : 'Sign in'}</span>
                    </a>
                  )}
                </>
              ) : (
                <>
                  <a href={savedPath} onClick={event => followLocalLink(event, savedPath, onNavigate, closeFloatingUi)} className="rf-header-action" aria-label={isAr ? `المفضلة ${savedCount}` : `Saved items ${savedCount}`}>
                    <span className="rf-header-action__icon"><Heart className="size-5" /><span className="rf-header-count">{savedCount || ''}</span></span><span>{isAr ? 'المفضلة' : 'Saved'}</span>
                  </a>
                  <a href={accountPath} onClick={event => followLocalLink(event, accountPath, onNavigate, closeFloatingUi)} className="rf-header-action rf-header-action--account">
                    <span className="rf-header-action__icon"><CircleUserRound className="size-5" /></span><span>{user ? (isAr ? 'حسابي' : 'Account') : (isAr ? 'دخول' : 'Sign in')}</span>
                  </a>
                </>
              )}
              {!isNexaCore && (
                <a href={cartPath} onClick={event => followLocalLink(event, cartPath, onNavigate, closeFloatingUi)} className={`rf-header-action rf-header-action--cart ${activePath.endsWith('/cart') ? 'is-active' : ''}`}>
                  <span className="sr-only">{cartAccessibleLabel}</span>
                  <span aria-hidden="true" className="contents">
                    <span className="rf-header-action__icon"><ShoppingBag className="size-5" />{cartCount > 0 && <span className="rf-header-count">{cartCount}</span>}</span>
                    <span className="rf-header-action__cart-label"><b>{isAr ? 'السلة' : 'Cart'}</b><small><bdi dir="ltr">{cartFormattedSubtotal} {cartCurrencyCode}</bdi></small></span>
                  </span>
                </a>
              )}
            </div>
          </div>
        </div>

        <div className="rf-store-header__nav-wrap">
          <div className={`mx-auto flex max-w-[90rem] items-center gap-2 px-4 sm:px-6 ${isNexaCore ? 'rf-nexa-nav' : ''}`} data-direction={isNexaCore ? 'ltr' : (isAr ? 'rtl' : 'ltr')} dir={isNexaCore ? 'ltr' : (isAr ? 'rtl' : 'ltr')}>
            {isNexaCore ? (
              <>
                <button ref={menuButtonRef} type="button" className={`rf-nexa-nav__all ${menuOpen ? 'is-active' : ''}`} aria-expanded={menuOpen} aria-controls={menuOpen ? menuId : undefined} onClick={event => toggleCategoryMenu(event.currentTarget)}>
                  <span className="rf-nexa-nav__all-icon"><Menu className="size-4" aria-hidden="true" /></span>
                  {isAr ? 'جميع الأقسام' : 'All categories'}
                  <ChevronDown className={`size-3.5 transition-transform ${menuOpen ? 'rotate-180' : ''}`} aria-hidden="true" />
                </button>
                <div
                  className={`rf-nexa-nav__rail-shell ${isCategoryRailPaused ? 'is-paused' : ''}`}
                  onMouseEnter={() => setIsCategoryRailPaused(true)}
                  onMouseLeave={event => {
                    if (!event.currentTarget.contains(document.activeElement)) setIsCategoryRailPaused(false);
                  }}
                  onFocusCapture={() => setIsCategoryRailPaused(true)}
                  onBlurCapture={event => {
                    const nextTarget = event.relatedTarget as Node | null;
                    const focusRemainsInside = Boolean(nextTarget && event.currentTarget.contains(nextTarget));
                    const pointerRemainsInside = event.currentTarget.matches(':hover');
                    if (!focusRemainsInside && !pointerRemainsInside) setIsCategoryRailPaused(false);
                  }}
                >
                  <button type="button" className="rf-nexa-nav__scroll" aria-label={isAr ? 'تحريك الأقسام للخلف' : 'Scroll categories left'} onClick={() => scrollCategoryRail(-1)}><ArrowLeft className="size-4" /></button>
                  <div ref={categoryRailRef} className="rf-nexa-nav__rail" dir="ltr" role="region" aria-label={isAr ? 'أقسام المتجر' : 'Store categories'}>
                    <div className="rf-nexa-nav__marquee-track">
                      {[false, true].map(isDuplicate => (
                        <div
                          key={isDuplicate ? 'duplicate' : 'primary'}
                          className="rf-nexa-nav__marquee-group"
                          aria-hidden={isDuplicate || undefined}
                        >
                          {navigationCategories.map(category => (
                            <a
                              key={`${isDuplicate ? 'duplicate-' : ''}${category.id}`}
                              href={`${basePath}/category/${encodeURIComponent(category.slug)}`}
                              onClick={event => followLocalLink(event, `${basePath}/category/${encodeURIComponent(category.slug)}`, onNavigate, closeFloatingUi)}
                              className={`rf-nexa-nav__category ${activePath === `${basePath}/category/${encodeURIComponent(category.slug)}` ? 'is-active' : ''}`}
                              aria-current={!isDuplicate && activePath === `${basePath}/category/${encodeURIComponent(category.slug)}` ? 'page' : undefined}
                              tabIndex={isDuplicate ? -1 : undefined}
                            >
                              {getCategoryName(category)}
                            </a>
                          ))}
                        </div>
                      ))}
                    </div>
                  </div>
                  <button type="button" className="rf-nexa-nav__scroll" aria-label={isAr ? 'تحريك الأقسام للأمام' : 'Scroll categories right'} onClick={() => scrollCategoryRail(1)}><ArrowRight className="size-4" /></button>
                </div>
              </>
            ) : (
              <>
                <a href={basePath} onClick={event => followLocalLink(event, basePath, onNavigate, closeFloatingUi)} className={`rf-store-nav-link ${activePath === basePath ? 'is-active' : ''}`} aria-current={activePath === basePath ? 'page' : undefined}>{isAr ? 'الكتالوج' : 'Catalog'}</a>
                <button ref={menuButtonRef} type="button" className={`rf-store-nav-link rf-store-nav-link--menu ${menuOpen ? 'is-active' : ''}`} aria-expanded={menuOpen} aria-controls={menuOpen ? menuId : undefined} onClick={event => toggleCategoryMenu(event.currentTarget)}>
                  {isAr ? 'التصنيفات' : 'Shop by category'} <ChevronDown className={`size-3.5 transition-transform ${menuOpen ? 'rotate-180' : ''}`} />
                </button>
                <a href={`${basePath}/track`} onClick={event => followLocalLink(event, `${basePath}/track`, onNavigate, closeFloatingUi)} className="rf-store-nav-link">{isAr ? 'تتبع الطلب' : 'Track order'}</a>
                {user && <span className="ms-auto hidden truncate text-xs font-medium text-muted-foreground lg:block">{isAr ? `مرحباً، ${user.displayName}` : `Hello, ${user.displayName}`}</span>}
              </>
            )}
          </div>
        </div>

        {menuOpen && (
          <nav id={menuId} className="rf-mega-menu" aria-label={isAr ? 'قائمة تصنيفات المتجر' : 'Store categories'}>
            <div className="rf-nexa-mega-layout" dir={isAr ? 'rtl' : 'ltr'}>
              <section className="rf-nexa-mega-categories" aria-label={isAr ? 'التصنيفات' : 'Departments'}>
                <div className="rf-nexa-mega-column-heading">
                  <span>{isAr ? 'الأقسام' : 'DEPARTMENTS'}</span>
                  <a href={`${basePath}/categories`} onClick={event => followLocalLink(event, `${basePath}/categories`, onNavigate, closeFloatingUi)}>{isAr ? 'عرض الكل' : 'View all'}</a>
                </div>
                {navigationCategories.length > 0 ? navigationCategories.map(category => (
                  <button
                    type="button"
                    key={category.id}
                    onMouseEnter={() => setActiveCategorySlug(category.slug)}
                    onFocus={() => setActiveCategorySlug(category.slug)}
                    onClick={() => goToCategory(category.slug)}
                    className={`rf-nexa-mega-category ${activeCategory?.slug === category.slug ? 'is-active' : ''}`}
                  >
                    <span className="min-w-0 truncate">{getCategoryName(category)}</span>
                    <span className="rf-nexa-mega-category__meta">{category.productCount !== undefined && <small>{category.productCount}</small>}<ArrowRight className="size-3.5 rtl:rotate-180" /></span>
                  </button>
                )) : <p className="rf-nexa-mega-empty">{isAr ? 'لا توجد تصنيفات منشورة حالياً.' : 'No published categories yet.'}</p>}
              </section>

              <section className="rf-nexa-mega-feature" aria-live="polite">
                {activeCategory ? (
                  <>
                    <div className="rf-nexa-mega-feature__copy">
                      <span className="rf-nexa-mega-eyebrow">{isAr ? 'القسم' : 'DEPARTMENT'}</span>
                      <h2>{getCategoryName(activeCategory)}</h2>
                      <p>{activeCategory.description || (isAr ? 'تصفّح المنتجات المتاحة ضمن هذا القسم.' : 'Explore products available in this department.')}</p>
                      {activeCategory.productCount !== undefined && <span className="rf-nexa-mega-feature__count">{activeCategory.productCount} {isAr ? 'منتج' : 'products'}</span>}
                      <button type="button" onClick={() => goToCategory(activeCategory.slug)}>{isAr ? `تسوّق ${getCategoryName(activeCategory)}` : `Shop ${activeCategory.name}`} <ArrowRight className="size-4 rtl:rotate-180" /></button>
                      {activeSubcategories.length > 0 && (
                        <div className="rf-nexa-mega-subcategories" aria-label={isAr ? 'الأقسام الفرعية' : 'Subcategories'}>
                          <strong>{isAr ? 'تصفح حسب النوع' : 'SHOP BY TYPE'}</strong>
                          <div>
                            {activeSubcategories.map(subcategory => (
                              <a key={subcategory.id} href={`${basePath}/category/${encodeURIComponent(subcategory.slug)}`} onClick={event => followLocalLink(event, `${basePath}/category/${encodeURIComponent(subcategory.slug)}`, onNavigate, closeFloatingUi)}>
                                <span>{getCategoryName(subcategory)}</span><ArrowRight className="size-3.5 rtl:rotate-180" />
                              </a>
                            ))}
                          </div>
                        </div>
                      )}
                    </div>
                    <div className="rf-nexa-mega-feature__media">
                      {activeCategory.imageUrl || featuredCategoryProduct?.primaryImageUrl
                        ? <img src={activeCategory.imageUrl || featuredCategoryProduct!.primaryImageUrl!} alt="" loading="lazy" />
                        : <span aria-hidden="true"><Store className="size-12" /></span>}
                    </div>
                  </>
                ) : (
                  <div className="rf-nexa-mega-feature__empty"><Store className="size-8" /><strong>{store?.storeName ?? 'NexaCore'}</strong><span>{isAr ? 'استكشف أقسام المتجر ومنتجاته.' : 'Explore store departments and products.'}</span></div>
                )}
              </section>

              <aside className="rf-nexa-mega-brands">
                <div className="rf-nexa-mega-column-heading"><span>{isAr ? 'علامات شائعة' : 'POPULAR BRANDS'}</span></div>
                {navigationBrands.slice(0, 10).map(brand => (
                  <a key={brand.id} href={`${basePath}/brand/${encodeURIComponent(brand.slug)}`} onClick={event => followLocalLink(event, `${basePath}/brand/${encodeURIComponent(brand.slug)}`, onNavigate, closeFloatingUi)} className="rf-nexa-mega-brand">
                    {brand.logoUrl && <img src={brand.logoUrl} alt="" loading="lazy" />}
                    <span>{brand.name}</span>
                  </a>
                ))}
                <a className="rf-nexa-mega-brands__all" href={brandsPath} onClick={event => followLocalLink(event, brandsPath, onNavigate, closeFloatingUi)}>{isAr ? 'كل العلامات التجارية' : 'All brands'} <ArrowRight className="size-3.5 rtl:rotate-180" /></a>
              </aside>
            </div>
          </nav>
        )}

      </header>

      <nav ref={mobileNavRef} className="rf-mobile-bottom-nav" aria-label={isAr ? 'التنقل السريع' : 'Quick navigation'}>
        <a href={basePath} onClick={event => followLocalLink(event, basePath, onNavigate, closeFloatingUi)} aria-current={activePath === basePath ? 'page' : undefined}><Store className="size-5" /><span>{isAr ? 'الرئيسية' : 'Home'}</span></a>
        <a href={dealsPath} onClick={event => followLocalLink(event, dealsPath, onNavigate, closeFloatingUi)} aria-current={activePath.endsWith('/deals') ? 'page' : undefined}><BadgePercent className="size-5" /><span>{isAr ? 'العروض' : 'Deals'}</span></a>
        <a href={savedPath} onClick={event => followLocalLink(event, savedPath, onNavigate, closeFloatingUi)} aria-current={activePath.endsWith('/saved') ? 'page' : undefined}><HugeiconsIcon icon={FavouriteIcon} size={20} strokeWidth={1.85} aria-hidden="true" /><span>{isAr ? 'المفضلة' : 'Saved'}</span>{savedCount > 0 && <i>{savedCount}</i>}</a>
        <a href={comparePath} onClick={event => followLocalLink(event, comparePath, onNavigate, closeFloatingUi)} aria-current={activePath.endsWith('/compare') ? 'page' : undefined}><HugeiconsIcon icon={ArrowDataTransferHorizontalIcon} size={20} strokeWidth={1.85} aria-hidden="true" /><span>{isAr ? 'مقارنة' : 'Compare'}</span>{compareCount > 0 && <i>{compareCount}</i>}</a>
        <a href={cartPath} onClick={event => followLocalLink(event, cartPath, onNavigate, closeFloatingUi)} aria-current={activePath.endsWith('/cart') ? 'page' : undefined}><HugeiconsIcon icon={ShoppingCart02Icon} size={20} strokeWidth={1.85} aria-hidden="true" /><span>{isAr ? 'السلة' : 'Cart'}</span>{cartCount > 0 && <i>{cartCount}</i>}</a>
      </nav>
    </>
  );
}
