import { useState } from 'react';
import { TrendingUp } from 'lucide-react';
import type { ApiError } from '@/api/client';
import { getUserFacingErrorMessage } from '@/api/error-messages';
import type { DailySalesPointDto } from '@/api/contracts';
import { Button } from '@/components/ui/button';
import { Skeleton } from '@/components/ui/skeleton';
import { MerchantDetailTag } from '../shared/charts';
import { MerchantAnimatedBarChart } from './MerchantAnimatedBarChart';
import { MerchantSalesAreaChart, type SalesChartMetric } from './MerchantSalesAreaChart';

export interface MerchantBentoPerformanceTileProps {
  loading: boolean;
  hasSummary: boolean;
  error: ApiError | null;
  salesSeries: DailySalesPointDto[];
  previousSeries: DailySalesPointDto[] | null | undefined;
  chartInterval: Parameters<typeof MerchantAnimatedBarChart>[0]['chartInterval'];
  chartMetric: SalesChartMetric;
  onChartMetricChange: (metric: SalesChartMetric) => void;
  onRetrySummary: () => void;
  currencyCode: string;
  locale: string;
  isAr: boolean;
}

export function MerchantBentoPerformanceTile({
  loading,
  hasSummary,
  error,
  salesSeries,
  previousSeries,
  chartInterval,
  chartMetric,
  onChartMetricChange,
  onRetrySummary,
  currencyCode,
  locale,
  isAr,
}: MerchantBentoPerformanceTileProps) {
  const [chartView, setChartView] = useState<'ribbon' | 'area'>('ribbon');
  const metrics: Array<{ id: SalesChartMetric; label: string }> = [
    { id: 'sales', label: isAr ? 'المبيعات' : 'Sales' },
    { id: 'orders', label: isAr ? 'الطلبات' : 'Orders' },
  ];

  return (
    <div className="flex h-full flex-col justify-between gap-3 text-start">
      <div className="flex flex-wrap items-center justify-between gap-2">
        <div>
          <h2 className="flex flex-wrap items-center gap-2 text-[15px] font-semibold text-foreground">
            <TrendingUp className="size-4 text-[var(--merchant-primary)]" aria-hidden="true" />
            <span>{isAr ? 'أداء المبيعات والطلبات' : 'Sales Performance'}</span>
            <MerchantDetailTag tone="neutral" className="text-[10.5px]">
              {chartMetric === 'sales'
                ? (isAr ? `المبيعات (${currencyCode})` : `Sales (${currencyCode})`)
                : (isAr ? 'الطلبات' : 'Orders')}
            </MerchantDetailTag>
          </h2>
          <p className="text-[12px] text-muted-foreground">
            {isAr ? 'مبيعات المنتجات المؤكدة حسب توقيت المتجر.' : 'Confirmed product sales in store timezone.'}
          </p>
        </div>

        <div className="flex flex-wrap items-center gap-1.5">
          <div role="group" aria-label={isAr ? 'مقياس المخطط' : 'Chart metric'} className="rf-bento-segment">
            {metrics.map(m => (
              <button
                key={m.id}
                type="button"
                onClick={() => onChartMetricChange(m.id)}
                aria-pressed={chartMetric === m.id}
                className="rf-bento-segment__btn"
              >
                {m.label}
              </button>
            ))}
          </div>
          <Button
            type="button"
            size="sm"
            variant="outline"
            className="rf-bento-cta h-7 px-2 text-[11px]"
            onClick={() => setChartView(v => (v === 'ribbon' ? 'area' : 'ribbon'))}
          >
            {chartView === 'ribbon'
              ? (isAr ? 'مقارنة وجدول' : 'Compare & Table')
              : (isAr ? 'مخطط مساحي' : 'Area Chart')}
          </Button>
        </div>
      </div>

      <div className="rf-bento-chart-well rf-chart-dot-grid min-h-0 flex-1 rounded-xl border border-border/50 p-2.5 sm:p-3">
        {loading && !hasSummary ? (
          <div
            aria-busy="true"
            className="flex h-[240px] flex-col justify-between overflow-hidden rounded-xl bg-[var(--merchant-surface-secondary)]/45 p-4"
          >
            <div className="space-y-6">
              <Skeleton className="h-px w-full opacity-50" />
              <Skeleton className="h-px w-full opacity-40" />
              <Skeleton className="h-px w-full opacity-40" />
            </div>
            <div className="flex items-end gap-2 pt-4">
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
        ) : error && !hasSummary ? (
          <div
            className="flex flex-col items-start gap-2 rounded-xl border border-destructive/30 bg-destructive/10 p-4 text-xs"
            role="alert"
          >
            <p className="text-destructive">{getUserFacingErrorMessage(error, isAr)}</p>
            <Button size="sm" variant="outline" onClick={onRetrySummary}>
              {isAr ? 'إعادة المحاولة' : 'Retry'}
            </Button>
          </div>
        ) : chartView === 'ribbon' ? (
          <MerchantAnimatedBarChart
            data={salesSeries}
            previousData={previousSeries}
            currencyCode={currencyCode}
            locale={locale}
            isAr={isAr}
            metric={chartMetric}
            chartInterval={chartInterval}
          />
        ) : (
          <MerchantSalesAreaChart
            data={salesSeries}
            previousData={previousSeries}
            currencyCode={currencyCode}
            locale={locale}
            isAr={isAr}
            metric={chartMetric}
            chartInterval={chartInterval}
          />
        )}
      </div>
    </div>
  );
}
