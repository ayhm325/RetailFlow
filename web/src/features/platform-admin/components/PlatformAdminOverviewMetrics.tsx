import type { PlatformOverviewDto } from '@/api/contracts';
import { Card, CardContent } from '@/components/ui/card';
import { Skeleton } from '@/components/ui/skeleton';
import { formatNumber } from '@/lib/format';

export interface PlatformAdminOverviewMetricsProps {
  overview: PlatformOverviewDto | null;
  loading: boolean;
  isAr: boolean;
  locale: string;
}

interface MetricDefinition {
  key: keyof PlatformOverviewDto;
  label: string;
  valueClassName?: string;
  valueSize?: 'large' | 'regular';
}

/** Pure presentation for the platform-wide KPI summary. */
export function PlatformAdminOverviewMetrics({
  overview,
  loading,
  isAr,
  locale,
}: PlatformAdminOverviewMetricsProps) {
  if (loading && !overview) {
    return (
      <section aria-label={isAr ? 'ملخص المنصة' : 'Platform Overview'}>
        <div className="grid grid-cols-2 gap-3 sm:grid-cols-4">
          {Array.from({ length: 4 }).map((_, index) => (
            <Skeleton key={index} className="h-20 w-full" />
          ))}
        </div>
      </section>
    );
  }

  if (!overview) return null;

  const metrics: MetricDefinition[] = [
    { key: 'totalStores', label: isAr ? 'إجمالي المتاجر' : 'Total Stores' },
    { key: 'activeStores', label: isAr ? 'المتاجر النشطة' : 'Active Stores', valueClassName: 'text-[var(--ok-ink)]' },
    { key: 'pendingApprovalStores', label: isAr ? 'بانتظار الاعتماد' : 'Pending Approval', valueClassName: 'text-[var(--warn-ink)]' },
    { key: 'pendingInvitations', label: isAr ? 'دعوات معلّقة' : 'Pending Invitations' },
    { key: 'suspendedStores', label: isAr ? 'متاجر معلّقة' : 'Suspended Stores', valueSize: 'regular' },
    { key: 'rejectedStores', label: isAr ? 'متاجر مرفوضة' : 'Rejected Stores', valueSize: 'regular' },
    { key: 'totalProducts', label: isAr ? 'إجمالي المنتجات' : 'Total Products', valueSize: 'regular' },
    { key: 'storesWithoutActiveMerchantOwner', label: isAr ? 'متاجر بلا تاجر نشط' : 'Without Active Merchant', valueSize: 'regular' },
  ];

  return (
    <section aria-label={isAr ? 'ملخص المنصة' : 'Platform Overview'}>
      <div className="grid grid-cols-2 gap-3 sm:grid-cols-4">
        {metrics.map(metric => (
          <Card key={metric.key}>
            <CardContent className="p-4">
              <p className="text-xs text-muted-foreground">{metric.label}</p>
              <p className={`mt-1 tabular-nums ${metric.valueSize === 'regular' ? 'text-xl font-semibold' : 'text-2xl font-bold'} ${metric.valueClassName ?? ''}`}>
                {formatNumber(overview[metric.key] as number, locale)}
              </p>
            </CardContent>
          </Card>
        ))}
      </div>
    </section>
  );
}
