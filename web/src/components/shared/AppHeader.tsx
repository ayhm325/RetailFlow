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

  const isMerchant = user?.role === AppRole.MerchantOwner;

  const navItems: PillNavItem[] = slug
    ? [
        {
          label: isAr ? 'الكتالوج' : 'Catalog',
          href: `/s/${encodeURIComponent(slug)}`,
        },
        ...(!isMerchant
          ? [
              {
                label: isAr ? 'السلة' : 'Cart',
                href: `/s/${encodeURIComponent(slug)}/cart`,
                icon: <ShoppingCart className="size-3.5" aria-hidden="true" />,
              },
            ]
          : []),
        ...(user && !isMerchant
          ? [
              {
                label: isAr ? 'طلباتي' : 'My Orders',
                href: `/s/${encodeURIComponent(slug)}/orders`,
              },
            ]
          : []),
        ...(isMerchant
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
    <header className="sticky top-0 z-30 overflow-x-clip border-b border-[var(--sidebar-border)] bg-[var(--sidebar-bg)]/95 px-3 py-2.5 text-[var(--sidebar-fg)] backdrop-blur-md sm:px-6">
      <div className="mx-auto flex max-w-7xl items-center justify-between gap-2 sm:gap-4">
        <div className="flex min-w-0 flex-1 items-center gap-2 sm:gap-5">
          <button
            type="button"
            onClick={() => onNavigate(slug ? `/s/${encodeURIComponent(slug)}` : '/')}
            className="inline-flex min-w-0 shrink cursor-pointer items-center gap-2.5 rounded-[var(--radius-control)] py-1 pe-1.5 text-sm font-bold tracking-tight text-[var(--sidebar-fg)] transition-colors hover:text-[var(--specular-rim)] focus-visible:outline-[3px] focus-visible:outline-solid focus-visible:outline-offset-2 focus-visible:outline-[var(--specular-rim)] sm:shrink-0 sm:pe-2 sm:text-base"
          >
            <span className="flex size-8 shrink-0 items-center justify-center overflow-hidden rounded-[var(--radius-control)] border border-[var(--sidebar-border)] bg-[var(--sidebar-active-bg)] text-[var(--specular-rim)]">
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
            <span className="truncate">{store?.storeName ?? 'RetailFlow'}</span>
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
            <div className="flex items-center gap-1.5 border-s border-[var(--sidebar-border)] ps-2 sm:gap-2 sm:ps-2.5">
              <Badge
                variant="secondary"
                className="hidden border border-[var(--sidebar-border)] bg-[var(--sidebar-hover)] text-[var(--sidebar-fg)] sm:inline-flex"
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
                  <span className="sr-only sm:not-sr-only">{isAr ? 'خروج' : 'Sign Out'}</span>
                </Button>
              )}
            </div>
          )}
        </div>
      </div>
    </header>
  );
}
