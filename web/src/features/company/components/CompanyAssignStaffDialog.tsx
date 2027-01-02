import { useState, type FormEvent } from 'react';
import { ShieldCheck } from 'lucide-react';
import type { ApiError } from '@/api/client';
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
import {
  companyApi,
  type CompanyOverviewMemberDto,
  type CompanyOverviewStoreDto,
} from '../api/company-api';
import { isCompanyMemberActive } from '../utils/company-status';

export interface CompanyAssignStaffDialogProps {
  isAr: boolean;
  merchantAccountId: string;
  store: CompanyOverviewStoreDto | null;
  members: CompanyOverviewMemberDto[];
  foundingOwnerMembershipId: string | null;
  onOpenChange: (open: boolean) => void;
  onAssigned: (message: string) => void;
}

/**
 * Grants StoreStaff on a store to an existing company member (A-008).
 * The backend enforces: StoreStaff only, no self-grant, fresh TOTP step-up.
 */
export function CompanyAssignStaffDialog({
  isAr,
  merchantAccountId,
  store,
  members,
  foundingOwnerMembershipId,
  onOpenChange,
  onAssigned,
}: CompanyAssignStaffDialogProps) {
  const [memberId, setMemberId] = useState('');
  const [code, setCode] = useState('');
  const [reason, setReason] = useState('');
  const [busy, setBusy] = useState(false);
  const [error, setError] = useState<ApiError | string | null>(null);

  const eligible = members.filter(
    (m) =>
      isCompanyMemberActive(m.status) &&
      m.merchantAccountMembershipId !== foundingOwnerMembershipId &&
      m.merchantAccountMembershipId !== store?.activeManager?.merchantAccountMembershipId
  );

  const close = (open: boolean) => {
    if (!open) {
      setMemberId('');
      setCode('');
      setReason('');
      setError(null);
    }
    onOpenChange(open);
  };

  const handleSubmit = async (e: FormEvent) => {
    e.preventDefault();
    if (!store) return;
    if (!memberId || !code.trim()) {
      setError(
        isAr ? 'اختر العضو وأدخل رمز التحقق الثنائي.' : 'Select a member and enter your 2FA code.'
      );
      return;
    }
    setBusy(true);
    setError(null);
    try {
      await companyApi.assignStoreStaff(merchantAccountId, store.id, {
        merchantAccountMembershipId: memberId,
        twoFactorCode: code.trim(),
        reason: reason.trim() || undefined,
      });
      const member = members.find((m) => m.merchantAccountMembershipId === memberId);
      const who = member?.displayName || member?.email || '';
      onAssigned(
        isAr
          ? `تمت إضافة ${who} كموظف في متجر "${store.name}".`
          : `${who} added as staff to "${store.name}".`
      );
      close(false);
    } catch (err) {
      setError(err as ApiError);
    } finally {
      setBusy(false);
    }
  };

  return (
    <Dialog open={store !== null} onOpenChange={close}>
      <DialogContent className="sm:max-w-md" closeLabel={isAr ? 'إغلاق' : 'Close'}>
        <DialogHeader>
          <div className="flex items-center gap-2">
            <span className="flex size-8 items-center justify-center rounded-lg bg-primary/10 text-primary">
              <ShieldCheck className="size-4" aria-hidden="true" />
            </span>
            <DialogTitle>{isAr ? 'إضافة موظف للمتجر' : 'Add store staff'}</DialogTitle>
          </div>
          <DialogDescription>
            {isAr
              ? `امنح عضواً من فريق الشركة صلاحية موظف في "${store?.name ?? ''}". يتطلب رمز التحقق الثنائي.`
              : `Give a company member staff access to "${store?.name ?? ''}". Requires your 2FA code.`}
          </DialogDescription>
        </DialogHeader>
        <form onSubmit={handleSubmit} className="space-y-4">
          {error ? <ApiErrorBanner error={error} /> : null}
          <div className="space-y-1.5">
            <Label htmlFor="company-staff-member">{isAr ? 'العضو' : 'Member'}</Label>
            <select
              id="company-staff-member"
              value={memberId}
              onChange={(e) => setMemberId(e.target.value)}
              disabled={busy}
              required
              className="flex h-9 w-full rounded-[var(--radius-control)] border border-input bg-background px-3 py-1 text-sm shadow-xs focus-visible:outline-none focus-visible:ring-2 focus-visible:ring-ring"
            >
              <option value="">{isAr ? '— اختر عضواً —' : '— Select a member —'}</option>
              {eligible.map((m) => (
                <option key={m.merchantAccountMembershipId} value={m.merchantAccountMembershipId}>
                  {m.displayName || m.email} ({m.email})
                </option>
              ))}
            </select>
            {eligible.length === 0 ? (
              <p className="text-[11px] text-muted-foreground">
                {isAr
                  ? 'لا يوجد أعضاء مؤهلون. ادعُ أعضاءً من قسم فريق الشركة أولاً.'
                  : 'No eligible members. Invite members from Company Team first.'}
              </p>
            ) : null}
          </div>
          <div className="space-y-1.5">
            <Label htmlFor="company-staff-2fa">{isAr ? 'رمز التحقق الثنائي (2FA)' : 'Two-factor code'}</Label>
            <Input
              id="company-staff-2fa"
              dir="ltr"
              inputMode="numeric"
              autoComplete="one-time-code"
              value={code}
              onChange={(e) => setCode(e.target.value)}
              placeholder="123456"
              disabled={busy}
              required
            />
          </div>
          <div className="space-y-1.5">
            <Label htmlFor="company-staff-reason">{isAr ? 'السبب (اختياري)' : 'Reason (optional)'}</Label>
            <Input
              id="company-staff-reason"
              value={reason}
              onChange={(e) => setReason(e.target.value)}
              disabled={busy}
              maxLength={200}
            />
          </div>
          <DialogFooter>
            <Button type="button" variant="outline" onClick={() => close(false)} disabled={busy}>
              {isAr ? 'إلغاء' : 'Cancel'}
            </Button>
            <Button type="submit" disabled={busy || eligible.length === 0}>
              {busy ? (isAr ? 'جارٍ الإضافة...' : 'Adding...') : isAr ? 'إضافة الموظف' : 'Add staff'}
            </Button>
          </DialogFooter>
        </form>
      </DialogContent>
    </Dialog>
  );
}
