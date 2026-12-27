import { lazy, Suspense, useCallback, useState } from 'react';
import { useReducedMotion } from 'motion/react';
import {
  ArrowUpRight,
  BadgeCheck,
  Banknote,
  BarChart3,
  Bell,
  ChevronRight,
  ClipboardList,
  FolderTree,
  History,
  Home,
  MapPin,
  Package,
  RotateCcw,
  Search,
  Settings,
  ShoppingCart,
  ShieldAlert,
  Sparkles,
  Users,
} from 'lucide-react';
import { Direction } from 'radix-ui';
import { CommandPalette, type CommandPaletteItem } from '@/components/shared/CommandPalette';
import { OptionalVisualEffectBoundary } from '@/components/shared/OptionalVisualEffectBoundary';
import type { StoreAuthStatus } from '@/state/store-session';
import {
  AppRole,
  type AuthenticatedUserDto,
  type PublicStoreIdentityDto,
} from '@/api/contracts';
import { MerchantNotificationBell } from '@/features/merchant/components/notifications/MerchantNotificationBell';
import { MerchantSidebar, type MerchantNavItem } from '@/features/merchant/components/navigation/MerchantSidebar';
import { MerchantEmptyState } from '@/features/merchant/components/shared/MerchantEmptyState';
import { MERCHANT_THEME_COLORS } from '@/features/merchant/components/shared/merchant-theme-colors';
import { Button } from '@/components/ui/button';
import { Card, CardContent, CardDescription, CardHeader, CardTitle } from '@/components/ui/card';
import { Skeleton } from '@/components/ui/skeleton';
import { ToastProvider, ToastViewport } from '@/components/ui/toast';
import { useAppPreferences } from '@/lib/app-preferences';
import { useDeferredVisualEffects } from '@/lib/use-deferred-visual-effects';

const Dither = lazy(() => import('@/components/effects/Dither'));
const Silk = lazy(() => import('@/components/effects/Silk'));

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
  onNavigate,
}: MerchantDashboardPageProps) {
  const { isAr } = useAppPreferences();
  const prefersReducedMotion = useReducedMotion();
  const [commandOpen, setCommandOpen] = useState(false);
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
  const visualEffectsReady = useDeferredVisualEffects(
    Boolean(user) && !sessionLoading &&
      authStatus !== 'mfa-enrollment-required' &&
      authStatus !== 'mfa-verification-required'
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
      id: 'customers',
      sectionLabel: isAr ? 'العملاء' : 'Customers',
      label: isAr ? 'العملاء' : 'Customers',
      href: `${base}/customers`,
      icon: Users,
    },
    {
      id: 'zones',
      sectionLabel: isAr ? 'التوصيل' : 'Delivery',
      label: isAr ? 'مناطق التوصيل' : 'Delivery Zones',
      href: `${base}/zones`,
      icon: MapPin,
    },
    {
      id: 'settings',
      sectionLabel: isAr ? 'إدارة المتجر' : 'Store Management',
      label: isAr ? 'إعدادات المتجر' : 'Store Settings',
      href: `${base}/settings`,
      icon: Settings,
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
    {
      id: 'reports',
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
      id: 'returns',
      label: isAr ? 'المرتجعات' : 'Returns & Refunds',
      href: `${base}/returns`,
      icon: RotateCcw,
    },
    {
      id: 'stock-counts',
      label: isAr ? 'جرد المخزون' : 'Stock Counts',
      href: `${base}/stock-counts`,
      icon: ClipboardList,
    },
  ];

  const activeNavItem = activeSection
    ? navItems.find(item => item.id === activeSection) ?? null
    : null;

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
        className="rf-merchant-shell relative mx-auto flex flex-col gap-5 md:flex-row md:items-start lg:gap-7"
      >
      <div
        aria-hidden="true"
        className="pointer-events-none fixed inset-0 z-0 opacity-30"
      >
        {visualEffectsReady ? (
          <OptionalVisualEffectBoundary>
            <Suspense fallback={null}>
        <Dither
          waveColor={MERCHANT_THEME_COLORS.primary}
          backgroundColor="transparent"
          ditherMode="bayer"
          colorNum={5}
          pixelSize={2}
          waveSpeed={0.05}
          waveFrequency={3}
          waveAmplitude={0.3}
          mouseEffect="erase"
          mouseRadius={0.3}
          palette={[]}
          scale={1}
          contrast={1.15}
          brightness={0.05}
          mouseStrength={1}
          trail={0.5}
          enableMouseInteraction={!prefersReducedMotion}
          clickRipple={!prefersReducedMotion}
          intro={false}
          disableAnimation={Boolean(prefersReducedMotion)}
        />
            </Suspense>
          </OptionalVisualEffectBoundary>
        ) : null}
      </div>
      <MerchantSidebar
        brandName={storeDisplayName}
        items={navItems}
        activePath={activeSection ? `${base}/${activeSection}` : ''}
        onNavigate={onNavigate}
        labels={{
          navAriaLabel: isAr ? 'تنقل لوحة التاجر' : 'Merchant Navigation',
          expandSidebar: isAr ? 'توسيع القائمة الجانبية' : 'Expand sidebar',
          collapseSidebar: isAr ? 'طي القائمة الجانبية' : 'Collapse sidebar',
          openMobileMenu: isAr ? 'فتح قائمة التاجر' : 'Open merchant menu',
          closeMobileMenu: isAr ? 'إغلاق قائمة التاجر' : 'Close merchant menu',
        }}
        footerCard={
          <div className="rf-sidebar-promo space-y-2.5 text-start">
            <div className="flex items-center gap-2 text-[var(--merchant-warning)]">
              <Sparkles className="size-4 shrink-0" aria-hidden="true" />
              <span className="text-xs font-bold tracking-wide">
                {isAr ? 'واجهة المتجر المباشرة' : 'Live Storefront'}
              </span>
            </div>
            <p className="text-xs leading-relaxed text-muted-foreground">
              {isAr
                ? 'عاين متجرك كما يراه العملاء وتأكد من جاهزية الطلبات والتوصيل.'
                : 'Preview your live storefront and verify catalog & delivery readiness.'}
            </p>
            <Button
              size="sm"
              variant="outline"
              className="w-full justify-between"
              onClick={() => onNavigate(`/s/${encodeURIComponent(slug)}`)}
            >
              <span>{isAr ? 'فتح المتجر' : 'Open Storefront'}</span>
              <ArrowUpRight className="size-3.5 rtl:-scale-x-100" aria-hidden="true" />
            </Button>
          </div>
        }
      />

      <main className="rf-merchant-main relative z-10 min-w-0 flex-1 space-y-5">
        <div className="relative z-20 flex flex-nowrap items-center justify-between gap-2 rounded-[var(--radius-card)] border border-border bg-card/90 px-3 py-2.5 sm:gap-3 sm:px-4">
        <div aria-hidden="true" className="pointer-events-none absolute inset-0 z-0 overflow-hidden rounded-[var(--radius-card)]">
          {visualEffectsReady ? (
            <OptionalVisualEffectBoundary>
              <Suspense fallback={null}>
          <Silk
            color={MERCHANT_THEME_COLORS.primarySoft}
            sheenColor={MERCHANT_THEME_COLORS.primary}
            speed={prefersReducedMotion ? 0 : 2.4}
            scale={1.2}
            rotation={0.12}
            sheen={0.32}
            depth={0.5}
            glow={0.18}
            noiseIntensity={0.9}
            mouseInteraction={!prefersReducedMotion}
            clickRipple={!prefersReducedMotion}
            intro={false}
            ripple={1}
            wave={1}
            variation={1}
            interactionStrength={0.8}
            fade={0}
            lightMode={false}
          />
              </Suspense>
            </OptionalVisualEffectBoundary>
          ) : null}
          <div className="absolute inset-0 bg-gradient-to-r from-[var(--merchant-background)]/70 via-[var(--merchant-background)]/55 to-[var(--merchant-background)]/75" />
        </div>
        <nav
          aria-label={isAr ? 'مسار التنقل' : 'Breadcrumb'}
          className="relative z-10 flex min-w-0 flex-1 flex-wrap items-center gap-1 text-xs text-muted-foreground sm:gap-1.5"
        >
          <a
            href={`/s/${encodeURIComponent(slug)}`}
            onClick={e => {
              e.preventDefault();
              onNavigate(`/s/${encodeURIComponent(slug)}`);
            }}
            className="min-w-0 break-words hover:text-foreground transition-colors"
          >
            <bdi dir="auto">{storeDisplayName}</bdi>
          </a>
          <ChevronRight className="size-3.5 shrink-0 rtl:rotate-180" aria-hidden="true" />
          <a
            href={`${base}/overview`}
            onClick={e => {
              e.preventDefault();
              onNavigate(`${base}/overview`);
            }}
            className="hover:text-foreground transition-colors"
          >
            {isAr ? 'لوحة التاجر' : 'Merchant'}
          </a>
          <ChevronRight className="size-3.5 shrink-0 rtl:rotate-180" aria-hidden="true" />
          <span className="rounded-md bg-[var(--merchant-surface-elevated)] px-2 py-0.5 font-semibold text-foreground" aria-current="location">
            {activeNavItem ? activeNavItem.label : (isAr ? 'قسم غير موجود' : 'Section Not Found')}
          </span>
        </nav>
        <div className="relative z-10 flex shrink-0 items-center gap-1.5 sm:gap-2.5">
          <Button
            type="button"
            variant="outline"
            size="sm"
            onClick={() => setCommandOpen(true)}
            aria-label={isAr ? 'بحث... Ctrl+K' : 'Jump... Ctrl+K'}
            className="h-7 gap-1.5 border-border bg-[var(--merchant-surface-elevated)] px-2 text-[11px] text-muted-foreground hover:text-foreground"
          >
            <Search className="size-3.5" aria-hidden="true" />
            <span className="hidden sm:inline">{isAr ? 'بحث...' : 'Jump...'}</span>
            <kbd dir="ltr" aria-hidden="true" className="hidden font-mono text-[10px] opacity-75 md:inline">Ctrl+K</kbd>
          </Button>
          {store?.currencyCode && (
            <span className="inline-flex shrink-0 rounded-md border border-border bg-[var(--merchant-surface-elevated)] px-2 py-0.5 text-[11px] font-semibold text-muted-foreground">
              {store.currencyCode}
            </span>
          )}
          <MerchantNotificationBell slug={slug} onNavigate={onNavigate} />
        </div>
        </div>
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
      </main>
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
