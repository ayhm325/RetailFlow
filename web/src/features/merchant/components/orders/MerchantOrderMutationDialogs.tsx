import type { FormEvent } from 'react';
import type { ApiError } from '@/api/client';
import type { OrderDto } from '@/api/contracts';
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
import {
  Select,
  SelectContent,
  SelectItem,
  SelectTrigger,
  SelectValue,
} from '@/components/ui/select';
import { Textarea } from '@/components/ui/textarea';
import { formatNumber } from '@/lib/format';
import { DELIVERY_FAILURE_REASON_OPTIONS } from '../merchant-labels';

interface MerchantOrderMutationDialogsProps {
  isAr: boolean;
  locale: string;
  maxReasonLength: number;
  rejectTarget: OrderDto | null;
  rejectReason: string;
  rejectSubmitting: boolean;
  rejectDialogApiError: ApiError | null;
  rejectValidationError: string | null;
  failTarget: OrderDto | null;
  failReasonCode: string;
  failNote: string;
  failSubmitting: boolean;
  failDialogApiError: ApiError | null;
  failValidationError: string | null;
  onCloseReject: () => void;
  onRejectReasonChange: (value: string) => void;
  onSubmitReject: (e: FormEvent) => void;
  onCloseFail: () => void;
  onFailReasonCodeChange: (value: string) => void;
  onFailNoteChange: (value: string) => void;
  onSubmitDeliveryFailure: (e: FormEvent) => void;
}

export function MerchantOrderMutationDialogs({
  isAr,
  locale,
  maxReasonLength,
  rejectTarget,
  rejectReason,
  rejectSubmitting,
  rejectDialogApiError,
  rejectValidationError,
  failTarget,
  failReasonCode,
  failNote,
  failSubmitting,
  failDialogApiError,
  failValidationError,
  onCloseReject,
  onRejectReasonChange,
  onSubmitReject,
  onCloseFail,
  onFailReasonCodeChange,
  onFailNoteChange,
  onSubmitDeliveryFailure,
}: MerchantOrderMutationDialogsProps) {
  return (
    <>
      <Dialog
        open={Boolean(rejectTarget)}
        onOpenChange={open => {
          if (!open && !rejectSubmitting) onCloseReject();
        }}
      >
        <DialogContent className="rf-merchant-portal">
          <DialogHeader>
            <DialogTitle>
              {isAr ? 'رفض الطلب المعلق' : 'Reject Pending Order'}
            </DialogTitle>
            <DialogDescription>
              {rejectTarget && (
                <>
                  {isAr ? 'سيتم رفض الطلب ' : 'Rejecting order '}
                  <bdi dir="ltr" className="font-mono font-semibold text-foreground">
                    {rejectTarget.orderNumber}
                  </bdi>
                  {isAr
                    ? ' وتحرير المخزون المحجوز فوراً. يجب توضيح سبب الرفض.'
                    : ' will release its reserved stock immediately. A rejection reason is required.'}
                </>
              )}
            </DialogDescription>
          </DialogHeader>

          <form onSubmit={onSubmitReject} className="space-y-4" noValidate>
            {rejectDialogApiError && <ApiErrorBanner error={rejectDialogApiError} />}

            <div className="space-y-1.5">
              <div className="flex items-center justify-between gap-2">
                <Label htmlFor="rejectOrderReason">
                  {isAr ? 'سبب الرفض' : 'Rejection Reason'}
                </Label>
                <span className="text-xs text-muted-foreground">
                  {formatNumber(rejectReason.trim().length, locale)} /{' '}
                  {formatNumber(maxReasonLength, locale)}
                </span>
              </div>
              <Textarea
                id="rejectOrderReason"
                value={rejectReason}
                onChange={e => onRejectReasonChange(e.target.value)}
                maxLength={maxReasonLength + 20}
                disabled={rejectSubmitting}
                aria-invalid={Boolean(rejectValidationError)}
                aria-describedby={rejectValidationError ? 'rejectOrderReasonError' : undefined}
                placeholder={
                  isAr
                    ? 'مثال: نفاد الكمية المطلوبة أو تعذر التوصيل للعنوان المذكور...'
                    : 'e.g. Requested item damaged during inspection or address outside service boundary...'
                }
                required
              />
              {rejectValidationError && (
                <p
                  id="rejectOrderReasonError"
                  role="alert"
                  className="text-xs font-medium text-destructive"
                >
                  {rejectValidationError}
                </p>
              )}
            </div>

            <DialogFooter>
              <Button
                type="button"
                variant="outline"
                disabled={rejectSubmitting}
                onClick={onCloseReject}
              >
                {isAr ? 'تراجع' : 'Cancel'}
              </Button>
              <Button type="submit" variant="destructive" disabled={rejectSubmitting}>
                {rejectSubmitting
                  ? isAr
                    ? 'جارٍ الرفض...'
                    : 'Rejecting...'
                  : isAr
                    ? 'تأكيد الرفض'
                    : 'Confirm Rejection'}
              </Button>
            </DialogFooter>
          </form>
        </DialogContent>
      </Dialog>

      <Dialog
        open={Boolean(failTarget)}
        onOpenChange={open => {
          if (!open && !failSubmitting) onCloseFail();
        }}
      >
        <DialogContent className="rf-merchant-portal">
          <DialogHeader>
            <DialogTitle>
              {isAr ? 'تسجيل تعذر التوصيل' : 'Record Delivery Failure'}
            </DialogTitle>
            <DialogDescription>
              {failTarget && (
                <>
                  {isAr
                    ? 'حدد رمز السبب المعتمد لتعذر توصيل الطلب '
                    : 'Select an authoritative failure reason for order '}
                  <bdi dir="ltr" className="font-mono font-semibold text-foreground">
                    {failTarget.orderNumber}
                  </bdi>
                  .
                </>
              )}
            </DialogDescription>
          </DialogHeader>

          <form onSubmit={onSubmitDeliveryFailure} className="space-y-4" noValidate>
            {failDialogApiError && <ApiErrorBanner error={failDialogApiError} />}

            <div className="space-y-1.5">
              <Label htmlFor="failReasonSelect">
                {isAr ? 'سبب تعذر التوصيل' : 'Failure Reason'}
              </Label>
              <Select
                dir={isAr ? 'rtl' : 'ltr'}
                value={failReasonCode}
                onValueChange={onFailReasonCodeChange}
                disabled={failSubmitting}
              >
                <SelectTrigger id="failReasonSelect" className="w-full">
                  <SelectValue />
                </SelectTrigger>
                <SelectContent>
                  {DELIVERY_FAILURE_REASON_OPTIONS.map(opt => (
                    <SelectItem key={opt.code} value={String(opt.code)}>
                      {isAr ? opt.labelAr : opt.labelEn}
                    </SelectItem>
                  ))}
                </SelectContent>
              </Select>
            </div>

            <div className="space-y-1.5">
              <div className="flex items-center justify-between gap-2">
                <Label htmlFor="failDeliveryNote">
                  {isAr ? 'ملاحظة التوصيل (اختياري)' : 'Delivery Note (Optional)'}
                </Label>
                <span className="text-xs text-muted-foreground">
                  {formatNumber(failNote.trim().length, locale)} /{' '}
                  {formatNumber(maxReasonLength, locale)}
                </span>
              </div>
              <Textarea
                id="failDeliveryNote"
                value={failNote}
                onChange={e => onFailNoteChange(e.target.value)}
                disabled={failSubmitting}
                aria-invalid={Boolean(failValidationError)}
              />
              {failValidationError && (
                <p role="alert" className="text-xs font-medium text-destructive">
                  {failValidationError}
                </p>
              )}
            </div>

            <DialogFooter>
              <Button
                type="button"
                variant="outline"
                disabled={failSubmitting}
                onClick={onCloseFail}
              >
                {isAr ? 'إلغاء' : 'Cancel'}
              </Button>
              <Button type="submit" variant="destructive" disabled={failSubmitting}>
                {failSubmitting
                  ? isAr
                    ? 'جارٍ الحفظ...'
                    : 'Saving...'
                  : isAr
                    ? 'تسجيل تعذر التوصيل'
                    : 'Record Failure'}
              </Button>
            </DialogFooter>
          </form>
        </DialogContent>
      </Dialog>
    </>
  );
}
