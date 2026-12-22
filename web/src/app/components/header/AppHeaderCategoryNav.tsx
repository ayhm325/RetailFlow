import type { RefObject } from 'react';
import { ArrowLeft, ArrowRight, ChevronDown, Menu, Store } from 'lucide-react';
import type {
  AuthenticatedUserDto,
  CatalogCategoryDto,
  CatalogProductSummaryDto,
  PublicStoreIdentityDto,
  StoreBrandDto,
} from '@/api/contracts';
import { followLocalLink } from '../../hooks/useAppHeaderData';

interface AppHeaderCategoryNavProps {
  isAr: boolean;
  isNexaCore: boolean;
  store?: PublicStoreIdentityDto | null;
  user?: AuthenticatedUserDto | null;
  activePath: string;
  basePath: string;
  brandsPath: string;
  menuId: string;
  menuOpen: boolean;
  isCategoryRailPaused: boolean;
  navigationCategories: CatalogCategoryDto[];
  navigationBrands: StoreBrandDto[];
  activeCategory?: CatalogCategoryDto;
  activeSubcategories: CatalogCategoryDto[];
  featuredCategoryProduct: CatalogProductSummaryDto | null;
  menuButtonRef: RefObject<HTMLButtonElement | null>;
  categoryRailRef: RefObject<HTMLDivElement | null>;
  getCategoryName: (category: CatalogCategoryDto) => string;
  onSetActiveCategorySlug: (slug: string) => void;
  onSetCategoryRailPaused: (paused: boolean) => void;
  onScrollCategoryRail: (direction: -1 | 1) => void;
  onToggleCategoryMenu: (button: HTMLButtonElement) => void;
  onGoToCategory: (categorySlug?: string) => void;
  onNavigate: (to: string) => void;
  onCloseFloatingUi: () => void;
}

export function AppHeaderCategoryNav({
  isAr,
  isNexaCore,
  store,
  user,
  activePath,
  basePath,
  brandsPath,
  menuId,
  menuOpen,
  isCategoryRailPaused,
  navigationCategories,
  navigationBrands,
  activeCategory,
  activeSubcategories,
  featuredCategoryProduct,
  menuButtonRef,
  categoryRailRef,
  getCategoryName,
  onSetActiveCategorySlug,
  onSetCategoryRailPaused,
  onScrollCategoryRail,
  onToggleCategoryMenu,
  onGoToCategory,
  onNavigate,
  onCloseFloatingUi,
}: AppHeaderCategoryNavProps) {
  return (
    <>
      <div className="rf-store-header__nav-wrap">
        <div
          className={`mx-auto flex max-w-[90rem] items-center gap-2 px-4 sm:px-6 ${isNexaCore ? 'rf-nexa-nav' : ''}`}
          data-direction={isNexaCore ? 'ltr' : (isAr ? 'rtl' : 'ltr')}
          dir={isNexaCore ? 'ltr' : (isAr ? 'rtl' : 'ltr')}
        >
          {isNexaCore ? (
            <>
              <button
                ref={menuButtonRef}
                type="button"
                className={`rf-nexa-nav__all ${menuOpen ? 'is-active' : ''}`}
                aria-expanded={menuOpen}
                aria-controls={menuOpen ? menuId : undefined}
                onClick={event => onToggleCategoryMenu(event.currentTarget)}
              >
                <span className="rf-nexa-nav__all-icon"><Menu className="size-4" aria-hidden="true" /></span>
                {isAr ? 'جميع الأقسام' : 'All categories'}
                <ChevronDown className={`size-3.5 transition-transform ${menuOpen ? 'rotate-180' : ''}`} aria-hidden="true" />
              </button>
              <div
                className={`rf-nexa-nav__rail-shell ${isCategoryRailPaused ? 'is-paused' : ''}`}
                onMouseEnter={() => onSetCategoryRailPaused(true)}
                onMouseLeave={event => {
                  if (!event.currentTarget.contains(document.activeElement)) onSetCategoryRailPaused(false);
                }}
                onFocusCapture={() => onSetCategoryRailPaused(true)}
                onBlurCapture={event => {
                  const nextTarget = event.relatedTarget as Node | null;
                  const focusRemainsInside = Boolean(nextTarget && event.currentTarget.contains(nextTarget));
                  const pointerRemainsInside = event.currentTarget.matches(':hover');
                  if (!focusRemainsInside && !pointerRemainsInside) onSetCategoryRailPaused(false);
                }}
              >
                <button type="button" className="rf-nexa-nav__scroll" aria-label={isAr ? 'تحريك الأقسام للخلف' : 'Scroll categories left'} onClick={() => onScrollCategoryRail(-1)}><ArrowLeft className="size-4" /></button>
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
                            onClick={event => followLocalLink(event, `${basePath}/category/${encodeURIComponent(category.slug)}`, onNavigate, onCloseFloatingUi)}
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
                <button type="button" className="rf-nexa-nav__scroll" aria-label={isAr ? 'تحريك الأقسام للأمام' : 'Scroll categories right'} onClick={() => onScrollCategoryRail(1)}><ArrowRight className="size-4" /></button>
              </div>
            </>
          ) : (
            <>
              <a href={basePath} onClick={event => followLocalLink(event, basePath, onNavigate, onCloseFloatingUi)} className={`rf-store-nav-link ${activePath === basePath ? 'is-active' : ''}`} aria-current={activePath === basePath ? 'page' : undefined}>{isAr ? 'الكتالوج' : 'Catalog'}</a>
              <button ref={menuButtonRef} type="button" className={`rf-store-nav-link rf-store-nav-link--menu ${menuOpen ? 'is-active' : ''}`} aria-expanded={menuOpen} aria-controls={menuOpen ? menuId : undefined} onClick={event => onToggleCategoryMenu(event.currentTarget)}>
                {isAr ? 'التصنيفات' : 'Shop by category'} <ChevronDown className={`size-3.5 transition-transform ${menuOpen ? 'rotate-180' : ''}`} />
              </button>
              <a href={`${basePath}/track`} onClick={event => followLocalLink(event, `${basePath}/track`, onNavigate, onCloseFloatingUi)} className="rf-store-nav-link">{isAr ? 'تتبع الطلب' : 'Track order'}</a>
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
                <a href={`${basePath}/categories`} onClick={event => followLocalLink(event, `${basePath}/categories`, onNavigate, onCloseFloatingUi)}>{isAr ? 'عرض الكل' : 'View all'}</a>
              </div>
              {navigationCategories.length > 0 ? navigationCategories.map(category => (
                <button
                  type="button"
                  key={category.id}
                  onMouseEnter={() => onSetActiveCategorySlug(category.slug)}
                  onFocus={() => onSetActiveCategorySlug(category.slug)}
                  onClick={() => onGoToCategory(category.slug)}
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
                    <button type="button" onClick={() => onGoToCategory(activeCategory.slug)}>{isAr ? `تسوّق ${getCategoryName(activeCategory)}` : `Shop ${activeCategory.name}`} <ArrowRight className="size-4 rtl:rotate-180" /></button>
                    {activeSubcategories.length > 0 && (
                      <div className="rf-nexa-mega-subcategories" aria-label={isAr ? 'الأقسام الفرعية' : 'Subcategories'}>
                        <strong>{isAr ? 'تصفح حسب النوع' : 'SHOP BY TYPE'}</strong>
                        <div>
                          {activeSubcategories.map(subcategory => (
                            <a key={subcategory.id} href={`${basePath}/category/${encodeURIComponent(subcategory.slug)}`} onClick={event => followLocalLink(event, `${basePath}/category/${encodeURIComponent(subcategory.slug)}`, onNavigate, onCloseFloatingUi)}>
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
                <a key={brand.id} href={`${basePath}/brand/${encodeURIComponent(brand.slug)}`} onClick={event => followLocalLink(event, `${basePath}/brand/${encodeURIComponent(brand.slug)}`, onNavigate, onCloseFloatingUi)} className="rf-nexa-mega-brand">
                  {brand.logoUrl && <img src={brand.logoUrl} alt="" loading="lazy" />}
                  <span>{brand.name}</span>
                </a>
              ))}
              <a className="rf-nexa-mega-brands__all" href={brandsPath} onClick={event => followLocalLink(event, brandsPath, onNavigate, onCloseFloatingUi)}>{isAr ? 'كل العلامات التجارية' : 'All brands'} <ArrowRight className="size-3.5 rtl:rotate-180" /></a>
            </aside>
          </div>
        </nav>
      )}
    </>
  );
}
