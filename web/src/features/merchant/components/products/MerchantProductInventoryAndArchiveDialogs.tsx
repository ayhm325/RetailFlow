import type { FormEvent } from 'react';
import type { ApiError } from '@/api/client';
import type { MerchantProductDto } from '@/api/contracts';
import { ApiErrorBanner } from '@/components/shared/ApiErrorBanner';
import { Button } from '@/components/ui/button';
import {
  Dialog,
  DialogContent,
  DialogDescription,
  DialogFooter,
  DialogHeader,
  DialogTitle,
} from '@/components/ui/dialog';
import { Label } from '@/components/ui/label';
import { NumericInput } from '@/components/ui/numeric-input';
import { formatNumber } from '@/lib/format';

interface MerchantProductInventoryAndArchiveDialogsProps {
  isAr: boolean;
  locale: string;
  inventoryTarget: MerchantProductDto | null;
  inventoryOnHandInput: string;
  inventorySubmitting: boolean;
  inventoryApiError: ApiError | null;
  inventoryValidationError: string | null;
  archiveTarget: MerchantProductDto | null;
  archiveSubmitting: boolean;
  onCloseInventory: () => void;
  onInventoryOnHandInputChange: (value: string) => void;
  onSubmitInventory: (e: FormEvent) => void;
  onCloseArchive: () => void;
  onConfirmArchive: () => void;
}

export function MerchantProductInventoryAndArchiveDialogs({
  isAr,
  locale,
  inventoryTarget,
  inventoryOnHandInput,
  inventorySubmitting,
  inventoryApiError,
  inventoryValidationError,
  archiveTarget,
  archiveSubmitting,
  onCloseInventory,
  onInventoryOnHandInputChange,
  onSubmitInventory,
  onCloseArchive,
  onConfirmArchive,
}: MerchantProductInventoryAndArchiveDialogsProps) {
  return (
    <>
      <Dialog
        open={Boolean(inventoryTarget)}
        onOpenChange={open => {
          if (!open && !inventorySubmitting) onCloseInventory();
        }}
      >
        <DialogContent className="rf-merchant-portal">
          <DialogHeader>
            <DialogTitle>
              {isAr ? 'تحديث المخزون الفعلي' : 'Update On-Hand Inventory'}
            </DialogTitle>
            <DialogDescription>
              {inventoryTarget && (
                <>
                  {inventoryTarget.name}
                  {inventoryTarget.sku ? (
                    <>
                      {' • '}
                      <bdi dir="ltr" className="font-mono">
                        {inventoryTarget.sku}
                      </bdi>
                    </>
                  ) : null}
                </>
              )}
            </DialogDescription>
          </DialogHeader>

          {inventoryTarget && (
            <form onSubmit={onSubmitInventory} className="space-y-4" noValidate>
              {inventoryApiError && <ApiErrorBanner error={inventoryApiError} />}

              <div className="grid grid-cols-3 gap-2 rounded-[var(--radius-control)] bg-well p-3 text-center text-xs">
                <div>
                  <div className="text-muted-foreground">
                    {isAr ? 'الفعلي الحالي' : 'Current On Hand'}
                  </div>
                  <div className="mt-1 text-base font-bold text-foreground">
                    {formatNumber(inventoryTarget.onHand, locale)}
                  </div>
                </div>
                <div>
                  <div className="text-muted-foreground">
                    {isAr ? 'المحجوز للطلبات' : 'Reserved'}
                  </div>
                  <div className="mt-1 text-base font-bold text-foreground">
                    {formatNumber(inventoryTarget.reserved, locale)}
                  </div>
                </div>
                <div>
                  <div className="text-muted-foreground">
                    {isAr ? 'المتاح للبيع' : 'Available'}
                  </div>
                  <div className="mt-1 text-base font-bold text-ok-ink">
                    {formatNumber(
                      Math.max(0, inventoryTarget.onHand - inventoryTarget.reserved),
                      locale
                    )}
                  </div>
                </div>
              </div>

              <div className="space-y-1.5">
                <Label htmlFor="mInvOnHand">
                  {isAr ? 'الكمية الفعلية الجديدة' : 'New On-Hand Quantity'}
                </Label>
                <NumericInput
                  id="mInvOnHand"
                  allowDecimal={false}
                  value={inventoryOnHandInput}
                  onValueChange={onInventoryOnHandInputChange}
                  disabled={inventorySubmitting}
                  aria-invalid={Boolean(inventoryValidationError)}
                  aria-describedby={inventoryValidationError ? 'mInvOnHandError' : undefined}
                />
                <p className="text-xs text-muted-foreground">
                  {isAr
                    ? `الحد الأدنى المسموح به حالياً: ${formatNumber(inventoryTarget.reserved, locale)} (بسبب الحجوزات النشطة).`
                    : `Minimum permitted quantity: ${formatNumber(inventoryTarget.reserved, locale)} (active reservations).`}
                </p>
                {inventoryValidationError && (
                  <p
                    id="mInvOnHandError"
                    role="alert"
                    className="text-xs font-medium text-destructive"
                  >
                    {inventoryValidationError}
                  </p>
                )}
              </div>

              <DialogFooter>
                <Button
                  type="button"
                  variant="outline"
                  disabled={inventorySubmitting}
                  onClick={onCloseInventory}
                >
                  {isAr ? 'إلغاء' : 'Cancel'}
                </Button>
                <Button type="submit" disabled={inventorySubmitting}>
                  {inventorySubmitting
                    ? isAr
                      ? 'جارٍ التحديث...'
                      : 'Updating...'
                    : isAr
                      ? 'حفظ المخزون'
                      : 'Update Inventory'}
                </Button>
              </DialogFooter>
            </form>
          )}
        </DialogContent>
      </Dialog>

      <Dialog
        open={Boolean(archiveTarget)}
        onOpenChange={open => {
          if (!open && !archiveSubmitting) onCloseArchive();
        }}
      >
        <DialogContent className="rf-merchant-portal">
          <DialogHeader>
            <DialogTitle>
              {isAr ? 'تأكيد أرشفة المنتج' : 'Confirm Product Archival'}
            </DialogTitle>
            <DialogDescription>
              {archiveTarget &&
                (isAr
                  ? `سيتم إخفاء المنتج «${archiveTarget.name}» من واجهة المتجر العامة وتعطيل إتمام شرائه في سلال التسوق الحالية.`
                  : `Archiving "${archiveTarget.name}" removes it from the public storefront and marks existing cart items unavailable for checkout.`)}
            </DialogDescription>
          </DialogHeader>
          <DialogFooter>
            <Button
              type="button"
              variant="outline"
              disabled={archiveSubmitting}
              onClick={onCloseArchive}
            >
              {isAr ? 'إلغاء' : 'Cancel'}
            </Button>
            <Button
              type="button"
              variant="destructive"
              disabled={archiveSubmitting}
              onClick={onConfirmArchive}
            >
              {archiveSubmitting
                ? isAr
                  ? 'جارٍ الأرشفة...'
                  : 'Archiving...'
                : isAr
                  ? 'تأكيد الأرشفة'
                  : 'Confirm Archive'}
            </Button>
          </DialogFooter>
        </DialogContent>
      </Dialog>
    </>
  );
}
