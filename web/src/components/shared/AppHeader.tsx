import { useState } from 'react';
import { LogOut, ShoppingCart, Store } from 'lucide-react';
import { AppRole, type AuthenticatedUserDto, type PublicStoreIdentityDto } from '@/api/contracts';
import { shouldHandleSpaNavigation } from '@/app/router';
import PillNav, { type PillNavItem } from '@/components/PillNav';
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
  const [failedLogoUrl, setFailedLogoUrl] = useState<string | null>(null);
  const showLogo = Boolean(store?.logoUrl && failedLogoUrl !== store.logoUrl);

  const navItems: PillNavItem[] = slug
    ? [
        {
          label: isAr ? 'الكتالوج' : 'Catalog',
          href: `/s/${encodeURIComponent(slug)}`,
        },
        {
          label: isAr ? 'السلة' : 'Cart',
          href: `/s/${encodeURIComponent(slug)}/cart`,
          icon: <ShoppingCart className="size-3.5" aria-hidden="true" />,
        },
        ...(user
          ? [
              {
                label: isAr ? 'طلباتي' : 'My Orders',
                href: `/s/${encodeURIComponent(slug)}/orders`,
              },
            ]
          : []),
        ...(user?.role === AppRole.MerchantOwner
          ? [
              {
                label: isAr ? 'لوحة التاجر' : 'Merchant',
                href: `/s/${encodeURIComponent(slug)}/merchant`,
              },
            ]
          : []),
      ]
    : [];

  const activeNavHref = slug
    ? activePath.startsWith(`/s/${slug}/merchant`)
      ? `/s/${encodeURIComponent(slug)}/merchant`
      : activePath === `/s/${slug}/cart`
        ? `/s/${encodeURIComponent(slug)}/cart`
        : activePath === `/s/${slug}/orders`
          ? `/s/${encodeURIComponent(slug)}/orders`
          : activePath === `/s/${slug}`
            ? `/s/${encodeURIComponent(slug)}`
            : undefined
    : undefined;

  return (
    <header className="sticky top-0 z-30 overflow-x-clip border-b border-[var(--sidebar-border)] bg-[var(--sidebar-bg)] px-4 py-2.5 text-[var(--sidebar-fg)] backdrop-blur-md sm:px-6">
      <div className="mx-auto flex max-w-7xl flex-wrap items-center justify-between gap-3 sm:gap-4">
        <div className="flex min-w-0 flex-1 items-center gap-3 sm:gap-5">
          <button
            type="button"
            onClick={() => onNavigate(slug ? `/s/${encodeURIComponent(slug)}` : '/')}
            className="inline-flex shrink-0 cursor-pointer items-center gap-2.5 rounded-[var(--radius-control)] py-1 pe-2 text-base font-bold tracking-tight text-[var(--sidebar-fg)] transition-colors hover:text-[var(--specular-rim)] focus-visible:outline-[3px] focus-visible:outline-solid focus-visible:outline-offset-2 focus-visible:outline-[var(--specular-rim)]"
          >
            <span className="flex size-8 items-center justify-center overflow-hidden rounded-[var(--radius-control)] bg-[var(--sidebar-active-bg)] text-[var(--specular-rim)]">
              {showLogo ? (
                <img
                  src={store!.logoUrl!}
                  alt=""
                  onError={() => setFailedLogoUrl(store!.logoUrl!)}
                  className="h-full w-full object-cover"
                />
              ) : (
                <Store className="size-4" aria-hidden="true" />
              )}
            </span>
            <span>{store?.storeName ?? 'RetailFlow'}</span>
          </button>

          {slug && navItems.length > 0 && (
            <div className="min-w-0 flex-1">
              <PillNav
                items={navItems}
                activeHref={activeNavHref}
                onItemClick={(item, _idx, e) => {
                  if (!item.href || !shouldHandleSpaNavigation(e)) return;
                  e.preventDefault();
                  onNavigate(item.href);
                }}
                ariaLabel={isAr ? 'تنقل المتجر' : 'Store Navigation'}
                openMenuLabel={isAr ? 'فتح قائمة التنقل' : 'Open navigation menu'}
                closeMenuLabel={isAr ? 'إغلاق قائمة التنقل' : 'Close navigation menu'}
                theme="dark"
                layout="joined"
                size="sm"
                surface="solid"
                collapse="auto"
                barColor="var(--sidebar-hover)"
                textColor="var(--sidebar-fg)"
                highlightColor="var(--sidebar-active-bg)"
                highlightTextColor="var(--sidebar-active-fg)"
              />
            </div>
          )}
        </div>

        <div className="flex shrink-0 flex-wrap items-center gap-2">
          <div
            id="btnLang"
            role="group"
            aria-label={isAr ? 'EN Switch to English' : 'AR التبديل إلى العربية'}
            className="inline-flex items-center"
            onClick={e => {
              if (e.target === e.currentTarget) {
                toggleLang();
              }
            }}
          >
            <PillNav
              items={[
                {
                  label: isAr ? 'EN' : 'AR',
                },
              ]}
              onItemClick={() => {
                toggleLang();
              }}
              ariaLabel={isAr ? 'EN Switch to English' : 'AR التبديل إلى العربية'}
              theme="dark"
              layout="joined"
              size="sm"
              surface="solid"
              collapse="never"
              indicator="none"
              barColor="var(--sidebar-hover)"
              textColor="var(--sidebar-fg)"
              highlightColor="var(--sidebar-active-bg)"
              highlightTextColor="var(--sidebar-active-fg)"
            />
          </div>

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
