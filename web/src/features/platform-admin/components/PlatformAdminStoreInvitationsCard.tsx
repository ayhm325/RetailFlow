import type { FormEvent } from 'react';
import { AlertTriangle, MailPlus, UserCheck, UserMinus } from 'lucide-react';
import type {
  PlatformMerchantAccountDto,
  PlatformMerchantInvitationDto,
  PlatformStoreDetailsDto,
} from '@/api/contracts';
import { Badge } from '@/components/ui/badge';
import { Button } from '@/components/ui/button';
import { Card, CardContent, CardDescription, CardHeader, CardTitle } from '@/components/ui/card';
import { Input } from '@/components/ui/input';
import { Label } from '@/components/ui/label';
import { formatDateTime } from '@/lib/format';
import { getInvitationStatusLabel } from '../view-models/platform-admin.view-model';

interface PlatformAdminStoreInvitationsCardProps {
  isAr: boolean;
  locale: string;
  storeDetails: PlatformStoreDetailsDto | null;
  canInviteMerchant: boolean;
  inviteEmail: string;
  inviting: boolean;
  invitationActionId: string | null;
  onInviteEmailChange: (value: string) => void;
  onInviteMerchant: (e: FormEvent) => void;
  onResendInvitation: (invitation: PlatformMerchantInvitationDto) => void;
  onRevokeInvitation: (invitation: PlatformMerchantInvitationDto) => void;
  onDeactivateMerchant: (merchant: PlatformMerchantAccountDto) => void;
  onReactivateMerchant: (merchant: PlatformMerchantAccountDto) => void;
}

export function PlatformAdminStoreInvitationsCard({
  isAr,
  locale,
  storeDetails,
  canInviteMerchant,
  inviteEmail,
  inviting,
  invitationActionId,
  onInviteEmailChange,
  onInviteMerchant,
  onResendInvitation,
  onRevokeInvitation,
  onDeactivateMerchant,
  onReactivateMerchant,
}: PlatformAdminStoreInvitationsCardProps) {
  return (
    <Card>
      <CardHeader>
        <CardTitle className="flex items-center gap-2 text-base">
          <MailPlus className="size-4 text-primary" aria-hidden="true" />
          <span>{isAr ? 'حسابات المتجر والدعوات' : 'Store Members & Invitations'}</span>
        </CardTitle>
        <CardDescription>
          {isAr
            ? 'مالك الشركة الرئيسي (Founding Owner) يُدار من قسم «الشركات». يعرض هذا القسم دعوات وحسابات الوصول المرتبطة بالمتجر.'
            : 'Company Founding Owners are managed in the Companies section. This panel shows store-scoped access accounts and invitations.'}
        </CardDescription>
      </CardHeader>
      <CardContent className="space-y-4">
        {storeDetails ? (
          <>
            {!canInviteMerchant && (
              <div className="flex items-start gap-2 rounded-[var(--radius-control)] border border-amber-500/40 bg-[var(--warn-bg)] p-2.5 text-xs text-[var(--warn-ink)]">
                <AlertTriangle className="mt-0.5 size-4 shrink-0" aria-hidden="true" />
                <span>
                  {isAr
                    ? 'يجب أن يكون المتجر في حالة نشط (معتمد) قبل إرسال دعوات التاجر.'
                    : 'Store must be Active before issuing Merchant Owner invitations.'}
                </span>
              </div>
            )}

            <form onSubmit={onInviteMerchant} className="flex flex-col gap-2 sm:flex-row sm:items-end">
              <div className="flex-1 space-y-1.5">
                <Label htmlFor="inviteMerchantEmail">
                  {isAr ? 'بريد مالك المتجر' : 'Merchant Email'}
                </Label>
                <Input
                  id="inviteMerchantEmail"
                  type="email"
                  dir="ltr"
                  value={inviteEmail}
                  onChange={e => onInviteEmailChange(e.target.value)}
                  placeholder="owner@store.example"
                  disabled={!canInviteMerchant || inviting}
                  required
                />
              </div>
              <Button
                type="submit"
                disabled={!canInviteMerchant || inviting}
              >
                {inviting
                  ? isAr
                    ? 'جارٍ الإرسال...'
                    : 'Inviting...'
                  : isAr
                    ? 'دعوة مالك المتجر'
                    : 'Invite Merchant'}
              </Button>
            </form>

            <div className="space-y-2">
              <h3 className="text-xs font-semibold uppercase tracking-wide text-muted-foreground">
                {isAr ? 'الدعوات' : 'Invitations'}
              </h3>
              {storeDetails.invitations.length === 0 ? (
                <p className="text-xs text-muted-foreground">
                  {isAr ? 'لا توجد دعوات مسجلة لهذا المتجر.' : 'No invitations recorded for this store.'}
                </p>
              ) : (
                <div className="space-y-2">
                  {storeDetails.invitations.map(inv => (
                    <div
                      key={inv.id}
                      className="flex flex-wrap items-center justify-between gap-2 rounded-[var(--radius-control)] border border-border/70 p-2.5 text-xs"
                    >
                      <div className="space-y-0.5">
                        <p className="font-medium">
                          <bdi dir="ltr">{inv.intendedEmail}</bdi>
                        </p>
                        <p className="text-muted-foreground">
                          {isAr ? 'تنتهي:' : 'Expires:'}{' '}
                          <span className="tabular-nums">
                            {formatDateTime(new Date(inv.expiresAtUtc), locale)}
                          </span>
                        </p>
                        {(inv.invitedByUserId || inv.acceptedAtUtc || inv.revokedAtUtc) && (
                          <div className="flex flex-wrap items-center gap-x-2 gap-y-0.5 text-[11px] text-muted-foreground">
                            {inv.invitedByUserId && (
                              <span>
                                {isAr ? 'بواسطة:' : 'Invited by:'}{' '}
                                <bdi dir="ltr" className="font-mono">{inv.invitedByUserId}</bdi>
                              </span>
                            )}
                            {inv.acceptedAtUtc && (
                              <span className="tabular-nums">
                                {isAr ? 'قُبلت:' : 'Accepted:'}{' '}
                                {formatDateTime(new Date(inv.acceptedAtUtc), locale)}
                              </span>
                            )}
                            {inv.revokedAtUtc && (
                              <span className="tabular-nums">
                                {isAr ? 'أُلغيت:' : 'Revoked:'}{' '}
                                {formatDateTime(new Date(inv.revokedAtUtc), locale)}
                              </span>
                            )}
                          </div>
                        )}
                      </div>
                      <div className="flex items-center gap-2">
                        <Badge
                          variant={
                            inv.status === 'Accepted'
                              ? 'success'
                              : inv.status === 'Pending'
                                ? 'warning'
                                : 'destructive'
                          }
                        >
                          {getInvitationStatusLabel(inv.status, isAr)}
                        </Badge>
                        {inv.status === 'Pending' && (
                          <>
                            <Button
                              type="button"
                              size="sm"
                              variant="outline"
                              disabled={!canInviteMerchant || invitationActionId === inv.id}
                              onClick={() => onResendInvitation(inv)}
                            >
                              {isAr ? 'إعادة إرسال' : 'Resend'}
                            </Button>
                            <Button
                              type="button"
                              size="sm"
                              variant="destructive"
                              disabled={invitationActionId === inv.id}
                              onClick={() => onRevokeInvitation(inv)}
                            >
                              {isAr ? 'إلغاء' : 'Revoke'}
                            </Button>
                          </>
                        )}
                      </div>
                    </div>
                  ))}
                </div>
              )}
            </div>

            <div className="space-y-2">
              <h3 className="text-xs font-semibold uppercase tracking-wide text-muted-foreground">
                {isAr ? 'حسابات ملاك المتجر' : 'Associated Merchant Accounts'}
              </h3>
              {storeDetails.merchants.length === 0 ? (
                <p className="text-xs text-muted-foreground">
                  {isAr ? 'لا يوجد ملاك متجر مسجلون بعد.' : 'No Merchant Owner accounts yet.'}
                </p>
              ) : (
                <div className="space-y-2">
                  {storeDetails.merchants.map(m => (
                    <div
                      key={m.userId}
                      className="flex flex-wrap items-center justify-between gap-2 rounded-[var(--radius-control)] border border-border/70 p-2.5 text-xs"
                    >
                      <div className="space-y-0.5">
                        <p className="font-medium">
                          {m.displayName} (<bdi dir="ltr">{m.email}</bdi>)
                        </p>
                        <p className="text-muted-foreground">
                          {m.emailConfirmed
                            ? isAr
                              ? 'البريد مؤكد'
                              : 'Email Confirmed'
                            : isAr
                              ? 'البريد غير مؤكد'
                              : 'Email Unconfirmed'}{' '}
                          · MFA: <bdi dir="ltr">{m.mfaEnrollmentStatus}</bdi>
                        </p>
                      </div>
                      <div className="flex items-center gap-2">
                        <Badge variant={m.isActive ? 'success' : 'destructive'}>
                          {m.isActive
                            ? isAr
                              ? 'نشط'
                              : 'Active'
                            : isAr
                              ? 'معطّل'
                              : 'Deactivated'}
                        </Badge>
                        {m.isActive ? (
                          <Button
                            type="button"
                            size="sm"
                            variant="outline"
                            onClick={() => onDeactivateMerchant(m)}
                          >
                            <UserMinus className="size-3.5" aria-hidden="true" />
                            <span>{isAr ? 'تعطيل' : 'Deactivate'}</span>
                          </Button>
                        ) : (
                          <Button
                            type="button"
                            size="sm"
                            variant="outline"
                            onClick={() => onReactivateMerchant(m)}
                          >
                            <UserCheck className="size-3.5" aria-hidden="true" />
                            <span>{isAr ? 'إعادة تفعيل' : 'Reactivate'}</span>
                          </Button>
                        )}
                      </div>
                    </div>
                  ))}
                </div>
              )}
            </div>
          </>
        ) : null}
      </CardContent>
    </Card>
  );
}
