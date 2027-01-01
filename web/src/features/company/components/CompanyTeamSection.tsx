import { useState, type FormEvent } from 'react';
import {
  CheckCircle2,
  MailPlus,
  RotateCw,
  ShieldAlert,
  UserCheck,
  UserMinus,
  Users,
  XCircle,
} from 'lucide-react';
import type { ApiError } from '@/api/client';
import {
  ConsolePageHeader,
  ConsolePanel,
  ConsoleStatusBadge,
} from '@/components/console';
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
import { Skeleton } from '@/components/ui/skeleton';
import {
  Table,
  TableBody,
  TableCell,
  TableHead,
  TableHeader,
  TableRow,
} from '@/components/ui/table';
import { formatDateTime } from '@/lib/format';
import {
  companyApi,
  type CompanyInvitationDto,
  type CompanyOverviewMemberDto,
} from '../api/company-api';
import {
  getCompanyMemberStatusMeta,
  getCompanyRoleLabel,
  getInvitationStatusMeta,
  isCompanyMemberActive,
  isStoreScopeInvitation,
} from '../utils/company-status';
import { CompanyMfaConfirmDialog } from './CompanyMfaConfirmDialog';

type StepUpTarget =
  | { kind: 'revoke-member'; member: CompanyOverviewMemberDto }
  | { kind: 'reactivate-member'; member: CompanyOverviewMemberDto }
  | { kind: 'resend-invite'; invitation: CompanyInvitationDto };

export interface CompanyTeamSectionProps {
  isAr: boolean;
  locale: string;
  merchantAccountId: string;
  foundingOwnerMembershipId: string | null;
  members: CompanyOverviewMemberDto[];
  invitations: CompanyInvitationDto[];
  loading: boolean;
  onChanged: () => void;
}

export function CompanyTeamSection({
  isAr,
  locale,
  merchantAccountId,
  foundingOwnerMembershipId,
  members,
  invitations,
  loading,
  onChanged,
}: CompanyTeamSectionProps) {
  const [inviteOpen, setInviteOpen] = useState(false);
  const [inviteEmail, setInviteEmail] = useState('');
  const [inviteRole, setInviteRole] = useState<2 | 3>(3);
  const [inviteCode, setInviteCode] = useState('');
  const [inviteBusy, setInviteBusy] = useState(false);
  const [inviteError, setInviteError] = useState<ApiError | string | null>(null);

  const [stepUp, setStepUp] = useState<StepUpTarget | null>(null);
  const [busyId, setBusyId] = useState<string | null>(null);
  const [bannerError, setBannerError] = useState<ApiError | string | null>(null);
  const [bannerSuccess, setBannerSuccess] = useState<string | null>(null);

  const accountInvites = invitations.filter((i) => !isStoreScopeInvitation(i.scope));

  const handleCreateInvite = async (e: FormEvent) => {
    e.preventDefault();
    setInviteError(null);
    if (!inviteEmail.trim() || !inviteCode.trim()) {
      setInviteError(
        isAr
          ? 'البريد الإلكتروني ورمز التحقق الثنائي مطلوبان.'
          : 'Email and 2FA code are required.'
      );
      return;
    }

    setInviteBusy(true);
    try {
      const created = await companyApi.createAccountInvitation(merchantAccountId, {
        email: inviteEmail.trim(),
        scope: 1,
        merchantAccountRole: inviteRole,
        twoFactorCode: inviteCode.trim(),
      });
      setInviteOpen(false);
      setInviteEmail('');
      setInviteCode('');
      setBannerSuccess(
        isAr
          ? `تم إرسال دعوة العضوية إلى ${created.intendedEmail}.`
          : `Account invitation sent to ${created.intendedEmail}.`
      );
      onChanged();
    } catch (err) {
      setInviteError(err as ApiError);
    } finally {
      setInviteBusy(false);
    }
  };

  const handleRevokeInvite = async (inv: CompanyInvitationDto) => {
    setBannerError(null);
    setBannerSuccess(null);
    setBusyId(inv.id);
    try {
      await companyApi.revokeAccountInvitation(merchantAccountId, inv.id);
      setBannerSuccess(
        isAr ? `تم إلغاء دعوة ${inv.intendedEmail}.` : `Invitation for ${inv.intendedEmail} revoked.`
      );
      onChanged();
    } catch (err) {
      setBannerError(err as ApiError);
    } finally {
      setBusyId(null);
    }
  };

  return (
    <div className="space-y-6">
      <ConsolePageHeader
        eyebrow={isAr ? 'الفريق والصلاحيات' : 'Team & Access'}
        title={isAr ? 'فريق الشركة والدعوات' : 'Company Team & Invitations'}
        description={
          isAr
            ? 'إدارة أعضاء حساب الشركة والدعوات المعلّقة. تتطلب تغييرات العضوية تأكيد التحقق الثنائي.'
            : 'Manage company-level memberships and pending invitations. Governance mutations require fresh 2FA.'
        }
        actions={
          <Button
            type="button"
            size="sm"
            onClick={() => {
              setInviteError(null);
              setInviteOpen(true);
            }}
          >
            <MailPlus className="size-3.5" aria-hidden="true" />
            {isAr ? 'دعوة عضو' : 'Invite Member'}
          </Button>
        }
      />

      {bannerError ? <ApiErrorBanner error={bannerError} /> : null}
      {bannerSuccess ? (
        <Alert className="border-emerald-500/30 bg-emerald-500/10 text-emerald-700 dark:text-emerald-300">
          <CheckCircle2 className="size-4" aria-hidden="true" />
          <AlertDescription>{bannerSuccess}</AlertDescription>
        </Alert>
      ) : null}

      <ConsolePanel
        title={isAr ? 'أعضاء الشركة' : 'Company Members'}
        description={
          isAr
            ? `${members.length} عضو مسجل على مستوى حساب الشركة.`
            : `${members.length} member(s) registered on this company account.`
        }
        flush
      >
        {loading && members.length === 0 ? (
          <div className="space-y-3 p-5">
            <Skeleton className="h-10 w-full" />
            <Skeleton className="h-10 w-full" />
          </div>
        ) : members.length === 0 ? (
          <div className="p-5">
            <EmptyState
              headingLevel="h3"
              icon={Users}
              title={isAr ? 'لا يوجد أعضاء آخرون' : 'No team members yet'}
              description={
                isAr
                  ? 'ادعُ أعضاءً إضافيين لمساعدتك في إدارة الشركة أو لتعيينهم كمدراء للمتاجر.'
                  : 'Invite members to collaborate on the company or appoint them as StoreManagers.'
              }
            />
          </div>
        ) : (
          <Table>
            <TableHeader>
              <TableRow>
                <TableHead>{isAr ? 'العضو' : 'Member'}</TableHead>
                <TableHead>{isAr ? 'الدور' : 'Role'}</TableHead>
                <TableHead>{isAr ? 'الحالة' : 'Status'}</TableHead>
                <TableHead className="text-end">{isAr ? 'إجراءات' : 'Actions'}</TableHead>
              </TableRow>
            </TableHeader>
            <TableBody>
              {members.map((m) => {
                const statusMeta = getCompanyMemberStatusMeta(m.status, isAr);
                const isActive = isCompanyMemberActive(m.status);
                const isFoundingOwner =
                  Boolean(foundingOwnerMembershipId) &&
                  m.merchantAccountMembershipId === foundingOwnerMembershipId;
                return (
                  <TableRow key={m.merchantAccountMembershipId}>
                    <TableCell>
                      <div className="min-w-0">
                        <p className="font-medium text-foreground">
                          {m.displayName || m.email}
                        </p>
                        <p className="text-xs text-muted-foreground">
                          <bdi dir="ltr">{m.email}</bdi>
                        </p>
                      </div>
                    </TableCell>
                    <TableCell>
                      <div className="flex flex-wrap items-center gap-1.5">
                        <span className="text-xs font-medium">
                          {getCompanyRoleLabel(m.role, isAr)}
                        </span>
                        {isFoundingOwner ? (
                          <ConsoleStatusBadge
                            tone="info"
                            label={isAr ? 'المالك المؤسس' : 'Founding Owner'}
                          />
                        ) : null}
                      </div>
                    </TableCell>
                    <TableCell>
                      <ConsoleStatusBadge tone={statusMeta.tone} label={statusMeta.label} />
                    </TableCell>
                    <TableCell className="text-end">
                      {isFoundingOwner ? (
                        <span className="inline-flex items-center gap-1 text-xs text-muted-foreground">
                          <ShieldAlert className="size-3.5" aria-hidden="true" />
                          {isAr ? 'محمي' : 'Protected'}
                        </span>
                      ) : isActive ? (
                        <Button
                          type="button"
                          variant="ghost"
                          size="sm"
                          className="text-destructive hover:text-destructive"
                          onClick={() => setStepUp({ kind: 'revoke-member', member: m })}
                        >
                          <UserMinus className="size-3.5" aria-hidden="true" />
                          {isAr ? 'إيقاف' : 'Revoke'}
                        </Button>
                      ) : (
                        <Button
                          type="button"
                          variant="outline"
                          size="sm"
                          onClick={() => setStepUp({ kind: 'reactivate-member', member: m })}
                        >
                          <UserCheck className="size-3.5" aria-hidden="true" />
                          {isAr ? 'إعادة تفعيل' : 'Reactivate'}
                        </Button>
                      )}
                    </TableCell>
                  </TableRow>
                );
              })}
            </TableBody>
          </Table>
        )}
      </ConsolePanel>

      <ConsolePanel
        title={isAr ? 'دعوات حساب الشركة' : 'Account Invitations'}
        description={
          isAr
            ? 'دعوات الانضمام إلى حساب الشركة (الأعضاء والمسؤولون).'
            : 'Invitations to join the company account (Members and Admins).'
        }
        flush={accountInvites.length > 0}
      >
        {loading && accountInvites.length === 0 ? (
          <div className="space-y-3 p-5">
            <Skeleton className="h-10 w-full" />
          </div>
        ) : accountInvites.length === 0 ? (
          <EmptyState
            headingLevel="h3"
            icon={MailPlus}
            title={isAr ? 'لا توجد دعوات على مستوى الشركة' : 'No account invitations'}
            description={
              isAr
                ? 'استخدم زر "دعوة عضو" بالأعلى لإرسال دعوة جديدة.'
                : 'Use the "Invite Member" button above to send a new account invitation.'
            }
          />
        ) : (
          <Table>
            <TableHeader>
              <TableRow>
                <TableHead>{isAr ? 'البريد الإلكتروني' : 'Email'}</TableHead>
                <TableHead>{isAr ? 'الدور' : 'Role'}</TableHead>
                <TableHead>{isAr ? 'الحالة' : 'Status'}</TableHead>
                <TableHead>{isAr ? 'تنتهي في' : 'Expires'}</TableHead>
                <TableHead className="text-end">{isAr ? 'إجراءات' : 'Actions'}</TableHead>
              </TableRow>
            </TableHeader>
            <TableBody>
              {accountInvites.map((inv) => {
                const statusMeta = getInvitationStatusMeta(inv.status, isAr);
                const isBusy = busyId === inv.id;
                return (
                  <TableRow key={inv.id}>
                    <TableCell className="font-medium">
                      <bdi dir="ltr">{inv.intendedEmail}</bdi>
                    </TableCell>
                    <TableCell className="text-xs">
                      {getCompanyRoleLabel(inv.merchantAccountRole, isAr)}
                    </TableCell>
                    <TableCell>
                      <ConsoleStatusBadge tone={statusMeta.tone} label={statusMeta.label} />
                    </TableCell>
                    <TableCell className="text-xs text-muted-foreground">
                      {formatDateTime(new Date(inv.expiresAtUtc), locale, {
                        dateStyle: 'medium',
                        timeStyle: 'short',
                      })}
                    </TableCell>
                    <TableCell className="text-end">
                      {statusMeta.isPending ? (
                        <div className="inline-flex items-center gap-1.5">
                          <Button
                            type="button"
                            variant="outline"
                            size="sm"
                            disabled={isBusy}
                            onClick={() => setStepUp({ kind: 'resend-invite', invitation: inv })}
                          >
                            <RotateCw className="size-3.5" aria-hidden="true" />
                            {isAr ? 'إعادة إرسال' : 'Resend'}
                          </Button>
                          <Button
                            type="button"
                            variant="ghost"
                            size="sm"
                            className="text-destructive hover:text-destructive"
                            disabled={isBusy}
                            onClick={() => void handleRevokeInvite(inv)}
                          >
                            <XCircle className="size-3.5" aria-hidden="true" />
                            {isAr ? 'إلغاء' : 'Revoke'}
                          </Button>
                        </div>
                      ) : (
                        <span className="text-xs text-muted-foreground">—</span>
                      )}
                    </TableCell>
                  </TableRow>
                );
              })}
            </TableBody>
          </Table>
        )}
      </ConsolePanel>

      <Dialog open={inviteOpen} onOpenChange={setInviteOpen}>
        <DialogContent className="sm:max-w-md" closeLabel={isAr ? 'إغلاق' : 'Close'}>
          <DialogHeader>
            <DialogTitle>{isAr ? 'دعوة عضو إلى الشركة' : 'Invite Company Member'}</DialogTitle>
            <DialogDescription>
              {isAr
                ? 'سيتم إرسال دعوة للانضمام إلى حساب الشركة. يتطلب هذا الإجراء رمز التحقق الثنائي.'
                : 'Send an invitation to join this company account. Requires a fresh 2FA code.'}
            </DialogDescription>
          </DialogHeader>
          <form onSubmit={handleCreateInvite} className="space-y-4">
            {inviteError ? <ApiErrorBanner error={inviteError} /> : null}

            <div className="space-y-1.5">
              <Label htmlFor="company-team-invite-email">{isAr ? 'البريد الإلكتروني' : 'Email'}</Label>
              <Input
                id="company-team-invite-email"
                type="email"
                dir="ltr"
                value={inviteEmail}
                onChange={(e) => setInviteEmail(e.target.value)}
                placeholder="member@company.com"
                disabled={inviteBusy}
                required
              />
            </div>

            <div className="space-y-1.5">
              <Label htmlFor="company-team-invite-role">{isAr ? 'دور العضو' : 'Role'}</Label>
              <select
                id="company-team-invite-role"
                value={inviteRole}
                onChange={(e) => setInviteRole(Number(e.target.value) as 2 | 3)}
                disabled={inviteBusy}
                className="flex h-9 w-full rounded-[var(--radius-control)] border border-input bg-background px-3 py-1 text-sm shadow-xs focus-visible:outline-none focus-visible:ring-2 focus-visible:ring-ring"
              >
                <option value={3}>{isAr ? 'عضو (Member)' : 'Member'}</option>
                <option value={2}>{isAr ? 'مسؤول (Admin)' : 'Admin'}</option>
              </select>
            </div>

            <div className="space-y-1.5">
              <Label htmlFor="company-team-invite-2fa">
                {isAr ? 'رمز التحقق الثنائي (2FA)' : 'Two-Factor Code'}
              </Label>
              <Input
                id="company-team-invite-2fa"
                dir="ltr"
                inputMode="numeric"
                autoComplete="one-time-code"
                value={inviteCode}
                onChange={(e) => setInviteCode(e.target.value)}
                placeholder="123456"
                disabled={inviteBusy}
                required
              />
            </div>

            <DialogFooter>
              <Button type="button" variant="outline" onClick={() => setInviteOpen(false)} disabled={inviteBusy}>
                {isAr ? 'إلغاء' : 'Cancel'}
              </Button>
              <Button type="submit" disabled={inviteBusy}>
                {inviteBusy ? (isAr ? 'جارٍ الإرسال...' : 'Sending...') : isAr ? 'إرسال الدعوة' : 'Send Invitation'}
              </Button>
            </DialogFooter>
          </form>
        </DialogContent>
      </Dialog>

      <CompanyMfaConfirmDialog
        open={stepUp !== null}
        onOpenChange={(open) => {
          if (!open) setStepUp(null);
        }}
        isAr={isAr}
        title={
          stepUp?.kind === 'revoke-member'
            ? isAr ? 'إيقاف عضوية العضو' : 'Revoke Member Access'
            : stepUp?.kind === 'reactivate-member'
              ? isAr ? 'إعادة تفعيل العضوية' : 'Reactivate Membership'
              : isAr ? 'إعادة إرسال الدعوة' : 'Resend Invitation'
        }
        description={
          stepUp?.kind === 'revoke-member'
            ? isAr
              ? `سيتم إيقاف وصول ${stepUp.member.email} لحساب الشركة.`
              : `Revoke company access for ${stepUp.member.email}.`
            : stepUp?.kind === 'reactivate-member'
              ? isAr
                ? `إعادة تفعيل عضوية ${stepUp.member.email} في حساب الشركة.`
                : `Reactivate company membership for ${stepUp.member.email}.`
              : stepUp?.kind === 'resend-invite'
                ? isAr
                  ? `إعادة إرسال الدعوة إلى ${stepUp.invitation.intendedEmail}.`
                  : `Resend account invitation to ${stepUp.invitation.intendedEmail}.`
                : ''
        }
        confirmLabel={
          stepUp?.kind === 'revoke-member'
            ? isAr ? 'تأكيد الإيقاف' : 'Confirm Revoke'
            : stepUp?.kind === 'reactivate-member'
              ? isAr ? 'تأكيد التفعيل' : 'Confirm Reactivate'
              : isAr ? 'إعادة الإرسال' : 'Resend'
        }
        destructive={stepUp?.kind === 'revoke-member'}
        showReason={stepUp?.kind !== 'resend-invite'}
        onConfirm={async (twoFactorCode, reason) => {
          if (!stepUp) return;
          setBannerError(null);
          setBannerSuccess(null);
          if (stepUp.kind === 'revoke-member') {
            await companyApi.revokeMembership(
              merchantAccountId,
              stepUp.member.merchantAccountMembershipId,
              { twoFactorCode, reason }
            );
            setBannerSuccess(
              isAr
                ? `تم إيقاف عضوية ${stepUp.member.email}.`
                : `Membership for ${stepUp.member.email} revoked.`
            );
          } else if (stepUp.kind === 'reactivate-member') {
            await companyApi.reactivateMembership(
              merchantAccountId,
              stepUp.member.merchantAccountMembershipId,
              { twoFactorCode, reason }
            );
            setBannerSuccess(
              isAr
                ? `تمت إعادة تفعيل عضوية ${stepUp.member.email}.`
                : `Membership for ${stepUp.member.email} reactivated.`
            );
          } else {
            await companyApi.resendAccountInvitation(
              merchantAccountId,
              stepUp.invitation.id,
              { twoFactorCode }
            );
            setBannerSuccess(
              isAr
                ? `تمت إعادة إرسال الدعوة إلى ${stepUp.invitation.intendedEmail}.`
                : `Invitation resent to ${stepUp.invitation.intendedEmail}.`
            );
          }
          onChanged();
        }}
      />
    </div>
  );
}
