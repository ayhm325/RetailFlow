import { Boxes, CheckCircle2, Package } from 'lucide-react';
import {
  BulkCatalogStateTarget,
  ProductStatus,
  type MerchantPagedProductsDto,
} from '@/api/contracts';
import { Button } from '@/components/ui/button';
import { Skeleton } from '@/components/ui/skeleton';
import { useAppPreferences } from '@/lib/app-preferences';
import { formatNumber } from '@/lib/format';

export function MerchantProductKpiGrid({
  productsPage,
  loadingProducts,
  isAr,
}: {
  productsPage: MerchantPagedProductsDto;
  loadingProducts: boolean;
  isAr: boolean;
}) {
  const { locale } = useAppPreferences();
  const publishedOnPage = productsPage.items.filter(p => p.status === ProductStatus.Published).length;
  const onHandOnPage = productsPage.items.reduce((sum, p) => sum + (p.onHand ?? 0), 0);

  const stats = [
    {
      key: 'total',
      label: isAr ? 'إجمالي المنتجات المطابقة' : 'Matching Products',
      value: productsPage.totalCount,
      icon: Package,
      valueClass: 'text-foreground',
      iconClass: 'bg-muted text-foreground',
    },
    {
      key: 'published',
      label: isAr ? 'منشور في هذه الصفحة' : 'Published on Page',
      value: publishedOnPage,
      icon: CheckCircle2,
      valueClass: 'text-[var(--merchant-success)]',
      iconClass: 'bg-[var(--merchant-success-soft)] text-[var(--merchant-success)]',
    },
    {
      key: 'onHand',
      label: isAr ? 'إجمالي الوحدات الفعلية (الصفحة)' : 'On-Hand Units (Page)',
      value: onHandOnPage,
      icon: Boxes,
      valueClass: 'text-foreground',
      iconClass: 'bg-muted text-foreground',
    },
  ];

  return (
    <div
      aria-label={isAr ? 'مؤشرات المنتجات' : 'Products summary metrics'}
      className="grid grid-cols-1 gap-3 sm:grid-cols-3"
    >
      {stats.map(stat => {
        const Icon = stat.icon;
        return (
          <div
            key={stat.key}
            className="flex items-center justify-between gap-3 rounded-[var(--radius-card)] border border-border bg-card px-4 py-3 text-start shadow-[var(--shadow-ambient)]"
          >
            <div className="min-w-0">
              <p className="truncate text-xs font-medium text-muted-foreground">
                {stat.label}
              </p>
              {loadingProducts && !productsPage ? (
                <Skeleton className="mt-1 h-6 w-14" />
              ) : (
                <p className={`mt-0.5 text-xl font-semibold tracking-tight tabular-nums ${stat.valueClass}`}>
                  {formatNumber(stat.value, locale)}
                </p>
              )}
            </div>
            <span className={`inline-flex size-9 shrink-0 items-center justify-center rounded-lg ${stat.iconClass}`}>
              <Icon className="size-4" aria-hidden="true" />
            </span>
          </div>
        );
      })}
    </div>
  );
}

export function MerchantProductBulkBar({
  selectedCount,
  bulkBusy,
  isAr,
  onBulkState,
  onClearSelection,
}: {
  selectedCount: number;
  bulkBusy: boolean;
  isAr: boolean;
  onBulkState: (target: BulkCatalogStateTarget) => void;
  onClearSelection: () => void;
}) {
  if (selectedCount === 0) return null;

  return (
    <div
      role="region"
      aria-label={isAr ? 'إجراءات جماعية للمنتجات' : 'Bulk product actions'}
      className="mx-4 mb-3 flex flex-wrap items-center justify-between gap-2 rounded-[var(--radius-control)] border border-[var(--merchant-primary)]/35 bg-[var(--merchant-primary-soft)] px-3.5 py-2 sm:mx-6"
    >
      <span className="text-xs font-semibold text-foreground tabular-nums">
        {isAr ? `${selectedCount} محدد` : `${selectedCount} selected`}
      </span>
      <div className="flex flex-wrap items-center gap-1.5">
        <Button
          size="sm"
          variant="outline"
          disabled={bulkBusy}
          onClick={() => onBulkState(BulkCatalogStateTarget.Publish)}
        >
          {isAr ? 'نشر المحدد' : 'Bulk Publish'}
        </Button>
        <Button
          size="sm"
          variant="outline"
          disabled={bulkBusy}
          onClick={() => onBulkState(BulkCatalogStateTarget.Draft)}
        >
          {isAr ? 'تحويل لمسودة' : 'Bulk Draft'}
        </Button>
        <Button
          size="sm"
          variant="outline"
          disabled={bulkBusy}
          onClick={() => onBulkState(BulkCatalogStateTarget.Archive)}
        >
          {isAr ? 'أرشفة المحدد' : 'Bulk Archive'}
        </Button>
        <Button
          size="sm"
          variant="ghost"
          disabled={bulkBusy}
          onClick={onClearSelection}
        >
          {isAr ? 'إلغاء التحديد' : 'Clear'}
        </Button>
      </div>
    </div>
  );
}
