import { Package } from 'lucide-react';
import {
  BulkCatalogStateTarget,
  ProductStatus,
  type MerchantPagedProductsDto,
} from '@/api/contracts';
import { Button } from '@/components/ui/button';
import { MerchantKpiCard } from '../shared/MerchantKpiCard';

export function MerchantProductKpiGrid({
  productsPage,
  loadingProducts,
  isAr,
}: {
  productsPage: MerchantPagedProductsDto;
  loadingProducts: boolean;
  isAr: boolean;
}) {
  return (
    <div className="grid grid-cols-1 gap-3 sm:grid-cols-3">
      <MerchantKpiCard
        label={isAr ? 'إجمالي المنتجات المطابقة' : 'Matching Products'}
        numericValue={productsPage.totalCount}
        icon={Package}
        loading={loadingProducts && !productsPage}
      />
      <MerchantKpiCard
        label={isAr ? 'منشور في هذه الصفحة' : 'Published on Page'}
        numericValue={productsPage.items.filter(p => p.status === ProductStatus.Published).length}
        icon={Package}
        loading={loadingProducts && !productsPage}
      />
      <MerchantKpiCard
        label={isAr ? 'إجمالي الوحدات المتاحة (الصفحة)' : 'On-Hand Units (Page)'}
        numericValue={productsPage.items.reduce((sum, p) => sum + (p.onHand ?? 0), 0)}
        icon={Package}
        loading={loadingProducts && !productsPage}
      />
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
      className="mx-4 mb-3 flex flex-wrap items-center justify-between gap-2 rounded-[var(--radius-control)] border border-primary/30 bg-primary/5 px-3 py-2 sm:mx-6"
    >
      <span className="text-xs font-semibold text-foreground">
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
