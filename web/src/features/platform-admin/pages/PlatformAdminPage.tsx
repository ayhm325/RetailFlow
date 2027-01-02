import { useState } from 'react';
import '@fontsource/readex-pro/arabic-400.css';
import '@fontsource/readex-pro/arabic-500.css';
import '@fontsource/readex-pro/arabic-600.css';
import '@fontsource/readex-pro/arabic-700.css';
import '@fontsource/readex-pro/latin-400.css';
import '@fontsource/readex-pro/latin-500.css';
import '@fontsource/readex-pro/latin-600.css';
import '@fontsource/readex-pro/latin-700.css';
import {
  Activity,
  Building2,
  CheckCircle2,
  Clock3,
  Languages,
  LayoutDashboard,
  LogOut,
  RefreshCw,
  ScrollText,
  ShieldCheck,
  Store,
} from 'lucide-react';
import { AppRole } from '@/api/contracts';
import { platformApi } from '@/api/endpoints';
import {
  ConsolePageHeader,
  ConsoleShell,
  type ConsoleAccountMenuItem,
  type ConsoleNavGroup,
} from '@/components/console';
import { ApiErrorBanner } from '@/components/shared/ApiErrorBanner';
import type { CommandPaletteItem } from '@/components/shared/CommandPalette';
import { Alert, AlertDescription } from '@/components/ui/alert';
import { Button } from '@/components/ui/button';
import { ToastProvider, ToastViewport } from '@/components/ui/toast';
import { useAppPreferences } from '@/lib/app-preferences';
import { usePlatformConsoleTheme } from '@/lib/use-platform-console-theme';
import { PlatformAdminAccessCard } from '../components/PlatformAdminAccessCard';
import { PlatformAdminAuditLogCard } from '../components/PlatformAdminAuditLogCard';
import { PlatformAdminCompaniesCard } from '../components/PlatformAdminCompaniesCard';
import { PlatformAdminConfirmDialogs } from '../components/PlatformAdminConfirmDialogs';
import { PlatformAdminDashboardSection } from '../components/PlatformAdminDashboardSection';
import { PlatformAdminMfaEnrollment } from '../components/PlatformAdminMfaEnrollment';
import { PlatformAdminOperationsCard } from '../components/PlatformAdminOperationsCard';
import type { PlatformOverviewMetricAction } from '../components/PlatformAdminOverviewMetrics';
import { PlatformAdminSecurityCard } from '../components/PlatformAdminSecurityCard';
import { PlatformAdminStoresSection } from '../components/PlatformAdminStoresSection';
import { usePlatformAdminConsole } from '../hooks/usePlatformAdminConsole';

export type PlatformSectionId = 'all' | 'companies' | 'stores' | 'provision' | 'audit' | 'operations' | 'access';

const PLATFORM_SECTIONS = new Set<PlatformSectionId>([
  'all',
  'companies',
  'stores',
  'provision',
  'audit',
  'operations',
  'access',
]);

function resolvePlatformSection(raw?: string): PlatformSectionId {
  const clean = (raw ?? 'all').trim().toLowerCase();
  if (clean === 'overview') return 'all';
  if (clean === 'provision') return 'companies';
  return PLATFORM_SECTIONS.has(clean as PlatformSectionId) ? (clean as PlatformSectionId) : 'all';
}

export interface PlatformAdminPageProps {
  section?: string;
  onNavigate?: (to: string) => void;
  onAuthStateChange?: (signedIn: boolean) => void;
}

export function PlatformAdminPage({
  section,
  onNavigate,
  onAuthStateChange,
}: PlatformAdminPageProps = {}) {
  usePlatformConsoleTheme();
  const { isAr, locale, toggleLang } = useAppPreferences();
  const [localSection, setLocalSection] = useState<PlatformSectionId>(() => resolvePlatformSection(section));
  const activeSection: PlatformSectionId = section ? resolvePlatformSection(section) : localSection;

  const selectSection = (next: PlatformSectionId) => {
    setLocalSection(next);
    if (onNavigate) {
      onNavigate(next === 'all' ? '/platform' : `/platform/${next}`);
    }
  };

  const state = usePlatformAdminConsole(isAr, onNavigate, onAuthStateChange);

  if (state.authChecking && !state.admin) {
    return (
      <div
        role="status"
        aria-live="polite"
        className="flex min-h-[60vh] w-full flex-col items-center justify-center gap-3 px-4 py-16 text-sm text-muted-foreground"
      >
        <div
          className="size-8 animate-spin rounded-full border-2 border-primary/25 border-t-primary"
          aria-hidden="true"
        />
        <span>{isAr ? 'جارٍ التحقق من الجلسة...' : 'Verifying session...'}</span>
      </div>
    );
  }

  if (!state.admin) {
    return (
      <div
        role="status"
        aria-live="polite"
        className="flex min-h-[60vh] w-full flex-col items-center justify-center gap-3 px-4 py-16 text-sm text-muted-foreground"
      >
        <span>{isAr ? 'جارٍ تحويلك إلى صفحة تسجيل الدخول...' : 'Redirecting to sign in...'}</span>
        <Button type="button" variant="outline" onClick={() => onNavigate?.('/')}>
          {isAr ? 'الانتقال إلى تسجيل الدخول' : 'Go to Sign In'}
        </Button>
      </div>
    );
  }

  if (state.admin.mfaRequiredForPlatformAccess) {
    return <PlatformAdminMfaEnrollment isAr={isAr} onAdminUpdated={state.setAdmin} />;
  }

  const totalPages = state.storesPage
    ? Math.max(1, Math.ceil(state.storesPage.totalCount / state.storesPage.pageSize))
    : 1;

  const displayedStoresPage =
    state.storesPage && state.noOwnerFilterOnly
      ? {
          ...state.storesPage,
          items: state.storesPage.items.filter((s) => s.activeMerchantCount === 0),
        }
      : state.storesPage;

  const pendingStores = (state.storesPage?.items ?? []).filter((s) => s.status === 1);

  const handleJumpToStores = (action: PlatformOverviewMetricAction) => {
    state.setPage(1);
    if (action === 'all') {
      state.setSearchTerm('');
      state.setStatusFilter('all');
      state.setTypeFilter('all');
      state.setNoOwnerFilterOnly(false);
    } else if (action === 'active') {
      state.setStatusFilter('2');
      state.setNoOwnerFilterOnly(false);
    } else if (action === 'pending') {
      state.setStatusFilter('1');
      state.setNoOwnerFilterOnly(false);
    } else if (action === 'suspended') {
      state.setStatusFilter('3');
      state.setNoOwnerFilterOnly(false);
    } else if (action === 'rejected') {
      state.setStatusFilter('4');
      state.setNoOwnerFilterOnly(false);
    } else if (action === 'noOwner') {
      state.setStatusFilter('all');
      state.setNoOwnerFilterOnly(true);
    }
    selectSection('stores');
  };

  const handleLogout = () => {
    void platformApi.logout().then(() => {
      state.setAdmin(null);
      onNavigate?.('/');
    });
  };

  const navGroups: ConsoleNavGroup[] = [
    {
      id: 'overview',
      label: isAr ? 'عام' : 'Overview',
      items: [
        {
          id: 'all',
          label: isAr ? 'لوحة القيادة' : 'Dashboard',
          icon: LayoutDashboard,
        },
      ],
    },
    {
      id: 'management',
      label: isAr ? 'الإدارة' : 'Management',
      items: [
        {
          id: 'companies',
          label: isAr ? 'الشركات' : 'Companies',
          icon: Building2,
        },
        {
          id: 'stores',
          label: isAr ? 'المتاجر' : 'Stores',
          icon: Store,
          badge: state.overview?.pendingApprovalStores || undefined,
          badgeTone: (state.overview?.pendingApprovalStores ?? 0) > 0 ? 'warning' : 'neutral',
        },
      ],
    },
    {
      id: 'monitoring',
      label: isAr ? 'المراقبة' : 'Monitoring',
      items: [
        {
          id: 'audit',
          label: isAr ? 'سجل التدقيق' : 'Audit Log',
          icon: ScrollText,
        },
        {
          id: 'operations',
          label: isAr ? 'العمليات' : 'Operations',
          icon: Activity,
        },
      ],
    },
    {
      id: 'account',
      label: isAr ? 'الحساب' : 'Account',
      items: [
        {
          id: 'access',
          label: isAr ? 'الأمان والوصول' : 'Security & Access',
          icon: ShieldCheck,
        },
      ],
    },
  ];

  const sectionTitles: Record<PlatformSectionId, string> = {
    all: isAr ? 'لوحة قيادة المنصة' : 'Platform Dashboard',
    companies: isAr ? 'الشركات' : 'Companies',
    provision: isAr ? 'الشركات' : 'Companies',
    stores: isAr ? 'المتاجر' : 'Stores',
    audit: isAr ? 'سجل التدقيق' : 'Audit Log',
    operations: isAr ? 'العمليات والصحة' : 'Operations & Health',
    access: isAr ? 'الأمان والوصول' : 'Security & Access',
  };

  const accountMenuItems: ConsoleAccountMenuItem[] = [
    {
      id: 'access',
      label: isAr ? 'الأمان والوصول' : 'Security & Access',
      icon: ShieldCheck,
      onSelect: () => selectSection('access'),
    },
    {
      id: 'logout',
      label: isAr ? 'تسجيل الخروج' : 'Sign Out',
      icon: LogOut,
      destructive: true,
      onSelect: handleLogout,
    },
  ];

  const commandItems: CommandPaletteItem[] = [
    ...navGroups.flatMap((g) =>
      g.items.map((item) => ({
        id: `nav:${item.id}`,
        group: isAr ? 'الأقسام' : 'Sections',
        label: item.label,
        icon: <item.icon className="size-4" aria-hidden="true" />,
        onSelect: () => selectSection(item.id as PlatformSectionId),
      }))
    ),
    {
      id: 'action:pending',
      group: isAr ? 'إجراءات' : 'Actions',
      label: isAr ? 'مراجعة المتاجر بانتظار الموافقة' : 'Review pending stores',
      keywords: ['approve', 'pending', 'اعتماد'],
      icon: <Clock3 className="size-4" aria-hidden="true" />,
      onSelect: () => handleJumpToStores('pending'),
    },
    {
      id: 'action:create-company',
      group: isAr ? 'إجراءات' : 'Actions',
      label: isAr ? 'إنشاء شركة جديدة' : 'Create a company',
      keywords: ['company', 'merchant', 'شركة'],
      icon: <Building2 className="size-4" aria-hidden="true" />,
      onSelect: () => selectSection('companies'),
    },
    {
      id: 'action:refresh',
      group: isAr ? 'إجراءات' : 'Actions',
      label: isAr ? 'تحديث البيانات' : 'Refresh data',
      icon: <RefreshCw className="size-4" aria-hidden="true" />,
      onSelect: () => void state.refreshAll(),
    },
    {
      id: 'action:logout',
      group: isAr ? 'إجراءات' : 'Actions',
      label: isAr ? 'تسجيل الخروج' : 'Sign out',
      icon: <LogOut className="size-4" aria-hidden="true" />,
      onSelect: handleLogout,
    },
    ...(state.storesPage?.items ?? []).map((s) => ({
      id: `store:${s.id}`,
      group: isAr ? 'المتاجر (الصفحة الحالية)' : 'Stores (current page)',
      label: s.name,
      description: `/${s.slug}`,
      keywords: [s.slug, s.primaryMerchantEmail ?? ''],
      icon: <Store className="size-4" aria-hidden="true" />,
      onSelect: () => {
        state.setSelectedStoreId(s.id);
        state.setActiveTenantTab('overview');
        state.setStoreDrawerOpen(true);
        selectSection('stores');
      },
    })),
  ];

  return (
    <ToastProvider swipeDirection={isAr ? 'left' : 'right'}>
      <ConsoleShell
        isAr={isAr}
        productLabel="RetailFlow"
        consoleLabel={isAr ? 'إدارة المنصة' : 'Platform Admin'}
        brandIcon={ShieldCheck}
        navLabel={isAr ? 'تنقل إدارة المنصة' : 'Platform admin navigation'}
        navGroups={navGroups}
        activeId={activeSection}
        onSelect={(id) => selectSection(id as PlatformSectionId)}
        topbarTitle={sectionTitles[activeSection]}
        topbarActions={
          <>
            <Button
              type="button"
              variant="ghost"
              size="sm"
              className="gap-1.5 text-xs"
              onClick={() => void state.refreshAll()}
              disabled={state.overviewLoading || state.storesLoading}
              aria-label={isAr ? 'تحديث البيانات' : 'Refresh data'}
            >
              <RefreshCw
                className={`size-3.5 ${state.overviewLoading || state.storesLoading ? 'animate-spin' : ''}`}
                aria-hidden="true"
              />
              <span className="hidden sm:inline">{isAr ? 'تحديث' : 'Refresh'}</span>
            </Button>
            <Button type="button" variant="ghost" size="sm" className="gap-1.5 text-xs" onClick={toggleLang}>
              <Languages className="size-3.5" aria-hidden="true" />
              <span>{isAr ? 'EN' : 'AR'}</span>
            </Button>
          </>
        }
        accountName={state.admin.displayName || state.admin.email}
        accountDetail={state.admin.email}
        accountMenuItems={accountMenuItems}
        commandItems={commandItems}
      >
        <ApiErrorBanner error={state.error} />

        {state.statusMsg ? (
          <Alert variant="success" role="status">
            <CheckCircle2 className="size-4 shrink-0" aria-hidden="true" />
            <AlertDescription className="text-ok-ink">{state.statusMsg}</AlertDescription>
          </Alert>
        ) : null}

        {activeSection === 'all' ? (
          <PlatformAdminDashboardSection
            isAr={isAr}
            locale={locale}
            overview={state.overview}
            overviewLoading={state.overviewLoading}
            pendingStores={pendingStores}
            storesLoading={state.storesLoading}
            refreshKey={state.auditRefreshKey}
            onJumpToStores={handleJumpToStores}
            onNavigateSection={(sec) => selectSection(sec)}
            onInspectStore={(storeId) => {
              state.setSelectedStoreId(storeId);
              state.setActiveTenantTab('overview');
              state.setStoreDrawerOpen(true);
              selectSection('stores');
            }}
            onQuickLifecycle={(storeId, action) => {
              state.setSelectedStoreId(storeId);
              state.setLifecycleConfirm(action);
            }}
          />
        ) : null}

        {activeSection === 'stores' ? (
          <PlatformAdminStoresSection
            isAr={isAr}
            locale={locale}
            searchTerm={state.searchTerm}
            statusFilter={state.statusFilter}
            typeFilter={state.typeFilter}
            noOwnerFilterOnly={state.noOwnerFilterOnly}
            sortBy={state.sortBy}
            page={state.page}
            totalPages={totalPages}
            storesPage={displayedStoresPage}
            storesLoading={state.storesLoading}
            selectedStoreId={state.selectedStoreId}
            storeDrawerOpen={state.storeDrawerOpen}
            storeDetails={state.storeDetails}
            detailsLoading={state.detailsLoading}
            activeTenantTab={state.activeTenantTab}
            copiedId={state.copiedId}
            lifecycleBusy={state.lifecycleBusy}
            editStoreType={state.editStoreType}
            updatingStoreType={state.updatingStoreType}
            inviteEmail={state.inviteEmail}
            inviting={state.inviting}
            invitationActionId={state.invitationActionId}
            auditRefreshKey={state.auditRefreshKey}
            onClearNoOwnerFilter={() => state.setNoOwnerFilterOnly(false)}
            onSearchTermChange={(value) => {
              state.setSearchTerm(value);
              state.setPage(1);
            }}
            onStatusFilterChange={(value) => {
              state.setStatusFilter(value);
              state.setNoOwnerFilterOnly(false);
              state.setPage(1);
            }}
            onTypeFilterChange={(value) => {
              state.setTypeFilter(value);
              state.setPage(1);
            }}
            onSortByChange={(value) => {
              state.setSortBy(value);
              state.setPage(1);
            }}
            onPageChange={state.setPage}
            onSelectStore={(id) => {
              state.setSelectedStoreId(id);
              state.setActiveTenantTab('overview');
              state.setStoreDrawerOpen(true);
            }}
            onDrawerOpenChange={state.setStoreDrawerOpen}
            onTabChange={state.setActiveTenantTab}
            onCopyStoreId={(id) => void state.handleCopyStoreId(id)}
            onLifecycleAction={state.setLifecycleConfirm}
            onEditStoreTypeChange={state.setEditStoreType}
            onSaveStoreType={() => void state.handleSaveStoreType()}
            onInviteEmailChange={state.setInviteEmail}
            onInviteMerchant={state.handleInviteMerchant}
            onResendInvitation={(inv) => void state.handleResendInvitation(inv)}
            onRevokeInvitation={state.setRevokeConfirm}
            onDeactivateMerchant={state.setDeactivateConfirm}
            onReactivateMerchant={state.setReactivateConfirm}
          />
        ) : null}

        {activeSection === 'companies' || activeSection === 'provision' ? (
          <div className="space-y-6">
            <ConsolePageHeader
              eyebrow={isAr ? 'إدارة الشركات' : 'Company Governance'}
              title={isAr ? 'الشركات وحسابات التجار' : 'Companies & Merchant Accounts'}
              description={
                isAr
                  ? 'إنشاء شركات جديدة، ومراجعة حسابات الشركات القائمة، وتعليقها أو إعادة تفعيلها.'
                  : 'Provision new companies, inspect existing merchant accounts, and manage suspension state.'
              }
            />
            <PlatformAdminCompaniesCard isAr={isAr} />
          </div>
        ) : null}

        {activeSection === 'audit' ? (
          <div className="space-y-6">
            <ConsolePageHeader
              eyebrow={isAr ? 'المراقبة والامتثال' : 'Monitoring & Compliance'}
              title={isAr ? 'سجل التدقيق' : 'Platform Audit Log'}
              description={
                isAr
                  ? 'تتبع العمليات الحساسة وتغييرات الحالة وتصدير السجلات بصيغة CSV.'
                  : 'Inspect sensitive platform operations, status changes, and export CSV records.'
              }
            />
            <PlatformAdminAuditLogCard
              isAr={isAr}
              locale={locale}
              stores={state.storesPage?.items ?? []}
              refreshKey={state.auditRefreshKey}
            />
          </div>
        ) : null}

        {activeSection === 'operations' ? (
          <div className="space-y-6">
            <ConsolePageHeader
              eyebrow={isAr ? 'البنية التشغيلية' : 'Runtime Operations'}
              title={isAr ? 'العمليات وصحة النظام' : 'Operations & System Health'}
              description={
                isAr
                  ? 'فحص حالة قاعدة البيانات والخدمات وصندوق البريد الصادر.'
                  : 'Monitor database, service components, and email outbox health.'
              }
            />
            <PlatformAdminOperationsCard isAr={isAr} locale={locale} />
          </div>
        ) : null}

        {activeSection === 'access' ? (
          <div className="space-y-6">
            <ConsolePageHeader
              eyebrow={isAr ? 'الأمان والحسابات' : 'Security & Access'}
              title={isAr ? 'الأمان والوصول' : 'Security & Access'}
              description={
                isAr
                  ? 'إدارة كلمة المرور والجلسات النشطة والتحقق الثنائي، ومراجعة حسابات مسؤولي المنصة.'
                  : 'Manage your password, active sessions, and 2FA, and review Platform Admin accounts.'
              }
            />
            <PlatformAdminSecurityCard isAr={isAr} locale={locale} />
            <PlatformAdminAccessCard
              isAr={isAr}
              locale={locale}
              canManageRoles={state.admin.role === AppRole.PlatformAdmin}
              currentAdminId={state.admin.userId}
            />
          </div>
        ) : null}

        <PlatformAdminConfirmDialogs
          isAr={isAr}
          storeDetails={state.storeDetails}
          lifecycleConfirm={state.lifecycleConfirm}
          lifecycleBusy={state.lifecycleBusy}
          revokeConfirm={state.revokeConfirm}
          invitationActionId={state.invitationActionId}
          deactivateConfirm={state.deactivateConfirm}
          deactivateBusy={state.deactivateBusy}
          reactivateConfirm={state.reactivateConfirm}
          reactivateBusy={state.reactivateBusy}
          onCloseLifecycle={() => state.setLifecycleConfirm(null)}
          onConfirmLifecycle={(reason, kind) => void state.executeLifecycleAction(reason, kind)}
          onCloseRevoke={() => state.setRevokeConfirm(null)}
          onConfirmRevoke={() => void state.executeRevokeInvitation()}
          onCloseDeactivate={() => state.setDeactivateConfirm(null)}
          onConfirmDeactivate={(reason) => void state.executeDeactivateMerchant(reason)}
          onCloseReactivate={() => state.setReactivateConfirm(null)}
          onConfirmReactivate={() => void state.executeReactivateMerchant()}
        />
      </ConsoleShell>
      <ToastViewport />
    </ToastProvider>
  );
}
