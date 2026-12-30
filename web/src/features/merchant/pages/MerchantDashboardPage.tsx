import { lazy, Suspense, useCallback, useState } from 'react';
import '@fontsource/readex-pro/arabic-400.css';
import '@fontsource/readex-pro/arabic-500.css';
import '@fontsource/readex-pro/arabic-600.css';
import '@fontsource/readex-pro/arabic-700.css';
import '@fontsource/readex-pro/latin-400.css';
import '@fontsource/readex-pro/latin-500.css';
import '@fontsource/readex-pro/latin-600.css';
import '@fontsource/readex-pro/latin-700.css';
import {
  ArrowUpRight,
  BadgeCheck,
  Banknote,
  BarChart3,
  Bell,
  ClipboardList,
  FolderTree,
  Globe,
  History,
  Home,
  LogOut,
  MapPin,
  Package,
  RotateCcw,
  Search,
  Settings,
  ShoppingCart,
  ShieldAlert,
  Store,
  UserCog,
  Users,
} from 'lucide-react';
import { Direction } from 'radix-ui';
import { CommandPalette, type CommandPaletteItem } from '@/components/shared/CommandPalette';
import type { StoreAuthStatus } from '@/state/store-session';
import {
  AppRole,
  type AuthenticatedUserDto,
  type PublicStoreIdentityDto,
} from '@/api/contracts';
import { MerchantNotificationBell } from '@/features/merchant/components/notifications/MerchantNotificationBell';
import { MerchantSidebar, type MerchantNavItem } from '@/features/merchant/components/navigation/MerchantSidebar';
import { MerchantEmptyState } from '@/features/merchant/components/shared/MerchantEmptyState';
import { Button } from '@/components/ui/button';
import { Card, CardContent, CardDescription, CardHeader, CardTitle } from '@/components/ui/card';
import { Skeleton } from '@/components/ui/skeleton';
import { ToastProvider, ToastViewport } from '@/components/ui/toast';
import { useAppPreferences } from '@/lib/app-preferences';

const MerchantCategoriesSection = lazy(() =>
  import('@/features/merchant/components/categories/MerchantCategoriesSection').then(module => ({
    default: module.MerchantCategoriesSection,
  }))
);
const MerchantBrandsSection = lazy(() =>
  import('@/features/merchant/components/brands/MerchantBrandsSection').then(module => ({
    default: module.MerchantBrandsSection,
  }))
);
const MerchantDeliveryZonesSection = lazy(() =>
  import('@/features/merchant/components/delivery-zones/MerchantDeliveryZonesSection').then(module => ({
    default: module.MerchantDeliveryZonesSection,
  }))
);
const MerchantInventoryMovementsSection = lazy(() =>
  import('@/features/merchant/components/inventory/MerchantInventoryMovementsSection').then(module => ({
    default: module.MerchantInventoryMovementsSection,
  }))
);
const MerchantCustomersSection = lazy(() =>
  import('@/features/merchant/components/MerchantCustomersSection').then(module => ({
    default: module.MerchantCustomersSection,
  }))
);
const MerchantOwnersSection = lazy(() =>
  import('@/features/merchant/components/MerchantOwnersSection').then(module => ({
    default: module.MerchantOwnersSection,
  }))
);
const MerchantTeamSection = lazy(() =>
  import('@/features/merchant/components/MerchantTeamSection').then(module => ({
    default: module.MerchantTeamSection,
  }))
);
const MerchantOrdersSection = lazy(() =>
  import('@/features/merchant/components/orders/MerchantOrdersSection').then(module => ({
    default: module.MerchantOrdersSection,
  }))
);
const MerchantOverviewSection = lazy(() =>
  import('@/features/merchant/components/overview/MerchantOverviewSection').then(module => ({
    default: module.MerchantOverviewSection,
  }))
);
const MerchantProductsSection = lazy(() =>
  import('@/features/merchant/components/products/MerchantProductsSection').then(module => ({
    default: module.MerchantProductsSection,
  }))
);
const MerchantSettingsSection = lazy(() =>
  import('@/features/merchant/components/settings/MerchantSettingsSection').then(module => ({
    default: module.MerchantSettingsSection,
  }))
);
const MerchantNotificationsSection = lazy(() =>
  import('@/features/merchant/components/notifications/MerchantNotificationsSection').then(module => ({
    default: module.MerchantNotificationsSection,
  }))
);
const MerchantReportsSection = lazy(() =>
  import('@/features/merchant/components/MerchantReportsSection').then(module => ({
    default: module.MerchantReportsSection,
  }))
);
const MerchantFinanceSection = lazy(() =>
  import('@/features/merchant/components/MerchantFinanceSection').then(module => ({
    default: module.MerchantFinanceSection,
  }))
);
const MerchantReturnsSection = lazy(() =>
  import('@/features/merchant/components/MerchantReturnsSection').then(module => ({
    default: module.MerchantReturnsSection,
  }))
);
const MerchantStockCountsSection = lazy(() =>
  import('@/features/merchant/components/inventory/MerchantStockCountsSection').then(module => ({
    default: module.MerchantStockCountsSection,
  }))
);

export type MerchantSectionId =
  | 'overview'
  | 'orders'
  | 'customers'
  | 'products'
  | 'inventory-movements'
  | 'categories'
  | 'brands'
  | 'zones'
  | 'settings'
  | 'team'
  | 'owners'
  | 'notifications'
  | 'reports'
  | 'finance'
  | 'returns'
  | 'stock-counts';

const VALID_SECTIONS = new Set<MerchantSectionId>([
  'overview',
  'orders',
  'customers',
  'products',
  'inventory-movements',
  'categories',
  'brands',
  'zones',
  'settings',
  'team',
  'owners',
  'notifications',
  'reports',
  'finance',
  'returns',
  'stock-counts',
]);

function resolveMerchantSection(raw: string): MerchantSectionId | null {
  const clean = raw.trim().toLowerCase() as MerchantSectionId;
  return VALID_SECTIONS.has(clean) ? clean : null;
}

export interface MerchantDashboardPageProps {
  slug: string;
  section: string;
  store?: PublicStoreIdentityDto | null;
  user: AuthenticatedUserDto | null;
  authStatus?: StoreAuthStatus;
  sessionLoading?: boolean;
  onRefreshStore?: () => void;
  onLogout?: () => void;
  onNavigate: (to: string) => void;
}

export function MerchantDashboardPage({
  slug,
  section,
  store,
  user,
  authStatus,
  sessionLoading = false,
  onRefreshStore,
  onLogout,
  onNavigate,
}: MerchantDashboardPageProps) {
  const { isAr, toggleLang } = useAppPreferences();
  const [commandOpen, setCommandOpen] = useState(false);
  const [failedHeaderLogoUrl, setFailedHeaderLogoUrl] = useState<string | null>(null);
  const [sidebarCounts, setSidebarCounts] = useState<{
    orders: number;
    inventory: number;
    finance: number;
  }>({ orders: 0, inventory: 0, finance: 0 });
  const handleSummaryCountsChange = useCallback(
    (counts: { pendingOrdersCount: number; outOfStockCount: number }) => {
      setSidebarCounts(prev =>
        prev.orders === counts.pendingOrdersCount && prev.inventory === counts.outOfStockCount
          ? prev
          : { ...prev, orders: counts.pendingOrdersCount, inventory: counts.outOfStockCount }
      );
    },
    []
  );
  const handleFinanceCountsChange = useCallback(
    (counts: { openSessionsCount: number; discrepancySessionsCount: number }) => {
      const next = (counts.openSessionsCount ?? 0) + (counts.discrepancySessionsCount ?? 0);
      setSidebarCounts(prev => (prev.finance === next ? prev : { ...prev, finance: next }));
    },
    []
  );

  if (authStatus === 'mfa-enrollment-required' || authStatus === 'mfa-verification-required') {
    return (
      <main className="mx-auto flex min-h-[calc(100vh-140px)] max-w-xl items-center justify-center p-6">
        <Card className="w-full overflow-hidden shadow-[var(--shadow-raised)]">
          <div
            aria-hidden="true"
            className="h-1.5 w-full bg-gradient-to-r from-primary via-accent to-primary/60"
          />
          <CardHeader className="space-y-3">
            <div className="inline-flex size-11 items-center justify-center rounded-[var(--radius-control)] border border-primary/20 bg-primary/10 text-primary">
              <ShieldAlert className="size-5" aria-hidden="true" />
            </div>
            <div className="space-y-1">
              <CardTitle className="text-xl">
                {authStatus === 'mfa-enrollment-required'
                  ? (isAr ? 'مطلوب تفعيل المصادقة الثنائية (MFA)' : 'MFA Enrollment Required')
                  : (isAr ? 'مطلوب إكمال التحقق الثنائي (TOTP)' : 'Two-Factor Verification Required')}
              </CardTitle>
              <CardDescription className="leading-relaxed">
                {authStatus === 'mfa-enrollment-required'
                  ? (isAr
                      ? 'لإدارة عمليات المتجر، يجب إكمال إعداد المصادقة الثنائية (TOTP) أولاً.'
                      : 'You must complete TOTP multi-factor authentication setup before accessing the merchant dashboard.')
                  : (isAr
                      ? 'يرجى إدخال رمز المصادقة الثنائية لإتمام تسجيل الدخول إلى لوحة التاجر.'
                      : 'Please complete TOTP two-factor verification before accessing the merchant dashboard.')}
              </CardDescription>
            </div>
          </CardHeader>
          <CardContent>
            <Button
              className="w-full sm:w-auto"
              onClick={() => onNavigate(`/s/${encodeURIComponent(slug)}/auth`)}
            >
              {isAr ? 'إكمال التحقق الآن' : 'Complete MFA Now'}
            </Button>
          </CardContent>
        </Card>
      </main>
    );
  }

  if (sessionLoading && !user) {
    return (
      <main
        role="status"
        aria-live="polite"
        className="mx-auto max-w-7xl space-y-4 p-4 sm:p-6"
      >
        <span className="sr-only">
          {isAr ? 'جارٍ التحقق من جلسة التاجر...' : 'Verifying merchant session...'}
        </span>
        <Skeleton className="h-16 w-full" />
        <div className="grid grid-cols-1 gap-4 sm:grid-cols-2 lg:grid-cols-4">
          <Skeleton className="h-28 w-full" />
          <Skeleton className="h-28 w-full" />
          <Skeleton className="h-28 w-full" />
          <Skeleton className="h-28 w-full" />
        </div>
      </main>
    );
  }

  if (!user) {
    return (
      <main className="mx-auto flex min-h-[calc(100vh-140px)] max-w-xl items-center justify-center p-6">
        <Card className="w-full overflow-hidden shadow-[var(--shadow-raised)]">
          <div
            aria-hidden="true"
            className="h-1.5 w-full bg-gradient-to-r from-primary via-accent to-primary/60"
          />
          <CardHeader className="space-y-3">
            <div className="inline-flex size-11 items-center justify-center rounded-[var(--radius-control)] border border-border bg-well/70 text-primary">
              <Home className="size-5" aria-hidden="true" />
            </div>
            <div className="space-y-1">
              <CardTitle className="text-xl">{isAr ? 'لوحة التاجر' : 'Merchant Dashboard'}</CardTitle>
              <CardDescription className="leading-relaxed">
                {isAr
                  ? 'يتطلب الوصول تسجيل الدخول بحساب مالك المتجر (MerchantOwner).'
                  : 'Access requires signing in with a MerchantOwner account.'}
              </CardDescription>
            </div>
          </CardHeader>
          <CardContent>
            <Button
              className="w-full sm:w-auto"
              onClick={() => onNavigate(`/s/${encodeURIComponent(slug)}/auth`)}
            >
              {isAr ? 'تسجيل الدخول' : 'Sign In'}
            </Button>
          </CardContent>
        </Card>
      </main>
    );
  }

  if (user.role !== AppRole.MerchantOwner) {
    return (
      <main className="mx-auto flex min-h-[calc(100vh-140px)] max-w-xl items-center justify-center p-6">
        <Card className="w-full overflow-hidden shadow-[var(--shadow-raised)]">
          <div
            aria-hidden="true"
            className="h-1.5 w-full bg-destructive"
          />
          <CardHeader className="space-y-3">
            <div className="inline-flex size-11 items-center justify-center rounded-[var(--radius-control)] border border-destructive/20 bg-destructive/10 text-destructive">
              <ShieldAlert className="size-5" aria-hidden="true" />
            </div>
            <div className="space-y-1">
              <CardTitle className="text-xl">
                {isAr ? 'صلاحية غير كافية (403)' : 'Forbidden Access (403)'}
              </CardTitle>
              <CardDescription className="leading-relaxed">
                {isAr
                  ? 'حسابك الحالي لا يملك صلاحية مالك المتجر (MerchantOwner) لإدارة عمليات هذا المتجر.'
                  : 'Your signed-in account does not have MerchantOwner permissions for this store.'}
              </CardDescription>
            </div>
          </CardHeader>
          <CardContent className="flex flex-wrap gap-2">
            <Button
              variant="outline"
              onClick={() => onNavigate(`/s/${encodeURIComponent(slug)}`)}
            >
              {isAr ? 'العودة إلى المتجر' : 'Back to Storefront'}
            </Button>
          </CardContent>
        </Card>
      </main>
    );
  }

  const activeSection = resolveMerchantSection(section);
  const base = `/s/${encodeURIComponent(slug)}/merchant`;

  const storeDisplayName = store?.storeName ?? slug;

  const navItems: MerchantNavItem[] = [
    {
      id: 'overview',
      sectionLabel: isAr ? 'مساحة العمل' : 'Workspace',
      label: isAr ? 'نظرة عامة' : 'Overview',
      href: `${base}/overview`,
      icon: Home,
    },
    {
      id: 'orders',
      sectionLabel: isAr ? 'المبيعات' : 'Sales',
      label: isAr ? 'الطلبات' : 'Orders',
      href: `${base}/orders`,
      icon: ShoppingCart,
      badge: sidebarCounts.orders > 0 ? sidebarCounts.orders : undefined,
    },
    {
      id: 'returns',
      label: isAr ? 'المرتجعات' : 'Returns & Refunds',
      href: `${base}/returns`,
      icon: RotateCcw,
    },
    {
      id: 'products',
      sectionLabel: isAr ? 'الكتالوج' : 'Catalog',
      label: isAr ? 'المنتجات' : 'Products',
      href: `${base}/products`,
      icon: Package,
    },
    {
      id: 'categories',
      label: isAr ? 'التصنيفات' : 'Categories',
      href: `${base}/categories`,
      icon: FolderTree,
    },
    {
      id: 'brands',
      label: isAr ? 'العلامات التجارية' : 'Brands',
      href: `${base}/brands`,
      icon: BadgeCheck,
    },
    {
      id: 'inventory-movements',
      sectionLabel: isAr ? 'المخزون' : 'Inventory',
      label: isAr ? 'حركات المخزون' : 'Inventory Movements',
      href: `${base}/inventory-movements`,
      icon: History,
      badge: sidebarCounts.inventory > 0 ? sidebarCounts.inventory : undefined,
    },
    {
      id: 'stock-counts',
      label: isAr ? 'جرد المخزون' : 'Stock Counts',
      href: `${base}/stock-counts`,
      icon: ClipboardList,
    },
    {
      id: 'customers',
      sectionLabel: isAr ? 'العملاء والتوصيل' : 'Customers & Delivery',
      label: isAr ? 'العملاء' : 'Customers',
      href: `${base}/customers`,
      icon: Users,
    },
    {
      id: 'zones',
      label: isAr ? 'مناطق التوصيل' : 'Delivery Zones',
      href: `${base}/zones`,
      icon: MapPin,
    },
    {
      id: 'reports',
      sectionLabel: isAr ? 'المالية والتقارير' : 'Analytics & Finance',
      label: isAr ? 'التقارير' : 'Reports',
      href: `${base}/reports`,
      icon: BarChart3,
    },
    {
      id: 'finance',
      label: isAr ? 'المالية والمطابقة' : 'Finance & COD',
      href: `${base}/finance`,
      icon: Banknote,
      badge: sidebarCounts.finance > 0 ? sidebarCounts.finance : undefined,
    },
    {
      id: 'settings',
      sectionLabel: isAr ? 'إدارة المتجر' : 'Store Management',
      label: isAr ? 'إعدادات المتجر' : 'Store Settings',
      href: `${base}/settings`,
      icon: Settings,
    },
    {
      id: 'team',
      label: isAr ? 'فريق المتجر' : 'Store Team',
      href: `${base}/team`,
      icon: UserCog,
    },
    {
      id: 'owners',
      label: isAr ? 'مالكو المتجر' : 'Store Owners',
      href: `${base}/owners`,
      icon: Users,
    },
    {
      id: 'notifications',
      label: isAr ? 'الإشعارات' : 'Notifications',
      href: `${base}/notifications`,
      icon: Bell,
    },
  ];

  const trimmedHeaderLogoUrl = store?.logoUrl?.trim() ?? '';
  const showHeaderLogo =
    trimmedHeaderLogoUrl.length > 0 &&
    (trimmedHeaderLogoUrl.startsWith('https://') || trimmedHeaderLogoUrl.startsWith('/')) &&
    failedHeaderLogoUrl !== trimmedHeaderLogoUrl;

  const commandItems: CommandPaletteItem[] = navItems.map(item => {
    const Icon = item.icon;
    return {
      id: `nav-${item.id}`,
      group: isAr ? 'أقسام لوحة التاجر' : 'Merchant Sections',
      label: item.label,
      keywords: [item.id, item.sectionLabel ?? ''],
      icon: <Icon className="size-4" />,
      onSelect: () => {
        if (item.href) onNavigate(item.href);
      },
    };
  });

  return (
    <Direction.Provider dir={isAr ? 'rtl' : 'ltr'}>
      <div
        data-density="editorial"
        className="rf-merchant-shell relative flex w-full flex-col"
      >
        <header
          data-testid="merchant-top-header"
          className="rf-merchant-header sticky top-0 z-30 flex h-14 w-full items-center justify-between gap-2 border-b border-[var(--sidebar-border)] bg-[var(--merchant-sidebar)] px-3 sm:gap-4 sm:px-5 lg:px-6"
        >
          {/* Start: Store Logo + Store Name */}
          <a
            href={`${base}/overview`}
            aria-label={storeDisplayName}
            onClick={e => {
              e.preventDefault();
              onNavigate(`${base}/overview`);
            }}
            className="rf-merchant-header__brand flex min-w-0 shrink-0 items-center gap-2.5 rounded-[var(--radius-control)] px-1.5 py-1 text-[var(--sidebar-fg)] transition-colors hover:bg-[var(--sidebar-hover)] focus-visible:outline-2 focus-visible:outline-offset-2 focus-visible:outline-[var(--sidebar-active-accent)]"
          >
            {showHeaderLogo ? (
              <span className="inline-flex h-9 shrink-0 items-center justify-center rounded-lg border border-white/15 bg-white px-1.5 py-1 shadow-xs">
                <img
                  src={trimmedHeaderLogoUrl}
                  alt=""
                  className="h-full w-auto max-w-[5rem] object-contain sm:max-w-[7.5rem]"
                  onError={() => setFailedHeaderLogoUrl(trimmedHeaderLogoUrl)}
                />
              </span>
            ) : (
              <span className="inline-flex size-9 shrink-0 items-center justify-center rounded-lg border border-[var(--sidebar-border)] bg-[var(--sidebar-active-bg)] text-[var(--sidebar-active-accent)]">
                <Store className="size-4.5" aria-hidden="true" />
              </span>
            )}
            <span className="hidden max-w-[10rem] truncate text-sm font-semibold sm:inline sm:max-w-[14rem]" dir="auto">
              <bdi dir="auto">{storeDisplayName}</bdi>
            </span>
          </a>

          {/* Center: Search Trigger */}
          <button
            type="button"
            onClick={() => setCommandOpen(true)}
            aria-label={isAr ? 'بحث سريع... Ctrl+K' : 'Search... Ctrl+K'}
            className="rf-merchant-header__search flex h-10 w-10 shrink-0 items-center justify-center gap-2 rounded-full border border-[var(--sidebar-border)] bg-[rgba(247,243,236,0.08)] px-0 text-xs text-[var(--sidebar-muted)] transition-colors hover:bg-[rgba(247,243,236,0.13)] hover:text-[var(--sidebar-fg)] focus-visible:outline-2 focus-visible:outline-offset-2 focus-visible:outline-[var(--sidebar-active-accent)] sm:h-9 sm:w-auto sm:min-w-0 sm:flex-1 sm:max-w-md sm:justify-between sm:rounded-[var(--radius-control)] sm:px-3"
          >
            <span className="flex min-w-0 items-center gap-2">
              <Search className="size-3.5 shrink-0" aria-hidden="true" />
              <span className="hidden truncate sm:inline">{isAr ? 'بحث سريع...' : 'Search...'}</span>
            </span>
            <kbd
              dir="ltr"
              aria-hidden="true"
              className="hidden shrink-0 rounded border border-[var(--sidebar-border)] bg-[rgba(247,243,236,0.06)] px-1.5 py-0.5 text-[10px] text-[var(--sidebar-muted)] md:inline"
            >
              Ctrl+K
            </kbd>
          </button>

          {/* End: Storefront Preview + Language Toggle + Notifications */}
          <div className="flex shrink-0 items-center gap-1.5 sm:gap-2">
            <button
              type="button"
              onClick={() => onNavigate(`/s/${encodeURIComponent(slug)}`)}
              aria-label={isAr ? 'معاينة المتجر' : 'Preview Store'}
              className="rf-merchant-header__action inline-flex h-10 w-10 shrink-0 items-center justify-center gap-1.5 rounded-full border border-[var(--sidebar-border)] bg-[rgba(247,243,236,0.08)] p-0 text-xs font-medium text-[var(--sidebar-fg)] transition-all hover:bg-[rgba(247,243,236,0.15)] active:scale-[0.96] focus-visible:outline-2 focus-visible:outline-offset-2 focus-visible:outline-[var(--sidebar-active-accent)] sm:h-8 sm:w-auto sm:px-3"
            >
              <ArrowUpRight className="size-3.5 shrink-0 text-[var(--sidebar-active-accent)] rtl:-scale-x-100" aria-hidden="true" />
              <span className="hidden lg:inline">{isAr ? 'معاينة المتجر' : 'Preview Store'}</span>
            </button>

            <button
              id="btnLang"
              type="button"
              onClick={toggleLang}
              aria-label={isAr ? 'AR — Switch language to English' : 'EN — Switch language to Arabic'}
              aria-pressed={isAr}
              className="rf-language-toggle--merchant inline-flex h-10 min-w-10 shrink-0 items-center justify-center gap-1.5 rounded-full border border-[var(--sidebar-border)] bg-[rgba(247,243,236,0.08)] px-2.5 text-xs font-semibold text-[var(--sidebar-fg)] transition-all hover:bg-[rgba(247,243,236,0.15)] active:scale-[0.96] focus-visible:outline-2 focus-visible:outline-offset-2 focus-visible:outline-[var(--sidebar-active-accent)] sm:h-8 sm:min-w-0 sm:px-3"
            >
              <Globe className="size-3.5 shrink-0 text-[var(--sidebar-active-accent)]" aria-hidden="true" />
              <span>{isAr ? 'AR' : 'EN'}</span>
            </button>

            <MerchantNotificationBell slug={slug} onNavigate={onNavigate} />
          </div>
        </header>

        <div className="flex min-w-0 flex-1 flex-col md:flex-row md:items-stretch">
      <MerchantSidebar
        brandName={storeDisplayName}
        logoUrl={store?.logoUrl}
        items={navItems}
        activePath={activeSection ? `${base}/${activeSection}` : ''}
        onNavigate={onNavigate}
        hideBrand
        labels={{
          navAriaLabel: isAr ? 'تنقل لوحة التاجر' : 'Merchant Navigation',
          expandSidebar: isAr ? 'توسيع القائمة الجانبية' : 'Expand sidebar',
          collapseSidebar: isAr ? 'طي القائمة الجانبية' : 'Collapse sidebar',
          openMobileMenu: isAr ? 'فتح قائمة التاجر' : 'Open merchant menu',
          closeMobileMenu: isAr ? 'إغلاق قائمة التاجر' : 'Close merchant menu',
        }}
        footerCard={
          <div className="rf-sidebar-promo space-y-2 text-start">
            {onLogout && (
              <button
                type="button"
                className="rf-merchant-topbar__logout w-full"
                onClick={onLogout}
                aria-label={isAr ? 'خروج' : 'Sign out'}
                title={isAr ? 'خروج' : 'Sign out'}
              >
                <LogOut className="size-3.5 shrink-0" aria-hidden="true" />
                <span>{isAr ? 'خروج' : 'Sign out'}</span>
              </button>
            )}
            {user?.email && (
              <p className="truncate text-[11px] text-[var(--sidebar-muted)]" title={user.email}>
                <bdi dir="ltr">{user.email}</bdi>
              </p>
            )}
          </div>
        }
      />

      <main className="rf-merchant-main relative z-10 min-w-0 flex-1">
        <div className="mx-auto w-full max-w-[100rem] space-y-5 p-4 sm:p-6 lg:p-8">
        <Suspense
          fallback={
            <div role="status" aria-live="polite" className="space-y-4">
              <Skeleton className="h-24 w-full" />
              <Skeleton className="h-64 w-full" />
            </div>
          }
        >
        {activeSection === null && (
          <MerchantEmptyState
            icon={ShieldAlert}
            title={isAr ? 'الصفحة المطلوبة غير موجودة في لوحة التاجر' : 'Merchant section not found'}
            description={
              isAr
                ? 'تحقق من الرابط أو ارجع إلى نظرة عامة على المتجر.'
                : 'Check the URL or return to your store overview.'
            }
            primaryAction={{
              label: isAr ? 'العودة إلى نظرة عامة' : 'Back to Overview',
              onClick: () => onNavigate(`${base}/overview`),
            }}
          />
        )}
        {activeSection === 'overview' && (
          <MerchantOverviewSection
            key={`overview:${slug}`}
            slug={slug}
            store={store}
            onNavigate={onNavigate}
            onSummaryCountsChange={handleSummaryCountsChange}
          />
        )}

        {activeSection === 'orders' && (
          <MerchantOrdersSection
            key={`orders:${slug}`}
            slug={slug}
            onNavigate={onNavigate}
          />
        )}

        {activeSection === 'customers' && (
          <MerchantCustomersSection
            key={`customers:${slug}`}
            slug={slug}
            onNavigate={onNavigate}
          />
        )}

        {activeSection === 'team' && (
          <MerchantTeamSection
            key={`team:${slug}`}
            slug={slug}
          />
        )}

        {activeSection === 'owners' && (
          <MerchantOwnersSection
            key={`owners:${slug}`}
            slug={slug}
            currentUserId={user?.userId}
          />
        )}

        {activeSection === 'products' && (
          <MerchantProductsSection
            key={`products:${slug}`}
            slug={slug}
            store={store}
            onNavigate={onNavigate}
          />
        )}

        {activeSection === 'inventory-movements' && (
          <MerchantInventoryMovementsSection
            key={`inventory-movements:${slug}`}
            slug={slug}
            onNavigate={onNavigate}
          />
        )}

        {activeSection === 'categories' && (
          <MerchantCategoriesSection
            key={`categories:${slug}`}
            slug={slug}
            onNavigate={onNavigate}
          />
        )}

        {activeSection === 'brands' && (
          <MerchantBrandsSection key={`brands:${slug}`} slug={slug} onNavigate={onNavigate} />
        )}

        {activeSection === 'zones' && (
          <MerchantDeliveryZonesSection
            key={`zones:${slug}`}
            slug={slug}
            store={store}
            onNavigate={onNavigate}
          />
        )}

        {activeSection === 'settings' && (
          <MerchantSettingsSection
            key={`settings:${slug}`}
            slug={slug}
            store={store}
            onRefreshStore={onRefreshStore}
            onNavigate={onNavigate}
          />
        )}

        {activeSection === 'notifications' && (
          <MerchantNotificationsSection
            key={`notifications:${slug}`}
            slug={slug}
            onNavigate={onNavigate}
          />
        )}

        {activeSection === 'reports' && (
          <MerchantReportsSection
            key={`reports:${slug}`}
            slug={slug}
            onNavigate={onNavigate}
          />
        )}

        {activeSection === 'finance' && (
          <MerchantFinanceSection
            key={`finance:${slug}`}
            slug={slug}
            onOverviewCountsChange={handleFinanceCountsChange}
          />
        )}

        {activeSection === 'returns' && (
          <MerchantReturnsSection
            key={`returns:${slug}`}
            slug={slug}
            onNavigate={onNavigate}
          />
        )}

        {activeSection === 'stock-counts' && (
          <MerchantStockCountsSection key={`stock-counts:${slug}`} slug={slug} />
        )}
        </Suspense>
        </div>
      </main>
        </div>
    </div>
    <CommandPalette
      open={commandOpen}
      onOpenChange={setCommandOpen}
      items={commandItems}
      isAr={isAr}
      portalClassName="rf-merchant-portal"
      title={isAr ? 'الانتقال السريع في لوحة التاجر' : 'Merchant Command Palette'}
      placeholder={isAr ? 'ابحث عن قسم (الطلبات، المنتجات، الجرد...)' : 'Jump to section (Orders, Products, Stock Counts...)'}
    />
    <ToastProvider swipeDirection={isAr ? 'left' : 'right'}>
      <ToastViewport />
    </ToastProvider>
    </Direction.Provider>
  );
}
