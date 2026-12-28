import { useCallback, useEffect, useState } from 'react';
import { RefreshCw, Users } from 'lucide-react';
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
import {
  Table,
  TableBody,
  TableCaption,
  TableCell,
  TableHead,
  TableHeader,
  TableRow,
} from '@/components/ui/table';
import { useAppPreferences } from '@/lib/app-preferences';
import { formatDateTime } from '@/lib/format';
import { useCompactViewport } from './use-compact-viewport';
import { MerchantDataTable } from './shared/MerchantDataTable';
import { MerchantEmptyState } from './shared/MerchantEmptyState';
import { MerchantPageHeader } from './shared/MerchantPageHeader';

interface MerchantOwnersSectionProps {
  slug: string;
  currentUserId?: string;
}

export function MerchantOwnersSection({ slug, currentUserId }: MerchantOwnersSectionProps) {
  const { locale } = useAppPreferences();
  const isAr = locale.startsWith('ar');
  const isCompactViewport = useCompactViewport();

  const [owners, setOwners] = useState<PlatformMerchantAccountDto[]>([]);
  const [invitations, setInvitations] = useState<PlatformMerchantInvitationDto[]>([]);
  const [reloadTick, setReloadTick] = useState(0);
  const requestKey = `${slug}:${reloadTick}`;
  const [settledKey, setSettledKey] = useState('');
  const [error, setError] = useState<unknown>(null);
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
        setError(err);
        setSettledKey(currentKey);
      });

    return () => {
      cancelled = true;
      controller.abort();
    };
  }, [slug, requestKey]);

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
      setError(getUserFacingErrorMessage(err, isAr));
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

      {error !== null && (
        <Alert variant="destructive">
          <AlertDescription>
            {typeof error === 'string' ? error : getUserFacingErrorMessage(error, isAr)}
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
            <MerchantDataTable
              isCompactViewport={isCompactViewport}
              desktopTable={
                <Table className="text-xs">
                  <TableCaption className="sr-only">
                    {isAr ? 'حسابات ملاك المتجر' : 'Store owner accounts'}
                  </TableCaption>
                  <TableHeader>
                    <TableRow>
                      <TableHead>{isAr ? 'المالك' : 'Owner'}</TableHead>
                      <TableHead>{isAr ? 'البريد الإلكتروني' : 'Email'}</TableHead>
                      <TableHead>{isAr ? 'تاريخ الإضافة' : 'Joined'}</TableHead>
                      <TableHead>{isAr ? 'الحالة' : 'Status'}</TableHead>
                      <TableHead className="text-end">{isAr ? 'الإجراء' : 'Action'}</TableHead>
                    </TableRow>
                  </TableHeader>
                  <TableBody>
                    {owners.map(owner => {
                      const isSelf = currentUserId === owner.userId;
                      return (
                        <TableRow
                          key={owner.userId}
                          data-testid={`owner-row-${owner.email.toLowerCase()}`}
                        >
                          <TableCell className="font-semibold text-foreground">
                            <span className="inline-flex items-center gap-2">
                              <span>{owner.displayName}</span>
                              {isSelf && <Badge variant="outline">{isAr ? 'أنت' : 'You'}</Badge>}
                            </span>
                          </TableCell>
                          <TableCell className="text-[var(--merchant-text-secondary)]">
                            <bdi dir="ltr">{owner.email}</bdi>
                          </TableCell>
                          <TableCell className="whitespace-nowrap text-[var(--merchant-text-muted)] tabular-nums">
                            <bdi dir="ltr">{formatDateTime(new Date(owner.createdAtUtc), locale)}</bdi>
                          </TableCell>
                          <TableCell>
                            <Badge variant={owner.isActive ? 'default' : 'secondary'}>
                              {owner.isActive ? (isAr ? 'نشط' : 'Active') : isAr ? 'معطّل' : 'Inactive'}
                            </Badge>
                          </TableCell>
                          <TableCell className="text-end">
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
                          </TableCell>
                        </TableRow>
                      );
                    })}
                  </TableBody>
                </Table>
              }
              mobileCards={
                <div className="space-y-2.5">
                  {owners.map(owner => {
                    const isSelf = currentUserId === owner.userId;
                    return (
                      <div
                        key={owner.userId}
                        data-testid={`owner-row-${owner.email.toLowerCase()}`}
                        className="flex flex-col gap-2.5 rounded-[var(--radius-control)] border border-border bg-[var(--merchant-card-default)] p-3.5"
                      >
                        <div className="flex items-start justify-between gap-2">
                          <div className="min-w-0 space-y-0.5">
                            <div className="flex flex-wrap items-center gap-1.5 font-semibold text-foreground">
                              <span>{owner.displayName}</span>
                              {isSelf && <Badge variant="outline">{isAr ? 'أنت' : 'You'}</Badge>}
                            </div>
                            <p className="truncate text-xs text-[var(--merchant-text-muted)]">
                              <bdi dir="ltr">{owner.email}</bdi>
                            </p>
                            <p className="text-[11px] text-[var(--merchant-text-muted)] tabular-nums">
                              <bdi dir="ltr">{formatDateTime(new Date(owner.createdAtUtc), locale)}</bdi>
                            </p>
                          </div>
                          <Badge variant={owner.isActive ? 'default' : 'secondary'}>
                            {owner.isActive ? (isAr ? 'نشط' : 'Active') : isAr ? 'معطّل' : 'Inactive'}
                          </Badge>
                        </div>
                        {owner.isActive ? (
                          <Button
                            type="button"
                            size="sm"
                            variant="outline"
                            className="min-h-11 w-full"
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
                            className="min-h-11 w-full"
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
                    );
                  })}
                </div>
              }
            />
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
            <MerchantDataTable
              isCompactViewport={isCompactViewport}
              desktopTable={
                <Table className="text-xs">
                  <TableCaption className="sr-only">
                    {isAr ? 'دعوات الملاك' : 'Owner invitations'}
                  </TableCaption>
                  <TableHeader>
                    <TableRow>
                      <TableHead>{isAr ? 'البريد الإلكتروني' : 'Email'}</TableHead>
                      <TableHead>{isAr ? 'الحالة' : 'Status'}</TableHead>
                      <TableHead>{isAr ? 'الصلاحية' : 'Validity'}</TableHead>
                      <TableHead className="text-end">{isAr ? 'الإجراءات' : 'Actions'}</TableHead>
                    </TableRow>
                  </TableHeader>
                  <TableBody>
                    {invitations.map(inv => (
                      <TableRow key={inv.id} data-testid={`invitation-row-${inv.id}`}>
                        <TableCell className="font-semibold text-foreground">
                          <bdi dir="ltr">{inv.intendedEmail}</bdi>
                        </TableCell>
                        <TableCell>
                          <Badge variant="outline">{inv.status}</Badge>
                        </TableCell>
                        <TableCell className="whitespace-nowrap text-[var(--merchant-text-muted)] tabular-nums">
                          {formatDateTime(new Date(inv.createdAtUtc), locale)} → {formatDateTime(new Date(inv.expiresAtUtc), locale)}
                        </TableCell>
                        <TableCell className="text-end">
                          {inv.status === 'Pending' && (
                            <div className="inline-flex gap-2">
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
                        </TableCell>
                      </TableRow>
                    ))}
                  </TableBody>
                </Table>
              }
              mobileCards={
                <div className="space-y-2.5">
                  {invitations.map(inv => (
                    <div
                      key={inv.id}
                      data-testid={`invitation-row-${inv.id}`}
                      className="flex flex-col gap-2.5 rounded-[var(--radius-control)] border border-border bg-[var(--merchant-card-default)] p-3.5"
                    >
                      <div className="flex items-start justify-between gap-2">
                        <div className="min-w-0 space-y-0.5">
                          <div className="truncate font-semibold text-foreground">
                            <bdi dir="ltr">{inv.intendedEmail}</bdi>
                          </div>
                          <p className="text-[11px] text-[var(--merchant-text-muted)] tabular-nums">
                            {formatDateTime(new Date(inv.createdAtUtc), locale)} → {formatDateTime(new Date(inv.expiresAtUtc), locale)}
                          </p>
                        </div>
                        <Badge variant="outline">{inv.status}</Badge>
                      </div>
                      {inv.status === 'Pending' && (
                        <div className="flex gap-2">
                          <Button
                            type="button"
                            size="sm"
                            variant="outline"
                            className="min-h-11 flex-1"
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
                            className="min-h-11 flex-1"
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
              }
            />
          )}
        </CardContent>
      </Card>
    </div>
  );
}
