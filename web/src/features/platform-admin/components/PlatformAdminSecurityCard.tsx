import { useCallback, useEffect, useState, type FormEvent } from 'react';
import {
  Check,
  CheckCircle2,
  Copy,
  KeyRound,
  MonitorSmartphone,
  RefreshCw,
  ShieldAlert,
  ShieldOff,
  Trash2,
} from 'lucide-react';
import type { ApiError } from '@/api/client';
import type {
  PlatformTwoFactorSetupDto,
  PlatformUserSessionDto,
} from '@/api/contracts';
import { platformApi } from '@/api/endpoints';
import { ConsolePanel } from '@/components/console';
import { ApiErrorBanner } from '@/components/shared/ApiErrorBanner';
import { EmptyState } from '@/components/shared/EmptyState';
import { Alert, AlertDescription } from '@/components/ui/alert';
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
import { PasswordInput } from '@/components/ui/password-input';
import { Skeleton } from '@/components/ui/skeleton';
import {
  Table,
  TableBody,
  TableCell,
  TableHead,
  TableHeader,
  TableRow,
} from '@/components/ui/table';
import { Tabs, TabsContent, TabsList, TabsTrigger } from '@/components/ui/tabs';
import { QrCodeSvg } from '@/features/auth/components/QrCodeSvg';
import { formatDateTime } from '@/lib/format';

export interface PlatformAdminSecurityCardProps {
  isAr: boolean;
  locale: string;
}

export function PlatformAdminSecurityCard({ isAr, locale }: PlatformAdminSecurityCardProps) {
  const [error, setError] = useState<ApiError | string | null>(null);
  const [success, setSuccess] = useState<string | null>(null);

  // Change password
  const [currentPassword, setCurrentPassword] = useState('');
  const [newPassword, setNewPassword] = useState('');
  const [confirmPassword, setConfirmPassword] = useState('');
  const [changingPassword, setChangingPassword] = useState(false);

  // Active sessions
  const [sessions, setSessions] = useState<PlatformUserSessionDto[]>([]);
  const [sessionsLoading, setSessionsLoading] = useState(false);
  const [revokeAllOpen, setRevokeAllOpen] = useState(false);
  const [revokingSessions, setRevokingSessions] = useState(false);

  // 2FA management
  const [replacePassword, setReplacePassword] = useState('');
  const [replaceCurrentCode, setReplaceCurrentCode] = useState('');
  const [replaceSetup, setReplaceSetup] = useState<PlatformTwoFactorSetupDto | null>(null);
  const [replaceNewCode, setReplaceNewCode] = useState('');
  const [replaceBusy, setReplaceBusy] = useState(false);

  const [regenCode, setRegenCode] = useState('');
  const [regenBusy, setRegenBusy] = useState(false);
  const [recoveryCodes, setRecoveryCodes] = useState<string[] | null>(null);
  const [copiedCodes, setCopiedCodes] = useState(false);

  const [disableOpen, setDisableOpen] = useState(false);
  const [disablePassword, setDisablePassword] = useState('');
  const [disableCode, setDisableCode] = useState('');
  const [disableBusy, setDisableBusy] = useState(false);

  const loadSessions = useCallback(async (signal?: AbortSignal) => {
    if (typeof platformApi.listSessions !== 'function') return;
    setSessionsLoading(true);
    try {
      const list = await platformApi.listSessions(signal);
      if (!signal?.aborted && Array.isArray(list)) {
        setSessions(list);
      }
    } catch (err) {
      if (!signal?.aborted) setError(err as ApiError);
    } finally {
      if (!signal?.aborted) setSessionsLoading(false);
    }
  }, []);

  useEffect(() => {
    if (typeof platformApi.listSessions !== 'function') return;
    const controller = new AbortController();
    let cancelled = false;
    platformApi
      .listSessions(controller.signal)
      .then((list) => {
        if (!cancelled && !controller.signal.aborted && Array.isArray(list)) {
          setSessions(list);
        }
      })
      .catch((err) => {
        if (!cancelled && !controller.signal.aborted) {
          setError(err as ApiError);
        }
      });
    return () => {
      cancelled = true;
      controller.abort();
    };
  }, []);

  const handleChangePassword = async (e: FormEvent) => {
    e.preventDefault();
    setError(null);
    setSuccess(null);

    if (!currentPassword || !newPassword) {
      setError(isAr ? 'أدخل كلمة المرور الحالية والجديدة.' : 'Enter current and new passwords.');
      return;
    }
    if (newPassword !== confirmPassword) {
      setError(isAr ? 'تأكيد كلمة المرور غير مطابق.' : 'New password and confirmation do not match.');
      return;
    }

    setChangingPassword(true);
    try {
      await platformApi.changePassword({ currentPassword, newPassword });
      setCurrentPassword('');
      setNewPassword('');
      setConfirmPassword('');
      setSuccess(isAr ? 'تم تحديث كلمة المرور بنجاح.' : 'Password updated successfully.');
    } catch (err) {
      setError(err as ApiError);
    } finally {
      setChangingPassword(false);
    }
  };

  const handleRevokeAllSessions = async () => {
    setError(null);
    setSuccess(null);
    setRevokingSessions(true);
    try {
      const res = await platformApi.revokeAllSessions();
      setRevokeAllOpen(false);
      setSuccess(
        isAr
          ? `تم إنهاء ${res.revokedCount} جلسة نشطة.`
          : `Revoked ${res.revokedCount} active session(s).`
      );
      await loadSessions();
    } catch (err) {
      setError(err as ApiError);
    } finally {
      setRevokingSessions(false);
    }
  };

  const handleBeginReplace2fa = async (e: FormEvent) => {
    e.preventDefault();
    setError(null);
    setSuccess(null);
    setReplaceBusy(true);
    try {
      const setup = await platformApi.beginTwoFactorReplacement({
        currentPassword: replacePassword,
        currentTwoFactorCode: replaceCurrentCode.trim() || undefined,
      });
      setReplaceSetup(setup);
      setReplacePassword('');
      setReplaceCurrentCode('');
    } catch (err) {
      setError(err as ApiError);
    } finally {
      setReplaceBusy(false);
    }
  };

  const handleConfirmReplace2fa = async (e: FormEvent) => {
    e.preventDefault();
    setError(null);
    setSuccess(null);
    setReplaceBusy(true);
    try {
      const res = await platformApi.confirmTwoFactorReplacement({ newCode: replaceNewCode.trim() });
      setReplaceSetup(null);
      setReplaceNewCode('');
      setRecoveryCodes(res.recoveryCodes);
      setSuccess(
        isAr
          ? 'تم استبدال تطبيق المصادقة وتحديث رموز الاسترداد.'
          : 'Authenticator replaced and new recovery codes generated.'
      );
    } catch (err) {
      setError(err as ApiError);
    } finally {
      setReplaceBusy(false);
    }
  };

  const handleRegenerateCodes = async (e: FormEvent) => {
    e.preventDefault();
    setError(null);
    setSuccess(null);
    setRegenBusy(true);
    try {
      const res = await platformApi.regenerateRecoveryCodes({ twoFactorCode: regenCode.trim() });
      setRegenCode('');
      setRecoveryCodes(res.recoveryCodes);
      setSuccess(
        isAr
          ? 'تم إنشاء رموز استرداد جديدة. احفظها في مكان آمن الآن.'
          : 'New recovery codes generated. Save them somewhere safe now.'
      );
    } catch (err) {
      setError(err as ApiError);
    } finally {
      setRegenBusy(false);
    }
  };

  const handleDisable2fa = async (e: FormEvent) => {
    e.preventDefault();
    setError(null);
    setSuccess(null);
    setDisableBusy(true);
    try {
      await platformApi.disableTwoFactor({
        currentPassword: disablePassword,
        twoFactorCode: disableCode.trim() || undefined,
      });
      setDisableOpen(false);
      setDisablePassword('');
      setDisableCode('');
      setSuccess(isAr ? 'تم تعطيل التحقق الثنائي.' : 'Two-factor authentication disabled.');
    } catch (err) {
      setError(err as ApiError);
    } finally {
      setDisableBusy(false);
    }
  };

  const copyRecoveryCodes = async () => {
    if (!recoveryCodes) return;
    try {
      await navigator.clipboard.writeText(recoveryCodes.join('\n'));
      setCopiedCodes(true);
      window.setTimeout(() => setCopiedCodes(false), 1800);
    } catch {
      // Clipboard may be unavailable.
    }
  };

  return (
    <ConsolePanel
      title={isAr ? 'أمان حسابك وجلساتك' : 'Your Account Security & Sessions'}
      description={
        isAr
          ? 'تغيير كلمة المرور، ومراجعة الجلسات النشطة، وإدارة التحقق الثنائي (2FA) ورموز الاسترداد.'
          : 'Update your password, review active sessions, and manage 2FA authenticator & recovery codes.'
      }
    >
      <div className="space-y-4">
        <ApiErrorBanner error={error} />
        {success ? (
          <Alert variant="success" role="status">
            <CheckCircle2 className="size-4 shrink-0" aria-hidden="true" />
            <AlertDescription className="text-ok-ink">{success}</AlertDescription>
          </Alert>
        ) : null}

        {recoveryCodes ? (
          <div className="space-y-3 rounded-lg border border-warn-ink/30 bg-warn-bg/60 p-4">
            <div className="flex flex-wrap items-center justify-between gap-2">
              <p className="text-xs font-semibold text-warn-ink">
                {isAr
                  ? 'رموز الاسترداد الجديدة (تظهر مرة واحدة فقط):'
                  : 'New Recovery Codes (shown once only):'}
              </p>
              <Button type="button" size="sm" variant="outline" onClick={() => void copyRecoveryCodes()}>
                {copiedCodes ? (
                  <Check className="size-3.5 text-ok-ink" aria-hidden="true" />
                ) : (
                  <Copy className="size-3.5" aria-hidden="true" />
                )}
                {copiedCodes ? (isAr ? 'تم النسخ' : 'Copied') : isAr ? 'نسخ الرموز' : 'Copy Codes'}
              </Button>
            </div>
            <div dir="ltr" className="grid grid-cols-2 gap-2 font-mono text-xs sm:grid-cols-4">
              {recoveryCodes.map((c) => (
                <code key={c} className="rounded border border-border bg-card px-2 py-1 text-center">
                  {c}
                </code>
              ))}
            </div>
          </div>
        ) : null}

        <Tabs dir={isAr ? 'rtl' : 'ltr'} defaultValue="password" className="space-y-4">
          <TabsList>
            <TabsTrigger value="password">{isAr ? 'كلمة المرور' : 'Password'}</TabsTrigger>
            <TabsTrigger value="sessions">{isAr ? 'الجلسات النشطة' : 'Active Sessions'}</TabsTrigger>
            <TabsTrigger value="2fa">{isAr ? 'التحقق الثنائي (2FA)' : 'Two-Factor (2FA)'}</TabsTrigger>
          </TabsList>

          <TabsContent value="password">
            <form onSubmit={handleChangePassword} className="max-w-md space-y-3.5">
              <div className="space-y-1.5">
                <Label htmlFor="plat-sec-curr-pw">{isAr ? 'كلمة المرور الحالية' : 'Current Password'}</Label>
                <PasswordInput
                  id="plat-sec-curr-pw"
                  value={currentPassword}
                  onChange={(e) => setCurrentPassword(e.target.value)}
                  autoComplete="current-password"
                  disabled={changingPassword}
                  required
                />
              </div>
              <div className="space-y-1.5">
                <Label htmlFor="plat-sec-new-pw">{isAr ? 'كلمة المرور الجديدة' : 'New Password'}</Label>
                <PasswordInput
                  id="plat-sec-new-pw"
                  value={newPassword}
                  onChange={(e) => setNewPassword(e.target.value)}
                  autoComplete="new-password"
                  disabled={changingPassword}
                  required
                />
              </div>
              <div className="space-y-1.5">
                <Label htmlFor="plat-sec-conf-pw">
                  {isAr ? 'تأكيد كلمة المرور الجديدة' : 'Confirm New Password'}
                </Label>
                <PasswordInput
                  id="plat-sec-conf-pw"
                  value={confirmPassword}
                  onChange={(e) => setConfirmPassword(e.target.value)}
                  autoComplete="new-password"
                  disabled={changingPassword}
                  required
                />
              </div>
              <Button type="submit" disabled={changingPassword} className="gap-1.5">
                <KeyRound className="size-4" aria-hidden="true" />
                {changingPassword
                  ? isAr ? 'جارٍ التحديث...' : 'Updating...'
                  : isAr ? 'تغيير كلمة المرور' : 'Change Password'}
              </Button>
            </form>
          </TabsContent>

          <TabsContent value="sessions" className="space-y-4">
            <div className="flex flex-wrap items-center justify-between gap-2">
              <p className="text-xs text-muted-foreground">
                {isAr
                  ? 'الجلسات المسجلة حالياً لحساب مسؤول المنصة.'
                  : 'Currently active sessions for your Platform Admin account.'}
              </p>
              <div className="flex items-center gap-2">
                <Button
                  type="button"
                  size="sm"
                  variant="outline"
                  disabled={sessionsLoading}
                  onClick={() => void loadSessions()}
                >
                  <RefreshCw className={`size-3.5 ${sessionsLoading ? 'animate-spin' : ''}`} aria-hidden="true" />
                  {isAr ? 'تحديث' : 'Refresh'}
                </Button>
                <Button
                  type="button"
                  size="sm"
                  variant="destructive"
                  disabled={sessions.length === 0}
                  onClick={() => setRevokeAllOpen(true)}
                >
                  <Trash2 className="size-3.5" aria-hidden="true" />
                  {isAr ? 'إنهاء كل الجلسات' : 'Revoke All'}
                </Button>
              </div>
            </div>

            {sessionsLoading && sessions.length === 0 ? (
              <div className="space-y-2">
                <Skeleton className="h-10 w-full" />
                <Skeleton className="h-10 w-full" />
              </div>
            ) : sessions.length === 0 ? (
              <EmptyState
                headingLevel="h3"
                icon={MonitorSmartphone}
                title={isAr ? 'لا توجد جلسات نشطة' : 'No active sessions'}
              />
            ) : (
              <Table>
                <TableHeader>
                  <TableRow>
                    <TableHead>{isAr ? 'معرّف الجلسة' : 'Session ID'}</TableHead>
                    <TableHead>{isAr ? 'بدأت في' : 'Created'}</TableHead>
                    <TableHead>{isAr ? 'آخر نشاط' : 'Last Seen'}</TableHead>
                    <TableHead>{isAr ? 'تنتهي في' : 'Expires'}</TableHead>
                  </TableRow>
                </TableHeader>
                <TableBody>
                  {sessions.map((s) => (
                    <TableRow key={s.sessionId}>
                      <TableCell className="font-mono text-xs">
                        <bdi dir="ltr">{s.sessionId.slice(0, 12)}...</bdi>
                      </TableCell>
                      <TableCell className="text-xs text-muted-foreground">
                        {formatDateTime(new Date(s.createdAtUtc), locale, {
                          dateStyle: 'short',
                          timeStyle: 'short',
                        })}
                      </TableCell>
                      <TableCell className="text-xs text-muted-foreground">
                        {formatDateTime(new Date(s.lastSeenAtUtc), locale, {
                          dateStyle: 'short',
                          timeStyle: 'short',
                        })}
                      </TableCell>
                      <TableCell className="text-xs text-muted-foreground">
                        {formatDateTime(new Date(s.expiresAtUtc), locale, {
                          dateStyle: 'short',
                          timeStyle: 'short',
                        })}
                      </TableCell>
                    </TableRow>
                  ))}
                </TableBody>
              </Table>
            )}
          </TabsContent>

          <TabsContent value="2fa" className="grid gap-6 lg:grid-cols-2">
            <div className="space-y-4 rounded-lg border border-border p-4">
              <h3 className="text-sm font-semibold">
                {isAr ? 'استبدال تطبيق المصادقة' : 'Replace Authenticator'}
              </h3>
              {!replaceSetup ? (
                <form onSubmit={handleBeginReplace2fa} className="space-y-3">
                  <div className="space-y-1.5">
                    <Label htmlFor="plat-2fa-rep-pw">{isAr ? 'كلمة المرور الحالية' : 'Current Password'}</Label>
                    <PasswordInput
                      id="plat-2fa-rep-pw"
                      value={replacePassword}
                      onChange={(e) => setReplacePassword(e.target.value)}
                      disabled={replaceBusy}
                      required
                    />
                  </div>
                  <div className="space-y-1.5">
                    <Label htmlFor="plat-2fa-rep-curr">
                      {isAr ? 'رمز المصادقة الحالي' : 'Current 2FA Code'}
                    </Label>
                    <Input
                      id="plat-2fa-rep-curr"
                      dir="ltr"
                      inputMode="numeric"
                      value={replaceCurrentCode}
                      onChange={(e) => setReplaceCurrentCode(e.target.value)}
                      placeholder="123456"
                      disabled={replaceBusy}
                    />
                  </div>
                  <Button type="submit" size="sm" disabled={replaceBusy}>
                    {replaceBusy
                      ? isAr ? 'جارٍ الإعداد...' : 'Preparing...'
                      : isAr ? 'بدء الاستبدال' : 'Begin Replacement'}
                  </Button>
                </form>
              ) : (
                <form onSubmit={handleConfirmReplace2fa} className="space-y-3">
                  <div className="flex flex-col items-center gap-2 rounded-lg border border-border bg-well/40 p-3">
                    <QrCodeSvg
                      value={replaceSetup.authenticatorUri}
                      size={148}
                      label={isAr ? 'رمز QR لإعداد المصادقة' : 'Authenticator setup QR code'}
                    />
                    <code dir="ltr" className="text-xs font-mono">
                      {replaceSetup.sharedKey}
                    </code>
                  </div>
                  <div className="space-y-1.5">
                    <Label htmlFor="plat-2fa-rep-new">
                      {isAr ? 'الرمز من التطبيق الجديد' : 'New Authenticator Code'}
                    </Label>
                    <Input
                      id="plat-2fa-rep-new"
                      dir="ltr"
                      inputMode="numeric"
                      value={replaceNewCode}
                      onChange={(e) => setReplaceNewCode(e.target.value)}
                      placeholder="123456"
                      disabled={replaceBusy}
                      required
                    />
                  </div>
                  <div className="flex gap-2">
                    <Button type="submit" size="sm" disabled={replaceBusy}>
                      {isAr ? 'تأكيد الاستبدال' : 'Confirm Replacement'}
                    </Button>
                    <Button
                      type="button"
                      size="sm"
                      variant="outline"
                      onClick={() => setReplaceSetup(null)}
                      disabled={replaceBusy}
                    >
                      {isAr ? 'إلغاء' : 'Cancel'}
                    </Button>
                  </div>
                </form>
              )}
            </div>

            <div className="space-y-5 rounded-lg border border-border p-4">
              <form onSubmit={handleRegenerateCodes} className="space-y-3">
                <h3 className="text-sm font-semibold">
                  {isAr ? 'إعادة إنشاء رموز الاسترداد' : 'Regenerate Recovery Codes'}
                </h3>
                <div className="space-y-1.5">
                  <Label htmlFor="plat-2fa-regen-code">
                    {isAr ? 'رمز التحقق الثنائي (TOTP)' : 'Current 2FA Code'}
                  </Label>
                  <Input
                    id="plat-2fa-regen-code"
                    dir="ltr"
                    inputMode="numeric"
                    value={regenCode}
                    onChange={(e) => setRegenCode(e.target.value)}
                    placeholder="123456"
                    disabled={regenBusy}
                    required
                  />
                </div>
                <Button type="submit" size="sm" variant="outline" disabled={regenBusy}>
                  {regenBusy
                    ? isAr ? 'جارٍ الإنشاء...' : 'Generating...'
                    : isAr ? 'إنشاء رموز جديدة' : 'Regenerate Codes'}
                </Button>
              </form>

              <div className="border-t border-border pt-4">
                <div className="flex items-start justify-between gap-3">
                  <div className="space-y-1">
                    <p className="text-xs font-semibold text-destructive">
                      {isAr ? 'تعطيل التحقق الثنائي' : 'Disable Two-Factor'}
                    </p>
                    <p className="text-[11px] text-muted-foreground">
                      {isAr
                        ? 'قد تمنع سياسة المنصة التعطيل إذا كان MFA إلزامياً للمسؤولين.'
                        : 'Platform policy may block disabling if MFA is enforced for admins.'}
                    </p>
                  </div>
                  <Button
                    type="button"
                    size="sm"
                    variant="destructive"
                    onClick={() => setDisableOpen(true)}
                  >
                    <ShieldOff className="size-3.5" aria-hidden="true" />
                    {isAr ? 'تعطيل' : 'Disable'}
                  </Button>
                </div>
              </div>
            </div>
          </TabsContent>
        </Tabs>
      </div>

      <Dialog open={revokeAllOpen} onOpenChange={setRevokeAllOpen}>
        <DialogContent className="sm:max-w-md" closeLabel={isAr ? 'إغلاق' : 'Close'}>
          <DialogHeader>
            <DialogTitle>{isAr ? 'إنهاء جميع الجلسات النشطة؟' : 'Revoke all active sessions?'}</DialogTitle>
            <DialogDescription>
              {isAr
                ? 'سيتم تسجيل الخروج من جميع الأجهزة المتصلة بهذا الحساب.'
                : 'This will invalidate all active sessions on every device for this account.'}
            </DialogDescription>
          </DialogHeader>
          <DialogFooter>
            <Button type="button" variant="outline" onClick={() => setRevokeAllOpen(false)} disabled={revokingSessions}>
              {isAr ? 'إلغاء' : 'Cancel'}
            </Button>
            <Button type="button" variant="destructive" onClick={() => void handleRevokeAllSessions()} disabled={revokingSessions}>
              {revokingSessions ? (isAr ? 'جارٍ الإنهاء...' : 'Revoking...') : isAr ? 'تأكيد الإنهاء' : 'Revoke All'}
            </Button>
          </DialogFooter>
        </DialogContent>
      </Dialog>

      <Dialog open={disableOpen} onOpenChange={setDisableOpen}>
        <DialogContent className="sm:max-w-md" closeLabel={isAr ? 'إغلاق' : 'Close'}>
          <DialogHeader>
            <div className="flex items-center gap-2">
              <ShieldAlert className="size-4 text-destructive" aria-hidden="true" />
              <DialogTitle>{isAr ? 'تعطيل التحقق الثنائي' : 'Disable Two-Factor Authentication'}</DialogTitle>
            </div>
            <DialogDescription>
              {isAr
                ? 'أدخل كلمة المرور ورمز التحقق لتعطيل 2FA.'
                : 'Enter your current password and 2FA code to disable two-factor authentication.'}
            </DialogDescription>
          </DialogHeader>
          <form onSubmit={handleDisable2fa} className="space-y-3">
            <div className="space-y-1.5">
              <Label htmlFor="plat-2fa-dis-pw">{isAr ? 'كلمة المرور الحالية' : 'Current Password'}</Label>
              <PasswordInput
                id="plat-2fa-dis-pw"
                value={disablePassword}
                onChange={(e) => setDisablePassword(e.target.value)}
                disabled={disableBusy}
                required
              />
            </div>
            <div className="space-y-1.5">
              <Label htmlFor="plat-2fa-dis-code">{isAr ? 'رمز 2FA' : '2FA Code'}</Label>
              <Input
                id="plat-2fa-dis-code"
                dir="ltr"
                inputMode="numeric"
                value={disableCode}
                onChange={(e) => setDisableCode(e.target.value)}
                placeholder="123456"
                disabled={disableBusy}
              />
            </div>
            <DialogFooter>
              <Button type="button" variant="outline" onClick={() => setDisableOpen(false)} disabled={disableBusy}>
                {isAr ? 'إلغاء' : 'Cancel'}
              </Button>
              <Button type="submit" variant="destructive" disabled={disableBusy}>
                {disableBusy ? (isAr ? 'جارٍ التعطيل...' : 'Disabling...') : isAr ? 'تأكيد التعطيل' : 'Confirm Disable'}
              </Button>
            </DialogFooter>
          </form>
        </DialogContent>
      </Dialog>
    </ConsolePanel>
  );
}
