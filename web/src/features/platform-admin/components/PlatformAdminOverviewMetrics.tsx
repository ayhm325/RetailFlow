import type { ComponentType } from 'react';
import {
  CheckCircle2,
  Clock,
  Mail,
  Package,
  PauseCircle,
  Store,
  UserX,
  XCircle,
} from 'lucide-react';
import type { PlatformOverviewDto } from '@/api/contracts';
import { Card, CardContent } from '@/components/ui/card';
import { Skeleton } from '@/components/ui/skeleton';
import { formatNumber } from '@/lib/format';

export type PlatformOverviewMetricAction =
  | 'all'
  | 'active'
  | 'pending'
  | 'suspended'
  | 'rejected'
  | 'noOwner';

export interface PlatformAdminOverviewMetricsProps {
  overview: PlatformOverviewDto | null;
  loading: boolean;
  isAr: boolean;
  locale: string;
  activeFilterKey?: PlatformOverviewMetricAction | null;
  onMetricClick?: (action: PlatformOverviewMetricAction) => void;
}

interface MetricDefinition {
  key: keyof PlatformOverviewDto;
  label: string;
  icon: ComponentType<{ className?: string }>;
  iconTone: string;
  valueClassName?: string;
  action?: PlatformOverviewMetricAction;
}

/** Interactive presentation for the platform-wide KPI summary with deep-link filtering. */
export function PlatformAdminOverviewMetrics({
  overview,
  loading,
  isAr,
  locale,
  activeFilterKey,
  onMetricClick,
}: PlatformAdminOverviewMetricsProps) {
  if (loading && !overview) {
    return (
      <section aria-label={isAr ? 'ملخص المنصة' : 'Platform Overview'}>
        <div className="grid grid-cols-2 gap-3 sm:grid-cols-4">
          {Array.from({ length: 8 }).map((_, index) => (
            <Skeleton key={index} className="h-[5.5rem] w-full rounded-[var(--radius-card)]" />
          ))}
        </div>
      </section>
    );
  }

  if (!overview) return null;

  const metrics: MetricDefinition[] = [
    {
      key: 'totalStores',
      label: isAr ? 'إجمالي المتاجر' : 'Total Stores',
      icon: Store,
      iconTone: 'bg-primary/10 text-primary',
      action: 'all',
    },
    {
      key: 'activeStores',
      label: isAr ? 'المتاجر النشطة' : 'Active Stores',
      icon: CheckCircle2,
      iconTone: 'bg-[var(--ok-bg)] text-[var(--ok-ink)]',
      valueClassName: 'text-[var(--ok-ink)]',
      action: 'active',
    },
    {
      key: 'pendingApprovalStores',
      label: isAr ? 'بانتظار الاعتماد' : 'Pending Approval',
      icon: Clock,
      iconTone: 'bg-[var(--warn-bg)] text-[var(--warn-ink)]',
      valueClassName: 'text-[var(--warn-ink)]',
      action: 'pending',
    },
    {
      key: 'pendingInvitations',
      label: isAr ? 'دعوات معلّقة' : 'Pending Invitations',
      icon: Mail,
      iconTone: 'bg-accent/15 text-accent',
    },
    {
      key: 'suspendedStores',
      label: isAr ? 'متاجر معلّقة' : 'Suspended Stores',
      icon: PauseCircle,
      iconTone: 'bg-well text-muted-foreground',
      action: 'suspended',
    },
    {
      key: 'rejectedStores',
      label: isAr ? 'متاجر مرفوضة' : 'Rejected Stores',
      icon: XCircle,
      iconTone: 'bg-destructive/10 text-destructive',
      action: 'rejected',
    },
    {
      key: 'totalProducts',
      label: isAr ? 'إجمالي المنتجات' : 'Total Products',
      icon: Package,
      iconTone: 'bg-primary/10 text-primary',
    },
    {
      key: 'storesWithoutActiveMerchantOwner',
      label: isAr ? 'متاجر بلا تاجر نشط' : 'Without Active Merchant',
      icon: UserX,
      iconTone: 'bg-[var(--warn-bg)] text-[var(--warn-ink)]',
      action: 'noOwner',
    },
  ];

  return (
    <section aria-label={isAr ? 'ملخص المنصة' : 'Platform Overview'}>
      <div className="grid grid-cols-2 gap-3 sm:grid-cols-4">
        {metrics.map(metric => {
          const Icon = metric.icon;
          const isInteractive = Boolean(metric.action && onMetricClick);
          const isActive = Boolean(metric.action && activeFilterKey === metric.action);
          const inner = (
            <CardContent className="flex items-center justify-between gap-3 p-4">
              <div className="flex min-w-0 flex-col gap-0.5 text-start">
                <p className="truncate text-xs font-medium text-muted-foreground">{metric.label}</p>
                <p
                  className={`text-[1.75rem] leading-tight font-bold tracking-tight tabular-nums ${
                    metric.valueClassName ?? 'text-foreground'
                  }`}
                >
                  {formatNumber(overview[metric.key] as number, locale)}
                </p>
              </div>
              <span
                className={`inline-flex size-10 shrink-0 items-center justify-center rounded-xl ${metric.iconTone}`}
                aria-hidden="true"
              >
                <Icon className="size-5" />
              </span>
            </CardContent>
          );

          if (isInteractive && metric.action) {
            return (
              <button
                key={metric.key}
                type="button"
                onClick={() => onMetricClick!(metric.action!)}
                aria-pressed={isActive}
                aria-label={`${metric.label}: ${formatNumber(overview[metric.key] as number, locale)}`}
                className={`rounded-[var(--radius-card)] text-start outline-none transition-shadow focus-visible:ring-2 focus-visible:ring-ring focus-visible:ring-offset-2 ${
                  isActive ? 'ring-2 ring-primary' : ''
                }`}
              >
                <Card
                  className={`rf-admin-metric h-full rounded-[var(--radius-card)] transition-colors hover:border-primary/50 ${
                    isActive ? 'border-primary/60' : ''
                  }`}
                >
                  {inner}
                </Card>
              </button>
            );
          }

          return (
            <Card key={metric.key} className="rf-admin-metric rounded-[var(--radius-card)]">
              {inner}
            </Card>
          );
        })}
      </div>
    </section>
  );
}
