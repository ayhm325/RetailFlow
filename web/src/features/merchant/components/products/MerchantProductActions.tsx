import { Boxes, Edit3, ImagePlus } from 'lucide-react';
import { ProductStatus, type MerchantProductDto } from '@/api/contracts';
import { Button } from '@/components/ui/button';

export interface MerchantProductActionsProps {
  product: MerchantProductDto;
  isAr: boolean;
  isBusy: boolean;
  onEdit: (product: MerchantProductDto) => void;
  onUpdateInventory: (product: MerchantProductDto) => void;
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
  onManageMedia,
  onTransitionStatus,
  onArchive,
}: MerchantProductActionsProps) {
  return (
    <div className="flex flex-wrap items-center gap-1.5">
      <Button size="sm" variant="outline" disabled={isBusy} onClick={() => onEdit(product)}>
        <Edit3 className="size-3.5" aria-hidden="true" />
        <span>{isAr ? 'تعديل' : 'Edit'}</span>
      </Button>
      <Button size="sm" variant="secondary" disabled={isBusy} onClick={() => onUpdateInventory(product)}>
        <Boxes className="size-3.5" aria-hidden="true" />
        <span>{isAr ? 'تحديث المخزون' : 'Inventory'}</span>
      </Button>
      <Button size="sm" variant="outline" disabled={isBusy} onClick={() => onManageMedia(product)}>
        <ImagePlus className="size-3.5" aria-hidden="true" />
        <span>{isAr ? 'الصور' : 'Media'}</span>
      </Button>
      {product.status === ProductStatus.Draft && (
        <Button size="sm" disabled={isBusy} onClick={() => onTransitionStatus(product, 'publish')}>
          {isAr ? 'نشر' : 'Publish'}
        </Button>
      )}
      {(product.status === ProductStatus.Published || product.status === ProductStatus.Archived) && (
        <Button size="sm" variant="outline" disabled={isBusy} onClick={() => onTransitionStatus(product, 'draft')}>
          {isAr ? 'تحويل لمسودة' : 'Move to Draft'}
        </Button>
      )}
      {product.status !== ProductStatus.Archived && (
        <Button
          size="sm"
          variant="ghost"
          className="text-destructive hover:bg-destructive/10 hover:text-destructive"
          disabled={isBusy}
          onClick={() => onArchive(product)}
        >
          {isAr ? 'أرشفة' : 'Archive'}
        </Button>
      )}
    </div>
  );
}
