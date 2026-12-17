import { useEffect, useState } from 'react';
import type { ApiError } from '@/api/client';
import { platformApi, storeAuthApi } from '@/api/endpoints';
import { ApiErrorBanner } from '@/components/shared/ApiErrorBanner';
import { Button } from '@/components/ui/button';
import { Card, CardContent, CardDescription, CardHeader, CardTitle } from '@/components/ui/card';
import { useAppPreferences } from '@/lib/app-preferences';
import { usePlatformConsoleTheme } from '@/lib/use-platform-console-theme';

type EmailConfirmationProps =
  | { scope: 'store'; slug: string; onNavigate: (to: string) => void }
  | { scope: 'platform'; onNavigate: (to: string) => void };

export function EmailConfirmationPage(props: EmailConfirmationProps) {
  const { isAr } = useAppPreferences();
  usePlatformConsoleTheme();
  const [params, setParams] = useState(() => {
    const sp = new URLSearchParams(window.location.search);
    return {
      userId: sp.get('userId')?.trim() ?? '',
      token: sp.get('token')?.trim() ?? '',
    };
  });
  const [submitting, setSubmitting] = useState(false);
  const [confirmed, setConfirmed] = useState(false);
  const [error, setError] = useState<ApiError | string | null>(null);

  useEffect(() => {
    if (window.location.search) {
      window.history.replaceState(null, '', window.location.pathname);
    }
  }, []);

  const signInPath =
    props.scope === 'store' ? `/s/${encodeURIComponent(props.slug)}/auth` : '/platform';
  const hasParams = Boolean(params.userId && params.token);

  const handleConfirm = async () => {
    if (!hasParams) return;
    setSubmitting(true);
    setError(null);
    try {
      if (props.scope === 'store') {
        await storeAuthApi.confirmEmail(props.slug, {
          userId: params.userId,
          token: params.token,
        });
      } else {
        await platformApi.confirmEmail({
          userId: params.userId,
          token: params.token,
        });
      }
      setConfirmed(true);
      setParams({ userId: '', token: '' });
    } catch (err) {
      setError(err as ApiError);
    } finally {
      setSubmitting(false);
    }
  };

  return (
    <main className="rf-viewport-centered-page mx-auto flex max-w-md items-center justify-center p-4 sm:p-6">
      <Card className="w-full overflow-hidden pt-0 shadow-[var(--shadow-raised)]">
        <CardHeader className="rf-admin-hero rounded-none border-0 border-b border-white/10 py-6">
          <span className="rf-admin-hero__eyebrow text-[11px] font-semibold tracking-wider uppercase">
            {props.scope === 'store' ? <bdi dir="ltr">{props.slug}</bdi> : 'RetailFlow Console'}
          </span>
          <CardTitle className="text-xl text-white">
            {isAr ? 'تأكيد البريد الإلكتروني' : 'Confirm Email Address'}
          </CardTitle>
          <CardDescription className="rf-admin-hero__muted">
            {props.scope === 'store' ? (
              isAr ? 'تأكيد حساب المتجر' : 'Store Account Verification'
            ) : isAr ? (
              'حساب إدارة المنصة'
            ) : (
              'Platform Administration Account'
            )}
          </CardDescription>
        </CardHeader>

        <CardContent className="space-y-4 pt-5">
          <ApiErrorBanner error={error} />

          {confirmed ? (
            <div className="space-y-3">
              <div
                role="status"
                className="rounded-[var(--radius-control)] border border-ok-ink/25 bg-ok-bg p-3 text-sm font-semibold text-ok-ink"
              >
                {isAr
                  ? 'تم تأكيد بريدك الإلكتروني بنجاح. يمكنك الآن تسجيل الدخول.'
                  : 'Your email has been confirmed. You can now sign in.'}
              </div>
              <Button className="w-full" onClick={() => props.onNavigate(signInPath)}>
                {isAr ? 'الانتقال إلى تسجيل الدخول' : 'Go to Sign In'}
              </Button>
            </div>
          ) : !hasParams ? (
            <div className="space-y-3">
              <div
                role="alert"
                className="rounded-[var(--radius-control)] border border-warn-ink/30 bg-warn-bg p-3 text-sm text-warn-ink"
              >
                {isAr
                  ? 'رابط التأكيد غير مكتمل أو انتهت صلاحيته. افتح الرابط من البريد الإلكتروني مرة أخرى أو انتقل لتسجيل الدخول.'
                  : 'Confirmation link parameters are missing or no longer in memory. Re-open the link from your email or return to Sign In.'}
              </div>
              <Button variant="outline" className="w-full" onClick={() => props.onNavigate(signInPath)}>
                {isAr ? 'العودة إلى تسجيل الدخول' : 'Back to Sign In'}
              </Button>
            </div>
          ) : (
            <div className="space-y-4">
              <p className="text-sm text-muted-foreground">
                {isAr
                  ? 'اضغط على الزر أدناه لإتمام تأكيد بريدك الإلكتروني.'
                  : 'Click the button below to complete your email confirmation.'}
              </p>
              <Button
                type="button"
                effect="specular"
                className="w-full"
                disabled={submitting}
                onClick={handleConfirm}
              >
                {submitting
                  ? isAr
                    ? 'جارٍ التأكيد...'
                    : 'Confirming...'
                  : isAr
                    ? 'تأكيد البريد الإلكتروني'
                    : 'Confirm Email'}
              </Button>
            </div>
          )}
        </CardContent>
      </Card>
    </main>
  );
}
