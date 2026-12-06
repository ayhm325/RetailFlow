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
    <header className="rf-specular-interactive sticky top-0 z-30 border-b border-border bg-card/90 px-4 py-3 backdrop-blur-md sm:px-6">
      <div className="mx-auto flex max-w-7xl flex-wrap items-center justify-between gap-3">
        <div className="flex flex-wrap items-center gap-3">
          <button
            type="button"
            onClick={() => onNavigate(slug ? `/s/${encodeURIComponent(slug)}` : '/')}
            className="inline-flex cursor-pointer items-center gap-2 rounded-[var(--radius-control)] px-2 py-1 text-base font-bold text-foreground hover:bg-well"
          >
            <Store className="size-5 text-primary" aria-hidden="true" />
            <span>{store?.storeName ?? 'RetailFlow'}</span>
          </button>

          {slug && (
            <nav aria-label={isAr ? 'تنقل المتجر' : 'Store Navigation'} className="flex flex-wrap items-center gap-1.5">
              <Button
                size="sm"
                variant={activePath === `/s/${slug}` ? 'default' : 'ghost'}
                onClick={() => onNavigate(`/s/${encodeURIComponent(slug)}`)}
              >
                {isAr ? 'الكتالوج' : 'Catalog'}
              </Button>
              <Button
                size="sm"
                variant={activePath === `/s/${slug}/cart` ? 'default' : 'ghost'}
                onClick={() => onNavigate(`/s/${encodeURIComponent(slug)}/cart`)}
              >
                <ShoppingCart className="size-4" aria-hidden="true" />
                {isAr ? 'السلة' : 'Cart'}
              </Button>
              {user && (
                <Button
                  size="sm"
                  variant={activePath === `/s/${slug}/orders` ? 'default' : 'ghost'}
                  onClick={() => onNavigate(`/s/${encodeURIComponent(slug)}/orders`)}
                >
                  {isAr ? 'طلباتي' : 'My Orders'}
                </Button>
              )}
              {user?.role === AppRole.MerchantOwner && (
                <Button
                  size="sm"
                  variant={activePath.startsWith(`/s/${slug}/merchant`) ? 'secondary' : 'outline'}
                  onClick={() => onNavigate(`/s/${encodeURIComponent(slug)}/merchant`)}
                >
                  {isAr ? 'لوحة التاجر' : 'Merchant'}
                </Button>
              )}
            </nav>
          )}
        </div>

        <div className="flex flex-wrap items-center gap-2">
          <Button id="btnDensity" variant="outline" size="sm" onClick={toggleDensity}>
            {density === 'sculpted'
              ? isAr
                ? 'المنحوت'
                : 'Sculpted'
              : isAr
                ? 'التحريري'
                : 'Editorial'}
          </Button>
          <Button id="btnLang" variant="outline" size="sm" onClick={toggleLang}>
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
                <Button size="sm" variant="ghost" onClick={onLogout}>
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
