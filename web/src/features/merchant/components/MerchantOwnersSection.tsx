import { useCallback, useEffect, useState } from 'react';
import { RefreshCw, Users } from 'lucide-react';
import type { ApiError } from '@/api/client';
import { getUserFacingErrorMessage } from '@/api/error-messages';
import type {
  PlatformMerchantAccountDto,
  PlatformMerchantInvitationDto,
} from '@/api/contracts';
import { merchantApi } from '@/api/endpoints/merchant.api';
import { Alert, AlertDescription } from '@/components/ui/alert';
import { Badge } from '@/components/ui/badge';
import { Button } from '@/components/ui/button';
import { Card, CardContent, CardDescription, CardHeader, CardTitle } from '@/components/ui/card';
import { FormField } from '@/components/ui/form-field';
import { Input } from '@/components/ui/input';
import { Skeleton } from '@/components/ui/skeleton';
import { useAppPreferences } from '@/lib/app-preferences';
import { formatDateTime } from '@/lib/format';
import { MerchantEmptyState } from './shared/MerchantEmptyState';
import { MerchantPageHeader } from './shared/MerchantPageHeader';

interface MerchantOwnersSectionProps {
  slug: string;
  currentUserId?: string;
}

export function MerchantOwnersSection({ slug, currentUserId }: MerchantOwnersSectionProps) {
  const { locale } = useAppPreferences();
  const isAr = locale.startsWith('ar');

  const [owners, setOwners] = useState<PlatformMerchantAccountDto[]>([]);
  const [invitations, setInvitations] = useState<PlatformMerchantInvitationDto[]>([]);
  const [reloadTick, setReloadTick] = useState(0);
  const requestKey = `${slug}:${reloadTick}`;
  const [settledKey, setSettledKey] = useState('');
  const [error, setError] = useState<string | null>(null);
  const [statusMsg, setStatusMsg] = useState<string | null>(null);
  const [busy, setBusy] = useState(false);

  const [inviteEmail, setInviteEmail] = useState('');
  const [totpCode, setTotpCode] = useState('');

  const loading = settledKey !== requestKey;

  const refreshData = useCallback(() => {
    setError(null);
    setReloadTick(tick => tick + 1);
  }, []);

  useEffect(() => {
    const controller = new AbortController();
    let cancelled = false;
    const currentKey = requestKey;

    Promise.all([
      merchantApi.getOwners(slug, controller.signal),
      merchantApi.getOwnerInvitations(slug, controller.signal),
    ])
      .then(([ownerRows, invitationRows]) => {
        if (cancelled || controller.signal.aborted) return;
        setOwners(ownerRows);
        setInvitations(invitationRows);
        setError(null);
        setSettledKey(currentKey);
      })
      .catch((err: unknown) => {
        if (
          cancelled ||
          controller.signal.aborted ||
          (err as { name?: string })?.name === 'AbortError'
        ) {
          return;
        }
        const apiErr = err as ApiError;
        const msg =
          err instanceof Error && err.message && !apiErr?.status
            ? err.message
            : getUserFacingErrorMessage(err, isAr);
        setError(msg || '__LOAD_FAILED__');
        setSettledKey(currentKey);
      });

    return () => {
      cancelled = true;
      controller.abort();
    };
  }, [slug, requestKey, isAr]);

  const runAction = async (fn: () => Promise<void>, successText: string) => {
    setBusy(true);
    setError(null);
    setStatusMsg(null);
    try {
      await fn();
      setStatusMsg(successText);
      setTotpCode('');
      refreshData();
    } catch (err) {
      const apiErr = err as ApiError;
      const msg =
        err instanceof Error && err.message && !apiErr?.status
          ? err.message
          : getUserFacingErrorMessage(err, isAr);
      setError(msg || (isAr ? 'تعذر تنفيذ الإجراء.' : 'Operation failed.'));
    } finally {
      setBusy(false);
    }
  };

  const handleInvite = (e: React.FormEvent) => {
    e.preventDefault();
    const email = inviteEmail.trim();
    const code = totpCode.trim();
    if (!email || !code) {
      setError(
        isAr
          ? 'يرجى إدخال البريد الإلكتروني ورمز التحقق (TOTP).'
          : 'Email and fresh authenticator code (TOTP) are required.',
      );
      return;
    }
    void runAction(
      async () => {
        await merchantApi.inviteOwner(slug, email, code);
        setInviteEmail('');
      },
      isAr ? 'تم إرسال دعوة المالك الجديد.' : 'Owner invitation sent.',
    );
  };

  return (
    <div className="space-y-6">
      <MerchantPageHeader
        title={isAr ? 'إدارة مالكي المتجر' : 'Store Owners'}
        description={
          isAr
            ? 'جميع المالكين النشطين يمتلكون صلاحيات متساوية. تتطلب الإجراءات الحساسة رمز تحقق حديث (TOTP).'
            : 'All active owners share equal permissions. High-impact actions require a fresh authenticator code (TOTP).'
        }
        actions={
          <Button type="button" size="sm" variant="outline" onClick={refreshData} disabled={loading}>
            <RefreshCw className="size-3.5" aria-hidden="true" />
            <span>{isAr ? 'تحديث' : 'Refresh'}</span>
          </Button>
        }
      />

      {error && (
        <Alert variant="destructive">
          <AlertDescription>
            {error === '__LOAD_FAILED__'
              ? isAr
                ? 'تعذر تحميل بيانات المالكين.'
                : 'Failed to load owners.'
              : error}
          </AlertDescription>
        </Alert>
      )}
      {statusMsg && (
        <Alert variant="success" role="status">
          <AlertDescription className="text-ok-ink">{statusMsg}</AlertDescription>
        </Alert>
      )}

      <Card>
        <CardHeader>
          <CardTitle asChild>
            <h2>{isAr ? 'رمز التحقق الحديث (TOTP)' : 'Fresh Authenticator Code (TOTP)'}</h2>
          </CardTitle>
          <CardDescription>
            {isAr
              ? 'مطلوب لدعوة مالك جديد، إعادة إرسال دعوة، تعطيل مالك، أو إعادة تفعيل مالك. لا تُقبل رموز الاسترداد.'
              : 'Required to invite, resend invitations, deactivate, or reactivate owners. Recovery codes are not accepted.'}
          </CardDescription>
        </CardHeader>
        <CardContent>
          <form onSubmit={handleInvite} className="grid gap-3 sm:grid-cols-3">
            <FormField
              id="ownerInviteEmail"
              label={isAr ? 'البريد الإلكتروني للمدعو' : 'Invitee Email'}
            >
              <Input
                type="email"
                dir="ltr"
                value={inviteEmail}
                onChange={e => setInviteEmail(e.target.value)}
                placeholder="co-owner@example.com"
                autoComplete="off"
              />
            </FormField>
            <FormField
              id="ownerTotpCode"
              label={isAr ? 'رمز TOTP الحديث' : 'Fresh TOTP Code'}
            >
              <Input
                inputMode="numeric"
                dir="ltr"
                className="tabular-nums"
                value={totpCode}
                onChange={e => setTotpCode(e.target.value)}
                placeholder="123456"
                autoComplete="one-time-code"
              />
            </FormField>
            <div className="flex items-end">
              <Button type="submit" disabled={busy} className="w-full">
                {isAr ? 'دعوة مالك' : 'Invite Owner'}
              </Button>
            </div>
          </form>
        </CardContent>
      </Card>

      <Card>
        <CardHeader className="flex flex-row items-center justify-between">
          <CardTitle asChild>
            <h2>{isAr ? 'المالكون الحاليون' : 'Current Owners'}</h2>
          </CardTitle>
        </CardHeader>
        <CardContent>
          {loading ? (
            <div aria-busy="true" className="space-y-3 py-1">
              <span className="sr-only">{isAr ? 'جاري التحميل...' : 'Loading...'}</span>
              <Skeleton className="h-14 w-full" />
              <Skeleton className="h-14 w-full" />
            </div>
          ) : owners.length === 0 ? (
            <MerchantEmptyState
              variant="no-data"
              headingLevel="h3"
              icon={Users}
              title={isAr ? 'لا يوجد مالكون.' : 'No owners found.'}
            />
          ) : (
            <div className="divide-y">
              {owners.map(owner => {
                const isSelf = currentUserId === owner.userId;
                return (
                  <div
                    key={owner.userId}
                    data-testid={`owner-row-${owner.email.toLowerCase()}`}
                    className="flex flex-wrap items-center justify-between gap-3 py-3"
                  >
                    <div className="space-y-0.5">
                      <div className="flex items-center gap-2 font-medium">
                        <span>{owner.displayName}</span>
                        <Badge variant={owner.isActive ? 'default' : 'secondary'}>
                          {owner.isActive ? (isAr ? 'نشط' : 'Active') : isAr ? 'معطّل' : 'Inactive'}
                        </Badge>
                        {isSelf && <Badge variant="outline">{isAr ? 'أنت' : 'You'}</Badge>}
                      </div>
                      <p className="text-xs text-muted-foreground">
                        {owner.email} · {formatDateTime(new Date(owner.createdAtUtc), locale)}
                      </p>
                    </div>
                    <div className="flex gap-2">
                      {owner.isActive ? (
                        <Button
                          type="button"
                          size="sm"
                          variant="outline"
                          disabled={busy || isSelf || !totpCode.trim()}
                          onClick={() =>
                            void runAction(
                              () => merchantApi.deactivateOwner(slug, owner.userId, totpCode.trim()),
                              isAr ? 'تم تعطيل المالك.' : 'Owner deactivated.',
                            )
                          }
                        >
                          {isAr ? 'تعطيل' : 'Deactivate'}
                        </Button>
                      ) : (
                        <Button
                          type="button"
                          size="sm"
                          disabled={busy || !totpCode.trim()}
                          onClick={() =>
                            void runAction(
                              () => merchantApi.reactivateOwner(slug, owner.userId, totpCode.trim()),
                              isAr ? 'تمت إعادة تفعيل المالك.' : 'Owner reactivated.',
                            )
                          }
                        >
                          {isAr ? 'إعادة تفعيل' : 'Reactivate'}
                        </Button>
                      )}
                    </div>
                  </div>
                );
              })}
            </div>
          )}
        </CardContent>
      </Card>

      <Card>
        <CardHeader>
          <CardTitle asChild>
            <h2>{isAr ? 'دعوات المالكين' : 'Owner Invitations'}</h2>
          </CardTitle>
        </CardHeader>
        <CardContent>
          {invitations.length === 0 ? (
            <MerchantEmptyState
              variant="no-data"
              headingLevel="h3"
              title={isAr ? 'لا توجد دعوات.' : 'No invitations.'}
            />
          ) : (
            <div className="divide-y">
              {invitations.map(inv => (
                <div
                  key={inv.id}
                  data-testid={`invitation-row-${inv.id}`}
                  className="flex flex-wrap items-center justify-between gap-3 py-3"
                >
                  <div className="space-y-0.5">
                    <div className="flex items-center gap-2 font-medium">
                      <span>{inv.intendedEmail}</span>
                      <Badge variant="outline">{inv.status}</Badge>
                    </div>
                    <p className="text-xs text-muted-foreground">
                      {formatDateTime(new Date(inv.createdAtUtc), locale)} → {formatDateTime(new Date(inv.expiresAtUtc), locale)}
                    </p>
                  </div>
                  {inv.status === 'Pending' && (
                    <div className="flex gap-2">
                      <Button
                        type="button"
                        size="sm"
                        variant="outline"
                        disabled={busy || !totpCode.trim()}
                        onClick={() =>
                          void runAction(
                            async () => {
                              await merchantApi.resendOwnerInvitation(slug, inv.id, totpCode.trim());
                            },
                            isAr ? 'تمت إعادة إرسال الدعوة.' : 'Invitation resent.',
                          )
                        }
                      >
                        {isAr ? 'إعادة إرسال' : 'Resend'}
                      </Button>
                      <Button
                        type="button"
                        size="sm"
                        variant="destructive"
                        disabled={busy}
                        onClick={() =>
                          void runAction(
                            () => merchantApi.revokeOwnerInvitation(slug, inv.id),
                            isAr ? 'تم إلغاء الدعوة.' : 'Invitation revoked.',
                          )
                        }
                      >
                        {isAr ? 'إلغاء' : 'Revoke'}
                      </Button>
                    </div>
                  )}
                </div>
              ))}
            </div>
          )}
        </CardContent>
      </Card>
    </div>
  );
}
