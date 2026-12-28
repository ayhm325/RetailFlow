import type { ReactNode } from 'react';
import { TrendingDown, TrendingUp } from 'lucide-react';
import { cn } from 'cn';
import { Skeleton } from '@/components/ui/skeleton';

export interface MerchantChartMetricOption<T extends string = string> {
  id: T;
  label: string;
}

export type MerchantChartSkeletonVariant = 'area' | 'bars' | 'list' | 'category';

export interface MerchantChartCardProps<T extends string = string> {
  title: string;
  description?: string;
  icon?: ReactNode;
  headlineValue?: ReactNode;
  headlineBadge?: ReactNode;
  deltaPercent?: number | null;
  deltaLabel?: string;
  metricOptions?: ReadonlyArray<MerchantChartMetricOption<T>>;
  activeMetric?: T;
  onMetricChange?: (metric: T) => void;
  metricGroupLabel?: string;
  actions?: ReactNode;
  loading?: boolean;
  skeletonVariant?: MerchantChartSkeletonVariant;
  skeletonHeightClass?: string;
  footer?: ReactNode;
  className?: string;
  contentClassName?: string;
  children: ReactNode;
}

function ChartSkeleton({
  variant,
  heightClass,
}: {
  variant: MerchantChartSkeletonVariant;
  heightClass: string;
}) {
  if (variant === 'list') {
    return (
      <div aria-busy="true" className={cn('flex flex-col justify-center gap-2.5', heightClass)}>
        {[100, 78, 62, 46, 32].map(width => (
          <div key={width} className="space-y-1">
            <div className="flex items-center justify-between gap-3">
              <Skeleton className="h-3.5 w-32" />
              <Skeleton className="h-3.5 w-14" />
            </div>
            <Skeleton className="h-2 rounded-full" style={{ width: `${width}%` }} />
          </div>
        ))}
      </div>
    );
  }

  if (variant === 'category') {
    return (
      <div aria-busy="true" className="space-y-3 py-2">
        <Skeleton className="h-3 w-full rounded-full" />
        <div className="flex flex-wrap gap-3">
          <Skeleton className="h-3.5 w-20" />
          <Skeleton className="h-3.5 w-24" />
          <Skeleton className="h-3.5 w-16" />
        </div>
      </div>
    );
  }

  if (variant === 'bars') {
    return (
      <div
        aria-busy="true"
        className={cn('flex items-end gap-2.5 rounded-xl bg-[var(--merchant-surface-secondary)]/50 p-4', heightClass)}
      >
        {[42, 68, 55, 84, 62, 92, 74, 58].map((pct, i) => (
          <Skeleton
            key={i}
            className="flex-1 rounded-t-md"
            style={{ height: `${pct}%` }}
          />
        ))}
      </div>
    );
  }

  // Default: calm wave/area silhouette matching an AreaChart to avoid CLS
  return (
    <div
      aria-busy="true"
      className={cn(
        'relative flex flex-col justify-between overflow-hidden rounded-xl bg-[var(--merchant-surface-secondary)]/45 p-4',
        heightClass
      )}
    >
      <div className="space-y-6">
        <Skeleton className="h-px w-full opacity-50" />
        <Skeleton className="h-px w-full opacity-40" />
        <Skeleton className="h-px w-full opacity-40" />
      </div>
      <div className="pointer-events-none flex items-end gap-2 pt-4">
        {[28, 38, 34, 52, 62, 48, 70, 58, 66, 78, 60, 72].map((pct, i) => (
          <Skeleton
            key={i}
            className="flex-1 rounded-t-full opacity-55"
            style={{ height: `${pct}px` }}
          />
        ))}
      </div>
      <div className="mt-2 flex items-center justify-between gap-4">
        <Skeleton className="h-2.5 w-12" />
        <Skeleton className="h-2.5 w-12" />
        <Skeleton className="h-2.5 w-12" />
      </div>
    </div>
  );
}

/**
 * Tremor-inspired analytics card primitive with title, tabular-nums headline KPI,
 * optional delta badge, accessible metric switcher, and CLS-free chart skeletons.
 */
export function MerchantChartCard<T extends string = string>({
  title,
  description,
  icon,
  headlineValue,
  headlineBadge,
  deltaPercent,
  deltaLabel,
  metricOptions,
  activeMetric,
  onMetricChange,
  metricGroupLabel,
  actions,
  loading = false,
  skeletonVariant = 'area',
  skeletonHeightClass = 'h-[240px]',
  footer,
  className,
  contentClassName,
  children,
}: MerchantChartCardProps<T>) {
  const showDelta = typeof deltaPercent === 'number' && Number.isFinite(deltaPercent);
  const isPositive = showDelta && deltaPercent >= 0;

  return (
    <section
      data-slot="merchant-chart-card"
      className={cn(
        'rf-card-default flex min-w-0 flex-col gap-3 rounded-[var(--merchant-card-radius)] border border-border bg-[var(--merchant-card-default)] p-4 text-start shadow-[var(--merchant-card-shadow)] sm:p-5',
        className
      )}
    >
      <div className="flex flex-wrap items-start justify-between gap-2.5">
        <div className="min-w-0 space-y-0.5">
          <h2 className="flex items-center gap-2 text-[15px] font-semibold text-foreground">
            {icon}
            <span className="truncate">{title}</span>
          </h2>
          {description && (
            <p className="text-[12px] text-[var(--merchant-text-muted)]">{description}</p>
          )}
        </div>

        {(metricOptions?.length || actions) && (
          <div className="flex flex-wrap items-center gap-1.5">
            {metricOptions && metricOptions.length > 0 && onMetricChange && (
              <div
                role="group"
                aria-label={metricGroupLabel ?? title}
                className="rf-bento-segment"
              >
                {metricOptions.map(option => (
                  <button
                    key={option.id}
                    type="button"
                    onClick={() => onMetricChange(option.id)}
                    aria-pressed={activeMetric === option.id}
                    className="rf-bento-segment__btn min-h-8 sm:min-h-0"
                  >
                    {option.label}
                  </button>
                ))}
              </div>
            )}
            {actions}
          </div>
        )}
      </div>

      {(headlineValue !== undefined || showDelta || headlineBadge) && (
        <div className="flex flex-wrap items-center gap-2">
          {headlineValue !== undefined && (
            <span className="text-xl font-bold tracking-tight text-foreground tabular-nums sm:text-[1.45rem]">
              {headlineValue}
            </span>
          )}
          {showDelta && (
            <span
              className={cn(
                'inline-flex items-center gap-1 rounded-full px-2 py-0.5 text-[11px] font-bold tabular-nums',
                isPositive
                  ? 'bg-[var(--ok-bg)] text-[var(--ok-ink)]'
                  : 'bg-[var(--err-bg)] text-[var(--err-ink)]'
              )}
            >
              {isPositive ? (
                <TrendingUp className="size-3" aria-hidden="true" />
              ) : (
                <TrendingDown className="size-3" aria-hidden="true" />
              )}
              <bdi dir="ltr">
                {isPositive ? '+' : ''}
                {deltaPercent}%
              </bdi>
            </span>
          )}
          {headlineBadge}
          {deltaLabel && (
            <span className="text-[11px] text-[var(--merchant-text-muted)]">{deltaLabel}</span>
          )}
        </div>
      )}

      <div className={cn('min-h-0 min-w-0 flex-1', contentClassName)}>
        {loading ? (
          <ChartSkeleton variant={skeletonVariant} heightClass={skeletonHeightClass} />
        ) : (
          children
        )}
      </div>

      {footer && <div className="border-t border-border/60 pt-2.5">{footer}</div>}
    </section>
  );
}
