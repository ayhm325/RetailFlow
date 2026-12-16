import { ChevronLeft, ChevronRight } from 'lucide-react';
import { Button } from '@/components/ui/button';
import { useAppPreferences } from '@/lib/app-preferences';
import { formatNumber } from '@/lib/format';

export interface MerchantPaginationProps {
  page: number;
  totalPages: number;
  totalCount?: number;
  loading?: boolean;
  onPageChange: (nextPage: number) => void;
  className?: string;
}

/**
 * Shared RTL-aware pagination bar for Merchant tables and lists.
 */
export function MerchantPagination({
  page,
  totalPages,
  totalCount,
  loading = false,
  onPageChange,
  className = '',
}: MerchantPaginationProps) {
  const { isAr, locale } = useAppPreferences();

  if (totalPages <= 1 && (totalCount === undefined || totalCount === 0)) {
    return null;
  }

  const safeTotalPages = Math.max(1, totalPages);
  const canPrev = page > 1 && !loading;
  const canNext = page < safeTotalPages && !loading;

  return (
    <nav
      aria-label={isAr ? 'ترقيم الصفحات' : 'Pagination'}
      data-slot="merchant-pagination"
      className={`flex flex-wrap items-center justify-between gap-3 border-t border-border pt-3 text-xs text-muted-foreground ${className}`.trim()}
    >
      <div className="flex flex-wrap items-center gap-2">
        <span>
          {isAr
            ? `صفحة ${formatNumber(page, locale)} من ${formatNumber(safeTotalPages, locale)}`
            : `Page ${formatNumber(page, locale)} of ${formatNumber(safeTotalPages, locale)}`}
        </span>
        {typeof totalCount === 'number' && (
          <span className="text-muted-foreground/80">
            •{' '}
            {isAr
              ? `إجمالي السجلات: ${formatNumber(totalCount, locale)}`
              : `${formatNumber(totalCount, locale)} total`}
          </span>
        )}
      </div>

      {safeTotalPages > 1 && (
        <div className="flex items-center gap-2">
          <Button
            type="button"
            size="sm"
            variant="outline"
            disabled={!canPrev}
            onClick={() => onPageChange(page - 1)}
          >
            <ChevronLeft className="size-3.5 rtl:rotate-180" aria-hidden="true" />
            <span>{isAr ? 'السابق' : 'Previous'}</span>
          </Button>
          <Button
            type="button"
            size="sm"
            variant="outline"
            disabled={!canNext}
            onClick={() => onPageChange(page + 1)}
          >
            <span>{isAr ? 'التالي' : 'Next'}</span>
            <ChevronRight className="size-3.5 rtl:rotate-180" aria-hidden="true" />
          </Button>
        </div>
      )}
    </nav>
  );
}
