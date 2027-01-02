import { useCallback, useEffect, useMemo, useState } from 'react';
import '@fontsource/readex-pro/arabic-400.css';
import '@fontsource/readex-pro/arabic-500.css';
import '@fontsource/readex-pro/arabic-600.css';
import '@fontsource/readex-pro/arabic-700.css';
import '@fontsource/readex-pro/latin-400.css';
import '@fontsource/readex-pro/latin-500.css';
import '@fontsource/readex-pro/latin-600.css';
import '@fontsource/readex-pro/latin-700.css';
import {
  AlertTriangle,
  Building2,
  CheckCircle2,
  Home,
  Languages,
  LayoutDashboard,
  MailPlus,
  Plus,
  RefreshCw,
  Settings,
  Store,
  UserCog,
  Users,
} from 'lucide-react';
import type { ApiError } from '@/api/client';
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
import {
  Sheet,
  SheetContent,
  SheetDescription,
  SheetHeader,
  SheetTitle,
} from '@/components/ui/sheet';
import { useAppPreferences } from '@/lib/app-preferences';
import { usePlatformConsoleTheme } from '@/lib/use-platform-console-theme';
import {
  companyApi,
  type CompanyInvitationDto,
  type CompanyOverviewMemberDto,
  type CompanyOverviewStoreDto,
} from '../api/company-api';
import { CompanyAssignStaffDialog } from '../components/CompanyAssignStaffDialog';
import { CompanyCreateStoreCard } from '../components/CompanyCreateStoreCard';
import { CompanyManagerInvitationsCard } from '../components/CompanyManagerInvitationsCard';
import { CompanyOverviewSection } from '../components/CompanyOverviewSection';
import { CompanySettingsCard } from '../components/CompanySettingsCard';
import { CompanyStoreManagerCard } from '../components/CompanyStoreManagerCard';
import { CompanyStoresSection } from '../components/CompanyStoresSection';
import { CompanyTeamSection } from '../components/CompanyTeamSection';
import { isCompanyStoreStatus } from '../utils/company-status';

export type CompanySectionId = 'overview' | 'stores' | 'managers' | 'team' | 'settings';

export interface CompanyDashboardPageProps {
  merchantAccountId: string;
  section?: string;
  initialCompanyName?: string;
  onNavigate?: (to: string) => void;
}

function resolveSection(raw?: string): CompanySectionId {
  const clean = (raw ?? 'overview').trim().toLowerCase();
  if (clean === 'stores' || clean === 'managers' || clean === 'team' || clean === 'settings') {
    return clean;
  }
  return 'overview';
}

export function CompanyDashboardPage({
  merchantAccountId,
  section,
  initialCompanyName = '',
  onNavigate,
}: CompanyDashboardPageProps) {
  usePlatformConsoleTheme();
  const { isAr, locale, toggleLang } = useAppPreferences();
  const [localSection, setLocalSection] = useState<CompanySectionId>(() => resolveSection(section));
  const activeSection = section ? resolveSection(section) : localSection;

  const [companyName, setCompanyName] = useState(initialCompanyName);
  const [foundingOwnerMembershipId, setFoundingOwnerMembershipId] = useState<string | null>(null);
  const [stores, setStores] = useState<CompanyOverviewStoreDto[]>([]);
  const [members, setMembers] = useState<CompanyOverviewMemberDto[]>([]);
  const [invitations, setInvitations] = useState<CompanyInvitationDto[]>([]);
  const [error, setError] = useState<ApiError | string | null>(null);
  const [reloadTick, setReloadTick] = useState(0);
  const [newStoreOpen, setNewStoreOpen] = useState(false);
  const [accountStatus, setAccountStatus] = useState<number | string>(1);
  const [staffStore, setStaffStore] = useState<CompanyOverviewStoreDto | null>(null);
  const [pageSuccess, setPageSuccess] = useState<string | null>(null);

  const requestKey = `${merchantAccountId}:${reloadTick}`;
  const [settledKey, setSettledKey] = useState('');
  const loading = settledKey !== requestKey;

  const refreshOverview = useCallback(() => {
    setReloadTick((t) => t + 1);
  }, []);

  useEffect(() => {
    const controller = new AbortController();
    let cancelled = false;
    const currentKey = requestKey;

    Promise.all([
      companyApi.getOverview(merchantAccountId, controller.signal),
      companyApi.listInvitations(merchantAccountId, controller.signal).catch(() => [] as CompanyInvitationDto[]),
    ])
      .then(([data, invs]) => {
        if (cancelled || controller.signal.aborted) return;
        setCompanyName(data.account.name);
        setAccountStatus(data.account.status);
        setFoundingOwnerMembershipId(data.account.foundingOwnerMembershipId);
        setStores(data.stores);
        setMembers(data.members);
        setInvitations(invs);
        setError(null);
        setSettledKey(currentKey);
      })
      .catch((err: unknown) => {
        if (
          cancelled ||
          controller.signal.aborted ||
          (err as { name?: string })?.name === 'AbortError'
        ) {
          return;
        }
        setError(err as ApiError);
        setSettledKey(currentKey);
      });

    return () => {
      cancelled = true;
      controller.abort();
    };
  }, [merchantAccountId, requestKey]);

  const pendingStoresCount = useMemo(
    () => stores.filter((s) => isCompanyStoreStatus(s.status, 1, 'PendingApproval')).length,
    [stores]
  );

  const handleSectionChange = useCallback(
    (next: string) => {
      const resolved = resolveSection(next);
      setLocalSection(resolved);
      if (onNavigate) {
        onNavigate(
          resolved === 'overview'
            ? `/company/${encodeURIComponent(merchantAccountId)}`
            : `/company/${encodeURIComponent(merchantAccountId)}/${resolved}`
        );
      }
    },
    [merchantAccountId, onNavigate]
  );

  const openStoreDashboard = useCallback(
    (slug: string) => {
      const target = `/s/${encodeURIComponent(slug)}/merchant/overview`;
      if (onNavigate) {
        onNavigate(target);
      } else {
        window.location.assign(target);
      }
    },
    [onNavigate]
  );

  const navGroups: ConsoleNavGroup[] = [
    {
      id: 'general',
      label: isAr ? 'عام' : 'General',
      items: [
        {
          id: 'overview',
          label: isAr ? 'نظرة عامة' : 'Overview',
          icon: LayoutDashboard,
        },
        {
          id: 'stores',
          label: isAr ? 'المتاجر' : 'Stores',
          icon: Store,
          badge: pendingStoresCount || undefined,
          badgeTone: pendingStoresCount > 0 ? 'warning' : 'neutral',
        },
      ],
    },
    {
      id: 'governance',
      label: isAr ? 'الحوكمة والفريق' : 'Governance',
      items: [
        {
          id: 'managers',
          label: isAr ? 'مدراء المتاجر' : 'Store Managers',
          icon: UserCog,
        },
        {
          id: 'team',
          label: isAr ? 'فريق الشركة' : 'Company Team',
          icon: Users,
        },
      ],
    },
    {
      id: 'account',
      label: isAr ? 'الحساب' : 'Account',
      items: [
        {
          id: 'settings',
          label: isAr ? 'إعدادات الشركة' : 'Settings',
          icon: Settings,
        },
      ],
    },
  ];

  const sectionTitles: Record<CompanySectionId, string> = {
    overview: isAr ? 'نظرة عامة' : 'Overview',
    stores: isAr ? 'المتاجر' : 'Stores',
    managers: isAr ? 'مدراء المتاجر' : 'Store Managers',
    team: isAr ? 'فريق الشركة' : 'Company Team',
    settings: isAr ? 'إعدادات الشركة' : 'Company Settings',
  };

  const accountMenuItems: ConsoleAccountMenuItem[] = [
    {
      id: 'settings',
      label: isAr ? 'إعدادات الشركة' : 'Company Settings',
      icon: Settings,
      onSelect: () => handleSectionChange('settings'),
    },
    ...(onNavigate
      ? [
          {
            id: 'portal',
            label: isAr ? 'البوابة الرئيسية' : 'Main Portal',
            icon: Home,
            onSelect: () => onNavigate('/'),
          },
        ]
      : []),
  ];

  const accountSuspended = accountStatus === 2 || String(accountStatus).toLowerCase() === 'suspended';
  const accountClosed = accountStatus === 3 || String(accountStatus).toLowerCase() === 'closed';

  const commandItems: CommandPaletteItem[] = [
    ...navGroups.flatMap((g) =>
      g.items.map((item) => ({
        id: `nav:${item.id}`,
        group: isAr ? 'الأقسام' : 'Sections',
        label: item.label,
        icon: <item.icon className="size-4" aria-hidden="true" />,
        onSelect: () => handleSectionChange(item.id),
      }))
    ),
    {
      id: 'action:new-store',
      group: isAr ? 'إجراءات' : 'Actions',
      label: isAr ? 'إنشاء متجر جديد' : 'Create new store',
      keywords: ['store', 'new', 'متجر'],
      icon: <Plus className="size-4" aria-hidden="true" />,
      onSelect: () => setNewStoreOpen(true),
    },
    {
      id: 'action:invite-manager',
      group: isAr ? 'إجراءات' : 'Actions',
      label: isAr ? 'دعوة مدير متجر' : 'Invite a store manager',
      keywords: ['manager', 'invite', 'مدير'],
      icon: <MailPlus className="size-4" aria-hidden="true" />,
      onSelect: () => handleSectionChange('managers'),
    },
    {
      id: 'action:refresh',
      group: isAr ? 'إجراءات' : 'Actions',
      label: isAr ? 'تحديث البيانات' : 'Refresh data',
      icon: <RefreshCw className="size-4" aria-hidden="true" />,
      onSelect: refreshOverview,
    },
    ...stores.map((s) => ({
      id: `store:${s.id}`,
      group: isAr ? 'المتاجر' : 'Stores',
      label: s.name,
      description: `/${s.slug}`,
      keywords: [s.slug],
      icon: <Store className="size-4" aria-hidden="true" />,
      onSelect: () => openStoreDashboard(s.slug),
    })),
  ];

  return (
    <ConsoleShell
      isAr={isAr}
      productLabel="RetailFlow"
      consoleLabel={isAr ? 'لوحة الشركة' : 'Company Console'}
      brandIcon={Building2}
      navLabel={isAr ? 'تنقل لوحة الشركة' : 'Company console navigation'}
      navGroups={navGroups}
      activeId={activeSection}
      onSelect={handleSectionChange}
      sidebarContext={
        <div className="rounded-lg border border-white/10 bg-white/5 px-3 py-2.5">
          <p className="truncate text-xs font-semibold text-white">
            {companyName || (isAr ? 'الشركة' : 'Company')}
          </p>
          <div className="mt-1 flex items-center justify-between gap-2">
            <p className="truncate font-mono text-[11px] text-[var(--console-sidebar-muted)]">
              <bdi dir="ltr">{merchantAccountId.slice(0, 8)}</bdi>
            </p>
            {!loading && !error ? (
              <span
                className={`rounded-full px-1.5 py-px text-[10px] font-semibold ${
                  accountSuspended || accountClosed
                    ? 'bg-rose-500/25 text-rose-100'
                    : 'bg-emerald-400/20 text-emerald-100'
                }`}
              >
                {accountClosed
                  ? isAr ? 'مغلق' : 'Closed'
                  : accountSuspended
                    ? isAr ? 'معلّق' : 'Suspended'
                    : isAr ? 'نشط' : 'Active'}
              </span>
            ) : null}
          </div>
        </div>
      }
      topbarTitle={sectionTitles[activeSection]}
      topbarActions={
        <>
          <Button
            type="button"
            variant="ghost"
            size="sm"
            className="gap-1.5 text-xs"
            onClick={refreshOverview}
            disabled={loading}
            aria-label={isAr ? 'تحديث البيانات' : 'Refresh data'}
          >
            <RefreshCw className={`size-3.5 ${loading ? 'animate-spin' : ''}`} aria-hidden="true" />
            <span className="hidden sm:inline">{isAr ? 'تحديث' : 'Refresh'}</span>
          </Button>
          <Button
            type="button"
            variant="ghost"
            size="sm"
            className="gap-1.5 text-xs"
            onClick={toggleLang}
          >
            <Languages className="size-3.5" aria-hidden="true" />
            <span>{isAr ? 'EN' : 'AR'}</span>
          </Button>
        </>
      }
      accountName={companyName || (isAr ? 'حساب الشركة' : 'Company Account')}
      accountDetail={isAr ? 'لوحة حوكمة الشركة' : 'Company Governance'}
      accountMenuItems={accountMenuItems}
      commandItems={commandItems}
    >
      {error ? <ApiErrorBanner error={error} /> : null}

      {accountSuspended || accountClosed ? (
        <Alert variant="warning" role="status">
          <AlertTriangle className="size-4 shrink-0" aria-hidden="true" />
          <AlertDescription className="text-warn-ink">
            {accountClosed
              ? isAr
                ? 'حساب الشركة مغلق. لا يمكن إجراء تغييرات حتى يعيد مسؤول المنصة فتحه.'
                : 'This company account is closed. Changes are blocked until a Platform Admin reopens it.'
              : isAr
                ? 'حساب الشركة معلّق حالياً. قد يرفض النظام عمليات الإنشاء والتعيين حتى يعيد مسؤول المنصة تفعيله.'
                : 'This company account is suspended. Create and appoint actions may be rejected until a Platform Admin reactivates it.'}
          </AlertDescription>
        </Alert>
      ) : null}

      {pageSuccess ? (
        <Alert variant="success" role="status">
          <CheckCircle2 className="size-4 shrink-0" aria-hidden="true" />
          <AlertDescription className="text-ok-ink">{pageSuccess}</AlertDescription>
        </Alert>
      ) : null}

      {activeSection === 'overview' ? (
        <CompanyOverviewSection
          isAr={isAr}
          companyName={companyName}
          stores={stores}
          members={members}
          loading={loading}
          onSelectSection={handleSectionChange}
          onOpenNewStore={() => setNewStoreOpen(true)}
          onOpenStoreDashboard={openStoreDashboard}
        />
      ) : null}

      {activeSection === 'stores' ? (
        <CompanyStoresSection
          isAr={isAr}
          stores={stores}
          loading={loading}
          onOpenNewStore={() => setNewStoreOpen(true)}
          onOpenStoreDashboard={openStoreDashboard}
          onGoToManagers={() => handleSectionChange('managers')}
          onAddStaff={setStaffStore}
        />
      ) : null}

      {activeSection === 'managers' ? (
        <div className="space-y-6">
          <ConsolePageHeader
            eyebrow={isAr ? 'حوكمة المتاجر' : 'Store Governance'}
            title={isAr ? 'مدراء المتاجر' : 'Store Managers'}
            description={
              isAr
                ? 'تعيين أو استبدال مدير المتجر بشكل ذري، أو إرسال دعوات للمدراء الجدد عبر البريد الإلكتروني.'
                : 'Appoint or replace a store manager atomically, or invite a new manager by email.'
            }
          />
          <div className="grid gap-6 xl:grid-cols-2">
            <CompanyStoreManagerCard
              isAr={isAr}
              merchantAccountId={merchantAccountId}
              stores={stores}
              members={members}
              invitations={invitations}
              onAppointed={() => refreshOverview()}
            />
            <CompanyManagerInvitationsCard
              isAr={isAr}
              locale={locale}
              merchantAccountId={merchantAccountId}
              stores={stores}
              invitations={invitations}
              loading={loading}
              onChanged={refreshOverview}
            />
          </div>
        </div>
      ) : null}

      {activeSection === 'team' ? (
        <CompanyTeamSection
          isAr={isAr}
          locale={locale}
          merchantAccountId={merchantAccountId}
          foundingOwnerMembershipId={foundingOwnerMembershipId}
          members={members}
          invitations={invitations}
          loading={loading}
          onChanged={refreshOverview}
        />
      ) : null}

      {activeSection === 'settings' ? (
        <div className="space-y-6">
          <ConsolePageHeader
            eyebrow={isAr ? 'إعدادات الحساب' : 'Account Settings'}
            title={isAr ? 'إعدادات الشركة' : 'Company Settings'}
            description={
              isAr
                ? 'حدّث الاسم التجاري الرسمي للشركة الظاهر في لوحات الإدارة والمتاجر.'
                : 'Update the official company name displayed across the console and stores.'
            }
          />
          <div className="max-w-2xl">
            <CompanySettingsCard
              key={`settings:${companyName}`}
              isAr={isAr}
              merchantAccountId={merchantAccountId}
              initialName={companyName}
              onRenamed={(name) => {
                setCompanyName(name);
                refreshOverview();
              }}
            />
          </div>
        </div>
      ) : null}

      <CompanyAssignStaffDialog
        isAr={isAr}
        merchantAccountId={merchantAccountId}
        store={staffStore}
        members={members}
        foundingOwnerMembershipId={foundingOwnerMembershipId}
        onOpenChange={(open) => {
          if (!open) setStaffStore(null);
        }}
        onAssigned={(message) => {
          setPageSuccess(message);
          refreshOverview();
        }}
      />

      <Sheet open={newStoreOpen} onOpenChange={setNewStoreOpen}>
        <SheetContent
          side="end"
          className="w-[min(96vw,34rem)]"
          closeLabel={isAr ? 'إغلاق' : 'Close'}
        >
          <SheetHeader>
            <SheetTitle>{isAr ? 'إنشاء متجر جديد' : 'Create New Store'}</SheetTitle>
            <SheetDescription>
              {isAr
                ? 'أضف متجراً جديداً تابعاً للشركة. يبدأ بحالة بانتظار موافقة مسؤول المنصة.'
                : 'Add a new store under this company. New stores start in Pending Approval.'}
            </SheetDescription>
          </SheetHeader>
          <CompanyCreateStoreCard
            isAr={isAr}
            merchantAccountId={merchantAccountId}
            onCreated={() => {
              refreshOverview();
            }}
          />
        </SheetContent>
      </Sheet>
    </ConsoleShell>
  );
}
