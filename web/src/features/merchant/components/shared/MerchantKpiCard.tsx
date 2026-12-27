import { RefreshCw, type LucideIcon } from 'lucide-react';
import { cn } from 'cn';
import { Button } from '@/components/ui/button';
import { Card } from '@/components/ui/card';
import { Skeleton } from '@/components/ui/skeleton';
import { useAppPreferences } from '@/lib/app-preferences';
import { MerchantAnimatedCounter } from './MerchantAnimatedCounter';

export interface MerchantKpiCardProps {
  label: string;
  value?: string | number;
  numericValue?: number;
  currencyCode?: string;
  decimals?: number;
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
  numericValue,
  currencyCode,
  decimals,
  supportingText,
  icon: Icon,
  loading = false,
  unavailable = false,
  unavailableMessage,
  onRetry,
  testId,
  className,
}: MerchantKpiCardProps) {
  const { isAr, locale } = useAppPreferences();

  return (
    <Card
      data-slot="merchant-kpi-card"
      data-testid={testId}
      className={cn(
        'gap-2.5 border-border bg-card p-5 text-start transition-colors hover:border-[var(--merchant-surface-active)]',
        className
      )}
    >
      <div className="flex items-start justify-between gap-2">
        <h3 className="text-[13px] font-semibold text-muted-foreground">{label}</h3>
        {Icon && (
          <span className="inline-flex size-7 shrink-0 items-center justify-center rounded-lg border border-border bg-[var(--merchant-surface-elevated)] text-[var(--merchant-primary)]">
            <Icon className="size-3.5" aria-hidden="true" />
          </span>
        )}
      </div>

      {loading ? (
        <div aria-busy="true" className="space-y-1.5 py-0.5">
          <Skeleton className="h-8 w-24" aria-hidden="true" />
          <span className="sr-only">{isAr ? 'جاري تحميل المؤشر' : 'Loading metric'}</span>
        </div>
      ) : unavailable ? (
        <div role="status" className="space-y-2 py-0.5">
          <p className="text-[13px] font-medium text-muted-foreground">
            {unavailableMessage ?? (isAr ? 'تعذر تحميل القيمة حالياً' : 'Currently unavailable')}
          </p>
          {onRetry && (
            <Button type="button" size="sm" variant="outline" onClick={onRetry}>
              <RefreshCw className="size-3.5" aria-hidden="true" />
              <span>{isAr ? 'إعادة المحاولة' : 'Retry'}</span>
            </Button>
          )}
        </div>
      ) : numericValue !== undefined ? (
        <div className="text-2xl font-semibold tracking-tight text-foreground tabular-nums break-words sm:text-[1.75rem]">
          <MerchantAnimatedCounter
            value={numericValue}
            currencyCode={currencyCode}
            decimals={decimals}
            locale={locale}
            fontSize="1.625rem"
            fontWeight={600}
          />
        </div>
      ) : (
        <div className="text-2xl font-semibold tracking-tight text-foreground tabular-nums break-words sm:text-[1.75rem]">
          {value ?? '—'}
        </div>
      )}

      {supportingText && !loading && (
        <p className="text-[12px] leading-relaxed text-[var(--merchant-text-muted)]">{supportingText}</p>
      )}
    </Card>
  );
}
