import { Globe, LogOut, ShoppingCart, Store } from 'lucide-react';
import { AppRole, type AuthenticatedUserDto, type PublicStoreIdentityDto } from '@/api/contracts';
import { Badge } from '@/components/ui/badge';
import { Button } from '@/components/ui/button';
import { useAppPreferences } from '@/lib/app-preferences';

interface AppHeaderProps {
  slug?: string;
  store?: PublicStoreIdentityDto | null;
  user?: AuthenticatedUserDto | null;
  activePath: string;
  onNavigate: (to: string) => void;
  onLogout?: () => void;
}

export function AppHeader({
  slug,
  store,
  user,
  activePath,
  onNavigate,
  onLogout,
}: AppHeaderProps) {
  const { isAr, toggleLang } = useAppPreferences();

  const navLinkClass = (isActive: boolean) =>
    isActive
      ? 'bg-[var(--sidebar-active-bg)] text-[var(--sidebar-active-fg)] font-semibold hover:bg-[var(--sidebar-active-bg)] hover:text-[var(--sidebar-active-fg)]'
      : 'text-[var(--sidebar-muted)] hover:bg-[var(--sidebar-hover)] hover:text-[var(--sidebar-fg)]';

  return (
    <header className="sticky top-0 z-30 border-b border-[var(--sidebar-border)] bg-[var(--sidebar-bg)] px-4 py-2.5 text-[var(--sidebar-fg)] backdrop-blur-md sm:px-6">
      <div className="mx-auto flex max-w-7xl flex-wrap items-center justify-between gap-4">
        <div className="flex flex-wrap items-center gap-5">
          <button
            type="button"
            onClick={() => onNavigate(slug ? `/s/${encodeURIComponent(slug)}` : '/')}
            className="inline-flex cursor-pointer items-center gap-2.5 rounded-[var(--radius-control)] py-1 pe-2 text-base font-bold tracking-tight text-[var(--sidebar-fg)] transition-colors hover:text-[var(--specular-rim)] focus-visible:outline-[3px] focus-visible:outline-solid focus-visible:outline-offset-2 focus-visible:outline-[var(--specular-rim)]"
          >
            <span className="flex size-8 items-center justify-center rounded-[var(--radius-control)] bg-[var(--sidebar-active-bg)] text-[var(--specular-rim)]">
              <Store className="size-4" aria-hidden="true" />
            </span>
            <span>{store?.storeName ?? 'RetailFlow'}</span>
          </button>

          {slug && (
            <nav
              aria-label={isAr ? 'تنقل المتجر' : 'Store Navigation'}
              className="flex flex-wrap items-center gap-1"
            >
              <Button
                size="sm"
                variant="ghost"
                className={navLinkClass(activePath === `/s/${slug}`)}
                onClick={() => onNavigate(`/s/${encodeURIComponent(slug)}`)}
              >
                {isAr ? 'الكتالوج' : 'Catalog'}
              </Button>
              <Button
                size="sm"
                variant="ghost"
                className={navLinkClass(activePath === `/s/${slug}/cart`)}
                onClick={() => onNavigate(`/s/${encodeURIComponent(slug)}/cart`)}
              >
                <ShoppingCart className="size-4" aria-hidden="true" />
                {isAr ? 'السلة' : 'Cart'}
              </Button>
              {user && (
                <Button
                  size="sm"
                  variant="ghost"
                  className={navLinkClass(activePath === `/s/${slug}/orders`)}
                  onClick={() => onNavigate(`/s/${encodeURIComponent(slug)}/orders`)}
                >
                  {isAr ? 'طلباتي' : 'My Orders'}
                </Button>
              )}
              {user?.role === AppRole.MerchantOwner && (
                <Button
                  size="sm"
                  variant="ghost"
                  className={navLinkClass(activePath.startsWith(`/s/${slug}/merchant`))}
                  onClick={() => onNavigate(`/s/${encodeURIComponent(slug)}/merchant`)}
                >
                  {isAr ? 'لوحة التاجر' : 'Merchant'}
                </Button>
              )}
            </nav>
          )}
        </div>

        <div className="flex flex-wrap items-center gap-2">
          <Button
            id="btnLang"
            variant="ghost"
            size="sm"
            aria-label={isAr ? 'Switch to English' : 'التبديل إلى العربية'}
            className="gap-1.5 text-[var(--sidebar-muted)] hover:bg-[var(--sidebar-hover)] hover:text-[var(--sidebar-fg)]"
            onClick={toggleLang}
          >
            <Globe className="size-4" aria-hidden="true" />
            <span>{isAr ? 'EN' : 'AR'}</span>
          </Button>

          {slug && !user && (
            <Button
              size="sm"
              effect="specular"
              onClick={() => onNavigate(`/s/${encodeURIComponent(slug)}/auth`)}
            >
              {isAr ? 'تسجيل الدخول' : 'Sign In'}
            </Button>
          )}

          {user && (
            <div className="flex items-center gap-2 border-s border-[var(--sidebar-border)] ps-2.5">
              <Badge
                variant="secondary"
                className="border border-[var(--sidebar-border)] bg-[var(--sidebar-hover)] text-[var(--sidebar-fg)]"
              >
                {user.displayName}
              </Badge>
              {onLogout && (
                <Button
                  size="sm"
                  variant="ghost"
                  className="gap-1.5 text-[var(--sidebar-muted)] hover:bg-[var(--sidebar-hover)] hover:text-[var(--sidebar-active-fg)]"
                  onClick={onLogout}
                >
                  <LogOut className="size-3.5" aria-hidden="true" />
                  <span>{isAr ? 'خروج' : 'Sign Out'}</span>
                </Button>
              )}
            </div>
          )}
        </div>
      </div>
    </header>
  );
}
