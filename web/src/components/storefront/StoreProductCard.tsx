import { Check, CheckCircle2, ShoppingBag, XCircle } from 'lucide-react';
import type { CatalogProductSummaryDto } from '@/api/contracts';
import { ProductImage } from '@/components/shared/ProductImage';
import { Badge } from '@/components/ui/badge';
import { Button } from '@/components/ui/button';
import { formatMoneyAmount } from '@/lib/format';

interface StoreProductCardProps {
  item: CatalogProductSummaryDto;
  isAr: boolean;
  locale: string;
  isAdding: boolean;
  isRecentlyAdded: boolean;
  onOpenDetails: (productId: string) => void;
  onAddToCart: (productId: string) => void;
}

export function StoreProductCard({
  item,
  isAr,
  locale,
  isAdding,
  isRecentlyAdded,
  onOpenDetails,
  onAddToCart,
}: StoreProductCardProps) {
  return (
    <article className="group rf-specular-interactive flex flex-col justify-between overflow-hidden rounded-[var(--radius-card)] border border-border bg-card">
      <div>
        <button
          type="button"
          onClick={() => onOpenDetails(item.id)}
          className="relative block w-full cursor-pointer overflow-hidden text-start outline-none"
          aria-label={isAr ? `عرض تفاصيل ${item.name}` : `View details for ${item.name}`}
        >
          <ProductImage
            src={item.primaryImageUrl}
            alt={item.name}
            emptyLabel={isAr ? 'لا توجد صورة' : 'No image'}
            unavailableLabel={isAr ? 'تعذر تحميل الصورة' : 'Image unavailable'}
            eyebrow={item.categoryName}
            aspectClassName="aspect-[4/3] sm:aspect-[4/5]"
            className="rounded-none border-0 border-b border-border/70"
            imageClassName="transition-transform duration-500 ease-out group-hover:scale-[1.03] motion-reduce:group-hover:scale-100"
          />

          {!item.isAvailable && (
            <div className="pointer-events-none absolute top-3 start-3">
              <Badge variant="warning" className="gap-1 bg-card/95 shadow-xs backdrop-blur-xs">
                <XCircle className="size-3" aria-hidden="true" />
                {isAr ? 'غير متوفر' : 'Out of Stock'}
              </Badge>
            </div>
          )}
        </button>

        <div className="space-y-1.5 px-3.5 pt-3 pb-2.5 sm:space-y-2 sm:px-4 sm:pt-4 sm:pb-3">
          <div className="flex items-center justify-between gap-2">
            <span className="truncate text-[11px] font-semibold tracking-wider text-accent uppercase">
              {item.categoryName}
            </span>
            {item.isAvailable && (
              <span className="inline-flex shrink-0 items-center gap-1 text-[11px] font-medium text-ok-ink">
                <CheckCircle2 className="size-3" aria-hidden="true" />
                {isAr ? 'متوفر' : 'In Stock'}
              </span>
            )}
          </div>

          <h2 className="line-clamp-2 text-base font-semibold leading-snug text-foreground">
            <button
              type="button"
              onClick={() => onOpenDetails(item.id)}
              className="cursor-pointer text-start transition-colors hover:text-primary"
            >
              {item.name}
            </button>
          </h2>

          <p className="text-lg font-bold tracking-tight text-primary tabular-nums">
            {formatMoneyAmount(item.price, locale, item.currencyCode)}{' '}
            <bdi dir="ltr" className="text-xs font-semibold text-muted-foreground">
              {item.currencyCode}
            </bdi>
          </p>
        </div>
      </div>

      <div className="flex items-center gap-2 border-t border-border/60 bg-well/30 px-3.5 py-2.5 sm:px-4 sm:py-3">
        <Button
          type="button"
          size="sm"
          variant="outline"
          className="flex-1 bg-card"
          onClick={() => onOpenDetails(item.id)}
        >
          {isAr ? 'التفاصيل' : 'Details'}
        </Button>

        <Button
          type="button"
          size="sm"
          className="flex-1 gap-1.5"
          disabled={!item.isAvailable || isAdding}
          onClick={() => onAddToCart(item.id)}
        >
          {isRecentlyAdded ? (
            <>
              <Check className="size-3.5" aria-hidden="true" />
              <span>{isAr ? 'تمت الإضافة' : 'Added'}</span>
            </>
          ) : (
            <>
              <ShoppingBag className="size-3.5" aria-hidden="true" />
              <span>
                {isAdding
                  ? isAr
                    ? 'جارٍ الإضافة...'
                    : 'Adding...'
                  : isAr
                    ? 'أضف للسلة'
                    : 'Add to Cart'}
              </span>
            </>
          )}
        </Button>
      </div>
    </article>
  );
}
