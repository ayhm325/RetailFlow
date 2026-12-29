import { useEffect, useId, useRef, useState, type FormEvent, type MouseEvent as ReactMouseEvent } from 'react';
import {
  AppRole,
  type AuthenticatedUserDto,
  type CatalogCategoryDto,
  type CatalogProductSummaryDto,
  type PublicStoreIdentityDto,
  type StoreBrandDto,
} from '@/api/contracts';
import { storePublicApi } from '@/api/endpoints';
import { useAppPreferences } from '@/lib/app-preferences';
import { formatMoneyAmount } from '@/lib/format';
import { getMotionSafeScrollBehavior } from '@/lib/motion';
import { shouldHandleSpaNavigation } from '@/lib/navigation';
import { isGenericStorefront } from '@/lib/store-brand';
import { useSpecularRim } from '@/lib/use-specular-rim';
import { useHeaderCommerceSummary } from './useHeaderCommerceSummary';
import { getHeaderCategoryName, getStorefrontNavigationFallback } from '../view-models/header-navigation';

export function followLocalLink(
  event: ReactMouseEvent<HTMLAnchorElement>,
  href: string,
  onNavigate: (to: string) => void,
  beforeNavigate?: () => void,
) {
  if (!shouldHandleSpaNavigation(event)) return;
  event.preventDefault();
  beforeNavigate?.();
  onNavigate(href);
}

interface UseAppHeaderDataOptions {
  slug?: string;
  store?: PublicStoreIdentityDto | null;
  user?: AuthenticatedUserDto | null;
  onNavigate: (to: string) => void;
}

export function useAppHeaderData({ slug, store, user, onNavigate }: UseAppHeaderDataOptions) {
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
  const cartPath = slug ? `${basePath}/cart` : '/';
  const accountPath = slug ? (user ? `${basePath}/account` : `${basePath}/auth`) : '/platform';

  const showLogo = Boolean(store?.logoUrl && failedLogoUrl !== store.logoUrl);
  const isStorefront = isGenericStorefront();

  const rootCategories = categories
    .filter(category => !category.parentCategoryId)
    .sort((a, b) => a.sortOrder - b.sortOrder || a.name.localeCompare(b.name));
  const navigationFallback = getStorefrontNavigationFallback();
  const navigationCategories: CatalogCategoryDto[] = rootCategories.length > 0
    ? rootCategories
    : (isStorefront ? navigationFallback.rootCategories : []);
  const navigationAllCategories: CatalogCategoryDto[] = categories.length > 0
    ? categories
    : (isStorefront ? navigationFallback.allCategories : []);
  const activeCategory = navigationCategories.find(category => category.slug === activeCategorySlug) ?? navigationCategories[0];
  const getCategoryName = (category: CatalogCategoryDto) => getHeaderCategoryName(category, isAr);
  const activeSubcategories = activeCategory
    ? navigationAllCategories.filter(category => category.parentCategoryId === activeCategory.id)
    : [];
  const navigationBrands: StoreBrandDto[] = brands.length > 0
    ? brands
    : (isStorefront ? navigationFallback.popularBrands : []);
  const activeCategorySlugValue = activeCategory?.slug;
  const activeCategoryImageUrl = activeCategory?.imageUrl;
  const featuredCategoryProductKey = slug && isStorefront && menuOpen && activeCategorySlugValue && !activeCategoryImageUrl
    ? `${slug}:${activeCategorySlugValue}`
    : null;
  const featuredCategoryProduct = featuredCategoryProductKey && featuredCategoryProductState?.key === featuredCategoryProductKey
    ? featuredCategoryProductState.product
    : null;

  const cartFormattedSubtotal = formatMoneyAmount(cartSubtotal, locale, cartCurrencyCode);
  const cartAccessibleLabel = isAr
    ? `السلة، ${cartCount} قطعة، الإجمالي ${cartFormattedSubtotal} ${cartCurrencyCode}`
    : `Cart, ${cartCount} items, total ${cartFormattedSubtotal} ${cartCurrencyCode}`;

  useSpecularRim(headerRef, '.rf-ruby-specular', isStorefront);

  useEffect(() => {
    const favicon = document.querySelector<HTMLLinkElement>('link[rel="icon"]');
    const themeColor = document.querySelector<HTMLMetaElement>('meta[name="theme-color"]');
    const previousThemeColor = themeColor?.content ?? '#261b1d';
    if (favicon) favicon.href = '/favicon.svg';
    if (themeColor) themeColor.content = isStorefront ? '#ffffff' : previousThemeColor;
    document.title = isStorefront && store?.storeName
      ? `${store.storeName} — ${isAr ? 'المتجر الإلكتروني' : 'Online Store'}`
      : 'RetailFlow — Commerce Workspace';
    return () => {
      if (favicon) favicon.href = '/favicon.svg';
      if (themeColor) themeColor.content = previousThemeColor;
      document.title = 'RetailFlow — Commerce Workspace';
    };
  }, [isStorefront, store?.storeName, isAr]);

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

  // Smooth, low-cost marquee movement for the Storefront category rail. The
  // second group is an aria-hidden visual duplicate so the loop has no seam.
  useEffect(() => {
    const rail = categoryRailRef.current;
    if (!isStorefront || !rail || isCategoryRailPaused) return;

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
  }, [isStorefront, isCategoryRailPaused, navigationCategories.length]);

  useEffect(() => {
    if (!slug || isMerchant || !isStorefront) return;
    const controller = new AbortController();
    storePublicApi.getBrands(slug, controller.signal)
      .then(result => {
        if (!controller.signal.aborted) setBrands(result);
      })
      .catch(() => {
        if (!controller.signal.aborted) setBrands([]);
      });
    return () => controller.abort();
  }, [slug, isMerchant, isStorefront]);

  useEffect(() => {
    if (!slug || !isStorefront || !menuOpen || !activeCategorySlugValue || activeCategoryImageUrl) return;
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
  }, [slug, isStorefront, menuOpen, activeCategorySlugValue, activeCategoryImageUrl]);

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

  const closeFloatingUi = () => {
    setMenuOpen(false);
    setProfileMenuOpen(false);
    setSuggestionsOpen(false);
    setActiveSuggestionIndex(-1);
    setMobileSearchOpen(false);
  };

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

  return {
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
    isStorefront,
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
  };
}
