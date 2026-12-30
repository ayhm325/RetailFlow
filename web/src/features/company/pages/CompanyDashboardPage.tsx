import { useCallback, useEffect, useState } from 'react';
import '@fontsource/readex-pro/arabic-400.css';
import '@fontsource/readex-pro/arabic-500.css';
import '@fontsource/readex-pro/arabic-600.css';
import '@fontsource/readex-pro/arabic-700.css';
import '@fontsource/readex-pro/latin-400.css';
import '@fontsource/readex-pro/latin-500.css';
import '@fontsource/readex-pro/latin-600.css';
import '@fontsource/readex-pro/latin-700.css';
import {
  Building2,
  CheckCircle2,
  Clock3,
  ExternalLink,
  Languages,
  RefreshCw,
  Store,
  UserCog,
} from 'lucide-react';
import type { ApiError } from '@/api/client';
import { ApiErrorBanner } from '@/components/shared/ApiErrorBanner';
import { Badge } from '@/components/ui/badge';
import { Button } from '@/components/ui/button';
import { Card, CardContent, CardDescription, CardHeader, CardTitle } from '@/components/ui/card';
import { Skeleton } from '@/components/ui/skeleton';
import { Tabs, TabsContent, TabsList, TabsTrigger } from '@/components/ui/tabs';
import { useAppPreferences } from '@/lib/app-preferences';
import { usePlatformConsoleTheme } from '@/lib/use-platform-console-theme';
import {
  companyApi,
  type CompanyOverviewMemberDto,
  type CompanyOverviewStoreDto,
} from '../api/company-api';
import { CompanyCreateStoreCard } from '../components/CompanyCreateStoreCard';
import { CompanyHero } from '../components/CompanyHero';
import { CompanySettingsCard } from '../components/CompanySettingsCard';
import { CompanyStoreManagerCard } from '../components/CompanyStoreManagerCard';

export type CompanySectionId = 'overview' | 'stores' | 'managers' | 'settings';

export interface CompanyDashboardPageProps {
  merchantAccountId: string;
  section?: string;
  initialCompanyName?: string;
  onNavigate?: (to: string) => void;
}

function resolveSection(raw?: string): CompanySectionId {
  const clean = (raw ?? 'overview').trim().toLowerCase();
  if (clean === 'stores' || clean === 'managers' || clean === 'settings') {
    return clean;
  }
  return 'overview';
}

function isStoreStatus(status: number | string, numeric: number, name: string): boolean {
  return status === numeric || String(status).toLowerCase() === name.toLowerCase();
}

export function CompanyDashboardPage({
  merchantAccountId,
  section,
  initialCompanyName = '',
  onNavigate,
}: CompanyDashboardPageProps) {
  usePlatformConsoleTheme();
  const { isAr, toggleLang } = useAppPreferences();
  const [localSection, setLocalSection] = useState<CompanySectionId>(() => resolveSection(section));
  const activeSection = section ? resolveSection(section) : localSection;

  const [companyName, setCompanyName] = useState(initialCompanyName);
  const [stores, setStores] = useState<CompanyOverviewStoreDto[]>([]);
  const [members, setMembers] = useState<CompanyOverviewMemberDto[]>([]);
  const [error, setError] = useState<ApiError | string | null>(null);
  const [reloadTick, setReloadTick] = useState(0);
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

    companyApi
      .getOverview(merchantAccountId, controller.signal)
      .then((data) => {
        if (cancelled || controller.signal.aborted) return;
        setCompanyName(data.account.name);
        setStores(data.stores);
        setMembers(data.members);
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

  const activeStoresCount = stores.filter((s) => isStoreStatus(s.status, 2, 'Active')).length;
  const pendingStoresCount = stores.filter((s) =>
    isStoreStatus(s.status, 1, 'PendingApproval')
  ).length;
  const assignedManagersCount = stores.filter((s) => Boolean(s.activeManager)).length;

  const handleSectionChange = (next: string) => {
    const resolved = resolveSection(next);
    setLocalSection(resolved);
    if (onNavigate) {
      onNavigate(
        resolved === 'overview'
          ? `/company/${encodeURIComponent(merchantAccountId)}`
          : `/company/${encodeURIComponent(merchantAccountId)}/${resolved}`
      );
    }
  };

  const renderStoreStatusBadge = (status: number | string) => {
    if (isStoreStatus(status, 2, 'Active')) {
      return (
        <Badge variant="outline" className="border-emerald-500/40 text-emerald-600 dark:text-emerald-300">
          {isAr ? 'نشط' : 'Active'}
        </Badge>
      );
    }
    if (isStoreStatus(status, 3, 'Suspended')) {
      return (
        <Badge variant="outline" className="border-destructive/40 text-destructive">
          {isAr ? 'معلّق' : 'Suspended'}
        </Badge>
      );
    }
    if (isStoreStatus(status, 4, 'Rejected')) {
      return (
        <Badge variant="outline" className="border-destructive/40 text-destructive">
          {isAr ? 'مرفوض' : 'Rejected'}
        </Badge>
      );
    }
    return (
      <Badge variant="outline" className="border-amber-500/40 text-amber-600 dark:text-amber-300">
        {isAr ? 'بانتظار الموافقة' : 'Pending Approval'}
      </Badge>
    );
  };

  return (
    <div dir={isAr ? 'rtl' : 'ltr'} className="rf-admin-console min-h-screen bg-background text-foreground">
      <CompanyHero
        isAr={isAr}
        companyName={companyName}
        merchantAccountId={merchantAccountId}
      >
        <nav
          aria-label={isAr ? 'تنقل لوحة الشركة' : 'Company console navigation'}
          className="flex items-center justify-between gap-3 rounded-full border border-white/15 bg-black/25 px-4 py-2 backdrop-blur-md"
        >
          <div className="flex items-center gap-2 text-sm font-semibold text-white">
            <Building2 className="size-4 text-indigo-300" aria-hidden="true" />
            <span>{isAr ? 'RetailFlow — لوحة الشركة' : 'RetailFlow — Company Console'}</span>
          </div>
          <div className="flex items-center gap-2">
            <Button
              type="button"
              variant="ghost"
              size="sm"
              className="gap-1.5 rounded-full text-xs text-white hover:bg-white/15 hover:text-white"
              onClick={refreshOverview}
              disabled={loading}
            >
              <RefreshCw className={`size-3.5 ${loading ? 'animate-spin' : ''}`} aria-hidden="true" />
              {isAr ? 'تحديث' : 'Refresh'}
            </Button>
            <Button
              type="button"
              variant="ghost"
              size="sm"
              className="gap-1.5 rounded-full text-xs text-white hover:bg-white/15 hover:text-white"
              onClick={toggleLang}
            >
              <Languages className="size-3.5" aria-hidden="true" />
              {isAr ? 'English' : 'العربية'}
            </Button>
            {onNavigate ? (
              <Button
                type="button"
                variant="ghost"
                size="sm"
                className="rounded-full text-xs text-white hover:bg-white/15 hover:text-white"
                onClick={() => onNavigate('/')}
              >
                {isAr ? 'البوابة الرئيسية' : 'Portal'}
              </Button>
            ) : null}
          </div>
        </nav>
      </CompanyHero>

      <main id="main-content" className="mx-auto w-full max-w-[90rem] space-y-6 px-3 py-6 sm:px-6 lg:px-8">
        {error ? <ApiErrorBanner error={error} /> : null}

        {/* Persisted KPI strip */}
        <section
          aria-label={isAr ? 'ملخص الشركة' : 'Company overview metrics'}
          className="grid grid-cols-2 gap-4 lg:grid-cols-4"
        >
          <Card className="border-border/70 shadow-[var(--shadow-card)]">
            <CardHeader className="flex flex-row items-center justify-between pb-2">
              <CardDescription className="text-xs font-medium">
                {isAr ? 'إجمالي المتاجر' : 'Total Stores'}
              </CardDescription>
              <Store className="size-4 text-primary" aria-hidden="true" />
            </CardHeader>
            <CardContent>
              {loading && stores.length === 0 ? (
                <Skeleton className="h-8 w-12" />
              ) : (
                <p className="text-2xl font-bold tabular-nums">{stores.length}</p>
              )}
            </CardContent>
          </Card>

          <Card className="border-border/70 shadow-[var(--shadow-card)]">
            <CardHeader className="flex flex-row items-center justify-between pb-2">
              <CardDescription className="text-xs font-medium">
                {isAr ? 'المتاجر النشطة' : 'Active Stores'}
              </CardDescription>
              <CheckCircle2 className="size-4 text-emerald-500" aria-hidden="true" />
            </CardHeader>
            <CardContent>
              {loading && stores.length === 0 ? (
                <Skeleton className="h-8 w-12" />
              ) : (
                <p className="text-2xl font-bold tabular-nums text-emerald-600 dark:text-emerald-400">
                  {activeStoresCount}
                </p>
              )}
            </CardContent>
          </Card>

          <Card className="border-border/70 shadow-[var(--shadow-card)]">
            <CardHeader className="flex flex-row items-center justify-between pb-2">
              <CardDescription className="text-xs font-medium">
                {isAr ? 'بانتظار موافقة مسؤول المنصة' : 'Pending Approval'}
              </CardDescription>
              <Clock3 className="size-4 text-amber-500" aria-hidden="true" />
            </CardHeader>
            <CardContent>
              {loading && stores.length === 0 ? (
                <Skeleton className="h-8 w-12" />
              ) : (
                <p className="text-2xl font-bold tabular-nums text-amber-600 dark:text-amber-400">
                  {pendingStoresCount}
                </p>
              )}
            </CardContent>
          </Card>

          <Card className="border-border/70 shadow-[var(--shadow-card)]">
            <CardHeader className="flex flex-row items-center justify-between pb-2">
              <CardDescription className="text-xs font-medium">
                {isAr ? 'مدراء متاجر معيّنون' : 'Assigned StoreManagers'}
              </CardDescription>
              <UserCog className="size-4 text-primary" aria-hidden="true" />
            </CardHeader>
            <CardContent>
              {loading && stores.length === 0 ? (
                <Skeleton className="h-8 w-12" />
              ) : (
                <p className="text-2xl font-bold tabular-nums">{assignedManagersCount}</p>
              )}
            </CardContent>
          </Card>
        </section>

        <Tabs value={activeSection} onValueChange={handleSectionChange} className="space-y-4">
          <TabsList className="grid w-full grid-cols-4 sm:w-auto sm:inline-flex">
            <TabsTrigger value="overview">{isAr ? 'نظرة عامة' : 'Overview'}</TabsTrigger>
            <TabsTrigger value="stores">{isAr ? 'المتاجر' : 'Stores'}</TabsTrigger>
            <TabsTrigger value="managers">{isAr ? 'مدراء المتاجر' : 'Managers'}</TabsTrigger>
            <TabsTrigger value="settings">{isAr ? 'إعدادات الشركة' : 'Settings'}</TabsTrigger>
          </TabsList>

          <TabsContent value="overview" className="grid gap-6 lg:grid-cols-2">
            <CompanySettingsCard
              isAr={isAr}
              merchantAccountId={merchantAccountId}
              initialName={companyName}
              onRenamed={(name) => {
                setCompanyName(name);
                refreshOverview();
              }}
            />
            <CompanyCreateStoreCard
              isAr={isAr}
              merchantAccountId={merchantAccountId}
              onCreated={() => refreshOverview()}
            />
          </TabsContent>

          <TabsContent value="stores" className="space-y-6">
            <CompanyCreateStoreCard
              isAr={isAr}
              merchantAccountId={merchantAccountId}
              onCreated={() => refreshOverview()}
            />

            <Card className="border-border/70 shadow-[var(--shadow-card)]">
              <CardHeader>
                <CardTitle className="text-base">
                  {isAr ? 'متاجر الشركة' : 'Company Stores'}
                </CardTitle>
                <CardDescription className="text-xs">
                  {isAr
                    ? 'جميع المتاجر التابعة للشركة مع حالتها ومديرها الحالي ورابط الدخول السريع للوحة التاجر.'
                    : 'All stores belonging to this company with status, active manager, and direct merchant dashboard link.'}
                </CardDescription>
              </CardHeader>
              <CardContent>
                {stores.length === 0 ? (
                  <p className="text-sm text-muted-foreground">
                    {loading
                      ? isAr ? 'جارٍ تحميل المتاجر...' : 'Loading stores...'
                      : isAr ? 'لا توجد متاجر مسجلة لهذه الشركة بعد.' : 'No stores registered for this company yet.'}
                  </p>
                ) : (
                  <ul className="divide-y divide-border">
                    {stores.map((s) => (
                      <li key={s.id} className="flex flex-wrap items-center justify-between gap-3 py-3">
                        <div className="min-w-0 space-y-0.5">
                          <p className="truncate text-sm font-semibold">{s.name}</p>
                          <p className="font-mono text-xs text-muted-foreground">
                            <bdi dir="ltr">{s.slug}</bdi>
                          </p>
                          <p className="text-xs text-muted-foreground">
                            {isAr ? 'مدير المتجر:' : 'Manager:'}{' '}
                            <span className="font-medium text-foreground">
                              {s.activeManager
                                ? s.activeManager.displayName || s.activeManager.email
                                : isAr ? 'غير معيّن' : 'Unassigned'}
                            </span>
                          </p>
                        </div>
                        <div className="flex flex-wrap items-center gap-2">
                          {renderStoreStatusBadge(s.status)}
                          <Button
                            type="button"
                            variant="outline"
                            size="sm"
                            className="gap-1.5"
                            onClick={() => {
                              const target = `/s/${encodeURIComponent(s.slug)}/merchant/overview`;
                              if (onNavigate) {
                                onNavigate(target);
                              } else {
                                window.location.assign(target);
                              }
                            }}
                          >
                            <ExternalLink className="size-3.5" aria-hidden="true" />
                            {isAr ? 'إدارة المتجر' : 'Open Store'}
                          </Button>
                        </div>
                      </li>
                    ))}
                  </ul>
                )}
              </CardContent>
            </Card>
          </TabsContent>

          <TabsContent value="managers">
            <CompanyStoreManagerCard
              key={`mgr:${stores.length}:${members.length}`}
              isAr={isAr}
              merchantAccountId={merchantAccountId}
              stores={stores}
              members={members}
              onAppointed={() => refreshOverview()}
            />
          </TabsContent>

          <TabsContent value="settings">
            <CompanySettingsCard
              isAr={isAr}
              merchantAccountId={merchantAccountId}
              initialName={companyName}
              onRenamed={(name) => {
                setCompanyName(name);
                refreshOverview();
              }}
            />
          </TabsContent>
        </Tabs>
      </main>
    </div>
  );
}
