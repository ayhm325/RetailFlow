import { RefreshCw, type LucideIcon } from 'lucide-react';
import { cn } from 'cn';
import { Button } from '@/components/ui/button';
import { Card } from '@/components/ui/card';
import { Skeleton } from '@/components/ui/skeleton';
import { useAppPreferences } from '@/lib/app-preferences';
import { MerchantAnimatedCounter } from './MerchantAnimatedCounter';

export type MerchantCardSurface = 'default' | 'featured' | 'soft';

export interface MerchantKpiCardProps {
  label: string;
  value?: string | number;
  numericValue?: number;
  currencyCode?: string;
  decimals?: number;
  supportingText?: string;
  icon?: LucideIcon;
  surface?: MerchantCardSurface;
  loading?: boolean;
  unavailable?: boolean;
  unavailableMessage?: string;
  onRetry?: () => void;
  testId?: string;
  className?: string;
}

/**
 * Presentational KPI card for approved Merchant summary metrics.
 * Supports Selective Contrast surfaces: default (warm white), featured (charcoal), soft (warm beige).
 */
export function MerchantKpiCard({
  label,
  value,
  numericValue,
  currencyCode,
  decimals,
  supportingText,
  icon: Icon,
  surface = 'default',
  loading = false,
  unavailable = false,
  unavailableMessage,
  onRetry,
  testId,
  className,
}: MerchantKpiCardProps) {
  const { isAr, locale } = useAppPreferences();
  const surfaceClass =
    surface === 'featured'
      ? 'rf-card-featured'
      : surface === 'soft'
        ? 'rf-card-soft'
        : 'rf-card-default';
  const isFeatured = surface === 'featured';

  return (
    <Card
      data-slot="merchant-kpi-card"
      data-surface={surface}
      data-testid={testId}
      className={cn(
        surfaceClass,
        'gap-2.5 p-5 text-start transition-colors',
        !isFeatured && 'hover:border-[var(--merchant-border-strong)]',
        className
      )}
    >
      <div className="flex items-start justify-between gap-2">
        <h3 className={cn('text-[13px] font-medium', isFeatured ? 'text-[var(--merchant-card-featured-muted)]' : 'text-muted-foreground')}>
          {label}
        </h3>
        {Icon && (
          <span
            className={cn(
              'inline-flex size-8 shrink-0 items-center justify-center rounded-xl',
              isFeatured
                ? 'bg-[rgba(232,201,138,0.16)] text-[var(--merchant-card-featured-accent)]'
                : surface === 'soft'
                  ? 'bg-white/75 text-[var(--merchant-text-primary)]'
                  : 'bg-[var(--merchant-primary-soft)] text-[var(--merchant-primary)]'
            )}
          >
            <Icon className="size-4" aria-hidden="true" />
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
          <p className={cn('text-[13px] font-medium', isFeatured ? 'text-[var(--merchant-card-featured-muted)]' : 'text-muted-foreground')}>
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
        <div className={cn('text-2xl font-semibold tracking-tight tabular-nums break-words sm:text-[1.75rem]', isFeatured ? 'text-[var(--merchant-card-featured-fg)]' : 'text-foreground')}>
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
        <div className={cn('text-2xl font-semibold tracking-tight tabular-nums break-words sm:text-[1.75rem]', isFeatured ? 'text-[var(--merchant-card-featured-fg)]' : 'text-foreground')}>
          {value ?? '—'}
        </div>
      )}

      {supportingText && !loading && (
        <p className={cn('text-[12px] leading-relaxed', isFeatured ? 'text-[var(--merchant-card-featured-muted)]' : 'text-[var(--merchant-text-muted)]')}>
          {supportingText}
        </p>
      )}
    </Card>
  );
}
