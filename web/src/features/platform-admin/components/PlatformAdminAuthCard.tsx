import type { FormEvent } from 'react';
import { CheckCircle2, ShieldCheck } from 'lucide-react';
import type { ApiError } from '@/api/client';
import { ApiErrorBanner } from '@/components/shared/ApiErrorBanner';
import { Button } from '@/components/ui/button';
import { Card, CardContent, CardDescription, CardHeader, CardTitle } from '@/components/ui/card';
import { Input } from '@/components/ui/input';
import { Label } from '@/components/ui/label';
import { PasswordInput } from '@/components/ui/password-input';

export interface PlatformAdminAuthCardProps {
  isAr: boolean;
  authMode: 'login' | 'forgot';
  error: ApiError | string | null;
  email: string;
  password: string;
  twoFactorCode: string;
  forgotEmail: string;
  forgotLoading: boolean;
  forgotSubmitted: boolean;
  forgotMessage: string | null;
  forgotError: ApiError | string | null;
  onEmailChange: (value: string) => void;
  onPasswordChange: (value: string) => void;
  onTwoFactorCodeChange: (value: string) => void;
  onForgotEmailChange: (value: string) => void;
  onLogin: (event: FormEvent<HTMLFormElement>) => void;
  onForgotPassword: (event: FormEvent<HTMLFormElement>) => void;
  onSwitchToForgot: () => void;
  onBackToLogin: () => void;
}

export function PlatformAdminAuthCard({
  isAr, authMode, error, email, password, twoFactorCode, forgotEmail, forgotLoading,
  forgotSubmitted, forgotMessage, forgotError, onEmailChange, onPasswordChange,
  onTwoFactorCodeChange, onForgotEmailChange, onLogin, onForgotPassword,
  onSwitchToForgot, onBackToLogin,
}: PlatformAdminAuthCardProps) {
  return (
    <main className="mx-auto max-w-md px-4 py-10">
      <Card>
        <CardHeader>
          <CardTitle className="flex items-center gap-2 text-lg">
            <ShieldCheck className="size-4 text-primary" aria-hidden="true" />
            <span>
              {authMode === 'forgot'
                ? isAr ? 'إعادة تعيين كلمة مرور المنصة' : 'Platform Password Reset'
                : isAr ? 'دخول إدارة المنصة' : 'Platform Admin Sign In'}
            </span>
          </CardTitle>
          <CardDescription>
            {isAr
              ? 'يتطلب هذا القسم صلاحية PlatformAdmin والمصادقة الثنائية TOTP.'
              : 'Requires PlatformAdmin role and TOTP multi-factor verification.'}
          </CardDescription>
        </CardHeader>
        <CardContent className="space-y-4">
          {authMode === 'login' ? (
            <>
              <ApiErrorBanner error={error} />
              <form onSubmit={onLogin} className="space-y-4">
                <div className="space-y-1.5">
                  <Label htmlFor="platEmail">{isAr ? 'البريد الإلكتروني' : 'Email'}</Label>
                  <Input id="platEmail" type="email" dir="ltr" value={email} onChange={event => onEmailChange(event.target.value)} required />
                </div>
                <div className="space-y-1.5">
                  <Label htmlFor="platPass">{isAr ? 'كلمة المرور' : 'Password'}</Label>
                  <PasswordInput id="platPass" dir="ltr" value={password} onChange={event => onPasswordChange(event.target.value)} required />
                </div>
                <div className="space-y-1.5">
                  <Label htmlFor="platTotp">{isAr ? 'رمز المصادقة (TOTP)' : 'TOTP Code'}</Label>
                  <Input id="platTotp" dir="ltr" value={twoFactorCode} onChange={event => onTwoFactorCodeChange(event.target.value)} placeholder="123456" />
                </div>
                <Button type="submit" effect="specular" className="w-full">
                  {isAr ? 'دخول إدارة المنصة' : 'Sign In to Platform'}
                </Button>
              </form>
              <div className="text-center">
                <button type="button" onClick={onSwitchToForgot} className="text-xs font-medium text-primary underline underline-offset-4 hover:text-primary/80">
                  {isAr ? 'نسيت كلمة المرور؟' : 'Forgot password?'}
                </button>
              </div>
            </>
          ) : (
            <>
              <ApiErrorBanner error={forgotError} />
              {forgotSubmitted && forgotMessage ? (
                <div className="space-y-3 rounded-[var(--radius-control)] border border-emerald-500/40 bg-[var(--ok-bg)] p-3 text-sm text-[var(--ok-ink)]">
                  <div className="flex items-start gap-2">
                    <CheckCircle2 className="mt-0.5 size-4 shrink-0" aria-hidden="true" />
                    <span>{forgotMessage}</span>
                  </div>
                </div>
              ) : null}
              <form onSubmit={onForgotPassword} noValidate className="space-y-4">
                <div className="space-y-1.5">
                  <Label htmlFor="platForgotEmail">{isAr ? 'البريد الإلكتروني' : 'Email'}</Label>
                  <Input id="platForgotEmail" type="email" dir="ltr" value={forgotEmail} onChange={event => onForgotEmailChange(event.target.value)} disabled={forgotLoading} required />
                </div>
                <Button type="submit" effect="specular" className="w-full" disabled={forgotLoading}>
                  {forgotLoading
                    ? isAr ? 'جارٍ الإرسال...' : 'Sending...'
                    : isAr ? 'إرسال رابط إعادة التعيين' : 'Send Reset Link'}
                </Button>
              </form>
              <div className="text-center">
                <button type="button" onClick={onBackToLogin} className="text-xs font-medium text-foreground underline underline-offset-4 hover:text-primary">
                  {isAr ? 'العودة لتسجيل الدخول' : 'Back to Sign In'}
                </button>
              </div>
            </>
          )}
        </CardContent>
      </Card>
    </main>
  );
}
