import { useState, type FormEvent } from 'react';
import { CheckCircle2, MailPlus, RotateCw, XCircle } from 'lucide-react';
import type { ApiError } from '@/api/client';
import { ConsolePanel, ConsoleStatusBadge } from '@/components/console';
import { ApiErrorBanner } from '@/components/shared/ApiErrorBanner';
import { EmptyState } from '@/components/shared/EmptyState';
import { Alert, AlertDescription } from '@/components/ui/alert';
import { Button } from '@/components/ui/button';
import { Input } from '@/components/ui/input';
import { Label } from '@/components/ui/label';
import { formatDateTime } from '@/lib/format';
import {
  companyApi,
  type CompanyInvitationDto,
  type CompanyOverviewStoreDto,
} from '../api/company-api';
import { getInvitationStatusMeta, isStoreScopeInvitation } from '../utils/company-status';

export interface CompanyManagerInvitationsCardProps {
  isAr: boolean;
  locale: string;
  merchantAccountId: string;
  stores: CompanyOverviewStoreDto[];
  invitations: CompanyInvitationDto[];
  loading: boolean;
  onChanged: () => void;
}

/**
 * Store-scoped StoreManager invitations (POST /stores/{storeId}/manager-invitations,
 * resend, revoke) paired with the filtered list from GET /invitations.
 */
export function CompanyManagerInvitationsCard({
  isAr,
  locale,
  merchantAccountId,
  stores,
  invitations,
  loading,
  onChanged,
}: CompanyManagerInvitationsCardProps) {
  const [selectedStoreId, setSelectedStoreId] = useState(stores[0]?.id ?? '');
  const [email, setEmail] = useState('');
  const [busyId, setBusyId] = useState<string | null>(null);
  const [submitting, setSubmitting] = useState(false);
  const [error, setError] = useState<ApiError | string | null>(null);
  const [success, setSuccess] = useState<string | null>(null);

  const effectiveStoreId = selectedStoreId || stores[0]?.id || '';
  const storeLookup = new Map(stores.map((s) => [s.id, s]));
  const managerInvites = invitations.filter((i) => isStoreScopeInvitation(i.scope));

  const handleInvite = async (e: FormEvent) => {
    e.preventDefault();
    setError(null);
    setSuccess(null);

    if (!effectiveStoreId || !email.trim()) {
      setError(isAr ? 'اختر المتجر وأدخل البريد الإلكتروني.' : 'Select a store and enter an email.');
      return;
    }

    setSubmitting(true);
    try {
      const created = await companyApi.inviteStoreManager(
        merchantAccountId,
        effectiveStoreId,
        email.trim()
      );
      setEmail('');
      setSuccess(
        isAr
          ? `تم إرسال دعوة مدير المتجر إلى ${created.intendedEmail}.`
          : `StoreManager invitation sent to ${created.intendedEmail}.`
      );
      onChanged();
    } catch (err) {
      setError(err as ApiError);
    } finally {
      setSubmitting(false);
    }
  };

  const handleResend = async (inv: CompanyInvitationDto) => {
    if (!inv.storeId) return;
    setError(null);
    setSuccess(null);
    setBusyId(inv.id);
    try {
      await companyApi.resendStoreManagerInvitation(merchantAccountId, inv.storeId, inv.id);
      setSuccess(
        isAr
          ? `تمت إعادة إرسال الدعوة إلى ${inv.intendedEmail}.`
          : `Invitation resent to ${inv.intendedEmail}.`
      );
      onChanged();
    } catch (err) {
      setError(err as ApiError);
    } finally {
      setBusyId(null);
    }
  };

  const handleRevoke = async (inv: CompanyInvitationDto) => {
    if (!inv.storeId) return;
    setError(null);
    setSuccess(null);
    setBusyId(inv.id);
    try {
      await companyApi.revokeStoreManagerInvitation(merchantAccountId, inv.storeId, inv.id);
      setSuccess(
        isAr ? `تم إلغاء دعوة ${inv.intendedEmail}.` : `Invitation for ${inv.intendedEmail} revoked.`
      );
      onChanged();
    } catch (err) {
      setError(err as ApiError);
    } finally {
      setBusyId(null);
    }
  };

  return (
    <ConsolePanel
      title={isAr ? 'دعوات مدراء المتاجر' : 'StoreManager Invitations'}
      description={
        isAr
          ? 'ادعُ مديراً جديداً عبر البريد الإلكتروني لمتجر محدد، أو أعد إرسال الدعوات المعلّقة أو ألغها.'
          : 'Invite a StoreManager by email for a specific store, or resend / revoke pending invitations.'
      }
    >
      <div className="space-y-5">
        {error ? <ApiErrorBanner error={error} /> : null}
        {success ? (
          <Alert className="border-emerald-500/30 bg-emerald-500/10 text-emerald-700 dark:text-emerald-300">
            <CheckCircle2 className="size-4" aria-hidden="true" />
            <AlertDescription>{success}</AlertDescription>
          </Alert>
        ) : null}

        <form onSubmit={handleInvite} className="grid gap-3 sm:grid-cols-12 sm:items-end">
          <div className="space-y-1.5 sm:col-span-5">
            <Label htmlFor="company-mgr-inv-store">{isAr ? 'المتجر' : 'Store'}</Label>
            <select
              id="company-mgr-inv-store"
              value={effectiveStoreId}
              onChange={(e) => setSelectedStoreId(e.target.value)}
              disabled={submitting || stores.length === 0}
              className="flex h-9 w-full rounded-[var(--radius-control)] border border-input bg-background px-3 py-1 text-sm shadow-xs focus-visible:outline-none focus-visible:ring-2 focus-visible:ring-ring"
            >
              {stores.length === 0 ? (
                <option value="">{isAr ? 'لا توجد متاجر' : 'No stores'}</option>
              ) : (
                stores.map((s) => (
                  <option key={s.id} value={s.id}>
                    {s.name} ({s.slug})
                  </option>
                ))
              )}
            </select>
          </div>
          <div className="space-y-1.5 sm:col-span-5">
            <Label htmlFor="company-mgr-inv-email">{isAr ? 'البريد الإلكتروني' : 'Manager Email'}</Label>
            <Input
              id="company-mgr-inv-email"
              type="email"
              dir="ltr"
              value={email}
              onChange={(e) => setEmail(e.target.value)}
              placeholder="manager@company.com"
              disabled={submitting || stores.length === 0}
              required
            />
          </div>
          <div className="sm:col-span-2">
            <Button type="submit" disabled={submitting || stores.length === 0} className="w-full gap-1.5">
              <MailPlus className="size-4" aria-hidden="true" />
              {submitting ? (isAr ? 'جارٍ الإرسال...' : 'Sending...') : isAr ? 'دعوة' : 'Invite'}
            </Button>
          </div>
        </form>

        <div className="border-t border-border pt-4">
          {loading && managerInvites.length === 0 ? (
            <p className="text-xs text-muted-foreground">
              {isAr ? 'جارٍ تحميل الدعوات...' : 'Loading invitations...'}
            </p>
          ) : managerInvites.length === 0 ? (
            <EmptyState
              headingLevel="h3"
              icon={MailPlus}
              title={isAr ? 'لا توجد دعوات مدراء بعد' : 'No manager invitations yet'}
              description={
                isAr
                  ? 'ستظهر هنا الدعوات المرسلة لمدراء المتاجر وحالاتها.'
                  : 'Invitations sent to StoreManagers will appear here.'
              }
            />
          ) : (
            <ul className="divide-y divide-border">
              {managerInvites.map((inv) => {
                const statusMeta = getInvitationStatusMeta(inv.status, isAr);
                const store = inv.storeId ? storeLookup.get(inv.storeId) : undefined;
                const isBusy = busyId === inv.id;
                return (
                  <li key={inv.id} className="flex flex-wrap items-center justify-between gap-3 py-3">
                    <div className="min-w-0 space-y-0.5">
                      <div className="flex flex-wrap items-center gap-2">
                        <p className="text-sm font-medium text-foreground">
                          <bdi dir="ltr">{inv.intendedEmail}</bdi>
                        </p>
                        <ConsoleStatusBadge tone={statusMeta.tone} label={statusMeta.label} />
                      </div>
                      <p className="text-xs text-muted-foreground">
                        {store ? `${store.name} (${store.slug})` : inv.storeId ?? '—'} ·{' '}
                        {isAr ? 'تنتهي:' : 'Expires:'}{' '}
                        {formatDateTime(new Date(inv.expiresAtUtc), locale, {
                          dateStyle: 'medium',
                          timeStyle: 'short',
                        })}
                      </p>
                    </div>
                    {statusMeta.isPending && inv.storeId ? (
                      <div className="flex items-center gap-1.5">
                        <Button
                          type="button"
                          variant="outline"
                          size="sm"
                          disabled={isBusy}
                          onClick={() => void handleResend(inv)}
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
                          onClick={() => void handleRevoke(inv)}
                        >
                          <XCircle className="size-3.5" aria-hidden="true" />
                          {isAr ? 'إلغاء' : 'Revoke'}
                        </Button>
                      </div>
                    ) : null}
                  </li>
                );
              })}
            </ul>
          )}
        </div>
      </div>
    </ConsolePanel>
  );
}
