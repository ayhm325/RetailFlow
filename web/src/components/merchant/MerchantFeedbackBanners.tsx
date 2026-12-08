import { AlertTriangle, CheckCircle2, Lock, RefreshCw, ShieldAlert, X } from 'lucide-react';
import type { ApiError } from '@/api/client';
import { ApiErrorBanner } from '@/components/shared/ApiErrorBanner';
import { Badge } from '@/components/ui/badge';
import { Button } from '@/components/ui/button';
import { useAppPreferences } from '@/lib/app-preferences';

export function ConcurrencyConflictBanner({
  error,
  refreshFailed,
  onDismiss,
  onRetryRefresh,
}: {
  error: ApiError | null;
  refreshFailed?: boolean;
  onDismiss: () => void;
  onRetryRefresh?: () => void;
}) {
  const { isAr } = useAppPreferences();
  if (!error) return null;

  return (
    <div
      role="alert"
      data-testid="concurrency-conflict-alert"
      className="rf-specular-subtle rounded-[var(--radius-card)] border border-warn-ink/35 bg-warn-bg p-4 text-sm text-foreground"
    >
      <div className="flex items-start justify-between gap-3">
        <div className="flex items-start gap-2.5">
          <AlertTriangle className="mt-0.5 size-4 shrink-0 text-warn-ink" aria-hidden="true" />
          <div className="space-y-1.5">
            <div className="flex flex-wrap items-center gap-2">
              <span className="font-semibold text-warn-ink">
                {isAr
                  ? 'تعارض تزامن — تغيرت البيانات من جلسة أخرى'
                  : 'Concurrency Conflict — Record Changed Elsewhere'}
              </span>
              {error.code && (
                <Badge variant="warning">
                  <bdi dir="ltr">{error.code}</bdi>
                </Badge>
              )}
            </div>
            <p className="text-sm text-foreground/90">
              {isAr
                ? 'تم تعديل هذا السجل أثناء تنفيذ العملية، لذا لم يُعد إرسال التغيير تلقائياً حفاظاً على سلامة البيانات. راجع الحالة المحدثة قبل المحاولة مجدداً.'
                : 'This record changed before your action completed. Your change was not retried automatically; review the updated state before trying again.'}
            </p>
            {error.detail && (
              <p className="text-xs text-muted-foreground">
                <bdi dir="ltr">{error.detail}</bdi>
              </p>
            )}
            {refreshFailed && (
              <div className="mt-2 flex flex-wrap items-center gap-2 rounded-[var(--radius-control)] border border-destructive/30 bg-destructive/10 px-3 py-2 text-xs font-medium text-destructive">
                <span>
                  {isAr
                    ? 'تعذر تحديث البيانات تلقائياً بعد التعارض؛ قد تكون القيم المعروضة قديمة.'
                    : 'Automatic refresh failed after the conflict; displayed data may be stale.'}
                </span>
                {onRetryRefresh && (
                  <Button size="sm" variant="outline" onClick={onRetryRefresh}>
                    <RefreshCw className="size-3.5" aria-hidden="true" />
                    <span>{isAr ? 'تحديث الآن' : 'Refresh Now'}</span>
                  </Button>
                )}
              </div>
            )}
          </div>
        </div>

        <Button
          size="sm"
          variant="ghost"
          onClick={onDismiss}
          aria-label={isAr ? 'إغلاق تنبيه التعارض' : 'Dismiss conflict alert'}
        >
          <X className="size-4" aria-hidden="true" />
        </Button>
      </div>
    </div>
  );
}

export function OperationNoticeBanner({
  message,
  onDismiss,
}: {
  message: string | null;
  onDismiss: () => void;
}) {
  const { isAr } = useAppPreferences();
  if (!message) return null;

  return (
    <div
      role="status"
      aria-live="polite"
      className="rf-specular-subtle flex items-center justify-between gap-3 rounded-[var(--radius-control)] border border-ok-ink/30 bg-ok-bg px-3.5 py-2.5 text-sm text-ok-ink"
    >
      <div className="flex items-center gap-2 font-medium">
        <CheckCircle2 className="size-4 shrink-0" aria-hidden="true" />
        <span>{message}</span>
      </div>
      <Button
        size="sm"
        variant="ghost"
        className="min-h-8 px-2 text-ok-ink hover:bg-ok-ink/10"
        onClick={onDismiss}
        aria-label={isAr ? 'إغلاق الإشعار' : 'Dismiss notice'}
      >
        <X className="size-3.5" aria-hidden="true" />
      </Button>
    </div>
  );
}

export function SectionErrorState({
  error,
  slug,
  onRetry,
  onNavigate,
}: {
  error: ApiError;
  slug: string;
  onRetry: () => void;
  onNavigate: (to: string) => void;
}) {
  const { isAr } = useAppPreferences();

  if (error.status === 401) {
    return (
      <div
        role="alert"
        className="rounded-[var(--radius-card)] border border-border bg-card p-5 shadow-[var(--shadow-ambient)]"
      >
        <div className="flex flex-col gap-3 sm:flex-row sm:items-center sm:justify-between">
          <div className="flex items-start gap-3">
            <Lock className="mt-0.5 size-5 shrink-0 text-primary" aria-hidden="true" />
            <div>
              <h3 className="font-semibold text-foreground">
                {isAr ? 'انتهت صلاحية الجلسة' : 'Session Expired'}
              </h3>
              <p className="text-sm text-muted-foreground">
                {isAr
                  ? 'يرجى إعادة تسجيل الدخول بحساب مالك المتجر للمتابعة.'
                  : 'Please sign in again with your MerchantOwner account to continue.'}
              </p>
            </div>
          </div>
          <Button onClick={() => onNavigate(`/s/${encodeURIComponent(slug)}/auth`)}>
            {isAr ? 'تسجيل الدخول' : 'Sign In'}
          </Button>
        </div>
      </div>
    );
  }

  if (error.status === 403) {
    return (
      <div
        role="alert"
        className="rounded-[var(--radius-card)] border border-destructive/35 bg-destructive/10 p-5"
      >
        <div className="flex items-start gap-3">
          <ShieldAlert className="mt-0.5 size-5 shrink-0 text-destructive" aria-hidden="true" />
          <div className="space-y-1">
            <h3 className="font-semibold text-foreground">
              {isAr ? 'غير مصرح بالوصول إلى بيانات هذا المتجر' : 'Access Forbidden for This Store'}
            </h3>
            <p className="text-sm text-muted-foreground">
              {isAr
                ? 'جلستك الحالية مرتبطة بمتجر آخر أو لا تملك صلاحية مالك المتجر المطلوبة.'
                : 'Your active session belongs to a different store tenant or lacks MerchantOwner permission.'}
            </p>
          </div>
        </div>
      </div>
    );
  }

  return (
    <div className="space-y-3">
      <ApiErrorBanner error={error} />
      <div>
        <Button size="sm" variant="outline" onClick={onRetry}>
          <RefreshCw className="size-3.5" aria-hidden="true" />
          <span>{isAr ? 'إعادة المحاولة' : 'Retry'}</span>
        </Button>
      </div>
    </div>
  );
}
