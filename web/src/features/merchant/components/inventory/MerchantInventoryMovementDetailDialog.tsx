import type { MerchantInventoryMovementDto } from '@/api/contracts';
import {
  Dialog,
  DialogContent,
  DialogDescription,
  DialogHeader,
  DialogTitle,
} from '@/components/ui/dialog';
import { formatDateTime } from '@/lib/format';
import {
  formatSignedDelta,
  getOperationPresentation,
} from '../../hooks/useMerchantInventoryMovementsData';
import { getDeliveryFailureReasonLabel } from '../merchant-labels';

interface MerchantInventoryMovementDetailDialogProps {
  isAr: boolean;
  locale: string;
  selectedMovement: MerchantInventoryMovementDto | null;
  onClose: () => void;
}

export function MerchantInventoryMovementDetailDialog({
  isAr,
  locale,
  selectedMovement,
  onClose,
}: MerchantInventoryMovementDetailDialogProps) {
  return (
    <Dialog
      open={Boolean(selectedMovement)}
      onOpenChange={open => {
        if (!open) onClose();
      }}
    >
      <DialogContent className="rf-merchant-portal sm:max-w-lg">
        <DialogHeader>
          <DialogTitle>{isAr ? 'تفاصيل حركة المخزون' : 'Inventory Movement Details'}</DialogTitle>
          <DialogDescription>
            {isAr
              ? 'سجل تاريخي غير قابل للتعديل من دفتر المخزون الفعلي.'
              : 'Immutable operational ledger entry.'}
          </DialogDescription>
        </DialogHeader>
        {selectedMovement && (
          <dl className="grid grid-cols-2 gap-3 text-xs">
            <div>
              <dt className="text-muted-foreground">{isAr ? 'المنتج' : 'Product'}</dt>
              <dd className="mt-0.5 font-semibold text-foreground">
                {selectedMovement.productName}
                {selectedMovement.variantSummary && (
                  <span className="block text-xs font-normal text-muted-foreground">
                    {selectedMovement.variantSummary}
                  </span>
                )}
              </dd>
            </div>
            <div>
              <dt className="text-muted-foreground">SKU</dt>
              <dd className="mt-0.5 font-mono text-foreground">{selectedMovement.variantSku ?? selectedMovement.sku ?? '—'}</dd>
            </div>
            <div>
              <dt className="text-muted-foreground">{isAr ? 'العملية' : 'Operation'}</dt>
              <dd className="mt-0.5 font-semibold text-foreground">
                {getOperationPresentation(selectedMovement.operationType, isAr).label}
              </dd>
            </div>
            <div>
              <dt className="text-muted-foreground">{isAr ? 'التاريخ' : 'Occurred At'}</dt>
              <dd className="mt-0.5 text-foreground">
                {formatDateTime(new Date(selectedMovement.occurredAtUtc), locale, {
                  dateStyle: 'medium',
                  timeStyle: 'short',
                })}
              </dd>
            </div>
            <div>
              <dt className="text-muted-foreground">{isAr ? 'تغير الفعلي (On-Hand)' : 'On-Hand Delta'}</dt>
              <dd className="mt-0.5 font-mono font-bold text-foreground">
                <bdi dir="ltr">{formatSignedDelta(selectedMovement.onHandDelta, locale)}</bdi>
              </dd>
            </div>
            <div>
              <dt className="text-muted-foreground">{isAr ? 'تغير المحجوز (Reserved)' : 'Reserved Delta'}</dt>
              <dd className="mt-0.5 font-mono text-foreground">
                <bdi dir="ltr">{formatSignedDelta(selectedMovement.reservedDelta, locale)}</bdi>
              </dd>
            </div>
            <div>
              <dt className="text-muted-foreground">{isAr ? 'الطلب المرتبط' : 'Related Order'}</dt>
              <dd className="mt-0.5 font-mono text-foreground">
                {selectedMovement.orderNumber ?? '—'}
              </dd>
            </div>
            <div>
              <dt className="text-muted-foreground">{isAr ? 'المسؤول' : 'Actor'}</dt>
              <dd className="mt-0.5 text-foreground">
                {selectedMovement.actorDisplayName ?? (isAr ? 'النظام / غير محدد' : 'System / Unspecified')}
              </dd>
            </div>
            {selectedMovement.reasonCode && (
              <div className="col-span-2">
                <dt className="text-muted-foreground">{isAr ? 'السبب' : 'Reason'}</dt>
                <dd className="mt-0.5 text-foreground">
                  {getDeliveryFailureReasonLabel(selectedMovement.reasonCode, isAr) ?? '—'}
                </dd>
              </div>
            )}
            {selectedMovement.note && (
              <div className="col-span-2">
                <dt className="text-muted-foreground">{isAr ? 'ملاحظة' : 'Note'}</dt>
                <dd className="mt-0.5 rounded bg-well/60 p-2 text-foreground">{selectedMovement.note}</dd>
              </div>
            )}
          </dl>
        )}
      </DialogContent>
    </Dialog>
  );
}
