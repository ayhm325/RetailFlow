import type { FormEvent } from 'react';
import type { ApiError } from '@/api/client';
import type { MerchantDeliveryZoneDto } from '@/api/contracts';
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
import { Input } from '@/components/ui/input';
import { Label } from '@/components/ui/label';
import { NumericInput } from '@/components/ui/numeric-input';
import {
  Select,
  SelectContent,
  SelectItem,
  SelectTrigger,
  SelectValue,
} from '@/components/ui/select';
import { formatNumber } from '@/lib/format';

interface MerchantDeliveryZoneDialogsProps {
  isAr: boolean;
  locale: string;
  currencyCode: string | null;
  modalMode: 'create' | 'edit' | null;
  zoneName: string;
  zoneFlatFee: string;
  zoneIsEnabled: 'true' | 'false';
  validationError: string | null;
  formApiError: ApiError | null;
  submitting: boolean;
  onZoneNameChange: (value: string) => void;
  onZoneFlatFeeChange: (value: string) => void;
  onZoneIsEnabledChange: (value: 'true' | 'false') => void;
  onClearValidationError: () => void;
  onCloseModal: () => void;
  onSubmit: (e: FormEvent) => void;
  deleteTarget: MerchantDeliveryZoneDto | null;
  deleting: boolean;
  deleteError: ApiError | null;
  onCloseDelete: () => void;
  onConfirmDelete: () => void;
}

export function MerchantDeliveryZoneDialogs({
  isAr,
  locale,
  currencyCode,
  modalMode,
  zoneName,
  zoneFlatFee,
  zoneIsEnabled,
  validationError,
  formApiError,
  submitting,
  onZoneNameChange,
  onZoneFlatFeeChange,
  onZoneIsEnabledChange,
  onClearValidationError,
  onCloseModal,
  onSubmit,
  deleteTarget,
  deleting,
  deleteError,
  onCloseDelete,
  onConfirmDelete,
}: MerchantDeliveryZoneDialogsProps) {
  return (
    <>
      <Dialog
        open={Boolean(modalMode)}
        onOpenChange={open => {
          if (!open) onCloseModal();
        }}
      >
        <DialogContent className="rf-merchant-portal max-h-[90vh] overflow-y-auto">
          <DialogHeader>
            <DialogTitle>
              {modalMode === 'edit'
                ? isAr
                  ? 'تعديل منطقة التوصيل'
                  : 'Edit Delivery Zone'
                : isAr
                  ? 'إضافة منطقة توصيل'
                  : 'Create Delivery Zone'}
            </DialogTitle>
            <DialogDescription>
              {isAr
                ? 'حدد اسم المنطقة، الرسوم الثابتة وفق دقة عملة المتجر، وحالة إتاحتها للعملاء.'
                : 'Configure the zone name, flat delivery fee matching store currency precision, and enabled status.'}
            </DialogDescription>
          </DialogHeader>

          <form onSubmit={onSubmit} className="space-y-3.5" noValidate>
            {formApiError && <ApiErrorBanner error={formApiError} />}

            <div className="space-y-1.5">
              <Label htmlFor="mZoneName">
                {isAr ? 'اسم المنطقة' : 'Zone Name'}
              </Label>
              <Input
                id="mZoneName"
                value={zoneName}
                onChange={e => onZoneNameChange(e.target.value)}
                maxLength={200}
                disabled={submitting}
                className="min-h-11 sm:min-h-9"
                required
              />
            </div>

            <div className="grid grid-cols-1 gap-3 sm:grid-cols-2">
              <div className="space-y-1.5">
                <Label htmlFor="mZoneFee">
                  {isAr ? 'رسوم التوصيل الثابتة' : 'Flat Fee'}
                  {currencyCode ? ` (${currencyCode})` : ''}
                </Label>
                <NumericInput
                  id="mZoneFee"
                  value={zoneFlatFee}
                  onValueChange={val => {
                    onZoneFlatFeeChange(val);
                    if (validationError) onClearValidationError();
                  }}
                  disabled={submitting}
                  aria-invalid={Boolean(validationError)}
                  placeholder="0.00"
                />
              </div>

              <div className="space-y-1.5">
                <Label htmlFor="mZoneEnabled">
                  {isAr ? 'حالة المنطقة' : 'Zone Status'}
                </Label>
                <Select
                  dir={isAr ? 'rtl' : 'ltr'}
                  value={zoneIsEnabled}
                  onValueChange={val => onZoneIsEnabledChange(val as 'true' | 'false')}
                  disabled={submitting}
                >
                  <SelectTrigger id="mZoneEnabled" className="min-h-11 w-full sm:min-h-9">
                    <SelectValue />
                  </SelectTrigger>
                  <SelectContent>
                    <SelectItem value="true">{isAr ? 'مفعّلة' : 'Enabled'}</SelectItem>
                    <SelectItem value="false">{isAr ? 'معطّلة' : 'Disabled'}</SelectItem>
                  </SelectContent>
                </Select>
              </div>
            </div>

            {validationError && (
              <p role="alert" className="text-xs font-medium text-destructive">
                {validationError}
              </p>
            )}

            <p className="rounded-[var(--radius-control)] border border-border bg-well/50 px-3 py-2 text-xs text-muted-foreground">
              {isAr
                ? 'ملاحظة: تسري التغييرات على رسوم التوصيل أو حالة المنطقة على طلبات إتمام الشراء (Checkout) القادمة فقط.'
                : 'Note: Changes to delivery fees or zone status apply to upcoming checkouts only.'}
            </p>

            <DialogFooter className="gap-2">
              <Button
                type="button"
                variant="outline"
                className="min-h-11 sm:min-h-9"
                disabled={submitting}
                onClick={onCloseModal}
              >
                {isAr ? 'إلغاء' : 'Cancel'}
              </Button>
              <Button type="submit" className="min-h-11 sm:min-h-9" disabled={submitting}>
                {submitting
                  ? isAr
                    ? 'جارٍ الحفظ...'
                    : 'Saving...'
                  : modalMode === 'edit'
                    ? isAr
                      ? 'حفظ التعديلات'
                      : 'Save Changes'
                    : isAr
                      ? 'إنشاء المنطقة'
                      : 'Create Zone'}
              </Button>
            </DialogFooter>
          </form>
        </DialogContent>
      </Dialog>

      <Dialog
        open={Boolean(deleteTarget)}
        onOpenChange={open => {
          if (!open && !deleting) {
            onCloseDelete();
          }
        }}
      >
        <DialogContent className="rf-merchant-portal max-h-[90vh] overflow-y-auto">
          <DialogHeader>
            <DialogTitle>{isAr ? 'حذف منطقة التوصيل' : 'Delete Delivery Zone'}</DialogTitle>
            <DialogDescription>
              {deleteTarget && (deleteTarget.orderCount ?? 0) > 0
                ? isAr
                  ? `لا يمكن حذف «${deleteTarget.name}» لأنها مرتبطة بطلبات سابقة (${formatNumber(deleteTarget.orderCount ?? 0, locale)}). قم بتعطيلها بدلاً من الحذف لإيقاف ظهورها في الدفع الجديد.`
                  : `"${deleteTarget.name}" cannot be deleted because it is referenced by ${formatNumber(deleteTarget.orderCount ?? 0, locale)} existing order(s). Disable it instead to exclude it from new checkouts.`
                : isAr
                  ? `هل أنت متأكد من حذف منطقة التوصيل «${deleteTarget?.name ?? ''}»؟ لا يمكن التراجع عن هذا الإجراء.`
                  : `Are you sure you want to delete "${deleteTarget?.name ?? ''}"? This action cannot be undone.`}
            </DialogDescription>
          </DialogHeader>
          {deleteError && <ApiErrorBanner error={deleteError} />}
          <DialogFooter>
            <Button
              type="button"
              variant="outline"
              disabled={deleting}
              onClick={onCloseDelete}
            >
              {isAr ? 'إلغاء' : 'Cancel'}
            </Button>
            <Button
              type="button"
              variant="destructive"
              disabled={deleting || !deleteTarget || (deleteTarget.orderCount ?? 0) > 0}
              onClick={onConfirmDelete}
            >
              {deleting ? (isAr ? 'جارٍ الحذف...' : 'Deleting...') : isAr ? 'تأكيد الحذف' : 'Confirm Delete'}
            </Button>
          </DialogFooter>
        </DialogContent>
      </Dialog>
    </>
  );
}
