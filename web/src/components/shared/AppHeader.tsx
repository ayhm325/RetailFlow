import { ShoppingCart, Store } from 'lucide-react';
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
  const { isAr, density, toggleLang, toggleDensity } = useAppPreferences();

  return (
    <header className="sticky top-0 z-30 border-b border-[var(--sidebar-border)] bg-[var(--sidebar-bg)] px-4 py-3 text-[var(--sidebar-fg)] backdrop-blur-md sm:px-6">
      <div className="mx-auto flex max-w-7xl flex-wrap items-center justify-between gap-3">
        <div className="flex flex-wrap items-center gap-3">
          <button
            type="button"
            onClick={() => onNavigate(slug ? `/s/${encodeURIComponent(slug)}` : '/')}
            className="inline-flex cursor-pointer items-center gap-2 rounded-[var(--radius-control)] px-2 py-1 text-base font-bold text-[var(--sidebar-fg)] transition-colors hover:bg-[var(--sidebar-hover)] focus-visible:outline-[3px] focus-visible:outline-solid focus-visible:outline-offset-2 focus-visible:outline-[var(--specular-rim)]"
          >
            <Store className="size-5 text-[var(--specular-rim)]" aria-hidden="true" />
            <span>{store?.storeName ?? 'RetailFlow'}</span>
          </button>

          {slug && (
            <nav aria-label={isAr ? 'تنقل المتجر' : 'Store Navigation'} className="flex flex-wrap items-center gap-1.5">
              <Button
                size="sm"
                variant={activePath === `/s/${slug}` ? 'default' : 'ghost'}
                className={
                  activePath === `/s/${slug}`
                    ? undefined
                    : 'text-[var(--sidebar-fg)] hover:bg-[var(--sidebar-hover)] hover:text-[var(--sidebar-active-fg)]'
                }
                onClick={() => onNavigate(`/s/${encodeURIComponent(slug)}`)}
              >
                {isAr ? 'الكتالوج' : 'Catalog'}
              </Button>
              <Button
                size="sm"
                variant={activePath === `/s/${slug}/cart` ? 'default' : 'ghost'}
                className={
                  activePath === `/s/${slug}/cart`
                    ? undefined
                    : 'text-[var(--sidebar-fg)] hover:bg-[var(--sidebar-hover)] hover:text-[var(--sidebar-active-fg)]'
                }
                onClick={() => onNavigate(`/s/${encodeURIComponent(slug)}/cart`)}
              >
                <ShoppingCart className="size-4" aria-hidden="true" />
                {isAr ? 'السلة' : 'Cart'}
              </Button>
              {user && (
                <Button
                  size="sm"
                  variant={activePath === `/s/${slug}/orders` ? 'default' : 'ghost'}
                  className={
                    activePath === `/s/${slug}/orders`
                      ? undefined
                      : 'text-[var(--sidebar-fg)] hover:bg-[var(--sidebar-hover)] hover:text-[var(--sidebar-active-fg)]'
                  }
                  onClick={() => onNavigate(`/s/${encodeURIComponent(slug)}/orders`)}
                >
                  {isAr ? 'طلباتي' : 'My Orders'}
                </Button>
              )}
              {user?.role === AppRole.MerchantOwner && (
                <Button
                  size="sm"
                  variant={activePath.startsWith(`/s/${slug}/merchant`) ? 'default' : 'ghost'}
                  className={
                    activePath.startsWith(`/s/${slug}/merchant`)
                      ? undefined
                      : 'border border-[var(--sidebar-border)] text-[var(--sidebar-active-fg)] hover:bg-[var(--sidebar-hover)]'
                  }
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
            id="btnDensity"
            variant="ghost"
            size="sm"
            className="border border-[var(--sidebar-border)] text-[var(--sidebar-fg)] hover:bg-[var(--sidebar-hover)] hover:text-[var(--sidebar-active-fg)]"
            onClick={toggleDensity}
          >
            {density === 'sculpted'
              ? isAr
                ? 'المنحوت'
                : 'Sculpted'
              : isAr
                ? 'التحريري'
                : 'Editorial'}
          </Button>
          <Button
            id="btnLang"
            variant="ghost"
            size="sm"
            className="border border-[var(--sidebar-border)] text-[var(--sidebar-fg)] hover:bg-[var(--sidebar-hover)] hover:text-[var(--sidebar-active-fg)]"
            onClick={toggleLang}
          >
            {isAr ? 'EN' : 'AR'}
          </Button>

          {slug && !user && (
            <Button size="sm" onClick={() => onNavigate(`/s/${encodeURIComponent(slug)}/auth`)}>
              {isAr ? 'تسجيل الدخول' : 'Sign In'}
            </Button>
          )}

          {user && (
            <div className="flex items-center gap-2">
              <Badge variant="secondary">{user.displayName}</Badge>
              {onLogout && (
                <Button
                  size="sm"
                  variant="ghost"
                  className="text-[var(--sidebar-fg)] hover:bg-[var(--sidebar-hover)] hover:text-[var(--sidebar-active-fg)]"
                  onClick={onLogout}
                >
                  {isAr ? 'خروج' : 'Sign Out'}
                </Button>
              )}
            </div>
          )}
        </div>
      </div>
    </header>
  );
}
