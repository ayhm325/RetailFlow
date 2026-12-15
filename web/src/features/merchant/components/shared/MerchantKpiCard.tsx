import { RefreshCw, type LucideIcon } from 'lucide-react';
import { cn } from 'cn';
import { Button } from '@/components/ui/button';
import { Card } from '@/components/ui/card';
import { Skeleton } from '@/components/ui/skeleton';
import { useAppPreferences } from '@/lib/app-preferences';

export interface MerchantKpiCardProps {
  label: string;
  value?: string | number;
  supportingText?: string;
  icon?: LucideIcon;
  loading?: boolean;
  unavailable?: boolean;
  unavailableMessage?: string;
  onRetry?: () => void;
  testId?: string;
  className?: string;
}

/**
 * Presentational KPI card for approved Merchant summary metrics.
 * Does not fetch data, compute formulas, or invent unapproved financial indicators.
 */
export function MerchantKpiCard({
  label,
  value,
  supportingText,
  icon: Icon,
  loading = false,
  unavailable = false,
  unavailableMessage,
  onRetry,
  testId,
  className,
}: MerchantKpiCardProps) {
  const { isAr } = useAppPreferences();

  return (
    <Card
      data-slot="merchant-kpi-card"
      data-testid={testId}
      className={cn('gap-2 p-5 text-start', className)}
    >
      <div className="flex items-start justify-between gap-2">
        <span className="text-xs font-semibold text-muted-foreground">{label}</span>
        {Icon && <Icon className="size-4 shrink-0 text-[var(--accent-ink,#8f5936)]" aria-hidden="true" />}
      </div>

      {loading ? (
        <div aria-busy="true" className="space-y-1.5 py-0.5">
          <Skeleton className="h-8 w-24" aria-hidden="true" />
          <span className="sr-only">{isAr ? 'جاري تحميل المؤشر' : 'Loading metric'}</span>
        </div>
      ) : unavailable ? (
        <div role="status" className="space-y-2 py-0.5">
          <p className="text-sm font-medium text-muted-foreground">
            {unavailableMessage ?? (isAr ? 'تعذر تحميل القيمة حالياً' : 'Currently unavailable')}
          </p>
          {onRetry && (
            <Button type="button" size="sm" variant="outline" onClick={onRetry}>
              <RefreshCw className="size-3.5" aria-hidden="true" />
              <span>{isAr ? 'إعادة المحاولة' : 'Retry'}</span>
            </Button>
          )}
        </div>
      ) : (
        <div className="text-2xl font-bold text-foreground tabular-nums break-words">
          {value ?? '—'}
        </div>
      )}

      {supportingText && !loading && (
        <p className="text-xs leading-relaxed text-muted-foreground">{supportingText}</p>
      )}
    </Card>
  );
}
