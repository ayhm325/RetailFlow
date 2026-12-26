import { useState } from 'react';
import type {
  PlatformMerchantAccountDto,
  PlatformMerchantInvitationDto,
  PlatformStoreDetailsDto,
} from '@/api/contracts';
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
import { Textarea } from '@/components/ui/textarea';

const MIN_REASON_LENGTH = 5;
const MAX_REASON_LENGTH = 500;

interface PlatformAdminConfirmDialogsProps {
  isAr: boolean;
  storeDetails: PlatformStoreDetailsDto | null;
  lifecycleConfirm: 'approve' | 'reactivate' | 'suspend' | 'reject' | null;
  lifecycleBusy: boolean;
  revokeConfirm: PlatformMerchantInvitationDto | null;
  invitationActionId: string | null;
  deactivateConfirm: PlatformMerchantAccountDto | null;
  deactivateBusy: boolean;
  reactivateConfirm: PlatformMerchantAccountDto | null;
  reactivateBusy: boolean;
  onCloseLifecycle: () => void;
  onConfirmLifecycle: (reason?: string, suspensionKind?: 1 | 2) => void;
  onCloseRevoke: () => void;
  onConfirmRevoke: () => void;
  onCloseDeactivate: () => void;
  onConfirmDeactivate: (reason: string) => void;
  onCloseReactivate: () => void;
  onConfirmReactivate: () => void;
}

export function PlatformAdminConfirmDialogs({
  isAr,
  storeDetails,
  lifecycleConfirm,
  lifecycleBusy,
  revokeConfirm,
  invitationActionId,
  deactivateConfirm,
  deactivateBusy,
  reactivateConfirm,
  reactivateBusy,
  onCloseLifecycle,
  onConfirmLifecycle,
  onCloseRevoke,
  onConfirmRevoke,
  onCloseDeactivate,
  onConfirmDeactivate,
  onCloseReactivate,
  onConfirmReactivate,
}: PlatformAdminConfirmDialogsProps) {
  const [lifecycleReason, setLifecycleReason] = useState('');
  const [suspensionKind, setSuspensionKind] = useState<1 | 2>(1);
  const [deactivateReason, setDeactivateReason] = useState('');

  const requiresLifecycleReason =
    lifecycleConfirm === 'suspend' || lifecycleConfirm === 'reject';
  const trimmedLifecycleReason = lifecycleReason.trim();
  const isLifecycleReasonValid =
    !requiresLifecycleReason ||
    (trimmedLifecycleReason.length >= MIN_REASON_LENGTH &&
      trimmedLifecycleReason.length <= MAX_REASON_LENGTH);

  const trimmedDeactivateReason = deactivateReason.trim();
  const isDeactivateReasonValid =
    trimmedDeactivateReason.length >= MIN_REASON_LENGTH &&
    trimmedDeactivateReason.length <= MAX_REASON_LENGTH;

  const handleCloseLifecycle = () => {
    setLifecycleReason('');
    setSuspensionKind(1);
    onCloseLifecycle();
  };

  const handleCloseDeactivate = () => {
    setDeactivateReason('');
    onCloseDeactivate();
  };

  return (
    <>
      <Dialog open={lifecycleConfirm !== null} onOpenChange={open => !open && handleCloseLifecycle()}>
        <DialogContent>
          <DialogHeader>
            <DialogTitle>
              {lifecycleConfirm === 'approve'
                ? isAr
                  ? 'تأكيد اعتماد المتجر'
                  : 'Confirm Store Approval'
                : lifecycleConfirm === 'reactivate'
                  ? isAr
                    ? 'تأكيد إعادة تفعيل المتجر'
                    : 'Confirm Store Reactivation'
                  : lifecycleConfirm === 'suspend'
                    ? isAr
                      ? 'تأكيد تعليق المتجر'
                      : 'Confirm Store Suspension'
                    : isAr
                      ? 'تأكيد رفض المتجر'
                      : 'Confirm Store Rejection'}
            </DialogTitle>
            <DialogDescription>
              {storeDetails ? `${storeDetails.name} (${storeDetails.slug})` : ''}
            </DialogDescription>
          </DialogHeader>
          {lifecycleConfirm === 'suspend' && (
            <div className="flex flex-col gap-2">
              <Label htmlFor="suspensionKindSelect">
                {isAr ? 'نوع التعليق (إلزامي)' : 'Suspension Kind (required)'}
              </Label>
              <select
                id="suspensionKindSelect"
                value={suspensionKind}
                onChange={e => setSuspensionKind(Number(e.target.value) as 1 | 2)}
                className="flex h-9 w-full rounded-md border border-input bg-background px-3 py-1 text-sm"
              >
                <option value={1}>
                  {isAr ? 'تعليق مؤقت (Temporary)' : 'Temporary Suspension'}
                </option>
                <option value={2}>
                  {isAr ? 'تعليق أمني (Security)' : 'Security Suspension'}
                </option>
              </select>
              <p className="text-xs text-muted-foreground">
                {suspensionKind === 2
                  ? isAr
                    ? 'يلغي جميع الدعوات المعلقة ويُبطل جلسات العملاء فوراً ولا يعيدها عند إعادة التفعيل.'
                    : 'Revokes all pending invitations and invalidates customer sessions immediately. They are not restored on reactivation.'
                  : isAr
                    ? 'يحتفظ بالدعوات المعلقة وجلسات العملاء (دون تمديد الصلاحية) ويوقف الوصول مؤقتاً حتى إعادة التفعيل.'
                    : 'Preserves pending invitations and customer sessions (without extending expiry) while blocking store access until reactivation.'}
              </p>
            </div>
          )}
          {requiresLifecycleReason && (
            <div className="flex flex-col gap-1.5">
              <Label htmlFor="lifecycleReasonInput">
                {isAr ? 'سبب الإجراء (إلزامي، 5–500 حرف)' : 'Reason (required, 5–500 chars)'}
              </Label>
              <Textarea
                id="lifecycleReasonInput"
                value={lifecycleReason}
                maxLength={MAX_REASON_LENGTH}
                onChange={e => setLifecycleReason(e.target.value)}
                placeholder={
                  isAr
                    ? 'أدخل سبباً واضحاً لهذا الإجراء الإداري...'
                    : 'Enter a clear reason for this governance action...'
                }
                rows={3}
              />
              {trimmedLifecycleReason.length > 0 && !isLifecycleReasonValid && (
                <p className="text-xs text-destructive" role="alert">
                  {isAr
                    ? 'يجب أن يكون السبب بين 5 و500 حرف.'
                    : 'Reason must be between 5 and 500 characters.'}
                </p>
              )}
            </div>
          )}
          <DialogFooter>
            <Button
              type="button"
              variant="outline"
              onClick={handleCloseLifecycle}
              disabled={lifecycleBusy}
            >
              {isAr ? 'إلغاء' : 'Cancel'}
            </Button>
            <Button
              type="button"
              variant={
                lifecycleConfirm === 'reject' ||
                (lifecycleConfirm === 'suspend' && suspensionKind === 2)
                  ? 'destructive'
                  : 'default'
              }
              onClick={() => {
                const reason = requiresLifecycleReason ? trimmedLifecycleReason : undefined;
                const kind = lifecycleConfirm === 'suspend' ? suspensionKind : undefined;
                setLifecycleReason('');
                setSuspensionKind(1);
                onConfirmLifecycle(reason, kind);
              }}
              disabled={lifecycleBusy || !isLifecycleReasonValid}
            >
              {isAr ? 'تأكيد' : 'Confirm'}
            </Button>
          </DialogFooter>
        </DialogContent>
      </Dialog>

      <Dialog open={revokeConfirm !== null} onOpenChange={open => !open && onCloseRevoke()}>
        <DialogContent>
          <DialogHeader>
            <DialogTitle>{isAr ? 'تأكيد إلغاء الدعوة' : 'Confirm Invitation Revocation'}</DialogTitle>
            <DialogDescription>
              {revokeConfirm ? revokeConfirm.intendedEmail : ''}
            </DialogDescription>
          </DialogHeader>
          <DialogFooter>
            <Button type="button" variant="outline" onClick={onCloseRevoke}>
              {isAr ? 'تراجع' : 'Cancel'}
            </Button>
            <Button
              type="button"
              variant="destructive"
              disabled={invitationActionId !== null}
              onClick={onConfirmRevoke}
            >
              {isAr ? 'إلغاء الدعوة' : 'Revoke Invitation'}
            </Button>
          </DialogFooter>
        </DialogContent>
      </Dialog>

      <Dialog open={deactivateConfirm !== null} onOpenChange={open => !open && handleCloseDeactivate()}>
        <DialogContent>
          <DialogHeader>
            <DialogTitle>{isAr ? 'تأكيد تعطيل حساب التاجر' : 'Confirm Account Deactivation'}</DialogTitle>
            <DialogDescription>
              {deactivateConfirm ? `${deactivateConfirm.displayName} (${deactivateConfirm.email})` : ''}
            </DialogDescription>
          </DialogHeader>
          <div className="flex flex-col gap-1.5">
            <Label htmlFor="deactivateReasonInput">
              {isAr ? 'سبب التعطيل (إلزامي، 5–500 حرف)' : 'Deactivation reason (required, 5–500 chars)'}
            </Label>
            <Textarea
              id="deactivateReasonInput"
              value={deactivateReason}
              maxLength={MAX_REASON_LENGTH}
              onChange={e => setDeactivateReason(e.target.value)}
              placeholder={
                isAr
                  ? 'أدخل سبب تعطيل حساب التاجر...'
                  : 'Enter the reason for deactivating this merchant account...'
              }
              rows={3}
            />
            {trimmedDeactivateReason.length > 0 && !isDeactivateReasonValid && (
              <p className="text-xs text-destructive" role="alert">
                {isAr
                  ? 'يجب أن يكون السبب بين 5 و500 حرف.'
                  : 'Reason must be between 5 and 500 characters.'}
              </p>
            )}
          </div>
          <DialogFooter>
            <Button type="button" variant="outline" onClick={handleCloseDeactivate}>
              {isAr ? 'إلغاء' : 'Cancel'}
            </Button>
            <Button
              type="button"
              variant="destructive"
              disabled={deactivateBusy || !isDeactivateReasonValid}
              onClick={() => {
                const reason = trimmedDeactivateReason;
                setDeactivateReason('');
                onConfirmDeactivate(reason);
              }}
            >
              {isAr ? 'تعطيل الحساب' : 'Deactivate Account'}
            </Button>
          </DialogFooter>
        </DialogContent>
      </Dialog>

      <Dialog open={reactivateConfirm !== null} onOpenChange={open => !open && onCloseReactivate()}>
        <DialogContent>
          <DialogHeader>
            <DialogTitle>{isAr ? 'تأكيد إعادة تفعيل حساب التاجر' : 'Confirm Account Reactivation'}</DialogTitle>
            <DialogDescription>
              {reactivateConfirm ? `${reactivateConfirm.displayName} (${reactivateConfirm.email})` : ''}
            </DialogDescription>
          </DialogHeader>
          <DialogFooter>
            <Button type="button" variant="outline" onClick={onCloseReactivate}>
              {isAr ? 'إلغاء' : 'Cancel'}
            </Button>
            <Button
              type="button"
              disabled={reactivateBusy}
              onClick={onConfirmReactivate}
            >
              {isAr ? 'إعادة تفعيل الحساب' : 'Reactivate Account'}
            </Button>
          </DialogFooter>
        </DialogContent>
      </Dialog>
    </>
  );
}
