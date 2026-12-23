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
    <div className="grid grid-cols-2 gap-1.5 sm:min-w-[232px]">
      <Button size="sm" variant="outline" className="min-h-8 w-full justify-center px-2.5 text-xs" specularProps={{ webgl: false }} disabled={isBusy} onClick={() => onEdit(product)}>
        <Edit3 className="size-3.5 shrink-0" aria-hidden="true" />
        <span>{isAr ? 'تعديل' : 'Edit'}</span>
      </Button>
      {!product.hasVariants && (
        <Button size="sm" variant="secondary" className="min-h-8 w-full justify-center px-2.5 text-xs" specularProps={{ webgl: false }} disabled={isBusy} onClick={() => onUpdateInventory(product)}>
          <Boxes className="size-3.5 shrink-0" aria-hidden="true" />
          <span>{isAr ? 'تحديث المخزون' : 'Inventory'}</span>
        </Button>
      )}
      {onManageVariants && (
        <Button size="sm" variant="secondary" className="min-h-8 w-full justify-center px-2.5 text-xs" specularProps={{ webgl: false }} disabled={isBusy} onClick={() => onManageVariants(product)}>
          <Layers className="size-3.5 shrink-0" aria-hidden="true" />
          <span>{isAr ? 'المتغيرات' : 'Variants'}</span>
        </Button>
      )}
      <Button size="sm" variant="outline" className="min-h-8 w-full justify-center px-2.5 text-xs" specularProps={{ webgl: false }} disabled={isBusy} onClick={() => onManageMedia(product)}>
        <ImagePlus className="size-3.5 shrink-0" aria-hidden="true" />
        <span>{isAr ? 'الصور' : 'Media'}</span>
      </Button>
      {product.status === ProductStatus.Draft && (
        <Button size="sm" className="min-h-8 w-full justify-center px-2.5 text-xs" specularProps={{ webgl: false }} disabled={isBusy} onClick={() => onTransitionStatus(product, 'publish')}>
          {isAr ? 'نشر' : 'Publish'}
        </Button>
      )}
      {(product.status === ProductStatus.Published || product.status === ProductStatus.Archived) && (
        <Button size="sm" variant="outline" className="min-h-8 w-full justify-center px-2.5 text-xs" specularProps={{ webgl: false }} disabled={isBusy} onClick={() => onTransitionStatus(product, 'draft')}>
          {isAr ? 'تحويل لمسودة' : 'Move to Draft'}
        </Button>
      )}
      {product.status !== ProductStatus.Archived && (
        <Button
          size="sm"
          variant="ghost"
          specularProps={{ webgl: false }}
          className="min-h-8 w-full justify-center px-2.5 text-xs text-[var(--merchant-danger)] hover:bg-[var(--merchant-danger-soft)] hover:text-[var(--merchant-danger)]"
          disabled={isBusy}
          onClick={() => onArchive(product)}
        >
          {isAr ? 'أرشفة' : 'Archive'}
        </Button>
      )}
    </div>
  );
}
