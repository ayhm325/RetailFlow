import { useEffect, useRef, useState, type FormEvent } from 'react';
import { ApiError } from '@/api/client';
import { getUserFacingErrorMessage } from '@/api/error-messages';
import type { AuthenticatedUserDto, MfaChallengeType } from '@/api/contracts';
import { storeAuthApi, storeTeamAuthApi } from '@/api/endpoints';
import { ApiErrorBanner } from '@/components/shared/ApiErrorBanner';
import { Button } from '@/components/ui/button';
import { Input } from '@/components/ui/input';
import { Label } from '@/components/ui/label';
import { PasswordInput } from '@/components/ui/password-input';
import { useAppPreferences } from '@/lib/app-preferences';
import { usePlatformConsoleTheme } from '@/lib/use-platform-console-theme';
import { MerchantMfaFlow } from './MerchantMfaFlow';
import './Login.css';

export interface LoginProps {
  slug: string;
  previousStoreSlug?: string | null;
  pendingMfaChallengeType?: MfaChallengeType | null;
  onMfaChallengeCleared?: () => void;
  onLogoutFromSlug?: (targetSlug: string) => Promise<void>;
  onAuthenticated: (user: AuthenticatedUserDto) => void;
  onNavigate: (to: string) => void;
}

function formatAuthError(err: unknown, isAr: boolean): string {
  if (typeof err === 'string') {
    return err;
  }

  // A bare 401 from a sign-in form means rejected credentials, not an expired session.
  if (err instanceof ApiError && err.status === 401 && !err.code && !err.title) {
    return isAr
      ? 'البريد الإلكتروني أو كلمة المرور غير صحيحة. يرجى التحقق والمحاولة مرة أخرى.'
      : 'Incorrect email or password. Please check your credentials and try again.';
  }

  return getUserFacingErrorMessage(err, isAr);
}

export function Login({
  slug,
  previousStoreSlug,
  pendingMfaChallengeType = null,
  onMfaChallengeCleared,
  onLogoutFromSlug,
  onAuthenticated,
  onNavigate,
}: LoginProps) {
  const { isAr } = useAppPreferences();
  usePlatformConsoleTheme();
  const [mode, setMode] = useState<'login' | 'register'>('login');
  const [accountType, setAccountType] = useState<'customer' | 'team'>(() =>
    window.location.hostname.trim().toLowerCase().replace(/\.$/, '').split('.', 1)[0] === 'merchant'
      ? 'team'
      : 'customer'
  );
  const [loginEmail, setLoginEmail] = useState('');
  const [loginPassword, setLoginPassword] = useState('');
  const [twoFactorCode, setTwoFactorCode] = useState('');
  const [recoveryCode, setRecoveryCode] = useState('');
  const [mfaMethod, setMfaMethod] = useState<'totp' | 'recovery'>('totp');
  const [showForgot, setShowForgot] = useState(false);
  const [forgotEmail, setForgotEmail] = useState('');
  const [showResendConfirmation, setShowResendConfirmation] = useState(false);
  const [resendEmail, setResendEmail] = useState('');

  const [regName, setRegName] = useState('');
  const [regEmail, setRegEmail] = useState('');
  const [regPassword, setRegPassword] = useState('');

  const [submitting, setSubmitting] = useState(false);
  const [error, setError] = useState<ApiError | string | null>(null);
  const [feedbackKey, setFeedbackKey] = useState<'register-sent' | 'forgot-sent' | 'resend-sent' | null>(null);
  const [recoverySlugInput, setRecoverySlugInput] = useState('');
  const [recoveringSession, setRecoveringSession] = useState(false);
  const [localChallengeType, setLocalChallengeType] = useState<MfaChallengeType | null>(null);
  const [challengeDismissed, setChallengeDismissed] = useState(false);

  const effectiveChallengeType = localChallengeType ?? (challengeDismissed ? null : pendingMfaChallengeType);

  const loginHeadingRef = useRef<HTMLHeadingElement>(null);
  const registerHeadingRef = useRef<HTMLHeadingElement>(null);
  const hasMountedRef = useRef(false);

  const isRegister = mode === 'register';

  useEffect(() => {
    if (!hasMountedRef.current) {
      hasMountedRef.current = true;
      return;
    }

    if (mode === 'register') {
      registerHeadingRef.current?.focus();
    } else {
      loginHeadingRef.current?.focus();
    }
  }, [mode]);

  const feedback =
    feedbackKey === 'register-sent'
      ? isAr
        ? 'إذا كان هذا البريد مؤهلاً للتسجيل، فسيتم إرسال تعليمات التأكيد إليه.'
        : 'If this address can be registered, further instructions will be sent.'
      : feedbackKey === 'forgot-sent'
        ? isAr
          ? 'إذا كان الحساب موجوداً، فسيتم إرسال تعليمات إعادة تعيين كلمة المرور إليه.'
          : 'If the account exists, a password reset instruction has been sent.'
        : feedbackKey === 'resend-sent'
          ? isAr
            ? 'إذا كان الحساب مؤهلاً، فسيتم إرسال رابط تأكيد البريد الإلكتروني إليه.'
            : 'If the account is eligible, a confirmation email has been sent.'
          : null;

  const switchMode = (next: 'login' | 'register') => {
    setMode(next);
    setError(null);
    setFeedbackKey(null);
  };

  const switchMfaMethod = (next: 'totp' | 'recovery') => {
    setMfaMethod(next);
    setError(null);
    if (next === 'recovery') {
      setTwoFactorCode('');
    } else {
      setRecoveryCode('');
    }
  };

  const handleLogin = async (event: FormEvent<HTMLFormElement>) => {
    event.preventDefault();
    if (!loginEmail.trim() || !loginPassword) {
      setError(
        isAr
          ? 'البريد الإلكتروني وكلمة المرور مطلوبان.'
          : 'Email and password are required.'
      );
      return;
    }

    setSubmitting(true);
    setError(null);
    setFeedbackKey(null);

    try {
      const loginFn = accountType === 'team' ? storeTeamAuthApi.login : storeAuthApi.login;
      const result = await loginFn(slug, {
        email: loginEmail.trim(),
        password: loginPassword,
        twoFactorCode: mfaMethod === 'totp' ? twoFactorCode.trim() || undefined : undefined,
        recoveryCode: mfaMethod === 'recovery' ? recoveryCode.trim() || undefined : undefined,
      });
      if (result.kind === 'mfa-challenge') {
        setLoginPassword('');
        setTwoFactorCode('');
        setRecoveryCode('');
        setChallengeDismissed(false);
        setLocalChallengeType(result.challengeType);
        return;
      }

      onAuthenticated(result.user);
      onNavigate(
        accountType === 'team'
          ? `/s/${encodeURIComponent(slug)}/merchant/overview`
          : `/s/${encodeURIComponent(slug)}`
      );
    } catch (err) {
      setError(formatAuthError(err, isAr));
    } finally {
      setSubmitting(false);
    }
  };

  const handleRegister = async (event: FormEvent<HTMLFormElement>) => {
    event.preventDefault();
    if (!regName.trim() || !regEmail.trim() || !regPassword) {
      setError(
        isAr
          ? 'الاسم والبريد الإلكتروني وكلمة المرور مطلوبة.'
          : 'Display name, email, and password are required.'
      );
      return;
    }

    setSubmitting(true);
    setError(null);
    setFeedbackKey(null);

    try {
      await storeAuthApi.register(slug, {
        displayName: regName.trim(),
        email: regEmail.trim(),
        password: regPassword,
      });
      setRegPassword('');
      setFeedbackKey('register-sent');
    } catch (err) {
      setError(formatAuthError(err, isAr));
    } finally {
      setSubmitting(false);
    }
  };

  const handleForgotPassword = async (event: FormEvent<HTMLFormElement>) => {
    event.preventDefault();
    const targetEmail = (forgotEmail || loginEmail).trim();
    if (!targetEmail) {
      setError(isAr ? 'أدخل البريد الإلكتروني أولاً.' : 'Enter your email address first.');
      return;
    }

    setSubmitting(true);
    setError(null);
    setFeedbackKey(null);
    try {
      await storeAuthApi.forgotPassword(slug, { email: targetEmail });
      setFeedbackKey('forgot-sent');
      setShowForgot(false);
    } catch (err) {
      setError(formatAuthError(err, isAr));
    } finally {
      setSubmitting(false);
    }
  };

  const handleResendConfirmation = async (event: FormEvent<HTMLFormElement>) => {
    event.preventDefault();
    const targetEmail = (resendEmail || loginEmail).trim();
    if (!targetEmail) {
      setError(isAr ? 'أدخل البريد الإلكتروني أولاً.' : 'Enter your email address first.');
      return;
    }

    setSubmitting(true);
    setError(null);
    setFeedbackKey(null);

    try {
      await storeAuthApi.resendConfirmation(slug, { email: targetEmail });
      setFeedbackKey('resend-sent');
      setShowResendConfirmation(false);
    } catch (err) {
      setError(formatAuthError(err, isAr));
    } finally {
      setSubmitting(false);
    }
  };

  if (effectiveChallengeType) {
    return (
      <MerchantMfaFlow
        slug={slug}
        portalKind={accountType === 'team' ? 'merchant' : 'storefront'}
        challengeType={effectiveChallengeType}
        isAr={isAr}
        onCompleted={user => {
          setLocalChallengeType(null);
          setChallengeDismissed(true);
          onAuthenticated(user);
          onNavigate(`/s/${encodeURIComponent(slug)}/merchant/overview`);
        }}
        onCancel={() => {
          setLocalChallengeType(null);
          setChallengeDismissed(true);
          onMfaChallengeCleared?.();
        }}
      />
    );
  }

  return (
    <main className="rf-auth-page">
      <section
        className={`rf-auth-card${isRegister ? ' is-register' : ''}`}
        aria-label={isAr ? 'بوابة حساب المتجر' : 'Store Account Portal'}
      >
        <div className="rf-auth-card-bg" aria-hidden="true" />

        {/* Welcome Hero: Login Active */}
        <div
          className="rf-auth-hero rf-auth-hero--login"
          aria-hidden={isRegister}
          inert={isRegister ? true : undefined}
        >
          <span className="rf-auth-hero-eyebrow">
            <bdi dir="ltr">{slug}</bdi>
          </span>
          <h1 className="rf-auth-hero-title">
            {isAr ? 'أهلاً بعودتك إلى متجرك' : 'Welcome back to your store'}
          </h1>
          <p className="rf-auth-hero-copy">
            {isAr
              ? 'سجّل الدخول لمتابعة طلباتك وإدارة سلة التسوق أو الانتقال إلى لوحة التاجر.'
              : 'Sign in to track your orders, manage your cart, or access your merchant workspace.'}
          </p>
          <Button
            type="button"
            variant="ghost"
            className="rf-admin-hero__action border"
            onClick={() => switchMode('register')}
          >
            {isAr ? 'إنشاء حساب جديد' : 'Create an account'}
          </Button>
        </div>

        {/* Welcome Hero: Register Active */}
        <div
          className="rf-auth-hero rf-auth-hero--register"
          aria-hidden={!isRegister}
          inert={!isRegister ? true : undefined}
        >
          <span className="rf-auth-hero-eyebrow">
            <bdi dir="ltr">{slug}</bdi>
          </span>
          <h2 className="rf-auth-hero-title">
            {isAr ? 'انضم إلى عملاء المتجر' : 'Join the storefront'}
          </h2>
          <p className="rf-auth-hero-copy">
            {isAr
              ? 'أنشئ حساب عميل جديد لإتمام الطلبات بسهولة ومتابعة حالة التوصيل.'
              : 'Create a customer account to place COD orders and follow delivery status.'}
          </p>
          <Button
            type="button"
            variant="ghost"
            className="rf-admin-hero__action border"
            onClick={() => switchMode('login')}
          >
            {isAr ? 'لدي حساب بالفعل' : 'Already have an account'}
          </Button>
        </div>

        {/* Login Form Panel */}
        <div
          className="rf-auth-form rf-auth-form--login"
          aria-hidden={isRegister}
          inert={isRegister ? true : undefined}
        >
          <div className="space-y-1">
            <h2
              ref={loginHeadingRef}
              tabIndex={-1}
              className="text-xl font-bold text-foreground focus:outline-none focus-visible:ring-2 focus-visible:ring-ring"
            >
              {isAr ? 'تسجيل الدخول' : 'Sign In'}
            </h2>
            <p className="text-xs text-muted-foreground">
              {isAr ? 'استخدم بريدك الإلكتروني وكلمة المرور' : 'Enter your credentials to continue'}
            </p>
          </div>

          <div
            role="group"
            aria-label={isAr ? 'نوع الحساب' : 'Account type'}
            className="grid grid-cols-2 gap-1 rounded-[var(--radius-control)] border border-border bg-muted/40 p-1"
          >
            <Button
              type="button"
              size="sm"
              variant={accountType === 'customer' ? 'default' : 'ghost'}
              aria-pressed={accountType === 'customer'}
              data-testid="login-account-type-customer"
              onClick={() => {
                setAccountType('customer');
                setError(null);
              }}
            >
              {isAr ? 'عميل' : 'Customer'}
            </Button>
            <Button
              type="button"
              size="sm"
              variant={accountType === 'team' ? 'default' : 'ghost'}
              aria-pressed={accountType === 'team'}
              data-testid="login-account-type-team"
              onClick={() => {
                setAccountType('team');
                setError(null);
              }}
            >
              {isAr ? 'فريق المتجر' : 'Store Team'}
            </Button>
          </div>

          {!isRegister && error instanceof ApiError && error.status === 409 ? (
            <div
              role="alert"
              data-testid="active-session-recovery"
              className="space-y-2.5 rounded-[var(--radius-control)] border border-warn-ink/35 bg-warn-bg p-3 text-xs text-foreground"
            >
              <p className="font-semibold text-warn-ink">
                {isAr
                  ? 'توجد جلسة نشطة بالفعل في هذا المتصفح'
                  : 'An Active Session Already Exists'}
              </p>
              <p className="text-foreground/90">
                {isAr
                  ? 'لا يمكن بدء جلسة جديدة قبل إنهاء الجلسة الحالية (قد تكون مرتبطة بمتجر آخر أو بحساب مختلف).'
                  : 'You must sign out of the active session (which may belong to another store) before signing in here.'}
              </p>
              {previousStoreSlug && previousStoreSlug !== slug && onLogoutFromSlug ? (
                <Button
                  type="button"
                  size="sm"
                  disabled={recoveringSession}
                  onClick={async () => {
                    setRecoveringSession(true);
                    try {
                      await onLogoutFromSlug(previousStoreSlug);
                      setError(null);
                    } finally {
                      setRecoveringSession(false);
                    }
                  }}
                >
                  {isAr
                    ? `تسجيل الخروج من ${previousStoreSlug}`
                    : `Sign out from ${previousStoreSlug}`}
                </Button>
              ) : (
                <div className="flex flex-wrap items-center gap-2">
                  {onLogoutFromSlug && (
                    <>
                      <Input
                        value={recoverySlugInput}
                        onChange={(e) => setRecoverySlugInput(e.target.value)}
                        placeholder={isAr ? 'معرف المتجر السابق' : 'Previous store slug'}
                        aria-label={isAr ? 'معرف المتجر السابق' : 'Previous store slug'}
                        className="h-8 w-44 bg-background"
                        dir="ltr"
                      />
                      <Button
                        type="button"
                        size="sm"
                        disabled={recoveringSession || !recoverySlugInput.trim()}
                        onClick={async () => {
                          setRecoveringSession(true);
                          try {
                            await onLogoutFromSlug(recoverySlugInput.trim());
                            setError(null);
                          } finally {
                            setRecoveringSession(false);
                          }
                        }}
                      >
                        {isAr ? 'إنهاء الجلسة' : 'Sign out'}
                      </Button>
                    </>
                  )}
                  <Button
                    type="button"
                    size="sm"
                    variant="outline"
                    onClick={() => onNavigate('/')}
                  >
                    {isAr ? 'العودة إلى البوابة' : 'Portal'}
                  </Button>
                </div>
              )}
            </div>
          ) : (
            !isRegister && <ApiErrorBanner error={error} />
          )}
          {!isRegister && feedback && (
            <div
              role="status"
              className="rounded-[var(--radius-control)] border border-ok-ink/25 bg-ok-bg p-3 text-xs font-semibold text-ok-ink"
            >
              {feedback}
            </div>
          )}

          {showForgot ? (
            <form onSubmit={handleForgotPassword} className="space-y-3">
              <div className="space-y-1.5">
                <Label htmlFor="forgotEmail">
                  {isAr ? 'البريد الإلكتروني للاستعادة' : 'Recovery Email'}
                </Label>
                <Input
                  id="forgotEmail"
                  type="email"
                  dir="ltr"
                  autoComplete="email"
                  value={forgotEmail}
                  onChange={e => setForgotEmail(e.target.value)}
                  required
                />
              </div>
              <div className="flex flex-wrap gap-2">
                <Button type="submit" disabled={submitting}>
                  {submitting
                    ? isAr
                      ? 'جارٍ الإرسال...'
                      : 'Sending...'
                    : isAr
                      ? 'إرسال رابط الاستعادة'
                      : 'Send reset link'}
                </Button>
                <Button
                  type="button"
                  variant="ghost"
                  onClick={() => setShowForgot(false)}
                >
                  {isAr ? 'رجوع' : 'Back'}
                </Button>
              </div>
            </form>
          ) : showResendConfirmation ? (
            <form onSubmit={handleResendConfirmation} className="space-y-3">
              <div className="space-y-1.5">
                <Label htmlFor="resendConfirmationEmail">
                  {isAr ? 'البريد الإلكتروني لتأكيد الحساب' : 'Account Email to Confirm'}
                </Label>
                <Input
                  id="resendConfirmationEmail"
                  type="email"
                  dir="ltr"
                  autoComplete="email"
                  value={resendEmail}
                  onChange={e => setResendEmail(e.target.value)}
                  required
                />
              </div>
              <div className="flex flex-wrap gap-2">
                <Button type="submit" disabled={submitting}>
                  {submitting
                    ? isAr
                      ? 'جارٍ الإرسال...'
                      : 'Sending...'
                    : isAr
                      ? 'إرسال رابط التأكيد'
                      : 'Send confirmation link'}
                </Button>
                <Button
                  type="button"
                  variant="ghost"
                  onClick={() => setShowResendConfirmation(false)}
                >
                  {isAr ? 'رجوع' : 'Back'}
                </Button>
              </div>
            </form>
          ) : (
            <form onSubmit={handleLogin} className="space-y-3">
              <div className="space-y-1.5">
                <Label htmlFor="loginEmail">{isAr ? 'البريد الإلكتروني' : 'Email'}</Label>
                <Input
                  id="loginEmail"
                  type="email"
                  dir="ltr"
                  autoComplete="email"
                  value={loginEmail}
                  onChange={e => setLoginEmail(e.target.value)}
                  required
                />
              </div>
              <div className="space-y-1.5">
                <Label htmlFor="loginPassword">{isAr ? 'كلمة المرور' : 'Password'}</Label>
                <PasswordInput
                  id="loginPassword"
                  dir="ltr"
                  autoComplete="current-password"
                  value={loginPassword}
                  onChange={e => setLoginPassword(e.target.value)}
                  required
                />
              </div>
              {mfaMethod === 'totp' ? (
                <div className="space-y-1.5">
                  <Label htmlFor="login2fa">
                    {isAr ? 'رمز التحقق الثنائي (اختياري)' : '2FA Code (optional)'}
                  </Label>
                  <Input
                    id="login2fa"
                    dir="ltr"
                    inputMode="numeric"
                    autoComplete="one-time-code"
                    value={twoFactorCode}
                    onChange={e => setTwoFactorCode(e.target.value)}
                  />
                </div>
              ) : (
                <div className="space-y-1.5">
                  <Label htmlFor="loginRecoveryCode">
                    {isAr ? 'رمز الاسترداد (Recovery Code)' : 'Recovery Code'}
                  </Label>
                  <Input
                    id="loginRecoveryCode"
                    dir="ltr"
                    value={recoveryCode}
                    onChange={e => setRecoveryCode(e.target.value)}
                  />
                </div>
              )}

              <div className="flex flex-wrap items-center justify-between gap-2 text-xs">
                <button
                  type="button"
                  onClick={() => switchMfaMethod(mfaMethod === 'totp' ? 'recovery' : 'totp')}
                  className="cursor-pointer font-medium text-primary underline-offset-4 hover:underline"
                >
                  {mfaMethod === 'totp'
                    ? isAr
                      ? 'استخدام رمز استرداد'
                      : 'Use recovery code'
                    : isAr
                      ? 'استخدام رمز التحقق الثنائي'
                      : 'Use authenticator code'}
                </button>
                <div className="flex flex-wrap items-center gap-3">
                  <button
                    type="button"
                    onClick={() => {
                      setResendEmail(loginEmail);
                      setShowResendConfirmation(true);
                    }}
                    className="cursor-pointer font-medium text-foreground underline-offset-4 hover:text-primary hover:underline"
                  >
                    {isAr ? 'إعادة إرسال تأكيد البريد' : 'Resend confirmation'}
                  </button>
                  <button
                    type="button"
                    onClick={() => {
                      setForgotEmail(loginEmail);
                      setShowForgot(true);
                    }}
                    className="cursor-pointer font-medium text-foreground underline-offset-4 hover:text-primary hover:underline"
                  >
                    {isAr ? 'نسيت كلمة المرور؟' : 'Forgot password?'}
                  </button>
                </div>
              </div>

              <Button
                type="submit"
                className="w-full"
                disabled={submitting}
              >
                {submitting
                  ? isAr
                    ? 'جارٍ الدخول...'
                    : 'Signing in...'
                  : isAr
                    ? 'دخول'
                    : 'Sign In'}
              </Button>
            </form>
          )}
        </div>

        {/* Register Form Panel */}
        <div
          className="rf-auth-form rf-auth-form--register"
          aria-hidden={!isRegister}
          inert={!isRegister ? true : undefined}
        >
          <div className="space-y-1">
            <h2
              ref={registerHeadingRef}
              tabIndex={-1}
              className="text-xl font-bold text-foreground focus:outline-none focus-visible:ring-2 focus-visible:ring-ring"
            >
              {isAr ? 'حساب عميل جديد' : 'Create Customer Account'}
            </h2>
            <p className="text-xs text-muted-foreground">
              {isAr
                ? 'سيتم إرسال تعليمات التأكيد إلى بريدك الإلكتروني'
                : 'Confirmation instructions will be sent to your email'}
            </p>
          </div>

          {isRegister && <ApiErrorBanner error={error} />}
          {isRegister && feedback && (
            <div
              role="status"
              className="space-y-2 rounded-[var(--radius-control)] border border-ok-ink/25 bg-ok-bg p-3 text-sm text-ok-ink"
            >
              <p className="font-semibold">{feedback}</p>
              <p className="text-xs">
                {isAr
                  ? 'بعد تأكيد البريد الإلكتروني، يمكنك تسجيل الدخول بحسابك.'
                  : 'After confirming your email, sign in with your account.'}
              </p>
              <Button
                type="button"
                size="sm"
                variant="outline"
                onClick={() => switchMode('login')}
              >
                {isAr ? 'الانتقال إلى تسجيل الدخول' : 'Go to Sign In'}
              </Button>
            </div>
          )}

          <form onSubmit={handleRegister} className="space-y-3">
            <div className="space-y-1.5">
              <Label htmlFor="regName">{isAr ? 'الاسم الكامل' : 'Display Name'}</Label>
              <Input
                id="regName"
                autoComplete="name"
                value={regName}
                onChange={e => setRegName(e.target.value)}
                required
              />
            </div>
            <div className="space-y-1.5">
              <Label htmlFor="regEmail">{isAr ? 'البريد الإلكتروني' : 'Email'}</Label>
              <Input
                id="regEmail"
                type="email"
                dir="ltr"
                autoComplete="email"
                value={regEmail}
                onChange={e => setRegEmail(e.target.value)}
                required
              />
            </div>
            <div className="space-y-1.5">
              <Label htmlFor="regPassword">{isAr ? 'كلمة المرور' : 'Password'}</Label>
              <PasswordInput
                id="regPassword"
                dir="ltr"
                autoComplete="new-password"
                value={regPassword}
                onChange={e => setRegPassword(e.target.value)}
                required
              />
            </div>
            <Button
              type="submit"
              className="w-full"
              disabled={submitting}
            >
              {submitting
                ? isAr
                  ? 'جارٍ الإنشاء...'
                  : 'Creating...'
                : isAr
                  ? 'إنشاء حساب عميل'
                  : 'Create Customer Account'}
            </Button>
          </form>
        </div>
      </section>
    </main>
  );
}
