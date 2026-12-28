import { useState, type FormEvent } from 'react';
import { AlertTriangle, LogOut, RefreshCw, ShieldAlert } from 'lucide-react';
import type { ApiError } from '@/api/client';
import { getUserFacingErrorMessage } from '@/api/error-messages';
import { ApiErrorBanner } from '@/components/shared/ApiErrorBanner';
import { Button } from '@/components/ui/button';
import { Input } from '@/components/ui/input';
import { useAppPreferences } from '@/lib/app-preferences';
import type { StoreAuthStatus } from '@/state/store-session';

export function SessionRecoveryBanner({
  slug,
  authStatus,
  authError,
  logoutError,
  lastAuthenticatedSlug,
  onRetrySession,
  onLogoutFromSlug,
  onRetryLogout,
  onDismissLogoutError,
  onNavigate,
}: {
  slug: string;
  authStatus: StoreAuthStatus;
  authError: ApiError | null;
  logoutError: ApiError | null;
  lastAuthenticatedSlug: string | null;
  onRetrySession: () => void;
  onLogoutFromSlug: (targetSlug: string) => Promise<void>;
  onRetryLogout: () => Promise<void>;
  onDismissLogoutError: () => void;
  onNavigate: (to: string) => void;
}) {
  const { isAr } = useAppPreferences();
  const [manualSlug, setManualSlug] = useState('');
  const [recovering, setRecovering] = useState(false);

  const knownOtherSlug =
    lastAuthenticatedSlug && lastAuthenticatedSlug !== slug ? lastAuthenticatedSlug : null;

  const handleLogoutTarget = async (target: string) => {
    const clean = target.trim();
    if (!clean || recovering) return;
    setRecovering(true);
    try {
      await onLogoutFromSlug(clean);
    } finally {
      setRecovering(false);
    }
  };

  const handleManualSubmit = async (e: FormEvent) => {
    e.preventDefault();
    await handleLogoutTarget(manualSlug);
  };

  const hasAnyBanner =
    Boolean(logoutError) ||
    authStatus === 'tenant-mismatch' ||
    (authStatus === 'error' && Boolean(authError));

  if (!hasAnyBanner) {
    return null;
  }

  return (
    <div className="mx-auto max-w-7xl space-y-3 px-4 pt-4 sm:px-6">
      {logoutError && (
        <div
          role="alert"
          data-testid="logout-error-banner"
          className="flex flex-col gap-3 rounded-[var(--radius-card)] border border-destructive/35 bg-destructive/10 p-4 text-sm sm:flex-row sm:items-center sm:justify-between"
        >
          <div className="flex items-start gap-2.5">
            <AlertTriangle className="mt-0.5 size-4 shrink-0 text-destructive" aria-hidden="true" />
            <div>
              <p className="font-semibold text-foreground">
                {isAr ? 'تعذر تسجيل الخروج' : 'Sign-Out Failed'}
              </p>
              <p className="text-xs text-muted-foreground">{getUserFacingErrorMessage(logoutError, isAr)}</p>
            </div>
          </div>
          <div className="flex flex-wrap gap-2">
            <Button size="sm" variant="outline" onClick={() => void onRetryLogout()}>
              {isAr ? 'إعادة المحاولة' : 'Retry Sign Out'}
            </Button>
            <Button size="sm" variant="ghost" onClick={onDismissLogoutError}>
              {isAr ? 'إغلاق' : 'Dismiss'}
            </Button>
          </div>
        </div>
      )}

      {authStatus === 'tenant-mismatch' && (
        <div
          role="alert"
          data-testid="tenant-mismatch-banner"
          className="rounded-[var(--radius-card)] border border-warn-ink/35 bg-warn-bg p-4 text-sm text-foreground"
        >
          <div className="flex items-start gap-3">
            <ShieldAlert className="mt-0.5 size-5 shrink-0 text-warn-ink" aria-hidden="true" />
            <div className="flex-1 space-y-3">
              <div>
                <h2 className="font-semibold text-warn-ink">
                  {isAr
                    ? 'لديك جلسة نشطة مرتبطة بمتجر آخر'
                    : 'Active Session Belongs to Another Store'}
                </h2>
                <p className="mt-1 text-sm text-foreground/90">
                  {isAr
                    ? 'الجلسة الحالية صالحة لمتجر آخر ولا يمكن استخدامها داخل هذا المتجر. سجّل الخروج من المتجر السابق للمتابعة هنا.'
                    : 'Your current browser session is scoped to a different store and cannot be used in this store. Sign out from the previous store to continue here.'}
                </p>
              </div>

              {knownOtherSlug ? (
                <div className="flex flex-wrap gap-2">
                  <Button
                    size="sm"
                    disabled={recovering}
                    onClick={() => void handleLogoutTarget(knownOtherSlug)}
                  >
                    <LogOut className="size-3.5" aria-hidden="true" />
                    <span>
                      {isAr
                        ? `تسجيل الخروج من ${knownOtherSlug} والمتابعة`
                        : `Sign out from ${knownOtherSlug} and continue`}
                    </span>
                  </Button>
                  <Button
                    size="sm"
                    variant="outline"
                    onClick={() => onNavigate(`/s/${encodeURIComponent(knownOtherSlug)}`)}
                  >
                    {isAr ? `العودة إلى ${knownOtherSlug}` : `Return to ${knownOtherSlug}`}
                  </Button>
                </div>
              ) : (
                <form onSubmit={(e) => void handleManualSubmit(e)} className="flex flex-wrap items-center gap-2">
                  <Input
                    value={manualSlug}
                    onChange={(e) => setManualSlug(e.target.value)}
                    placeholder={isAr ? 'معرف المتجر السابق (slug)' : 'Previous store slug'}
                    aria-label={isAr ? 'معرف المتجر السابق' : 'Previous store slug'}
                    className="h-9 w-56"
                    dir="ltr"
                  />
                  <Button size="sm" type="submit" disabled={recovering || !manualSlug.trim()}>
                    <LogOut className="size-3.5" aria-hidden="true" />
                    <span>{isAr ? 'تسجيل الخروج من المتجر السابق' : 'Sign out previous store'}</span>
                  </Button>
                  <Button size="sm" variant="outline" type="button" onClick={() => onNavigate('/')}>
                    {isAr ? 'العودة إلى البوابة' : 'Back to Portal'}
                  </Button>
                </form>
              )}
            </div>
          </div>
        </div>
      )}

      {authStatus === 'error' && authError && (
        <div
          data-testid="session-service-error-banner"
          className="space-y-2 rounded-[var(--radius-card)] border border-destructive/35 bg-destructive/5 p-4"
        >
          <ApiErrorBanner error={authError} />
          <Button size="sm" variant="outline" onClick={onRetrySession}>
            <RefreshCw className="size-3.5" aria-hidden="true" />
            <span>{isAr ? 'إعادة التحقق من الجلسة' : 'Retry Session Check'}</span>
          </Button>
        </div>
      )}
    </div>
  );
}
