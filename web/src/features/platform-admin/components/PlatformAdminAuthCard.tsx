import type { FormEvent } from 'react';
import {
  Activity,
  CheckCircle2,
  KeyRound,
  Lock,
  ShieldCheck,
  Store,
} from 'lucide-react';
import type { ApiError } from '@/api/client';
import { ApiErrorBanner } from '@/components/shared/ApiErrorBanner';
import { Badge } from '@/components/ui/badge';
import { Button } from '@/components/ui/button';
import { CodeSlots, type CodeSlotsStatus } from '@/components/ui/code-slots';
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
  twoFactorStatus?: CodeSlotsStatus;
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
  isAr, authMode, error, email, password, twoFactorCode, twoFactorStatus, forgotEmail, forgotLoading,
  forgotSubmitted, forgotMessage, forgotError, onEmailChange, onPasswordChange,
  onTwoFactorCodeChange, onForgotEmailChange, onLogin, onForgotPassword,
  onSwitchToForgot, onBackToLogin,
}: PlatformAdminAuthCardProps) {
  const highlights = [
    {
      icon: Store,
      title: isAr ? 'حوكمة المتاجر متعددة المستأجرين' : 'Multi-Tenant Store Governance',
      desc: isAr
        ? 'إنشاء المتاجر، مراجعة دورة الاعتماد، وإدارة الحالة التشغيلية.'
        : 'Create stores, review lifecycle approvals, and manage tenant state.',
    },
    {
      icon: KeyRound,
      title: isAr ? 'دعوات الملاك والتحقق الثنائي' : 'Owner Invitations & MFA',
      desc: isAr
        ? 'دعوات مشفرة لملاك المتاجر مع فرض TOTP على الحسابات الإدارية.'
        : 'Encrypted merchant owner invitations with enforced TOTP verification.',
    },
    {
      icon: Activity,
      title: isAr ? 'جلسات مراقبة وسجل تدقيق' : 'Audited Administrative Sessions',
      desc: isAr
        ? 'توثيق كافة الإجراءات الحساسة لحماية عزل البيانات وسلامتها.'
        : 'Every sensitive platform operation is tracked for tenant isolation.',
    },
  ];

  return (
    <main className="mx-auto flex min-h-[calc(100vh-88px)] max-w-5xl items-center justify-center px-3 py-6 sm:px-6 sm:py-8">
      <div className="grid w-full min-w-0 overflow-hidden rounded-[calc(var(--radius-card)+8px)] border border-border bg-card shadow-[var(--shadow-raised)] md:grid-cols-[1.02fr_1.1fr]">
        {/* Executive Dark Security Panel */}
        <section
          aria-label={isAr ? 'معلومات أمان إدارة المنصة' : 'Platform security overview'}
          className="relative flex min-w-0 flex-col justify-between gap-6 overflow-hidden bg-[var(--sidebar-bg)] px-4 py-6 text-[var(--sidebar-fg)] sm:gap-8 sm:p-9"
          style={{
            backgroundImage:
              'radial-gradient(circle at 18% 18%, rgba(178, 116, 76, 0.28), transparent 55%), radial-gradient(circle at 86% 84%, rgba(132, 43, 59, 0.34), transparent 60%)',
          }}
        >
          <div className="min-w-0 space-y-4">
            <Badge
              variant="outline"
              className="w-fit max-w-full border-[var(--sidebar-border)] bg-white/5 text-[var(--sidebar-active-fg)]"
            >
              <Lock className="me-1.5 size-3 shrink-0" aria-hidden="true" />
              <span>{isAr ? 'بوابة الحوكمة المركزية' : 'CENTRAL GOVERNANCE'}</span>
            </Badge>

            <div className="space-y-2">
              <h2 className="text-2xl font-bold tracking-tight text-[var(--sidebar-fg)] sm:text-[1.75rem]">
                {isAr ? 'لوحة تحكم إدارة المنصة' : 'RetailFlow Platform Console'}
              </h2>
              <p className="text-sm leading-relaxed text-[var(--sidebar-muted)]">
                {isAr
                  ? 'بيئة إدارية معزولة لإدارة المتاجر، اعتماد الملاك، ومراقبة أمان المنصة.'
                  : 'Isolated administrative workspace for store onboarding, lifecycle control, and platform security.'}
              </p>
            </div>
          </div>

          <ul className="space-y-4">
            {highlights.map(item => {
              const Icon = item.icon;
              return (
                <li key={item.title} className="flex min-w-0 items-start gap-3">
                  <span className="mt-0.5 inline-flex size-8 shrink-0 items-center justify-center rounded-[var(--radius-control)] border border-[var(--sidebar-border)] bg-white/5 text-[var(--sidebar-active-fg)]">
                    <Icon className="size-4" aria-hidden="true" />
                  </span>
                  <div className="min-w-0 space-y-0.5">
                    <p className="text-sm font-semibold text-[var(--sidebar-fg)]">{item.title}</p>
                    <p className="text-xs leading-relaxed text-[var(--sidebar-muted)]">{item.desc}</p>
                  </div>
                </li>
              );
            })}
          </ul>

          <div className="flex flex-wrap items-center justify-between gap-2 border-t border-[var(--sidebar-border)] pt-4 text-xs text-[var(--sidebar-muted)]">
            <span>{isAr ? 'الصلاحية المطلوبة' : 'Required Role'}</span>
            <code dir="ltr" className="max-w-full rounded-md bg-white/10 px-2 py-0.5 font-mono text-[11px] text-[var(--sidebar-active-fg)]">
              PlatformAdmin + TOTP
            </code>
          </div>
        </section>

        {/* Auth Form Panel */}
        <section className="flex min-w-0 flex-col justify-center px-4 py-6 sm:p-10">
          <div className="mx-auto w-full min-w-0 max-w-sm space-y-6">
            <div className="space-y-2">
              <div className="inline-flex size-10 items-center justify-center rounded-[var(--radius-control)] border border-border bg-well/70 text-primary shadow-xs">
                <ShieldCheck className="size-5" aria-hidden="true" />
              </div>
              <h1 className="text-xl font-bold tracking-tight text-foreground sm:text-2xl">
                {authMode === 'forgot'
                  ? isAr ? 'إعادة تعيين كلمة مرور المنصة' : 'Platform Password Reset'
                  : isAr ? 'دخول إدارة المنصة' : 'Platform Admin Sign In'}
              </h1>
              <p className="text-sm text-muted-foreground">
                {isAr
                  ? 'يتطلب هذا القسم صلاحية PlatformAdmin والمصادقة الثنائية TOTP.'
                  : 'Requires PlatformAdmin role and TOTP multi-factor verification.'}
              </p>
            </div>

            {authMode === 'login' ? (
              <div className="space-y-4">
                <ApiErrorBanner error={error} />
                <form onSubmit={onLogin} className="space-y-4">
                  <div className="space-y-1.5">
                    <Label htmlFor="platEmail">{isAr ? 'البريد الإلكتروني' : 'Email'}</Label>
                    <Input
                      id="platEmail"
                      type="email"
                      dir="ltr"
                      autoComplete="username"
                      placeholder="admin@retailflow.local"
                      value={email}
                      onChange={event => onEmailChange(event.target.value)}
                      required
                    />
                  </div>
                  <div className="space-y-1.5">
                    <Label htmlFor="platPass">{isAr ? 'كلمة المرور' : 'Password'}</Label>
                    <PasswordInput
                      id="platPass"
                      dir="ltr"
                      autoComplete="current-password"
                      value={password}
                      onChange={event => onPasswordChange(event.target.value)}
                      required
                    />
                  </div>
                  <div className="space-y-2">
                    <Label htmlFor="platTotp">{isAr ? 'رمز المصادقة (TOTP)' : 'TOTP Code'}</Label>
                    <div className="flex max-w-full justify-center overflow-x-auto py-0.5">
                      <CodeSlots
                        id="platTotp"
                        length={6}
                        value={twoFactorCode}
                        onChange={onTwoFactorCodeChange}
                        status={twoFactorStatus ?? (error ? 'error' : 'idle')}
                        slotSize={36}
                        gap={6}
                        ariaLabel={isAr ? 'رمز المصادقة (TOTP)' : 'TOTP Code'}
                      />
                    </div>
                  </div>
                  <Button type="submit" effect="specular" className="w-full">
                    {isAr ? 'دخول إدارة المنصة' : 'Sign In to Platform'}
                  </Button>
                </form>
                <div className="text-center">
                  <button
                    type="button"
                    onClick={onSwitchToForgot}
                    className="text-xs font-medium text-primary underline underline-offset-4 hover:text-primary/80"
                  >
                    {isAr ? 'نسيت كلمة المرور؟' : 'Forgot password?'}
                  </button>
                </div>
              </div>
            ) : (
              <div className="space-y-4">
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
                    <Input
                      id="platForgotEmail"
                      type="email"
                      dir="ltr"
                      autoComplete="email"
                      value={forgotEmail}
                      onChange={event => onForgotEmailChange(event.target.value)}
                      disabled={forgotLoading}
                      required
                    />
                  </div>
                  <Button type="submit" effect="specular" className="w-full" disabled={forgotLoading}>
                    {forgotLoading
                      ? isAr ? 'جارٍ الإرسال...' : 'Sending...'
                      : isAr ? 'إرسال رابط إعادة التعيين' : 'Send Reset Link'}
                  </Button>
                </form>
                <div className="text-center">
                  <button
                    type="button"
                    onClick={onBackToLogin}
                    className="text-xs font-medium text-foreground underline underline-offset-4 hover:text-primary"
                  >
                    {isAr ? 'العودة لتسجيل الدخول' : 'Back to Sign In'}
                  </button>
                </div>
              </div>
            )}
          </div>
        </section>
      </div>
    </main>
  );
}
