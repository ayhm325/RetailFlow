import { useEffect, useState, type FormEvent } from 'react';
import type { ApiError } from '@/api/client';
import { platformApi, storeAuthApi } from '@/api/endpoints';
import { ApiErrorBanner } from '@/components/shared/ApiErrorBanner';
import { Button } from '@/components/ui/button';
import { Card, CardContent, CardDescription, CardHeader, CardTitle } from '@/components/ui/card';
import { Input } from '@/components/ui/input';
import { Label } from '@/components/ui/label';
import { useAppPreferences } from '@/lib/app-preferences';

const MIN_PASSWORD_LENGTH = 15;

type PasswordResetProps =
  | { scope: 'store'; slug: string; onNavigate: (to: string) => void }
  | { scope: 'platform'; onNavigate: (to: string) => void };

export function PasswordResetPage(props: PasswordResetProps) {
  const { isAr } = useAppPreferences();
  const [params, setParams] = useState(() => {
    const sp = new URLSearchParams(window.location.search);
    return {
      email: sp.get('email')?.trim() ?? '',
      token: sp.get('token')?.trim() ?? '',
    };
  });
  const [newPassword, setNewPassword] = useState('');
  const [confirmPassword, setConfirmPassword] = useState('');
  const [submitting, setSubmitting] = useState(false);
  const [succeeded, setSucceeded] = useState(false);
  const [error, setError] = useState<ApiError | string | null>(null);

  useEffect(() => {
    if (window.location.search) {
      window.history.replaceState(null, '', window.location.pathname);
    }
  }, []);

  const signInPath =
    props.scope === 'store' ? `/s/${encodeURIComponent(props.slug)}/auth` : '/platform';
  const hasParams = Boolean(params.email && params.token);

  const handleSubmit = async (e: FormEvent<HTMLFormElement>) => {
    e.preventDefault();
    if (!hasParams) return;

    if ([...newPassword].length < MIN_PASSWORD_LENGTH) {
      setError(
        isAr
          ? 'يجب أن تتكون كلمة المرور الجديدة من 15 حرفاً على الأقل.'
          : 'New password must be at least 15 characters long.'
      );
      return;
    }

    if (newPassword !== confirmPassword) {
      setError(
        isAr
          ? 'كلمتا المرور غير متطابقتين.'
          : 'New password and confirmation do not match.'
      );
      return;
    }

    setSubmitting(true);
    setError(null);
    try {
      if (props.scope === 'store') {
        await storeAuthApi.resetPassword(props.slug, {
          email: params.email,
          token: params.token,
          newPassword,
        });
      } else {
        await platformApi.resetPassword({
          email: params.email,
          token: params.token,
          newPassword,
        });
      }
      setSucceeded(true);
      setNewPassword('');
      setConfirmPassword('');
      setParams({ email: '', token: '' });
    } catch (err) {
      setError(err as ApiError);
    } finally {
      setSubmitting(false);
    }
  };

  return (
    <main className="mx-auto flex min-h-[calc(100vh-72px)] max-w-md items-center justify-center p-4 sm:p-6">
      <Card className="w-full overflow-hidden pt-0">
        <CardHeader className="bg-[var(--sidebar-bg)] py-5 text-[var(--sidebar-fg)]">
          <CardTitle className="text-[var(--sidebar-fg)]">
            {isAr ? 'إعادة تعيين كلمة المرور' : 'Reset Password'}
          </CardTitle>
          <CardDescription className="text-[var(--sidebar-muted)]">
            {props.scope === 'store' ? (
              <bdi dir="ltr">{props.slug}</bdi>
            ) : isAr ? (
              'حساب إدارة المنصة'
            ) : (
              'Platform Administration Account'
            )}
          </CardDescription>
        </CardHeader>

        <CardContent className="space-y-4 pt-5">
          <ApiErrorBanner error={error} />

          {succeeded ? (
            <div className="space-y-3">
              <div
                role="status"
                className="rounded-[var(--radius-control)] border border-ok-ink/25 bg-ok-bg p-3 text-sm font-semibold text-ok-ink"
              >
                {isAr
                  ? 'تم تحديث كلمة المرور وإبطال الجلسات السابقة. يمكنك الآن تسجيل الدخول بكلمة المرور الجديدة.'
                  : 'Your password has been reset and prior sessions invalidated. Sign in with your new password.'}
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
                  ? 'رابط إعادة التعيين غير مكتمل أو انتهت صلاحيته. اطلب رابطاً جديداً من صفحة تسجيل الدخول.'
                  : 'Password reset parameters are missing or no longer in memory. Request a new reset link from Sign In.'}
              </div>
              <Button variant="outline" className="w-full" onClick={() => props.onNavigate(signInPath)}>
                {isAr ? 'العودة إلى تسجيل الدخول' : 'Back to Sign In'}
              </Button>
            </div>
          ) : (
            <form onSubmit={handleSubmit} className="space-y-3">
              <div className="space-y-1.5">
                <Label htmlFor="resetNewPassword">
                  {isAr ? 'كلمة المرور الجديدة (15 حرفاً فأكثر)' : 'New Password (15+ characters)'}
                </Label>
                <Input
                  id="resetNewPassword"
                  type="password"
                  dir="ltr"
                  autoComplete="new-password"
                  value={newPassword}
                  onChange={e => setNewPassword(e.target.value)}
                  required
                />
              </div>
              <div className="space-y-1.5">
                <Label htmlFor="resetConfirmPassword">
                  {isAr ? 'تأكيد كلمة المرور الجديدة' : 'Confirm New Password'}
                </Label>
                <Input
                  id="resetConfirmPassword"
                  type="password"
                  dir="ltr"
                  autoComplete="new-password"
                  value={confirmPassword}
                  onChange={e => setConfirmPassword(e.target.value)}
                  required
                />
              </div>
              <Button
                type="submit"
                effect="specular"
                className="w-full"
                disabled={submitting}
              >
                {submitting
                  ? isAr
                    ? 'جارٍ الحفظ...'
                    : 'Saving...'
                  : isAr
                    ? 'حفظ كلمة المرور الجديدة'
                    : 'Reset Password'}
              </Button>
            </form>
          )}
        </CardContent>
      </Card>
    </main>
  );
}
