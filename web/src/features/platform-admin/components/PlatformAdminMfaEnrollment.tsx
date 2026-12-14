import { useState, type FormEvent } from 'react';
import { ShieldCheck } from 'lucide-react';
import type { ApiError } from '@/api/client';
import type { AuthenticatedUserDto } from '@/api/contracts';
import { platformApi } from '@/api/endpoints';
import { ApiErrorBanner } from '@/components/shared/ApiErrorBanner';
import { Button } from '@/components/ui/button';
import { Card, CardContent, CardDescription, CardHeader, CardTitle } from '@/components/ui/card';
import { CodeSlots } from '@/components/ui/code-slots';
import { Label } from '@/components/ui/label';
import { PasswordInput } from '@/components/ui/password-input';

export interface PlatformAdminMfaEnrollmentProps {
  isAr: boolean;
  onAdminUpdated: (admin: AuthenticatedUserDto | null) => void;
}

/** Owns the TOTP enrollment workflow required before Platform Admin access. */
export function PlatformAdminMfaEnrollment({
  isAr,
  onAdminUpdated,
}: PlatformAdminMfaEnrollmentProps) {
  const [currentPassword, setCurrentPassword] = useState('');
  const [setup, setSetup] = useState<{ sharedKey: string; authenticatorUri: string } | null>(null);
  const [code, setCode] = useState('');
  const [codeVerified, setCodeVerified] = useState(false);
  const [busy, setBusy] = useState(false);
  const [recoveryCodes, setRecoveryCodes] = useState<string[] | null>(null);
  const [error, setError] = useState<ApiError | string | null>(null);

  const handleBegin = async (event: FormEvent<HTMLFormElement>) => {
    event.preventDefault();
    setError(null);
    setBusy(true);
    try {
      const result = await platformApi.setupTwoFactor({ currentPassword });
      setCurrentPassword('');
      setSetup({ sharedKey: result.sharedKey, authenticatorUri: result.authenticatorUri });
    } catch (cause) {
      setError(cause as ApiError);
    } finally {
      setBusy(false);
    }
  };

  const handleEnable = async (event: FormEvent<HTMLFormElement>) => {
    event.preventDefault();
    setError(null);
    setCodeVerified(false);
    setBusy(true);
    try {
      const result = await platformApi.enableTwoFactor({ code: code.trim() });
      setCodeVerified(true);
      await new Promise(resolve => window.setTimeout(resolve, 650));
      setRecoveryCodes(result.recoveryCodes);
      setCode('');
      setCodeVerified(false);
      const refreshedAdmin = await platformApi.me();
      onAdminUpdated(refreshedAdmin);
    } catch (cause) {
      setError(cause as ApiError);
    } finally {
      setBusy(false);
    }
  };

  const handleLogout = async () => {
    await platformApi.logout();
    onAdminUpdated(null);
  };

  return (
    <main className="mx-auto max-w-lg px-4 py-10">
      <Card>
        <CardHeader>
          <CardTitle className="flex items-center gap-2 text-lg">
            <ShieldCheck className="size-4 text-primary" aria-hidden="true" />
            <span>{isAr ? 'تفعيل المصادقة الثنائية (TOTP) للمنصة' : 'Platform Admin MFA Enrollment'}</span>
          </CardTitle>
          <CardDescription>
            {isAr
              ? 'حساب PlatformAdmin يتطلب تفعيل TOTP قبل الوصول إلى لوحة التحكم.'
              : 'PlatformAdmin accounts must enroll TOTP MFA before accessing the console.'}
          </CardDescription>
        </CardHeader>
        <CardContent className="space-y-4">
          <ApiErrorBanner error={error} />
          {recoveryCodes ? (
            <div className="space-y-3 rounded-[var(--radius-control)] border border-emerald-500/40 bg-[var(--ok-bg)] p-3 text-xs text-[var(--ok-ink)]">
              <p className="font-semibold">
                {isAr ? 'تم تفعيل TOTP. احفظ رموز الاسترداد:' : 'MFA enabled. Save your recovery codes:'}
              </p>
              <div dir="ltr" className="grid grid-cols-2 gap-1 font-mono">
                {recoveryCodes.map(recoveryCode => (
                  <span key={recoveryCode}>{recoveryCode}</span>
                ))}
              </div>
            </div>
          ) : !setup ? (
            <form onSubmit={handleBegin} className="space-y-4">
              <div className="space-y-1.5">
                <Label htmlFor="mfaCurrPass">{isAr ? 'كلمة المرور الحالية' : 'Current Password'}</Label>
                <PasswordInput
                  id="mfaCurrPass"
                  dir="ltr"
                  value={currentPassword}
                  onChange={event => setCurrentPassword(event.target.value)}
                  required
                />
              </div>
              <Button type="submit" effect="specular" className="w-full" disabled={busy}>
                {isAr ? 'بدء إعداد TOTP' : 'Begin TOTP Setup'}
              </Button>
            </form>
          ) : (
            <form onSubmit={handleEnable} className="space-y-4">
              <div className="space-y-1.5 rounded-[var(--radius-control)] border border-border bg-muted/40 p-3 text-xs">
                <p className="font-semibold">{isAr ? 'المفتاح السري لتطبيق المصادقة:' : 'Authenticator Shared Key:'}</p>
                <p dir="ltr" className="break-all font-mono text-foreground">{setup.sharedKey}</p>
              </div>
              <div className="space-y-2">
                <Label htmlFor="mfaVerifyCode" className="block text-center">
                  {isAr ? 'رمز التحقق (6 أرقام)' : 'Verification Code (6 digits)'}
                </Label>
                <div className="flex justify-center">
                  <CodeSlots
                    id="mfaVerifyCode"
                    length={6}
                    value={code}
                    onChange={setCode}
                    status={codeVerified ? 'success' : error ? 'error' : 'idle'}
                    disabled={busy}
                    ariaLabel={isAr ? 'رمز التحقق (6 أرقام)' : 'Verification Code (6 digits)'}
                  />
                </div>
              </div>
              <Button type="submit" effect="specular" className="w-full" disabled={busy}>
                {isAr ? 'تأكيد وتفعيل MFA' : 'Verify & Enable MFA'}
              </Button>
            </form>
          )}
          <Button
            type="button"
            variant="outline"
            size="sm"
            className="w-full"
            onClick={() => void handleLogout()}
          >
            {isAr ? 'تسجيل الخروج' : 'Sign Out'}
          </Button>
        </CardContent>
      </Card>
    </main>
  );
}
