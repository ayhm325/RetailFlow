import { Boxes, Edit3, ImagePlus, Layers } from 'lucide-react';
import { ProductStatus, type MerchantProductDto } from '@/api/contracts';
import { Button } from '@/components/ui/button';

export interface MerchantProductActionsProps {
  product: MerchantProductDto;
  isAr: boolean;
  isBusy: boolean;
  onEdit: (product: MerchantProductDto) => void;
  onUpdateInventory: (product: MerchantProductDto) => void;
  onManageVariants?: (product: MerchantProductDto) => void;
  onManageMedia: (product: MerchantProductDto) => void;
  onTransitionStatus: (product: MerchantProductDto, action: 'publish' | 'draft') => void;
  onArchive: (product: MerchantProductDto) => void;
}

export function MerchantProductActions({
  product,
  isAr,
  isBusy,
  onEdit,
  onUpdateInventory,
  onManageVariants,
  onManageMedia,
  onTransitionStatus,
  onArchive,
}: MerchantProductActionsProps) {
  return (
    <div className="flex flex-wrap items-center gap-1 sm:max-w-[240px]">
      <Button size="sm" variant="outline" className="h-7 min-h-7 px-2 text-[11px]" specularProps={{ webgl: false }} disabled={isBusy} onClick={() => onEdit(product)}>
        <Edit3 className="size-3 shrink-0" aria-hidden="true" />
        <span>{isAr ? 'تعديل' : 'Edit'}</span>
      </Button>
      {!product.hasVariants && (
        <Button size="sm" variant="secondary" className="h-7 min-h-7 px-2 text-[11px]" specularProps={{ webgl: false }} disabled={isBusy} onClick={() => onUpdateInventory(product)}>
          <Boxes className="size-3 shrink-0" aria-hidden="true" />
          <span>{isAr ? 'المخزون' : 'Stock'}</span>
        </Button>
      )}
      {onManageVariants && (
        <Button size="sm" variant="secondary" className="h-7 min-h-7 px-2 text-[11px]" specularProps={{ webgl: false }} disabled={isBusy} onClick={() => onManageVariants(product)}>
          <Layers className="size-3 shrink-0" aria-hidden="true" />
          <span>{isAr ? 'المتغيرات' : 'Variants'}</span>
        </Button>
      )}
      <Button size="sm" variant="outline" className="h-7 min-h-7 px-2 text-[11px]" specularProps={{ webgl: false }} disabled={isBusy} onClick={() => onManageMedia(product)}>
        <ImagePlus className="size-3 shrink-0" aria-hidden="true" />
        <span>{isAr ? 'الصور' : 'Media'}</span>
      </Button>
      {product.status === ProductStatus.Draft && (
        <Button size="sm" className="h-7 min-h-7 px-2 text-[11px]" specularProps={{ webgl: false }} disabled={isBusy} onClick={() => onTransitionStatus(product, 'publish')}>
          {isAr ? 'نشر' : 'Publish'}
        </Button>
      )}
      {(product.status === ProductStatus.Published || product.status === ProductStatus.Archived) && (
        <Button size="sm" variant="outline" className="h-7 min-h-7 px-2 text-[11px]" specularProps={{ webgl: false }} disabled={isBusy} onClick={() => onTransitionStatus(product, 'draft')}>
          {isAr ? 'لمسودة' : 'Draft'}
        </Button>
      )}
      {product.status !== ProductStatus.Archived && (
        <Button
          size="sm"
          variant="outline"
          specularProps={{ webgl: false }}
          className="h-7 min-h-7 border-[var(--merchant-danger-border)] px-2 text-[11px] text-[var(--merchant-danger)] hover:bg-[var(--merchant-danger-soft)] hover:text-[var(--merchant-danger)]"
          disabled={isBusy}
          onClick={() => onArchive(product)}
        >
          {isAr ? 'أرشفة' : 'Archive'}
        </Button>
      )}
    </div>
  );
}
