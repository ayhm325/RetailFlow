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
  onConfirmLifecycle: () => void;
  onCloseRevoke: () => void;
  onConfirmRevoke: () => void;
  onCloseDeactivate: () => void;
  onConfirmDeactivate: () => void;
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
  return (
    <>
      <Dialog open={lifecycleConfirm !== null} onOpenChange={open => !open && onCloseLifecycle()}>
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
          <DialogFooter>
            <Button
              type="button"
              variant="outline"
              onClick={onCloseLifecycle}
              disabled={lifecycleBusy}
            >
              {isAr ? 'إلغاء' : 'Cancel'}
            </Button>
            <Button
              type="button"
              variant={lifecycleConfirm === 'reject' ? 'destructive' : 'default'}
              onClick={onConfirmLifecycle}
              disabled={lifecycleBusy}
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

      <Dialog open={deactivateConfirm !== null} onOpenChange={open => !open && onCloseDeactivate()}>
        <DialogContent>
          <DialogHeader>
            <DialogTitle>{isAr ? 'تأكيد تعطيل حساب التاجر' : 'Confirm Account Deactivation'}</DialogTitle>
            <DialogDescription>
              {deactivateConfirm ? `${deactivateConfirm.displayName} (${deactivateConfirm.email})` : ''}
            </DialogDescription>
          </DialogHeader>
          <DialogFooter>
            <Button type="button" variant="outline" onClick={onCloseDeactivate}>
              {isAr ? 'إلغاء' : 'Cancel'}
            </Button>
            <Button
              type="button"
              variant="destructive"
              disabled={deactivateBusy}
              onClick={onConfirmDeactivate}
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
