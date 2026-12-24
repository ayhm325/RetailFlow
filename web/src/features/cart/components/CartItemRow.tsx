import { AlertTriangle, Minus, Plus, Trash2 } from 'lucide-react';
import type { CartItemDto } from '@/api/contracts';
import { ProductImage } from '@/components/shared/ProductImage';
import { Badge } from '@/components/ui/badge';
import { Button } from '@/components/ui/button';
import { formatMoneyAmount, formatNumber } from '@/lib/format';

interface CartItemRowProps {
  item: CartItemDto;
  currencyCode: string;
  imageUrl?: string;
  isAr: boolean;
  locale: string;
  isBusy: boolean;
  disabled: boolean;
  onUpdateQuantity: (productId: string, nextQuantity: number, variantId?: string | null) => void;
  onRemove: (productId: string, variantId?: string | null) => void;
}

export function CartItemRow({
  item,
  currencyCode,
  imageUrl,
  isAr,
  locale,
  isBusy,
  disabled,
  onUpdateQuantity,
  onRemove,
}: CartItemRowProps) {
  const controlsDisabled = isBusy || disabled;

  return (
    <div className="flex flex-col gap-4 py-4 first:pt-0 last:pb-0 sm:flex-row sm:items-center sm:justify-between">
      <div className="flex min-w-0 flex-1 items-start gap-3.5 sm:items-center sm:gap-4">
        <ProductImage
          src={imageUrl}
          alt={item.productName}
          emptyLabel={isAr ? 'صورة' : 'Item'}
          unavailableLabel={isAr ? 'غير متوفرة' : 'Unavailable'}
          aspectClassName="aspect-square"
          className="size-20 shrink-0 rounded-[var(--radius-control)] p-2 sm:size-22"
        />

        <div className="min-w-0 flex-1 space-y-1">
          <h3 className="text-base font-semibold leading-snug text-foreground">
            {item.productName}
          </h3>
          {item.variantSummary && (
            <p className="text-xs font-medium text-muted-foreground">{item.variantSummary}</p>
          )}

          <div className="flex flex-wrap items-center gap-x-3 gap-y-1 text-xs text-muted-foreground">
            <span className="tabular-nums">
              {isAr ? 'سعر الوحدة:' : 'Unit:'}{' '}
              <span className="font-medium text-foreground">
                {formatMoneyAmount(item.unitPrice, locale, currencyCode)}{' '}
                <bdi dir="ltr">{currencyCode}</bdi>
              </span>
            </span>
            {item.sku && (
              <bdi dir="ltr" className="font-mono">
                SKU: <span>{item.sku}</span>
              </bdi>
            )}
          </div>

          {!item.isAvailable && (
            <div className="pt-1">
              <Badge variant="warning" className="gap-1 text-[11px]">
                <AlertTriangle className="size-3" aria-hidden="true" />
                <span>{isAr ? 'غير متوفر حالياً' : 'Unavailable'}</span>
              </Badge>
            </div>
          )}
        </div>
      </div>

      <div className="flex items-center justify-between gap-3 border-t border-border/50 pt-3 sm:justify-end sm:border-t-0 sm:pt-0">
        <div
          className="inline-flex items-center rounded-[var(--radius-control)] border border-border bg-well/60 p-0.5"
          role="group"
          aria-label={isAr ? `كمية ${item.productName}` : `Quantity for ${item.productName}`}
        >
          <Button
            type="button"
            size="icon"
            variant="ghost"
            className="size-8 rounded-[calc(var(--radius-control)-2px)]"
            disabled={controlsDisabled || item.quantity <= 1}
            aria-label={isAr ? `إنقاص كمية ${item.productName}` : `Decrease quantity of ${item.productName}`}
            onClick={() => onUpdateQuantity(item.productId, item.quantity - 1, item.variantId)}
          >
            <Minus className="size-3.5" aria-hidden="true" />
          </Button>

          <span
            className="min-w-9 px-2 text-center text-sm font-semibold text-foreground tabular-nums"
            aria-live="polite"
          >
            {formatNumber(item.quantity, locale)}
          </span>

          <Button
            type="button"
            size="icon"
            variant="ghost"
            className="size-8 rounded-[calc(var(--radius-control)-2px)]"
            disabled={controlsDisabled}
            aria-label={isAr ? `زيادة كمية ${item.productName}` : `Increase quantity of ${item.productName}`}
            onClick={() => onUpdateQuantity(item.productId, item.quantity + 1, item.variantId)}
          >
            <Plus className="size-3.5" aria-hidden="true" />
          </Button>
        </div>

        <div className="min-w-[5.5rem] text-end">
          <p className="text-sm font-bold text-primary tabular-nums sm:text-base">
            {formatMoneyAmount(item.lineTotal, locale, currencyCode)}{' '}
            <bdi dir="ltr" className="text-[11px] font-semibold text-muted-foreground">
              {currencyCode}
            </bdi>
          </p>
        </div>

        <Button
          type="button"
          size="icon"
          variant="ghost"
          className="size-9 shrink-0 text-foreground hover:bg-destructive/10 hover:text-destructive"
          disabled={controlsDisabled}
          aria-label={isAr ? `حذف ${item.productName}` : `Remove ${item.productName}`}
          onClick={() => onRemove(item.productId, item.variantId)}
        >
          <Trash2 className="size-4" aria-hidden="true" />
        </Button>
      </div>
    </div>
  );
}
