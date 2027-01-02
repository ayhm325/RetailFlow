import { useCallback, useEffect, useState, type FormEvent } from 'react';
import {
  AlertTriangle,
  ArrowLeft,
  Check,
  Copy,
  Download,
  KeyRound,
  Printer,
  RefreshCw,
  ShieldCheck,
} from 'lucide-react';
import type { ApiError } from '@/api/client';
import type {
  AuthenticatedUserDto,
  MfaChallengeType,
  TwoFactorSetupDto,
} from '@/api/contracts';
import { storeAuthApi, storeTeamAuthApi } from '@/api/endpoints';
import { ApiErrorBanner } from '@/components/shared/ApiErrorBanner';
import { Alert, AlertDescription } from '@/components/ui/alert';
import { Button } from '@/components/ui/button';
import { Card, CardContent, CardDescription, CardHeader, CardTitle } from '@/components/ui/card';
import { Input } from '@/components/ui/input';
import { Label } from '@/components/ui/label';
import { Skeleton } from '@/components/ui/skeleton';
import { QrCodeSvg } from './QrCodeSvg';
import { TotpCodeInput } from './TotpCodeInput';

export interface MerchantMfaFlowProps {
  slug: string;
  challengeType: MfaChallengeType;
  isAr: boolean;
  onCompleted: (user: AuthenticatedUserDto) => void;
  onCancel: () => void;
  portalKind?: 'storefront' | 'merchant';
}

type FlowState =
  | { stage: 'enrollment'; setup: TwoFactorSetupDto | null; loadingSetup: boolean }
  | { stage: 'recovery-codes'; user: AuthenticatedUserDto; recoveryCodes: string[] }
  | { stage: 'verification'; method: 'totp' | 'recovery' };

export function MerchantMfaFlow({
  slug,
  challengeType,
  isAr,
  onCompleted,
  onCancel,
  portalKind = 'merchant',
}: MerchantMfaFlowProps) {
  const authApi = portalKind === 'merchant' ? storeTeamAuthApi : storeAuthApi;
  const [flow, setFlow] = useState<FlowState>(() =>
    challengeType === 'enrollment'
      ? { stage: 'enrollment', setup: null, loadingSetup: true }
      : { stage: 'verification', method: 'totp' }
  );
  const [totpCode, setTotpCode] = useState('');
  const [codeVerified, setCodeVerified] = useState(false);
  const [recoveryCode, setRecoveryCode] = useState('');
  const [busy, setBusy] = useState(false);
  const [error, setError] = useState<ApiError | string | null>(null);
  const [copiedKey, setCopiedKey] = useState(false);
  const [copiedCodes, setCopiedCodes] = useState(false);
  const [acknowledgedCodes, setAcknowledgedCodes] = useState(false);

  const loadEnrollmentSetup = useCallback(async () => {
    setError(null);
    setFlow({ stage: 'enrollment', setup: null, loadingSetup: true });
    try {
      const setup = await authApi.beginMfaEnrollmentSetup(slug);
      setFlow({ stage: 'enrollment', setup, loadingSetup: false });
    } catch (cause) {
      setError(cause as ApiError);
      setFlow({ stage: 'enrollment', setup: null, loadingSetup: false });
    }
  }, [slug]);

  useEffect(() => {
    if (challengeType !== 'enrollment') {
      return;
    }

    let cancelled = false;
    storeAuthApi
      .beginMfaEnrollmentSetup(slug)
      .then((setup) => {
        if (!cancelled) {
          setFlow({ stage: 'enrollment', setup, loadingSetup: false });
        }
      })
      .catch((cause) => {
        if (!cancelled) {
          setError(cause as ApiError);
          setFlow({ stage: 'enrollment', setup: null, loadingSetup: false });
        }
      });

    return () => {
      cancelled = true;
    };
  }, [challengeType, slug]);

  const handleCancel = async () => {
    setBusy(true);
    try {
      await authApi.cancelMfaChallenge(slug);
    } catch {
      // Ignore cancel errors and return to sign-in cleanly.
    } finally {
      setBusy(false);
      onCancel();
    }
  };

  const handleCopySharedKey = async (sharedKey: string) => {
    try {
      await navigator.clipboard.writeText(sharedKey);
      setCopiedKey(true);
      setTimeout(() => setCopiedKey(false), 2000);
    } catch {
      // Clipboard may be unavailable in restricted contexts.
    }
  };

  const handleCopyRecoveryCodes = async (codes: string[]) => {
    try {
      await navigator.clipboard.writeText(codes.join('\n'));
      setCopiedCodes(true);
      setTimeout(() => setCopiedCodes(false), 2000);
    } catch {
      // Clipboard may be unavailable in restricted contexts.
    }
  };

  const handleDownloadRecoveryCodes = (codes: string[]) => {
    const content = [
      `RetailFlow (${slug}) — Merchant MFA Recovery Codes`,
      'Keep these single-use recovery codes in a safe place.',
      '',
      ...codes,
    ].join('\n');
    const blob = new Blob([content], { type: 'text/plain;charset=utf-8' });
    const url = URL.createObjectURL(blob);
    const link = document.createElement('a');
    link.href = url;
    link.download = `retailflow-${slug}-recovery-codes.txt`;
    link.click();
    URL.revokeObjectURL(url);
  };

  const handleEnrollVerify = async (event: FormEvent<HTMLFormElement>) => {
    event.preventDefault();
    if (totpCode.trim().length !== 6) {
      setError(
        isAr
          ? 'يرجى إدخال رمز التحقق المكون من 6 أرقام.'
          : 'Please enter the 6-digit verification code.'
      );
      return;
    }

    setBusy(true);
    setError(null);
    setCodeVerified(false);
    try {
      const result = await authApi.completeMfaEnrollment(slug, totpCode.trim());
      setCodeVerified(true);
      await new Promise(resolve => window.setTimeout(resolve, 650));
      setTotpCode('');
      setCodeVerified(false);
      setAcknowledgedCodes(false);
      setFlow({
        stage: 'recovery-codes',
        user: result.user,
        recoveryCodes: result.recoveryCodes,
      });
    } catch (cause) {
      setError(cause as ApiError);
    } finally {
      setBusy(false);
    }
  };

  const handleVerifyLogin = async (event: FormEvent<HTMLFormElement>) => {
    event.preventDefault();
    if (flow.stage !== 'verification') return;

    if (flow.method === 'totp' && totpCode.trim().length !== 6) {
      setError(
        isAr
          ? 'يرجى إدخال رمز المصادقة المكون من 6 أرقام.'
          : 'Please enter the 6-digit authenticator code.'
      );
      return;
    }

    if (flow.method === 'recovery' && !recoveryCode.trim()) {
      setError(
        isAr
          ? 'يرجى إدخال رمز الاسترداد.'
          : 'Please enter a recovery code.'
      );
      return;
    }

    setBusy(true);
    setError(null);
    setCodeVerified(false);
    try {
      const user = await authApi.verifyMfaChallenge(slug, {
        twoFactorCode: flow.method === 'totp' ? totpCode.trim() : undefined,
        recoveryCode: flow.method === 'recovery' ? recoveryCode.trim() : undefined,
      });
      if (flow.method === 'totp') {
        setCodeVerified(true);
        await new Promise(resolve => window.setTimeout(resolve, 650));
      }
      setTotpCode('');
      setCodeVerified(false);
      setRecoveryCode('');
      onCompleted(user);
    } catch (cause) {
      setError(cause as ApiError);
    } finally {
      setBusy(false);
    }
  };

  if (flow.stage === 'recovery-codes') {
    return (
      <main className="mx-auto max-w-lg px-4 py-10">
        <Card>
          <CardHeader>
            <CardTitle className="flex items-center gap-2 text-lg">
              <ShieldCheck className="size-5 text-ok-ink" aria-hidden="true" />
              <span>
                {isAr ? 'احفظ رموز الاسترداد الاحتياطية' : 'Save Your Recovery Codes'}
              </span>
            </CardTitle>
            <CardDescription>
              {isAr
                ? 'تم تفعيل المصادقة الثنائية بنجاح. تُعرض هذه الرموز لمرة واحدة فقط ولن تتمكن من استرجاعها لاحقاً.'
                : 'MFA is now active. These single-use codes are shown once only and cannot be retrieved later.'}
            </CardDescription>
          </CardHeader>
          <CardContent className="space-y-4">
            <Alert variant="warning" className="text-xs">
              <AlertTriangle className="size-4 shrink-0" aria-hidden="true" />
              <AlertDescription className="text-xs text-warn-ink">
                {isAr
                  ? 'كل رمز صالح للاستخدام مرة واحدة فقط عند فقدان تطبيق المصادقة. احفظها في مكان آمن.'
                  : 'Each code can be used once if you lose access to your authenticator app. Store them securely.'}
              </AlertDescription>
            </Alert>

            <div
              dir="ltr"
              className="grid grid-cols-2 gap-2 rounded-[var(--radius-control)] border border-border bg-muted/40 p-3 font-mono text-sm tabular-nums"
            >
              {flow.recoveryCodes.map(code => (
                <div key={code} className="rounded bg-background px-2 py-1 text-center">
                  {code}
                </div>
              ))}
            </div>

            <div className="flex flex-wrap gap-2">
              <Button
                type="button"
                variant="outline"
                size="sm"
                onClick={() => void handleCopyRecoveryCodes(flow.recoveryCodes)}
              >
                {copiedCodes ? <Check className="size-3.5" aria-hidden="true" /> : <Copy className="size-3.5" aria-hidden="true" />}
                <span>
                  {copiedCodes
                    ? (isAr ? 'تم النسخ' : 'Copied')
                    : (isAr ? 'نسخ الرموز' : 'Copy Codes')}
                </span>
              </Button>
              <Button
                type="button"
                variant="outline"
                size="sm"
                onClick={() => handleDownloadRecoveryCodes(flow.recoveryCodes)}
              >
                <Download className="size-3.5" aria-hidden="true" />
                <span>{isAr ? 'تنزيل (.txt)' : 'Download (.txt)'}</span>
              </Button>
              <Button
                type="button"
                variant="outline"
                size="sm"
                onClick={() => window.print()}
              >
                <Printer className="size-3.5" aria-hidden="true" />
                <span>{isAr ? 'طباعة' : 'Print'}</span>
              </Button>
            </div>

            <label className="flex cursor-pointer items-start gap-2.5 rounded-[var(--radius-control)] border border-border p-3 text-sm">
              <input
                type="checkbox"
                className="mt-1 size-4 accent-primary"
                checked={acknowledgedCodes}
                onChange={e => setAcknowledgedCodes(e.target.checked)}
              />
              <span>
                {isAr
                  ? 'أؤكد أنني قمت بحفظ رموز الاسترداد في مكان آمن وأدرك أنها لن تُعرض مرة أخرى.'
                  : 'I confirm I have saved these recovery codes in a safe place and understand they will not be shown again.'}
              </span>
            </label>

            <Button
              type="button"
              className="w-full"
              disabled={!acknowledgedCodes}
              onClick={() => onCompleted(flow.user)}
            >
              {isAr ? 'المتابعة إلى لوحة التاجر' : 'Continue to Merchant Dashboard'}
            </Button>
          </CardContent>
        </Card>
      </main>
    );
  }

  if (flow.stage === 'enrollment') {
    return (
      <main className="mx-auto max-w-lg px-4 py-10">
        <Card>
          <CardHeader>
            <CardTitle className="flex items-center gap-2 text-lg">
              <ShieldCheck className="size-5 text-primary" aria-hidden="true" />
              <span>
                {isAr ? 'إعداد المصادقة الثنائية للتاجر (TOTP)' : 'Merchant MFA Enrollment (TOTP)'}
              </span>
            </CardTitle>
            <CardDescription>
              {isAr
                ? 'حماية حساب مالك المتجر تتطلب تفعيل المصادقة الثنائية عبر تطبيق مثل Google Authenticator أو Microsoft Authenticator قبل فتح لوحة التاجر.'
                : 'MerchantOwner accounts require TOTP two-factor authentication (Google Authenticator or Microsoft Authenticator) before accessing the merchant dashboard.'}
            </CardDescription>
          </CardHeader>
          <CardContent className="space-y-5">
            <ApiErrorBanner error={error} />

            {flow.loadingSetup ? (
              <div className="space-y-3" role="status" aria-live="polite">
                <Skeleton className="mx-auto h-48 w-48" />
                <Skeleton className="h-10 w-full" />
              </div>
            ) : !flow.setup ? (
              <div className="space-y-3">
                <Button
                  type="button"
                  variant="outline"
                  className="w-full"
                  onClick={() => void loadEnrollmentSetup()}
                >
                  <RefreshCw className="size-4" aria-hidden="true" />
                  <span>{isAr ? 'إعادة تحميل رمز الإعداد' : 'Retry Setup'}</span>
                </Button>
              </div>
            ) : (
              <form onSubmit={handleEnrollVerify} className="space-y-5">
                <ol className="list-inside list-decimal space-y-1 text-xs text-muted-foreground">
                  <li>
                    {isAr
                      ? 'افتح تطبيق Google Authenticator أو Microsoft Authenticator على هاتفك.'
                      : 'Open Google Authenticator or Microsoft Authenticator on your phone.'}
                  </li>
                  <li>
                    {isAr
                      ? 'امسح رمز الاستجابة السريعة (QR) أدناه أو أدخل المفتاح يدوياً.'
                      : 'Scan the QR code below or enter the setup key manually.'}
                  </li>
                  <li>
                    {isAr
                      ? 'أدخل الرمز المكون من 6 أرقام لتفعيل الحماية.'
                      : 'Enter the 6-digit code generated by the app to activate MFA.'}
                  </li>
                </ol>

                <div className="flex justify-center">
                  <QrCodeSvg
                    value={flow.setup.authenticatorUri}
                    label={isAr ? 'رمز QR لتطبيق المصادقة' : 'Authenticator QR code'}
                  />
                </div>

                <div className="space-y-1.5 rounded-[var(--radius-control)] border border-border bg-muted/40 p-3 text-xs">
                  <div className="flex items-center justify-between gap-2">
                    <span className="font-semibold text-foreground">
                      {isAr ? 'مفتاح الإعداد اليدوي:' : 'Manual setup key:'}
                    </span>
                    <Button
                      type="button"
                      variant="ghost"
                      size="sm"
                      className="h-7 px-2 text-xs"
                      onClick={() => void handleCopySharedKey(flow.setup!.sharedKey)}
                    >
                      {copiedKey ? <Check className="size-3.5" aria-hidden="true" /> : <Copy className="size-3.5" aria-hidden="true" />}
                      <span>{copiedKey ? (isAr ? 'تم النسخ' : 'Copied') : (isAr ? 'نسخ' : 'Copy')}</span>
                    </Button>
                  </div>
                  <p dir="ltr" className="break-all font-mono text-sm text-foreground select-all">
                    {flow.setup.sharedKey}
                  </p>
                </div>

                <div className="space-y-2">
                  <Label htmlFor="enroll-totp-0" className="block text-center">
                    {isAr ? 'أدخل رمز التحقق (6 أرقام)' : 'Enter 6-digit verification code'}
                  </Label>
                  <TotpCodeInput
                    idPrefix="enroll-totp"
                    value={totpCode}
                    onChange={setTotpCode}
                    status={codeVerified ? 'success' : error ? 'error' : 'idle'}
                    disabled={busy}
                    isAr={isAr}
                  />
                </div>

                <Button type="submit" className="w-full" disabled={busy}>
                  {busy
                    ? (isAr ? 'جارٍ التحقق والتفعيل...' : 'Verifying and activating...')
                    : (isAr ? 'تحقق وتفعيل MFA' : 'Verify and Activate MFA')}
                </Button>
              </form>
            )}

            <Button
              type="button"
              variant="outline"
              size="sm"
              className="w-full"
              disabled={busy}
              onClick={() => void handleCancel()}
            >
              <ArrowLeft className="size-3.5 rtl:rotate-180" aria-hidden="true" />
              <span>{isAr ? 'العودة إلى تسجيل الدخول' : 'Back to Sign In'}</span>
            </Button>
          </CardContent>
        </Card>
      </main>
    );
  }

  return (
    <main className="mx-auto max-w-md px-4 py-10">
      <Card>
        <CardHeader>
          <CardTitle className="flex items-center gap-2 text-lg">
            <KeyRound className="size-5 text-primary" aria-hidden="true" />
            <span>
              {isAr ? 'التحقق الثنائي لحساب التاجر' : 'Merchant Two-Factor Verification'}
            </span>
          </CardTitle>
          <CardDescription>
            {flow.method === 'totp'
              ? (isAr
                  ? 'أدخل الرمز المكون من 6 أرقام من تطبيق المصادقة الخاص بك للمتابعة.'
                  : 'Enter the 6-digit code from your authenticator app to complete sign-in.')
              : (isAr
                  ? 'أدخل أحد رموز الاسترداد الاحتياطية (يُستخدم لمرة واحدة فقط).'
                  : 'Enter one of your single-use backup recovery codes.')}
          </CardDescription>
        </CardHeader>
        <CardContent className="space-y-4">
          <ApiErrorBanner error={error} />

          <form onSubmit={handleVerifyLogin} className="space-y-4">
            {flow.method === 'totp' ? (
              <div className="space-y-2">
                <Label htmlFor="verify-totp-0" className="block text-center">
                  {isAr ? 'رمز المصادقة (6 أرقام)' : 'Authenticator code (6 digits)'}
                </Label>
                <TotpCodeInput
                  idPrefix="verify-totp"
                  value={totpCode}
                  onChange={setTotpCode}
                  status={codeVerified ? 'success' : error ? 'error' : 'idle'}
                  disabled={busy}
                  isAr={isAr}
                />
              </div>
            ) : (
              <div className="space-y-1.5">
                <Label htmlFor="verify-recovery-code">
                  {isAr ? 'رمز الاسترداد' : 'Recovery Code'}
                </Label>
                <Input
                  id="verify-recovery-code"
                  dir="ltr"
                  autoFocus
                  disabled={busy}
                  value={recoveryCode}
                  onChange={e => setRecoveryCode(e.target.value)}
                  placeholder="XXXXX-XXXXX"
                  required
                />
              </div>
            )}

            <Button type="submit" className="w-full" disabled={busy}>
              {busy
                ? (isAr ? 'جارٍ التحقق...' : 'Verifying...')
                : (isAr ? 'تأكيد الدخول' : 'Verify & Sign In')}
            </Button>
          </form>

          <div className="flex flex-col gap-2">
            <Button
              type="button"
              variant="ghost"
              size="sm"
              disabled={busy}
              onClick={() => {
                setError(null);
                setTotpCode('');
                setRecoveryCode('');
                setFlow({
                  stage: 'verification',
                  method: flow.method === 'totp' ? 'recovery' : 'totp',
                });
              }}
            >
              {flow.method === 'totp'
                ? (isAr ? 'استخدام رمز استرداد بدلاً من ذلك' : 'Use a recovery code instead')
                : (isAr ? 'استخدام تطبيق المصادقة (TOTP)' : 'Use authenticator app (TOTP)')}
            </Button>

            <Button
              type="button"
              variant="outline"
              size="sm"
              disabled={busy}
              onClick={() => void handleCancel()}
            >
              <ArrowLeft className="size-3.5 rtl:rotate-180" aria-hidden="true" />
              <span>{isAr ? 'العودة إلى تسجيل الدخول' : 'Back to Sign In'}</span>
            </Button>
          </div>
        </CardContent>
      </Card>
    </main>
  );
}
