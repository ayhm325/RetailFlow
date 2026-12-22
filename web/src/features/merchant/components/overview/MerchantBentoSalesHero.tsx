import type { ReactNode } from 'react';
import { Wallet } from 'lucide-react';
import { Skeleton } from '@/components/ui/skeleton';
import { formatMoneyAmount } from '@/lib/format';
import { MerchantAnimatedCounter } from '../shared/MerchantAnimatedCounter';
import { BentoInfoHint, BentoSparkline } from './MerchantBentoParts';

export interface MerchantBentoSalesHeroProps {
  loading: boolean;
  hasSummary: boolean;
  hasError: boolean;
  confirmedSales: number;
  previousSalesAmount: number | null;
  salesDelta: number | null;
  salesSpark: number[];
  currencyCode: string;
  locale: string;
  isAr: boolean;
  trendBadge: ReactNode;
  periodControls: ReactNode;
}

const RING_RADIUS = 26;

export function MerchantBentoSalesHero({
  loading,
  hasSummary,
  hasError,
  confirmedSales,
  previousSalesAmount,
  salesDelta,
  salesSpark,
  currencyCode,
  locale,
  isAr,
  trendBadge,
  periodControls,
}: MerchantBentoSalesHeroProps) {
  // Ring = current period as a share of max(current, previous). Full ring when growing.
  const hasBaseline = previousSalesAmount !== null && previousSalesAmount > 0;
  const ringShare = hasBaseline
    ? Math.min(1, Math.max(0, confirmedSales / Math.max(confirmedSales, previousSalesAmount)))
    : 1;
  const ringTone = !hasBaseline ? 'idle' : (salesDelta ?? 0) >= 0 ? 'up' : 'down';

  return (
    <div
      data-testid="kpi-sales-card"
      className="rf-bento-hero relative flex h-full flex-col justify-between gap-3 text-start"
    >
      <span className="rf-bento-hero__grid" aria-hidden="true" />
      <BentoSparkline values={salesSpark} className="rf-bento-hero__spark" />

      <div className="relative flex items-start justify-between gap-3">
        <div className="min-w-0 space-y-1.5">
          <div className="flex items-center gap-1.5">
            <span className="rf-bento-hero__dot" aria-hidden="true" />
            <span className="text-[15px] font-semibold text-foreground">
              {isAr ? 'مبيعات المنتجات المؤكدة' : 'Confirmed Product Sales'}
            </span>
            <BentoInfoHint
              title={
                isAr
                  ? 'مجموع (سعر الوحدة × الكمية) للطلبات المؤكدة والمكتملة حالياً، منسوباً إلى تاريخ إنشاء الطلب. يستثني رسوم التوصيل والطلبات المعلقة والملغاة والمرفوضة.'
                  : 'Sum of (UnitPrice × Quantity) for currently Confirmed and Completed orders, attributed by order creation date. Excludes delivery fees, Pending, Cancelled, and Rejected orders.'
              }
              label={
                isAr
                  ? 'مجموع قيمة المنتجات للطلبات المؤكدة والمكتملة بدون رسوم التوصيل'
                  : 'Sum of product line values for Confirmed and Completed orders excluding delivery fees'
              }
            />
          </div>

          {loading && !hasSummary ? (
            <Skeleton className="h-11 w-44" />
          ) : hasError && !hasSummary ? (
            <p className="text-[2.5rem] font-bold leading-tight text-muted-foreground tabular-nums">—</p>
          ) : (
            <div className="rf-bento-hero__value text-[2.5rem] font-extrabold leading-tight tracking-tight text-foreground tabular-nums">
              <MerchantAnimatedCounter
                value={confirmedSales}
                currencyCode={currencyCode}
                locale={locale}
                fontSize="2.5rem"
                fontWeight={800}
              />
            </div>
          )}

          <div className="flex flex-wrap items-center gap-2 pt-0.5">
            {trendBadge}
            {!loading && hasSummary && previousSalesAmount !== null && salesDelta !== null && (
              <div className="flex flex-wrap items-center gap-x-2.5 gap-y-1 text-[11.5px] text-[var(--merchant-text-secondary)]">
                <span>
                  {isAr ? 'السابق:' : 'Prev:'}{' '}
                  <bdi dir="ltr" className="font-mono font-medium text-foreground">
                    {formatMoneyAmount(previousSalesAmount, locale, currencyCode)} {currencyCode}
                  </bdi>
                </span>
                <span
                  className={`font-mono font-semibold ${
                    salesDelta >= 0 ? 'text-[var(--ok-ink)]' : 'text-[var(--err-ink)]'
                  }`}
                >
                  {isAr ? 'الفرق: ' : 'Diff: '}
                  <bdi dir="ltr">
                    {salesDelta >= 0 ? '+' : ''}
                    {formatMoneyAmount(salesDelta, locale, currencyCode)} {currencyCode}
                  </bdi>
                </span>
              </div>
            )}
          </div>
        </div>

        <span className="rf-bento-ring" data-tone={ringTone} aria-hidden="true">
          <svg viewBox="0 0 64 64">
            <circle className="rf-bento-ring__track" cx="32" cy="32" r={RING_RADIUS} />
            <circle
              className="rf-bento-ring__value"
              cx="32"
              cy="32"
              r={RING_RADIUS}
              pathLength={100}
              strokeDasharray={`${(ringShare * 100).toFixed(1)} 100`}
            />
          </svg>
          <Wallet className="rf-bento-ring__icon size-5" />
        </span>
      </div>

      <div className="relative">{periodControls}</div>
    </div>
  );
}
