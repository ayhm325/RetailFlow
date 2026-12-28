import type { ComponentType } from 'react';
import {
  AlertCircle,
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

  const activeRate =
    overview.totalStores > 0
      ? Math.round((overview.activeStores / overview.totalStores) * 100)
      : 0;

  const lifecycleSegments = [
    {
      key: 'active' as const,
      label: isAr ? 'نشط' : 'Active',
      count: Math.max(0, overview.activeStores),
      color: 'var(--ok-ink)',
    },
    {
      key: 'pending' as const,
      label: isAr ? 'بانتظار الاعتماد' : 'Awaiting Approval',
      count: Math.max(0, overview.pendingApprovalStores),
      color: 'var(--warn-ink)',
    },
    {
      key: 'suspended' as const,
      label: isAr ? 'معلّق' : 'Suspended',
      count: Math.max(0, overview.suspendedStores),
      color: 'var(--muted-foreground)',
    },
    {
      key: 'rejected' as const,
      label: isAr ? 'مرفوض' : 'Rejected',
      count: Math.max(0, overview.rejectedStores),
      color: 'var(--destructive)',
    },
  ];
  const lifecycleTotal = lifecycleSegments.reduce((sum, s) => sum + s.count, 0);

  return (
    <section aria-label={isAr ? 'ملخص المنصة' : 'Platform Overview'} className="space-y-3">
      <div className="grid grid-cols-2 gap-3 sm:grid-cols-4">
        {metrics.map(metric => {
          const Icon = metric.icon;
          const countValue = overview[metric.key] as number;
          const needsAttention =
            (metric.key === 'pendingApprovalStores' ||
              metric.key === 'storesWithoutActiveMerchantOwner') &&
            countValue > 0;
          const isInteractive = Boolean(metric.action && onMetricClick);
          const isActive = Boolean(metric.action && activeFilterKey === metric.action);
          const inner = (
            <CardContent className="flex items-center justify-between gap-2 p-3 sm:gap-3 sm:p-4">
              <div className="flex min-w-0 flex-col gap-0.5 text-start">
                <p className="flex items-start gap-1 text-xs leading-snug font-medium text-muted-foreground">
                  <span className="line-clamp-2 whitespace-normal">{metric.label}</span>
                  {needsAttention && (
                    <AlertCircle
                      className="mt-0.5 size-3.5 shrink-0 text-[var(--warn-ink)]"
                      aria-hidden="true"
                    />
                  )}
                </p>
                <p
                  className={`text-[1.75rem] leading-tight font-bold tracking-tight tabular-nums ${
                    metric.valueClassName ?? 'text-foreground'
                  }`}
                >
                  {formatNumber(countValue, locale)}
                </p>
              </div>
              <span
                className={`inline-flex size-9 shrink-0 items-center justify-center rounded-xl sm:size-10 ${metric.iconTone}`}
                aria-hidden="true"
              >
                <Icon className="size-4 sm:size-5" />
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
                aria-label={`${metric.label}: ${formatNumber(countValue, locale)}`}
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

      {/* Store Lifecycle Distribution Summary (real PlatformOverviewDto counts) */}
      <Card className="rounded-[var(--radius-card)]">
        <CardContent className="space-y-3 p-4">
          <div className="flex flex-wrap items-center justify-between gap-2">
            <h2 className="text-sm font-semibold text-foreground">
              {isAr ? 'توزيع حالات المتاجر' : 'Store Lifecycle Distribution'}
            </h2>
            <span className="inline-flex items-center gap-1.5 rounded-full border border-[var(--ok-ink)]/25 bg-[var(--ok-bg)] px-2.5 py-0.5 text-[11px] font-semibold text-[var(--ok-ink)] tabular-nums">
              <span>{isAr ? 'نسبة التفعيل:' : 'Active rate:'}</span>
              <bdi dir="ltr">{formatNumber(activeRate, locale)}%</bdi>
            </span>
          </div>

          <div
            role="img"
            aria-label={
              lifecycleTotal > 0
                ? lifecycleSegments
                    .map(s => {
                      const pct = Math.round((s.count / lifecycleTotal) * 100);
                      return `${s.label}: ${formatNumber(s.count, locale)} (${formatNumber(pct, locale)}%)`;
                    })
                    .join(isAr ? '، ' : ', ')
                : isAr
                  ? 'لا توجد متاجر مسجلة بعد'
                  : 'No stores registered yet'
            }
            className="flex h-3 w-full gap-0.5 overflow-hidden rounded-full bg-well p-0.5"
          >
            {lifecycleTotal <= 0 ? (
              <div className="h-full w-full rounded-full bg-border/60" />
            ) : (
              lifecycleSegments
                .filter(s => s.count > 0)
                .map(segment => (
                  <div
                    key={segment.key}
                    className="h-full origin-left rounded-full transition-transform duration-300 first:rounded-s-full last:rounded-e-full rtl:origin-right motion-reduce:transition-none"
                    style={{
                      width: `${(segment.count / lifecycleTotal) * 100}%`,
                      backgroundColor: segment.color,
                      backgroundImage:
                        'repeating-linear-gradient(135deg, transparent 0 6px, rgba(255, 255, 255, 0.2) 6px 10px)',
                    }}
                    title={`${segment.label}: ${formatNumber(segment.count, locale)}`}
                  />
                ))
            )}
          </div>

          <div className="flex flex-wrap items-center gap-x-4 gap-y-1.5 text-xs">
            {lifecycleSegments.map(segment => {
              const pct =
                lifecycleTotal > 0 ? Math.round((segment.count / lifecycleTotal) * 100) : 0;
              const isSelected = activeFilterKey === segment.key;
              return (
                <span
                  key={segment.key}
                  className={`inline-flex items-center gap-1.5 rounded-full px-2 py-0.5 ${
                    isSelected ? 'bg-well ring-1 ring-primary/40' : ''
                  }`}
                >
                  <span
                    aria-hidden="true"
                    className="size-2.5 shrink-0 rounded-[3px]"
                    style={{ backgroundColor: segment.color }}
                  />
                  <span className="text-muted-foreground">{segment.label}</span>
                  <bdi dir="ltr" className="font-semibold text-foreground tabular-nums">
                    {formatNumber(segment.count, locale)}
                  </bdi>
                  <span className="text-[11px] text-muted-foreground tabular-nums">
                    (<bdi dir="ltr">{formatNumber(pct, locale)}%</bdi>)
                  </span>
                </span>
              );
            })}
          </div>
        </CardContent>
      </Card>
    </section>
  );
}
