import {
  AlertTriangle,
  ArrowUpRight,
  CheckCircle2,
  Clock3,
  Plus,
  Settings,
  Store,
  UserCog,
  Users,
} from 'lucide-react';
import {
  ConsoleKpiCard,
  ConsolePageHeader,
  ConsolePanel,
  ConsoleStatusBadge,
} from '@/components/console';
import { EmptyState } from '@/components/shared/EmptyState';
import { Button } from '@/components/ui/button';
import type { CompanyOverviewMemberDto, CompanyOverviewStoreDto } from '../api/company-api';
import {
  getCompanyStoreStatusMeta,
  isCompanyMemberActive,
  isCompanyStoreStatus,
} from '../utils/company-status';

export interface CompanyOverviewSectionProps {
  isAr: boolean;
  companyName: string;
  stores: CompanyOverviewStoreDto[];
  members: CompanyOverviewMemberDto[];
  loading: boolean;
  onSelectSection: (section: 'stores' | 'managers' | 'team' | 'settings') => void;
  onOpenNewStore: () => void;
  onOpenStoreDashboard: (slug: string) => void;
}

export function CompanyOverviewSection({
  isAr,
  companyName,
  stores,
  members,
  loading,
  onSelectSection,
  onOpenNewStore,
  onOpenStoreDashboard,
}: CompanyOverviewSectionProps) {
  const activeStores = stores.filter((s) => isCompanyStoreStatus(s.status, 2, 'Active'));
  const pendingStores = stores.filter((s) => isCompanyStoreStatus(s.status, 1, 'PendingApproval'));
  const unassignedStores = stores.filter((s) => !s.activeManager);
  const assignedManagersCount = stores.length - unassignedStores.length;
  const activeMembersCount = members.filter((m) => isCompanyMemberActive(m.status)).length;
  const coveragePct = stores.length > 0 ? Math.round((assignedManagersCount / stores.length) * 100) : 0;

  const attentionStores = stores.filter(
    (s) => isCompanyStoreStatus(s.status, 1, 'PendingApproval') || !s.activeManager
  );

  return (
    <div className="space-y-6">
      <ConsolePageHeader
        eyebrow={isAr ? 'نظرة عامة على الشركة' : 'Company Overview'}
        title={companyName || (isAr ? 'لوحة الشركة' : 'Company Console')}
        description={
          isAr
            ? 'ملخص المتاجر والمدراء وفريق العمل، مع العناصر التي تحتاج إلى متابعة فورية.'
            : 'Summary of company stores, store managers, team members, and items requiring attention.'
        }
        actions={
          <>
            <Button type="button" variant="outline" size="sm" onClick={() => onSelectSection('settings')}>
              <Settings className="size-3.5" aria-hidden="true" />
              {isAr ? 'إعدادات الشركة' : 'Company Settings'}
            </Button>
            <Button type="button" size="sm" onClick={onOpenNewStore}>
              <Plus className="size-3.5" aria-hidden="true" />
              {isAr ? 'متجر جديد' : 'New Store'}
            </Button>
          </>
        }
      />

      <section
        aria-label={isAr ? 'مؤشرات الشركة' : 'Company key metrics'}
        className="grid grid-cols-2 gap-4 lg:grid-cols-4"
      >
        <ConsoleKpiCard
          label={isAr ? 'إجمالي المتاجر' : 'Total Stores'}
          value={stores.length}
          icon={Store}
          tone="info"
          loading={loading && stores.length === 0}
          hint={
            isAr
              ? `${activeStores.length} نشط حالياً`
              : `${activeStores.length} active`
          }
          onClick={() => onSelectSection('stores')}
        />
        <ConsoleKpiCard
          label={isAr ? 'بانتظار الموافقة' : 'Pending Approval'}
          value={pendingStores.length}
          icon={Clock3}
          tone={pendingStores.length > 0 ? 'warning' : 'neutral'}
          loading={loading && stores.length === 0}
          hint={isAr ? 'تتطلب تفعيل مسؤول المنصة' : 'Awaiting Platform Admin'}
          onClick={() => onSelectSection('stores')}
        />
        <ConsoleKpiCard
          label={isAr ? 'تغطية المدراء' : 'Manager Coverage'}
          value={stores.length > 0 ? `${coveragePct}%` : '—'}
          icon={UserCog}
          tone={unassignedStores.length > 0 ? 'warning' : 'success'}
          loading={loading && stores.length === 0}
          hint={
            isAr
              ? `${assignedManagersCount} من ${stores.length} متجر`
              : `${assignedManagersCount} of ${stores.length} stores`
          }
          onClick={() => onSelectSection('managers')}
        />
        <ConsoleKpiCard
          label={isAr ? 'أعضاء الفريق النشطون' : 'Active Team Members'}
          value={activeMembersCount}
          icon={Users}
          tone="neutral"
          loading={loading && members.length === 0}
          hint={isAr ? `من أصل ${members.length} عضو` : `of ${members.length} total`}
          onClick={() => onSelectSection('team')}
        />
      </section>

      <div className="grid gap-6 lg:grid-cols-3">
        <ConsolePanel
          className="lg:col-span-2"
          title={isAr ? 'تحتاج انتباهك' : 'Needs Attention'}
          description={
            isAr
              ? 'المتاجر المعلّقة للموافقة أو التي لا يوجد لها مدير متجر معيّن حتى الآن.'
              : 'Stores awaiting Platform Admin approval or missing an assigned StoreManager.'
          }
          flush={attentionStores.length > 0}
          actions={
            <Button type="button" variant="ghost" size="sm" onClick={() => onSelectSection('stores')}>
              {isAr ? 'عرض كل المتاجر' : 'All Stores'}
            </Button>
          }
        >
          {attentionStores.length === 0 ? (
            <EmptyState
              headingLevel="h3"
              icon={CheckCircle2}
              title={isAr ? 'كل المتاجر بحالة ممتازة' : 'Everything looks good'}
              description={
                stores.length === 0
                  ? isAr
                    ? 'لم تُنشئ أي متجر بعد. ابدأ بإنشاء متجرك الأول.'
                    : 'No stores created yet. Create your first store to get started.'
                  : isAr
                    ? 'جميع متاجرك مفعّلة ولديها مدير متجر معيّن.'
                    : 'All company stores are active and have an assigned StoreManager.'
              }
              primaryAction={
                stores.length === 0
                  ? {
                      label: isAr ? 'إنشاء متجر' : 'Create Store',
                      onClick: onOpenNewStore,
                      icon: Plus,
                    }
                  : undefined
              }
            />
          ) : (
            <ul className="divide-y divide-border">
              {attentionStores.map((store) => {
                const statusMeta = getCompanyStoreStatusMeta(store.status, isAr);
                return (
                  <li
                    key={store.id}
                    className="flex flex-wrap items-center justify-between gap-3 px-5 py-3.5"
                  >
                    <div className="min-w-0 space-y-1">
                      <div className="flex flex-wrap items-center gap-2">
                        <p className="truncate text-sm font-semibold">{store.name}</p>
                        <ConsoleStatusBadge tone={statusMeta.tone} label={statusMeta.label} />
                        {!store.activeManager ? (
                          <ConsoleStatusBadge
                            tone="warning"
                            label={isAr ? 'بلا مدير متجر' : 'No Manager'}
                          />
                        ) : null}
                      </div>
                      <p className="font-mono text-xs text-muted-foreground">
                        <bdi dir="ltr">/{store.slug}</bdi>
                      </p>
                    </div>
                    <div className="flex items-center gap-2">
                      {!store.activeManager ? (
                        <Button
                          type="button"
                          variant="outline"
                          size="sm"
                          onClick={() => onSelectSection('managers')}
                        >
                          <UserCog className="size-3.5" aria-hidden="true" />
                          {isAr ? 'تعيين مدير' : 'Assign Manager'}
                        </Button>
                      ) : null}
                      <Button
                        type="button"
                        variant="ghost"
                        size="sm"
                        onClick={() => onOpenStoreDashboard(store.slug)}
                      >
                        {isAr ? 'فتح' : 'Open'}
                        <ArrowUpRight className="size-3.5" aria-hidden="true" />
                      </Button>
                    </div>
                  </li>
                );
              })}
            </ul>
          )}
        </ConsolePanel>

        <ConsolePanel
          title={isAr ? 'ملخص الحوكمة' : 'Governance Snapshot'}
          description={
            isAr
              ? 'حالة تغطية المدراء وإجراءات الحوكمة السريعة.'
              : 'Manager coverage and quick governance actions.'
          }
        >
          <div className="space-y-4">
            <div className="space-y-2 rounded-lg border border-border bg-well/50 p-3.5">
              <div className="flex items-center justify-between text-xs font-medium">
                <span className="text-muted-foreground">
                  {isAr ? 'نسبة تغطية المدراء' : 'Manager Coverage'}
                </span>
                <span className="tabular-nums font-semibold text-foreground">{coveragePct}%</span>
              </div>
              <div className="h-2 overflow-hidden rounded-full bg-border">
                <div
                  className="h-full rounded-full bg-primary transition-[width] duration-300"
                  style={{ width: `${coveragePct}%` }}
                />
              </div>
              {unassignedStores.length > 0 ? (
                <p className="flex items-center gap-1.5 text-xs text-warn-ink">
                  <AlertTriangle className="size-3.5 shrink-0" aria-hidden="true" />
                  {isAr
                    ? `${unassignedStores.length} متجر بحاجة إلى تعيين أو دعوة مدير.`
                    : `${unassignedStores.length} store(s) need a manager appointed or invited.`}
                </p>
              ) : null}
            </div>

            <div className="flex flex-col gap-2">
              <Button
                type="button"
                variant="outline"
                className="justify-between"
                onClick={() => onSelectSection('managers')}
              >
                <span>{isAr ? 'إدارة مدراء المتاجر والدعوات' : 'Manage Store Managers & Invites'}</span>
                <UserCog className="size-4 text-muted-foreground" aria-hidden="true" />
              </Button>
              <Button
                type="button"
                variant="outline"
                className="justify-between"
                onClick={() => onSelectSection('team')}
              >
                <span>{isAr ? 'إدارة فريق الشركة والعضويات' : 'Manage Company Team & Roles'}</span>
                <Users className="size-4 text-muted-foreground" aria-hidden="true" />
              </Button>
            </div>
          </div>
        </ConsolePanel>
      </div>
    </div>
  );
}
