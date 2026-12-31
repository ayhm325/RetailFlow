import { useCallback, useEffect, useState, type FormEvent } from 'react';
import { Mail, PauseCircle, PlayCircle, RefreshCw, ShieldCheck, Trash2, UserCog, UserPlus, Users, XCircle } from 'lucide-react';
import {
  merchantApi,
  type StoreStaffInvitationDto,
  type StoreTeamDto,
  type StoreTeamMemberDto,
} from '@/api/endpoints/merchant.api';
import { getUserFacingErrorMessage } from '@/api/error-messages';
import { Alert, AlertDescription } from '@/components/ui/alert';
import { Badge } from '@/components/ui/badge';
import { Button } from '@/components/ui/button';
import { Card, CardContent, CardDescription, CardHeader, CardTitle } from '@/components/ui/card';
import {
  Dialog,
  DialogContent,
  DialogDescription,
  DialogFooter,
  DialogHeader,
  DialogTitle,
} from '@/components/ui/dialog';
import { FormField } from '@/components/ui/form-field';
import { Input } from '@/components/ui/input';
import { Skeleton } from '@/components/ui/skeleton';
import {
  Table,
  TableBody,
  TableCell,
  TableHead,
  TableHeader,
  TableRow,
} from '@/components/ui/table';
import { useAppPreferences } from '@/lib/app-preferences';
import { formatDateTime } from '@/lib/format';
import { MerchantEmptyState } from './shared/MerchantEmptyState';
import { MerchantPageHeader } from './shared/MerchantPageHeader';

interface MerchantTeamSectionProps {
  slug: string;
}

export function MerchantTeamSection({ slug }: MerchantTeamSectionProps) {
  const { locale } = useAppPreferences();
  const isAr = locale.startsWith('ar');

  const [team, setTeam] = useState<StoreTeamDto | null>(null);
  const [invitations, setInvitations] = useState<StoreStaffInvitationDto[]>([]);
  const [reloadTick, setReloadTick] = useState(0);
  const requestKey = `${slug}:${reloadTick}`;
  const [settledKey, setSettledKey] = useState('');
  const [error, setError] = useState<string | null>(null);
  const [statusMsg, setStatusMsg] = useState<string | null>(null);
  const [busy, setBusy] = useState(false);

  const [manualEmail, setManualEmail] = useState('');

  const [pendingRemove, setPendingRemove] = useState<StoreTeamMemberDto | null>(null);
  const [removeReason, setRemoveReason] = useState('');

  const loading = settledKey !== requestKey;

  const refreshData = useCallback(() => {
    setError(null);
    setReloadTick(tick => tick + 1);
  }, []);

  useEffect(() => {
    const controller = new AbortController();
    let cancelled = false;
    const currentKey = requestKey;

    merchantApi
      .getTeam(slug, controller.signal)
      .then(async data => {
        if (cancelled || controller.signal.aborted) return;
        setTeam(data);
        if (data.canManageStaff) {
          try {
            const list = await merchantApi.getInvitations(slug, controller.signal);
            if (!cancelled && !controller.signal.aborted) {
              setInvitations(Array.isArray(list) ? list : []);
            }
          } catch (invErr) {
            if (
              !cancelled &&
              !controller.signal.aborted &&
              (invErr as { name?: string })?.name !== 'AbortError'
            ) {
              setInvitations([]);
            }
          }
        } else {
          setInvitations([]);
        }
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
        setError(getUserFacingErrorMessage(err, isAr));
        setSettledKey(currentKey);
      });

    return () => {
      cancelled = true;
      controller.abort();
    };
  }, [slug, requestKey, isAr]);

  const handleAddStaff = async (e: FormEvent) => {
    e.preventDefault();
    const email = manualEmail.trim();
    if (!email) {
      setError(
        isAr
          ? 'أدخل البريد الإلكتروني للموظف لإرسال دعوة.'
          : 'Enter an email address to send a StoreStaff invitation.',
      );
      return;
    }

    setBusy(true);
    setError(null);
    setStatusMsg(null);
    try {
      await merchantApi.inviteStaff(slug, email);
      setStatusMsg(
        isAr
          ? 'تم إرسال دعوة موظف الإدارة بنجاح.'
          : 'StoreStaff invitation sent successfully.',
      );
      setManualEmail('');
      refreshData();
    } catch (err) {
      setError(getUserFacingErrorMessage(err, isAr));
    } finally {
      setBusy(false);
    }
  };

  const handleConfirmRemove = async () => {
    if (!pendingRemove) return;
    setBusy(true);
    setError(null);
    setStatusMsg(null);
    try {
      await merchantApi.removeStaff(
        slug,
        pendingRemove.storeMembershipId,
        removeReason.trim() || undefined,
      );
      setStatusMsg(
        isAr ? 'تم حذف الموظف الإداري من المتجر.' : 'Administrative staff member removed.',
      );
      setPendingRemove(null);
      setRemoveReason('');
      refreshData();
    } catch (err) {
      setError(getUserFacingErrorMessage(err, isAr));
    } finally {
      setBusy(false);
    }
  };

  const handleToggleSuspend = async (member: StoreTeamMemberDto) => {
    setBusy(true);
    setError(null);
    setStatusMsg(null);
    try {
      if (member.status === 'Active') {
        await merchantApi.suspendStaff(slug, member.storeMembershipId);
        setStatusMsg(isAr ? 'تم تعليق الموظف الإداري مؤقتاً.' : 'Staff member suspended.');
      } else {
        await merchantApi.reactivateStaff(slug, member.storeMembershipId);
        setStatusMsg(isAr ? 'تمت إعادة تفعيل الموظف الإداري.' : 'Staff member reactivated.');
      }
      refreshData();
    } catch (err) {
      setError(getUserFacingErrorMessage(err, isAr));
    } finally {
      setBusy(false);
    }
  };

  const handleRevokeInvitation = async (inv: StoreStaffInvitationDto) => {
    setBusy(true);
    setError(null);
    setStatusMsg(null);
    try {
      await merchantApi.revokeInvitation(slug, inv.id);
      setStatusMsg(
        isAr ? 'تم إلغاء دعوة الموظف الإداري.' : 'StoreStaff invitation revoked.',
      );
      refreshData();
    } catch (err) {
      setError(getUserFacingErrorMessage(err, isAr));
    } finally {
      setBusy(false);
    }
  };

  const canManageStaff = Boolean(team?.canManageStaff);
  const pendingInvitations = invitations.filter(inv => inv.status === 'Pending');
  const statusLabel = (status: string) => {
    if (status === 'Active') return isAr ? 'نشط' : 'Active';
    if (status === 'Suspended') return isAr ? 'معلّق' : 'Suspended';
    return isAr ? 'ملغى' : 'Revoked';
  };

  return (
    <div className="flex flex-col gap-5">
      <MerchantPageHeader
        title={isAr ? 'فريق المتجر' : 'Store Team'}
        description={
          isAr
            ? 'عرض مدير المتجر والموظفين الإداريين. إضافة الموظفين وحذفهم متاحة لمدير المتجر فقط.'
            : 'View the store manager and administrative staff. Adding and removing staff is restricted to the store manager.'
        }
        actions={
          <Button
            type="button"
            variant="outline"
            size="sm"
            onClick={refreshData}
            disabled={loading || busy}
          >
            <RefreshCw className={`size-4 ${loading ? 'animate-spin' : ''}`} />
            {isAr ? 'تحديث' : 'Refresh'}
          </Button>
        }
      />

      {error && (
        <Alert variant="destructive">
          <AlertDescription>{error}</AlertDescription>
        </Alert>
      )}
      {statusMsg && (
        <Alert>
          <AlertDescription>{statusMsg}</AlertDescription>
        </Alert>
      )}

      {loading && !team ? (
        <div className="space-y-4">
          <Skeleton className="h-32 w-full rounded-[var(--radius-card)]" />
          <Skeleton className="h-56 w-full rounded-[var(--radius-card)]" />
        </div>
      ) : (
        <>
          {/* Store Manager Card */}
          <Card className="rounded-[var(--radius-card)]">
            <CardHeader>
              <CardTitle className="flex items-center gap-2 text-base">
                <ShieldCheck className="size-4 text-primary" aria-hidden="true" />
                {isAr ? 'مدير المتجر' : 'Store Manager'}
              </CardTitle>
              <CardDescription>
                {isAr
                  ? 'المسؤول الأول عن تشغيل المتجر وإدارة موظفي الإدارة.'
                  : 'Primary operator responsible for store operations and administrative staff.'}
              </CardDescription>
            </CardHeader>
            <CardContent>
              {team?.manager ? (
                <div className="flex flex-wrap items-center justify-between gap-3 rounded-[var(--radius-control)] border border-border bg-muted/30 p-4">
                  <div className="flex min-w-0 items-center gap-3">
                    <span className="inline-flex size-10 shrink-0 items-center justify-center rounded-full bg-primary/10 text-primary">
                      <UserCog className="size-5" aria-hidden="true" />
                    </span>
                    <div className="min-w-0">
                      <p className="truncate font-semibold text-foreground">
                        {team.manager.displayName || team.manager.email}
                      </p>
                      <p className="truncate text-xs text-muted-foreground" dir="ltr">
                        {team.manager.email}
                      </p>
                    </div>
                  </div>
                  <div className="flex items-center gap-2">
                    <Badge variant="default">{isAr ? 'مدير المتجر' : 'Store Manager'}</Badge>
                    <Badge variant={team.manager.status === 'Active' ? 'secondary' : 'outline'}>
                      {statusLabel(team.manager.status)}
                    </Badge>
                    <span className="hidden text-xs text-muted-foreground sm:inline">
                      {formatDateTime(new Date(team.manager.createdAtUtc), locale)}
                    </span>
                  </div>
                </div>
              ) : (
                <MerchantEmptyState
                  icon={UserCog}
                  title={isAr ? 'لا يوجد مدير متجر معيّن حالياً' : 'No store manager assigned'}
                  description={
                    isAr
                      ? 'يُعيَّن مدير المتجر من لوحة الشركة.'
                      : 'A store manager can be appointed from the company dashboard.'
                  }
                />
              )}
            </CardContent>
          </Card>

          {/* Add Staff Form — Strictly visible to StoreManager only */}
          {canManageStaff && (
            <Card className="rounded-[var(--radius-card)]">
              <CardHeader>
                <CardTitle className="flex items-center gap-2 text-base">
                  <UserPlus className="size-4 text-primary" aria-hidden="true" />
                  {isAr ? 'دعوة موظف إداري' : 'Invite Administrative Staff'}
                </CardTitle>
                <CardDescription>
                  {isAr
                    ? 'أدخل بريداً إلكترونياً جديداً لإرسال دعوة موظف إدارة (ينشئ حساباً مستقلاً ولا يحوّل حساب عميل).'
                    : 'Enter a new email address to send a StoreStaff invitation (creates a dedicated staff account without converting customer accounts).'}
                </CardDescription>
              </CardHeader>
              <CardContent>
                <form onSubmit={handleAddStaff} className="grid gap-4 md:grid-cols-2">
                  <FormField
                    label={isAr ? 'البريد الإلكتروني للموظف' : 'Staff email address'}
                    id="team-staff-email"
                  >
                    <Input
                      id="team-staff-email"
                      type="email"
                      dir="ltr"
                      placeholder="staff@company.com"
                      value={manualEmail}
                      onChange={e => setManualEmail(e.target.value)}
                      disabled={busy}
                      required
                    />
                  </FormField>

                  <div className="flex items-end">
                    <Button type="submit" disabled={busy}>
                      <UserPlus className="size-4" />
                      {isAr ? 'إرسال دعوة موظف' : 'Send Staff Invitation'}
                    </Button>
                  </div>
                </form>
              </CardContent>
            </Card>
          )}

          {/* Pending StoreStaff Invitations — Strictly visible to StoreManager only */}
          {canManageStaff && pendingInvitations.length > 0 && (
            <Card className="rounded-[var(--radius-card)]">
              <CardHeader>
                <CardTitle className="flex items-center gap-2 text-base">
                  <Mail className="size-4 text-primary" aria-hidden="true" />
                  {isAr ? 'الدعوات المعلّقة' : 'Pending Invitations'}
                  <Badge variant="outline" className="ms-1 tabular-nums">
                    {pendingInvitations.length}
                  </Badge>
                </CardTitle>
                <CardDescription>
                  {isAr
                    ? 'دعوات الموظفين الإداريين التي لم تُقبل بعد. يمكنك إلغاء أي دعوة معلّقة.'
                    : 'Administrative staff invitations awaiting acceptance. You can revoke any pending invitation.'}
                </CardDescription>
              </CardHeader>
              <CardContent>
                <div className="overflow-x-auto">
                  <Table>
                    <TableHeader>
                      <TableRow>
                        <TableHead>{isAr ? 'البريد الإلكتروني' : 'Email'}</TableHead>
                        <TableHead>{isAr ? 'الحالة' : 'Status'}</TableHead>
                        <TableHead>{isAr ? 'تاريخ الإرسال' : 'Sent'}</TableHead>
                        <TableHead>{isAr ? 'تنتهي في' : 'Expires'}</TableHead>
                        <TableHead className="text-end">{isAr ? 'إجراء' : 'Action'}</TableHead>
                      </TableRow>
                    </TableHeader>
                    <TableBody>
                      {pendingInvitations.map(inv => (
                        <TableRow key={inv.id}>
                          <TableCell dir="ltr" className="font-medium">
                            {inv.intendedEmail}
                          </TableCell>
                          <TableCell>
                            <Badge variant="secondary">
                              {isAr ? 'معلّقة' : 'Pending'}
                            </Badge>
                          </TableCell>
                          <TableCell className="text-xs text-muted-foreground">
                            {formatDateTime(new Date(inv.createdAtUtc), locale)}
                          </TableCell>
                          <TableCell className="text-xs text-muted-foreground">
                            {formatDateTime(new Date(inv.expiresAtUtc), locale)}
                          </TableCell>
                          <TableCell className="text-end">
                            <Button
                              type="button"
                              variant="outline"
                              size="sm"
                              disabled={busy}
                              onClick={() => handleRevokeInvitation(inv)}
                            >
                              <XCircle className="size-3.5" />
                              {isAr ? 'إلغاء الدعوة' : 'Revoke'}
                            </Button>
                          </TableCell>
                        </TableRow>
                      ))}
                    </TableBody>
                  </Table>
                </div>
              </CardContent>
            </Card>
          )}

          {/* Administrative Staff List */}
          <Card className="rounded-[var(--radius-card)]">
            <CardHeader>
              <CardTitle className="flex items-center gap-2 text-base">
                <Users className="size-4 text-primary" aria-hidden="true" />
                {isAr ? 'الموظفون الإداريون' : 'Administrative Staff'}
                <Badge variant="outline" className="ms-1 tabular-nums">
                  {team?.staff.length ?? 0}
                </Badge>
              </CardTitle>
              <CardDescription>
                {canManageStaff
                  ? isAr
                    ? 'قائمة الموظفين الإداريين العاملين في هذا المتجر مع إمكانية الإزالة.'
                    : 'Administrative staff members assigned to this store. You can remove members below.'
                  : isAr
                    ? 'عرض للقراءة فقط — إدارة الموظفين متاحة لمدير المتجر فقط.'
                    : 'Read-only view — only the store manager can add or remove staff.'}
              </CardDescription>
            </CardHeader>
            <CardContent>
              {team && team.staff.length > 0 ? (
                <div className="overflow-x-auto">
                  <Table>
                    <TableHeader>
                      <TableRow>
                        <TableHead>{isAr ? 'الاسم' : 'Name'}</TableHead>
                        <TableHead>{isAr ? 'البريد الإلكتروني' : 'Email'}</TableHead>
                        <TableHead>{isAr ? 'الحالة' : 'Status'}</TableHead>
                        <TableHead>{isAr ? 'تاريخ الإضافة' : 'Joined'}</TableHead>
                        {canManageStaff && (
                          <TableHead className="text-end">{isAr ? 'إجراء' : 'Action'}</TableHead>
                        )}
                      </TableRow>
                    </TableHeader>
                    <TableBody>
                      {team.staff.map(member => (
                        <TableRow key={member.storeMembershipId}>
                          <TableCell className="font-medium">
                            {member.displayName || member.email}
                          </TableCell>
                          <TableCell dir="ltr" className="text-muted-foreground">
                            {member.email}
                          </TableCell>
                          <TableCell>
                            <Badge variant={member.status === 'Active' ? 'secondary' : 'outline'}>
                              {statusLabel(member.status)}
                            </Badge>
                          </TableCell>
                          <TableCell className="text-xs text-muted-foreground">
                            {formatDateTime(new Date(member.createdAtUtc), locale)}
                          </TableCell>
                          {canManageStaff && (
                            <TableCell className="text-end">
                              <div className="inline-flex flex-wrap items-center justify-end gap-2">
                                <Button
                                  type="button"
                                  variant="outline"
                                  size="sm"
                                  disabled={busy}
                                  onClick={() => handleToggleSuspend(member)}
                                >
                                  {member.status === 'Active' ? (
                                    <>
                                      <PauseCircle className="size-3.5" />
                                      {isAr ? 'تعليق' : 'Suspend'}
                                    </>
                                  ) : (
                                    <>
                                      <PlayCircle className="size-3.5" />
                                      {isAr ? 'تفعيل' : 'Reactivate'}
                                    </>
                                  )}
                                </Button>
                                <Button
                                  type="button"
                                  variant="destructive"
                                  size="sm"
                                  disabled={busy}
                                  onClick={() => {
                                    setPendingRemove(member);
                                    setRemoveReason('');
                                  }}
                                >
                                  <Trash2 className="size-3.5" />
                                  {isAr ? 'حذف' : 'Remove'}
                                </Button>
                              </div>
                            </TableCell>
                          )}
                        </TableRow>
                      ))}
                    </TableBody>
                  </Table>
                </div>
              ) : (
                <MerchantEmptyState
                  icon={Users}
                  title={isAr ? 'لا يوجد موظفون إداريون بعد' : 'No administrative staff yet'}
                  description={
                    canManageStaff
                      ? isAr
                        ? 'استخدم النموذج أعلاه لإضافة أول موظف إداري.'
                        : 'Use the form above to add the first administrative staff member.'
                      : isAr
                        ? 'لم يضف مدير المتجر أي موظفين إداريين حتى الآن.'
                        : 'The store manager has not added any administrative staff yet.'
                  }
                />
              )}
            </CardContent>
          </Card>
        </>
      )}

      {/* Confirm Remove Staff Dialog */}
      <Dialog
        open={Boolean(pendingRemove)}
        onOpenChange={open => {
          if (!open && !busy) {
            setPendingRemove(null);
            setRemoveReason('');
          }
        }}
      >
        <DialogContent>
          <DialogHeader>
            <DialogTitle>
              {isAr ? 'تأكيد حذف الموظف الإداري' : 'Confirm Staff Removal'}
            </DialogTitle>
            <DialogDescription>
              {isAr
                ? `سيتم سحب صلاحية الوصول إلى المتجر من ${pendingRemove?.displayName || pendingRemove?.email}.`
                : `Store access will be revoked for ${pendingRemove?.displayName || pendingRemove?.email}.`}
            </DialogDescription>
          </DialogHeader>
          <FormField
            label={isAr ? 'سبب الحذف (اختياري)' : 'Reason (optional)'}
            id="remove-staff-reason"
          >
            <Input
              id="remove-staff-reason"
              value={removeReason}
              onChange={e => setRemoveReason(e.target.value)}
              disabled={busy}
              placeholder={isAr ? 'إنهاء الصلاحية من المتجر' : 'Access removed by store manager'}
            />
          </FormField>
          <DialogFooter>
            <Button
              type="button"
              variant="outline"
              disabled={busy}
              onClick={() => {
                setPendingRemove(null);
                setRemoveReason('');
              }}
            >
              {isAr ? 'إلغاء' : 'Cancel'}
            </Button>
            <Button
              type="button"
              variant="destructive"
              disabled={busy}
              onClick={handleConfirmRemove}
            >
              {isAr ? 'تأكيد الحذف' : 'Confirm Remove'}
            </Button>
          </DialogFooter>
        </DialogContent>
      </Dialog>
    </div>
  );
}
