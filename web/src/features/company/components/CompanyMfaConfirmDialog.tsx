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

export interface CompanyMfaConfirmDialogProps {
  open: boolean;
  onOpenChange: (open: boolean) => void;
  isAr: boolean;
  title: string;
  description: string;
  confirmLabel: string;
  destructive?: boolean;
  showReason?: boolean;
  reasonPlaceholder?: string;
  onConfirm: (twoFactorCode: string, reason?: string) => Promise<void>;
}

/**
 * Step-up TOTP confirmation dialog required by account-level governance
 * endpoints (inviting/resending account members, revoking/reactivating memberships).
 */
export function CompanyMfaConfirmDialog({
  open,
  onOpenChange,
  isAr,
  title,
  description,
  confirmLabel,
  destructive = false,
  showReason = false,
  reasonPlaceholder,
  onConfirm,
}: CompanyMfaConfirmDialogProps) {
  const [code, setCode] = useState('');
  const [reason, setReason] = useState('');
  const [busy, setBusy] = useState(false);
  const [error, setError] = useState<ApiError | string | null>(null);

  const resetAndClose = (nextOpen: boolean) => {
    if (!nextOpen) {
      setCode('');
      setReason('');
      setError(null);
    }
    onOpenChange(nextOpen);
  };

  const handleSubmit = async (e: FormEvent) => {
    e.preventDefault();
    const cleanCode = code.trim();
    if (!cleanCode) {
      setError(isAr ? 'أدخل رمز التحقق الثنائي (6 أرقام).' : 'Enter your 6-digit 2FA code.');
      return;
    }

    setBusy(true);
    setError(null);
    try {
      await onConfirm(cleanCode, reason.trim() || undefined);
      resetAndClose(false);
    } catch (err) {
      setError(err as ApiError);
    } finally {
      setBusy(false);
    }
  };

  return (
    <Dialog open={open} onOpenChange={resetAndClose}>
      <DialogContent className="sm:max-w-md" closeLabel={isAr ? 'إغلاق' : 'Close'}>
        <DialogHeader>
          <div className="flex items-center gap-2">
            <span className="flex size-8 items-center justify-center rounded-lg bg-primary/10 text-primary">
              <ShieldCheck className="size-4" aria-hidden="true" />
            </span>
            <DialogTitle>{title}</DialogTitle>
          </div>
          <DialogDescription>{description}</DialogDescription>
        </DialogHeader>

        <form onSubmit={handleSubmit} className="space-y-4">
          {error ? <ApiErrorBanner error={error} /> : null}

          <div className="space-y-1.5">
            <Label htmlFor="company-mfa-stepup-code">
              {isAr ? 'رمز التحقق الثنائي (2FA)' : 'Two-Factor Code'}
            </Label>
            <Input
              id="company-mfa-stepup-code"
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

          {showReason ? (
            <div className="space-y-1.5">
              <Label htmlFor="company-mfa-stepup-reason">
                {isAr ? 'السبب (اختياري)' : 'Reason (optional)'}
              </Label>
              <Input
                id="company-mfa-stepup-reason"
                value={reason}
                onChange={(e) => setReason(e.target.value)}
                placeholder={reasonPlaceholder}
                disabled={busy}
              />
            </div>
          ) : null}

          <DialogFooter>
            <Button type="button" variant="outline" onClick={() => resetAndClose(false)} disabled={busy}>
              {isAr ? 'إلغاء' : 'Cancel'}
            </Button>
            <Button type="submit" variant={destructive ? 'destructive' : 'default'} disabled={busy}>
              {busy ? (isAr ? 'جارٍ التنفيذ...' : 'Processing...') : confirmLabel}
            </Button>
          </DialogFooter>
        </form>
      </DialogContent>
    </Dialog>
  );
}
