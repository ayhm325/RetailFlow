import { useEffect, useState } from 'react';
import {
  Activity,
  Building2,
  CheckCircle2,
  Clock3,
  Eye,
  Package,
  PauseCircle,
  ScrollText,
  Store,
  UserX,
  XCircle,
} from 'lucide-react';
import type {
  PlatformAuditLogDto,
  PlatformOperationsHealthDto,
  PlatformOverviewDto,
  PlatformStoreListItemDto,
} from '@/api/contracts';
import { platformApi } from '@/api/endpoints';
import {
  ConsoleKpiCard,
  ConsolePageHeader,
  ConsolePanel,
  ConsoleStatusBadge,
} from '@/components/console';
import { EmptyState } from '@/components/shared/EmptyState';
import { Button } from '@/components/ui/button';
import { Skeleton } from '@/components/ui/skeleton';
import { formatDateTime } from '@/lib/format';
import type { PlatformOverviewMetricAction } from './PlatformAdminOverviewMetrics';

export interface PlatformAdminDashboardSectionProps {
  isAr: boolean;
  locale: string;
  overview: PlatformOverviewDto | null;
  overviewLoading: boolean;
  pendingStores: PlatformStoreListItemDto[];
  storesLoading: boolean;
  refreshKey: number;
  onJumpToStores: (action: PlatformOverviewMetricAction) => void;
  onNavigateSection: (section: 'companies' | 'stores' | 'audit' | 'operations') => void;
  onInspectStore: (storeId: string) => void;
  onQuickLifecycle: (storeId: string, action: 'approve' | 'reject') => void;
}

export function PlatformAdminDashboardSection({
  isAr,
  locale,
  overview,
  overviewLoading,
  pendingStores,
  storesLoading,
  refreshKey,
  onJumpToStores,
  onNavigateSection,
  onInspectStore,
  onQuickLifecycle,
}: PlatformAdminDashboardSectionProps) {
  const [health, setHealth] = useState<PlatformOperationsHealthDto | null>(null);
  const [recentLogs, setRecentLogs] = useState<PlatformAuditLogDto[]>([]);
  const [snapshotLoading, setSnapshotLoading] = useState(true);

  useEffect(() => {
    const controller = new AbortController();
    let cancelled = false;

    Promise.all([
      typeof platformApi.getOperationsHealth === 'function'
        ? platformApi.getOperationsHealth(controller.signal).catch(() => null)
        : Promise.resolve(null),
      typeof platformApi.listAuditLogs === 'function'
        ? platformApi.listAuditLogs({ page: 1, pageSize: 5 }, controller.signal).catch(() => null)
        : Promise.resolve(null),
    ]).then(([healthRes, logsRes]) => {
      if (cancelled || controller.signal.aborted) return;
      setHealth(healthRes);
      setRecentLogs(logsRes?.items ?? []);
      setSnapshotLoading(false);
    });

    return () => {
      cancelled = true;
      controller.abort();
    };
  }, [refreshKey]);

  const healthTone =
    health?.status === 'Healthy'
      ? 'success'
      : health?.status === 'Degraded'
        ? 'warning'
        : health
          ? 'danger'
          : 'neutral';

  return (
    <div className="space-y-6">
      <ConsolePageHeader
        eyebrow={isAr ? 'نظرة عامة على المنصة' : 'Platform Overview'}
        title={isAr ? 'لوحة قيادة المنصة' : 'Platform Dashboard'}
        description={
          isAr
            ? 'متابعة طلبات اعتماد المتاجر، وصحة الخدمات، وآخر نشاطات التدقيق عبر المنصة.'
            : 'Monitor pending store approvals, platform health, and recent audit activity.'
        }
        actions={
          <>
            <Button type="button" variant="outline" size="sm" onClick={() => onNavigateSection('companies')}>
              <Building2 className="size-3.5" aria-hidden="true" />
              {isAr ? 'الشركات' : 'Companies'}
            </Button>
            <Button type="button" size="sm" onClick={() => onJumpToStores('pending')}>
              <Clock3 className="size-3.5" aria-hidden="true" />
              {isAr ? 'مراجعة المعلّقة' : 'Review Pending'}
            </Button>
          </>
        }
      />

      <section
        aria-label={isAr ? 'مؤشرات المنصة' : 'Platform key metrics'}
        className="grid grid-cols-2 gap-4 sm:grid-cols-3 lg:grid-cols-6"
      >
        <ConsoleKpiCard
          label={isAr ? 'إجمالي المتاجر' : 'Total Stores'}
          value={overview?.totalStores ?? 0}
          icon={Store}
          tone="info"
          loading={overviewLoading && !overview}
          onClick={() => onJumpToStores('all')}
        />
        <ConsoleKpiCard
          label={isAr ? 'المتاجر النشطة' : 'Active'}
          value={overview?.activeStores ?? 0}
          icon={CheckCircle2}
          tone="success"
          loading={overviewLoading && !overview}
          onClick={() => onJumpToStores('active')}
        />
        <ConsoleKpiCard
          label={isAr ? 'بانتظار الموافقة' : 'Pending'}
          value={overview?.pendingApprovalStores ?? 0}
          icon={Clock3}
          tone={(overview?.pendingApprovalStores ?? 0) > 0 ? 'warning' : 'neutral'}
          loading={overviewLoading && !overview}
          onClick={() => onJumpToStores('pending')}
        />
        <ConsoleKpiCard
          label={isAr ? 'معلّقة' : 'Suspended'}
          value={overview?.suspendedStores ?? 0}
          icon={PauseCircle}
          tone={(overview?.suspendedStores ?? 0) > 0 ? 'danger' : 'neutral'}
          loading={overviewLoading && !overview}
          onClick={() => onJumpToStores('suspended')}
        />
        <ConsoleKpiCard
          label={isAr ? 'بلا مالك نشط' : 'No Owner'}
          value={overview?.storesWithoutActiveMerchantOwner ?? 0}
          icon={UserX}
          tone={(overview?.storesWithoutActiveMerchantOwner ?? 0) > 0 ? 'warning' : 'neutral'}
          loading={overviewLoading && !overview}
          onClick={() => onJumpToStores('noOwner')}
        />
        <ConsoleKpiCard
          label={isAr ? 'إجمالي المنتجات' : 'Products'}
          value={overview?.totalProducts ?? 0}
          icon={Package}
          tone="neutral"
          loading={overviewLoading && !overview}
        />
      </section>

      <div className="grid gap-6 lg:grid-cols-3">
        <ConsolePanel
          className="lg:col-span-2"
          title={isAr ? 'طابور موافقات المتاجر' : 'Pending Store Approvals'}
          description={
            isAr
              ? 'المتاجر الجديدة التي تنتظر الاعتماد أو الرفض من مسؤول المنصة.'
              : 'New stores awaiting Platform Admin approval or rejection.'
          }
          flush={pendingStores.length > 0}
          actions={
            <Button type="button" variant="ghost" size="sm" onClick={() => onJumpToStores('all')}>
              {isAr ? 'كل المتاجر' : 'All Stores'}
            </Button>
          }
        >
          {storesLoading && pendingStores.length === 0 ? (
            <div className="space-y-3 p-5">
              <Skeleton className="h-12 w-full" />
              <Skeleton className="h-12 w-full" />
            </div>
          ) : pendingStores.length === 0 ? (
            <EmptyState
              headingLevel="h3"
              icon={CheckCircle2}
              title={isAr ? 'لا توجد متاجر بانتظار الموافقة' : 'No pending store approvals'}
              description={
                isAr
                  ? 'تمت مراجعة جميع طلبات المتاجر الحالية.'
                  : 'All store requests have been reviewed.'
              }
            />
          ) : (
            <ul className="divide-y divide-border">
              {pendingStores.map((store) => (
                <li
                  key={store.id}
                  className="flex flex-wrap items-center justify-between gap-3 px-5 py-3.5"
                >
                  <div className="min-w-0 space-y-0.5">
                    <div className="flex flex-wrap items-center gap-2">
                      <p className="truncate text-sm font-semibold">{store.name}</p>
                      <ConsoleStatusBadge
                        tone="warning"
                        label={isAr ? 'بانتظار الموافقة' : 'Pending'}
                      />
                    </div>
                    <p className="font-mono text-xs text-muted-foreground">
                      <bdi dir="ltr">/{store.slug}</bdi> · {store.currencyCode}
                    </p>
                  </div>
                  <div className="flex flex-wrap items-center gap-1.5">
                    <Button
                      type="button"
                      size="sm"
                      variant="success"
                      onClick={() => onQuickLifecycle(store.id, 'approve')}
                    >
                      <CheckCircle2 className="size-3.5" aria-hidden="true" />
                      {isAr ? 'اعتماد' : 'Approve'}
                    </Button>
                    <Button
                      type="button"
                      size="sm"
                      variant="ghost"
                      className="text-destructive hover:text-destructive"
                      onClick={() => onQuickLifecycle(store.id, 'reject')}
                    >
                      <XCircle className="size-3.5" aria-hidden="true" />
                      {isAr ? 'رفض' : 'Reject'}
                    </Button>
                    <Button
                      type="button"
                      size="sm"
                      variant="outline"
                      onClick={() => onInspectStore(store.id)}
                    >
                      <Eye className="size-3.5" aria-hidden="true" />
                      {isAr ? 'تفاصيل' : 'Inspect'}
                    </Button>
                  </div>
                </li>
              ))}
            </ul>
          )}
        </ConsolePanel>

        <ConsolePanel
          title={isAr ? 'صحة النظام' : 'System Health'}
          description={isAr ? 'حالة الخدمات وصندوق البريد الصادر.' : 'Core services and email outbox.'}
          actions={
            <Button type="button" variant="ghost" size="sm" onClick={() => onNavigateSection('operations')}>
              {isAr ? 'العمليات' : 'Operations'}
            </Button>
          }
        >
          {snapshotLoading && !health ? (
            <div className="space-y-3">
              <Skeleton className="h-8 w-28" />
              <Skeleton className="h-14 w-full" />
            </div>
          ) : !health ? (
            <p className="text-xs text-muted-foreground">
              {isAr ? 'تعذر تحميل ملخص الصحة.' : 'Health snapshot unavailable.'}
            </p>
          ) : (
            <div className="space-y-4">
              <div className="flex items-center justify-between">
                <span className="flex items-center gap-2 text-xs font-medium text-muted-foreground">
                  <Activity className="size-4" aria-hidden="true" />
                  {isAr ? 'الحالة العامة' : 'Overall Status'}
                </span>
                <ConsoleStatusBadge tone={healthTone} label={health.status} />
              </div>

              <div className="grid grid-cols-2 gap-3 rounded-lg border border-border bg-well/50 p-3">
                <div>
                  <p className="text-[11px] text-muted-foreground">
                    {isAr ? 'بريد بالانتظار' : 'Outbox Pending'}
                  </p>
                  <p className="text-lg font-semibold tabular-nums">{health.emailOutbox?.pendingCount ?? 0}</p>
                </div>
                <div>
                  <p className="text-[11px] text-muted-foreground">
                    {isAr ? 'بريد فاشل' : 'Outbox Failed'}
                  </p>
                  <p className="text-lg font-semibold tabular-nums text-destructive">
                    {health.emailOutbox?.failedCount ?? 0}
                  </p>
                </div>
              </div>

              <p className="text-[11px] text-muted-foreground">
                {health.environmentName} · v{health.apiVersion}
              </p>
            </div>
          )}
        </ConsolePanel>
      </div>

      <ConsolePanel
        title={isAr ? 'آخر نشاطات التدقيق' : 'Recent Audit Activity'}
        description={isAr ? 'أحدث 5 عمليات مسجلة في سجل التدقيق.' : 'Latest 5 recorded audit events.'}
        flush={recentLogs.length > 0}
        actions={
          <Button type="button" variant="ghost" size="sm" onClick={() => onNavigateSection('audit')}>
            <ScrollText className="size-3.5" aria-hidden="true" />
            {isAr ? 'السجل الكامل' : 'Full Audit Log'}
          </Button>
        }
      >
        {snapshotLoading && recentLogs.length === 0 ? (
          <div className="space-y-2 p-5">
            <Skeleton className="h-9 w-full" />
            <Skeleton className="h-9 w-full" />
          </div>
        ) : recentLogs.length === 0 ? (
          <p className="text-xs text-muted-foreground">
            {isAr ? 'لا توجد سجلات تدقيق حديثة.' : 'No recent audit events.'}
          </p>
        ) : (
          <ul className="divide-y divide-border">
            {recentLogs.map((log) => (
              <li key={log.id} className="flex flex-wrap items-center justify-between gap-3 px-5 py-3">
                <div className="min-w-0 space-y-0.5">
                  <p className="truncate text-xs font-semibold text-foreground">
                    {log.action}
                    {log.targetStoreSlug ? ` · /${log.targetStoreSlug}` : ''}
                  </p>
                  <p className="truncate text-xs text-muted-foreground">{log.summary}</p>
                </div>
                <div className="text-end text-[11px] text-muted-foreground">
                  <p>{log.actorEmail ?? 'system'}</p>
                  <p>
                    {formatDateTime(new Date(log.createdAtUtc), locale, {
                      dateStyle: 'short',
                      timeStyle: 'short',
                    })}
                  </p>
                </div>
              </li>
            ))}
          </ul>
        )}
      </ConsolePanel>
    </div>
  );
}
