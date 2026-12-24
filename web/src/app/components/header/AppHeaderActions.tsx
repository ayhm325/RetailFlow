import type { RefObject } from 'react';
import { HugeiconsIcon } from '@hugeicons/react';
import {
  ArrowDataTransferHorizontalIcon,
  FavouriteIcon,
  ShoppingCart02Icon,
  UserCircleIcon,
} from '@hugeicons/core-free-icons';
import { CircleUserRound, Heart, LogOut, Search, ShoppingBag } from 'lucide-react';
import type { AuthenticatedUserDto } from '@/api/contracts';
import { followLocalLink } from '../../hooks/useAppHeaderData';

export function LanguageToggle({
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

interface AppHeaderActionsProps {
  isAr: boolean;
  isNexaCore: boolean;
  user?: AuthenticatedUserDto | null;
  activePath: string;
  basePath: string;
  savedPath: string;
  comparePath: string;
  cartPath: string;
  accountPath: string;
  searchWrapId: string;
  savedCount: number;
  compareCount: number;
  cartCount: number;
  cartFormattedSubtotal: string;
  cartCurrencyCode: string;
  cartAccessibleLabel: string;
  mobileSearchOpen: boolean;
  profileMenuOpen: boolean;
  mobileSearchButtonRef: RefObject<HTMLButtonElement | null>;
  profileMenuRef: RefObject<HTMLDivElement | null>;
  onToggleLang: () => void;
  onToggleMobileSearch: () => void;
  onToggleProfileMenu: () => void;
  onNavigate: (to: string) => void;
  onCloseFloatingUi: () => void;
  onLogout?: () => void;
}

export function AppHeaderActions({
  isAr,
  isNexaCore,
  user,
  activePath,
  basePath,
  savedPath,
  comparePath,
  cartPath,
  accountPath,
  searchWrapId,
  savedCount,
  compareCount,
  cartCount,
  cartFormattedSubtotal,
  cartCurrencyCode,
  cartAccessibleLabel,
  mobileSearchOpen,
  profileMenuOpen,
  mobileSearchButtonRef,
  profileMenuRef,
  onToggleLang,
  onToggleMobileSearch,
  onToggleProfileMenu,
  onNavigate,
  onCloseFloatingUi,
  onLogout,
}: AppHeaderActionsProps) {
  return (
    <div className="rf-store-header__actions">
      <button
        ref={mobileSearchButtonRef}
        type="button"
        onClick={onToggleMobileSearch}
        className="rf-header-icon-button lg:hidden"
        aria-label={isAr ? 'فتح البحث' : 'Open search'}
        aria-expanded={mobileSearchOpen}
        aria-controls={searchWrapId}
      >
        <Search className="size-5" />
      </button>
      {isNexaCore ? (
        <>
          <a href={savedPath} onClick={event => followLocalLink(event, savedPath, onNavigate, onCloseFloatingUi)} className="rf-header-action rf-header-action--icon-only" aria-label={isAr ? `المفضلة ${savedCount}` : `Wishlist ${savedCount}`}>
            <span className="rf-header-action__icon rf-ruby-specular"><HugeiconsIcon icon={FavouriteIcon} size={20} strokeWidth={1.85} aria-hidden="true" /><span className="rf-header-count">{savedCount || ''}</span></span>
          </a>
          <LanguageToggle
            isAr={isAr}
            onToggle={onToggleLang}
            className="rf-header-action rf-header-action--language rf-ruby-specular"
          />
          <a href={comparePath} onClick={event => followLocalLink(event, comparePath, onNavigate, onCloseFloatingUi)} className={`rf-header-action rf-header-action--icon-only ${activePath.endsWith('/compare') ? 'is-active' : ''}`} aria-label={isAr ? `مقارنة ${compareCount}` : `Compare ${compareCount}`}>
            <span className="rf-header-action__icon rf-ruby-specular"><HugeiconsIcon icon={ArrowDataTransferHorizontalIcon} size={20} strokeWidth={1.85} aria-hidden="true" /><span className="rf-header-count">{compareCount || ''}</span></span>
          </a>
          <a href={cartPath} onClick={event => followLocalLink(event, cartPath, onNavigate, onCloseFloatingUi)} className={`rf-header-action rf-header-action--cart rf-ruby-specular ${activePath.endsWith('/cart') ? 'is-active' : ''}`}>
            <span className="sr-only">{cartAccessibleLabel}</span>
            <span className="rf-header-action__icon" aria-hidden="true"><HugeiconsIcon icon={ShoppingCart02Icon} size={20} strokeWidth={1.85} aria-hidden="true" />{cartCount > 0 && <span className="rf-header-count">{cartCount}</span>}</span>
            <span className="rf-header-action__cart-label" aria-hidden="true"><b>{isAr ? 'السلة' : 'Cart'}</b><small><bdi dir="ltr">{cartFormattedSubtotal} {cartCurrencyCode}</bdi></small></span>
          </a>
          {user ? (
            <div className="rf-profile-menu-wrap" ref={profileMenuRef}>
              <button
                type="button"
                onClick={onToggleProfileMenu}
                className="rf-header-action rf-header-action--profile rf-ruby-specular"
                aria-haspopup="menu"
                aria-expanded={profileMenuOpen}
              >
                <span className="rf-header-action__icon" aria-hidden="true">
                  <span className="rf-header-avatar">{(user.displayName?.trim().slice(0, 1) || 'A').toUpperCase()}</span>
                </span>
                <span>{user.displayName?.trim() || (isAr ? 'حسابي' : 'Account')}</span>
                <span className="sr-only">{isAr ? 'قائمة الحساب' : 'Account menu'}</span>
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
                    <button type="button" role="menuitem" onClick={() => { onCloseFloatingUi(); onNavigate(`${basePath}/account`); }}>
                      <CircleUserRound className="size-4" aria-hidden="true" />
                      <span>{isAr ? 'حسابي' : 'Account'}</span>
                    </button>
                    <button type="button" role="menuitem" onClick={() => { onCloseFloatingUi(); onNavigate(`${basePath}/orders`); }}>
                      <ShoppingBag className="size-4" aria-hidden="true" />
                      <span>{isAr ? 'طلباتي' : 'Orders'}</span>
                    </button>
                    {onLogout && (
                      <button type="button" role="menuitem" className="rf-profile-menu__logout" onClick={() => { onCloseFloatingUi(); onLogout(); }}>
                        <LogOut className="size-4" aria-hidden="true" />
                        <span>{isAr ? 'تسجيل الخروج' : 'Log out'}</span>
                      </button>
                    )}
                  </div>
                </div>
              )}
            </div>
          ) : (
            <a href={accountPath} onClick={event => followLocalLink(event, accountPath, onNavigate, onCloseFloatingUi)} className="rf-header-action rf-header-action--profile rf-ruby-specular" aria-label={isAr ? 'تسجيل الدخول' : 'Sign in'}>
              <span className="rf-header-action__icon">
                <HugeiconsIcon icon={UserCircleIcon} size={20} strokeWidth={1.85} aria-hidden="true" />
              </span>
              <span>{isAr ? 'تسجيل الدخول' : 'Sign in'}</span>
            </a>
          )}
        </>
      ) : (
        <>
          <a href={savedPath} onClick={event => followLocalLink(event, savedPath, onNavigate, onCloseFloatingUi)} className="rf-header-action" aria-label={isAr ? `المفضلة ${savedCount}` : `Saved items ${savedCount}`}>
            <span className="rf-header-action__icon"><Heart className="size-5" /><span className="rf-header-count">{savedCount || ''}</span></span><span>{isAr ? 'المفضلة' : 'Saved'}</span>
          </a>
          <a href={accountPath} onClick={event => followLocalLink(event, accountPath, onNavigate, onCloseFloatingUi)} className="rf-header-action rf-header-action--account">
            <span className="rf-header-action__icon"><CircleUserRound className="size-5" /></span><span>{user ? (isAr ? 'حسابي' : 'Account') : (isAr ? 'دخول' : 'Sign in')}</span>
          </a>
        </>
      )}
      {!isNexaCore && (
        <a href={cartPath} onClick={event => followLocalLink(event, cartPath, onNavigate, onCloseFloatingUi)} className={`rf-header-action rf-header-action--cart ${activePath.endsWith('/cart') ? 'is-active' : ''}`}>
          <span className="sr-only">{cartAccessibleLabel}</span>
          <span aria-hidden="true" className="contents">
            <span className="rf-header-action__icon"><ShoppingBag className="size-5" />{cartCount > 0 && <span className="rf-header-count">{cartCount}</span>}</span>
            <span className="rf-header-action__cart-label"><b>{isAr ? 'السلة' : 'Cart'}</b><small><bdi dir="ltr">{cartFormattedSubtotal} {cartCurrencyCode}</bdi></small></span>
          </span>
        </a>
      )}
    </div>
  );
}
