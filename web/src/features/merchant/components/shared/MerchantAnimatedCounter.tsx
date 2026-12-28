import type { CSSProperties } from 'react';
import { formatNumber, getCurrencyMinorUnit } from '@/lib/format';
import { cn } from 'cn';

export interface MerchantAnimatedCounterProps {
  value: number;
  currencyCode?: string;
  decimals?: number;
  locale?: string;
  fontSize?: number | string;
  fontWeight?: CSSProperties['fontWeight'];
  animateOnMount?: boolean;
  className?: string;
  currencyClassName?: string;
}

/**
 * Instant, crisp, accessible numeric & currency display for Merchant KPIs.
 * Enforces exact decimal precision (e.g., JOD 3 decimals), Latin digits,
 * tabular numerals, and RTL-safe bidi isolation with zero layout shift.
 */
export function MerchantAnimatedCounter({
  value,
  currencyCode,
  decimals,
  locale = 'en-JO',
  fontSize,
  fontWeight,
  className,
  currencyClassName,
}: MerchantAnimatedCounterProps) {
  const safeValue = Number.isFinite(value) ? value : 0;
  const resolvedDecimals =
    decimals ?? (currencyCode ? (getCurrencyMinorUnit(currencyCode) ?? 3) : 0);

  const formatted = formatNumber(safeValue, locale, {
    useGrouping: true,
    minimumFractionDigits: resolvedDecimals,
    maximumFractionDigits: resolvedDecimals,
  });

  const style: CSSProperties | undefined =
    fontSize !== undefined || fontWeight !== undefined
      ? { fontSize, fontWeight }
      : undefined;

  return (
    <span
      className={cn('inline-flex items-baseline gap-1.5 whitespace-nowrap tabular-nums', className)}
      style={style}
    >
      <bdi dir="ltr">{formatted}</bdi>
      {currencyCode && (
        <span className={cn('text-[13px] font-semibold text-muted-foreground', currencyClassName)}>
          {currencyCode}
        </span>
      )}
    </span>
  );
}
