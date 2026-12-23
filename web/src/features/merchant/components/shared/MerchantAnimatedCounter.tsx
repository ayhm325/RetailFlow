import type { CSSProperties } from 'react';
import Counter from '@/components/effects/Counter';
import { getCurrencyMinorUnit } from '@/lib/format';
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
}

/**
 * Merchant-scoped wrapper around React Bits Counter.
 * Preserves exact numeric precision, tabular numerals, JOD 3-decimal formatting,
 * RTL-safe isolation, and reduced-motion compliance without replaying on polling.
 */
export function MerchantAnimatedCounter({
  value,
  currencyCode,
  decimals,
  locale = 'en-JO',
  fontSize = '1.75rem',
  fontWeight = 700,
  animateOnMount = true,
  className,
}: MerchantAnimatedCounterProps) {
  const safeValue = Number.isFinite(value) ? value : 0;
  const resolvedDecimals =
    decimals ?? (currencyCode ? (getCurrencyMinorUnit(currencyCode) ?? 3) : 0);

  const safeLocale = locale.includes('-u-') ? locale : `${locale}-u-nu-latn`;

  return (
    <span className={cn('inline-flex items-baseline gap-1.5 tabular-nums', className)}>
      <Counter
        value={safeValue}
        locale={safeLocale}
        decimals={resolvedDecimals}
        format={{
          useGrouping: true,
          minimumFractionDigits: resolvedDecimals,
          maximumFractionDigits: resolvedDecimals,
          numberingSystem: 'latn',
        }}
        duration={0.35}
        bounce={0}
        stagger={0.015}
        motionBlur={false}
        intro={animateOnMount}
        fade={0}
        fontSize={fontSize}
        fontWeight={fontWeight}
        tabular={true}
      />
      {currencyCode && (
        <span className="text-[13px] font-semibold text-muted-foreground">
          {currencyCode}
        </span>
      )}
    </span>
  );
}
