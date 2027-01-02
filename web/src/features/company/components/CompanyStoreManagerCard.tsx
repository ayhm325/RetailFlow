import { useState, type FormEvent } from 'react';
import { CheckCircle2, UserCog, UserPlus } from 'lucide-react';
import type { ApiError } from '@/api/client';
import { ConsolePanel, ConsoleStatusBadge } from '@/components/console';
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
import {
  Table,
  TableBody,
  TableCell,
  TableHead,
  TableHeader,
  TableRow,
} from '@/components/ui/table';
import {
  companyApi,
  type CompanyInvitationDto,
  type CompanyOverviewMemberDto,
  type CompanyOverviewStoreDto,
  type CompanyStoreManagerDto,
} from '../api/company-api';
import {
  getCompanyStoreStatusMeta,
  getInvitationStatusMeta,
  isCompanyMemberActive,
  isStoreScopeInvitation,
} from '../utils/company-status';

export interface CompanyStoreManagerCardProps {
  isAr: boolean;
  merchantAccountId: string;
  stores: CompanyOverviewStoreDto[];
  members?: CompanyOverviewMemberDto[];
  invitations?: CompanyInvitationDto[];
  onAppointed: (manager: CompanyStoreManagerDto) => void;
}

/**
 * Per-store StoreManager coverage with an appoint/replace dialog.
 * The previous StoreMembership id is derived from the overview (never typed by the user)
 * so the backend's optimistic `expectedPreviousStoreMembershipId` guard stays intact.
 */
export function CompanyStoreManagerCard({
  isAr,
  merchantAccountId,
  stores,
  members = [],
  invitations = [],
  onAppointed,
}: CompanyStoreManagerCardProps) {
  const [target, setTarget] = useState<CompanyOverviewStoreDto | null>(null);
  const [memberId, setMemberId] = useState('');
  const [reason, setReason] = useState('');
  const [saving, setSaving] = useState(false);
  const [dialogError, setDialogError] = useState<ApiError | string | null>(null);
  const [success, setSuccess] = useState<string | null>(null);

  const activeMembers = members.filter((m) => isCompanyMemberActive(m.status));
  const pendingByStore = new Map<string, number>();
  for (const inv of invitations) {
    if (inv.storeId && isStoreScopeInvitation(inv.scope) && getInvitationStatusMeta(inv.status, isAr).isPending) {
      pendingByStore.set(inv.storeId, (pendingByStore.get(inv.storeId) ?? 0) + 1);
    }
  }

  const openDialog = (store: CompanyOverviewStoreDto) => {
    setTarget(store);
    setMemberId('');
    setReason('');
    setDialogError(null);
  };

  const handleSubmit = async (e: FormEvent) => {
    e.preventDefault();
    if (!target) return;
    if (!memberId) {
      setDialogError(isAr ? 'اختر عضواً من فريق الشركة.' : 'Select a company member.');
      return;
    }

    setSaving(true);
    setDialogError(null);
    try {
      const result = await companyApi.appointOrReplaceStoreManager(merchantAccountId, target.id, {
        targetMerchantAccountMembershipId: memberId,
        expectedPreviousStoreMembershipId: target.activeManager?.storeMembershipId ?? null,
        reason: reason.trim() || undefined,
      });
      setSuccess(
        result.replacedStoreMembershipId
          ? isAr
            ? `تم استبدال مدير متجر "${target.name}".`
            : `StoreManager for "${target.name}" replaced.`
          : isAr
            ? `تم تعيين مدير لمتجر "${target.name}".`
            : `StoreManager appointed for "${target.name}".`
      );
      setTarget(null);
      onAppointed(result);
    } catch (err) {
      setDialogError(err as ApiError);
    } finally {
      setSaving(false);
    }
  };

  return (
    <ConsolePanel
      title={isAr ? 'تغطية مدراء المتاجر' : 'StoreManager Coverage'}
      description={
        isAr
          ? 'مدير واحد نشط لكل متجر. يتم الاستبدال بشكل ذري دون فترة بلا مدير.'
          : 'Exactly one active StoreManager per store. Replacement is atomic with no gap.'
      }
      flush={stores.length > 0}
    >
      {success ? (
        <div className="border-b border-border p-4">
          <Alert className="border-emerald-500/30 bg-emerald-500/10 text-emerald-700 dark:text-emerald-300">
            <CheckCircle2 className="size-4" aria-hidden="true" />
            <AlertDescription>{success}</AlertDescription>
          </Alert>
        </div>
      ) : null}

      {stores.length === 0 ? (
        <EmptyState
          headingLevel="h3"
          icon={UserCog}
          title={isAr ? 'لا توجد متاجر بعد' : 'No stores yet'}
          description={
            isAr
              ? 'أنشئ متجراً أولاً ثم عيّن له مديراً.'
              : 'Create a store first, then appoint its manager.'
          }
        />
      ) : (
        <Table>
          <TableHeader>
            <TableRow>
              <TableHead>{isAr ? 'المتجر' : 'Store'}</TableHead>
              <TableHead>{isAr ? 'المدير الحالي' : 'Current manager'}</TableHead>
              <TableHead className="text-end">{isAr ? 'إجراء' : 'Action'}</TableHead>
            </TableRow>
          </TableHeader>
          <TableBody>
            {stores.map((s) => {
              const statusMeta = getCompanyStoreStatusMeta(s.status, isAr);
              const pending = pendingByStore.get(s.id) ?? 0;
              return (
                <TableRow key={s.id}>
                  <TableCell>
                    <div className="min-w-0 space-y-1">
                      <p className="font-semibold text-foreground">{s.name}</p>
                      <ConsoleStatusBadge tone={statusMeta.tone} label={statusMeta.label} />
                    </div>
                  </TableCell>
                  <TableCell>
                    {s.activeManager ? (
                      <div className="min-w-0">
                        <p className="text-xs font-medium">
                          {s.activeManager.displayName || s.activeManager.email}
                        </p>
                        <p className="text-[11px] text-muted-foreground">
                          <bdi dir="ltr">{s.activeManager.email}</bdi>
                        </p>
                      </div>
                    ) : (
                      <div className="flex flex-wrap items-center gap-1.5">
                        <ConsoleStatusBadge tone="warning" label={isAr ? 'غير معيّن' : 'Unassigned'} />
                        {pending > 0 ? (
                          <ConsoleStatusBadge
                            tone="info"
                            label={isAr ? `${pending} دعوة معلّقة` : `${pending} pending invite(s)`}
                          />
                        ) : null}
                      </div>
                    )}
                  </TableCell>
                  <TableCell className="text-end">
                    <Button
                      type="button"
                      size="sm"
                      variant={s.activeManager ? 'outline' : 'default'}
                      onClick={() => openDialog(s)}
                      aria-label={
                        s.activeManager
                          ? isAr ? `استبدال مدير ${s.name}` : `Replace manager of ${s.name}`
                          : isAr ? `تعيين مدير ${s.name}` : `Appoint manager for ${s.name}`
                      }
                    >
                      {s.activeManager ? (
                        <UserCog className="size-3.5" aria-hidden="true" />
                      ) : (
                        <UserPlus className="size-3.5" aria-hidden="true" />
                      )}
                      {s.activeManager ? (isAr ? 'استبدال' : 'Replace') : isAr ? 'تعيين' : 'Appoint'}
                    </Button>
                  </TableCell>
                </TableRow>
              );
            })}
          </TableBody>
        </Table>
      )}

      <Dialog open={target !== null} onOpenChange={(open) => (!open ? setTarget(null) : undefined)}>
        <DialogContent className="sm:max-w-md" closeLabel={isAr ? 'إغلاق' : 'Close'}>
          <DialogHeader>
            <DialogTitle>
              {target?.activeManager
                ? isAr ? 'استبدال مدير المتجر' : 'Replace StoreManager'
                : isAr ? 'تعيين مدير المتجر' : 'Appoint StoreManager'}
            </DialogTitle>
            <DialogDescription>
              {target?.activeManager
                ? isAr
                  ? `المدير الحالي لـ "${target.name}" هو ${target.activeManager.displayName || target.activeManager.email}. سيُستبدل فوراً بالعضو المختار.`
                  : `"${target.name}" is managed by ${target.activeManager.displayName || target.activeManager.email}. The selected member replaces them immediately.`
                : isAr
                  ? `اختر عضواً من فريق الشركة ليصبح مدير "${target?.name ?? ''}".`
                  : `Choose a company member to manage "${target?.name ?? ''}".`}
            </DialogDescription>
          </DialogHeader>
          <form onSubmit={handleSubmit} className="space-y-4">
            {dialogError ? <ApiErrorBanner error={dialogError} /> : null}
            <div className="space-y-1.5">
              <Label htmlFor="company-mgr-target">{isAr ? 'المدير الجديد' : 'New manager'}</Label>
              <select
                id="company-mgr-target"
                value={memberId}
                onChange={(e) => setMemberId(e.target.value)}
                disabled={saving}
                required
                className="flex h-9 w-full rounded-[var(--radius-control)] border border-input bg-background px-3 py-1 text-sm shadow-xs focus-visible:outline-none focus-visible:ring-2 focus-visible:ring-ring"
              >
                <option value="">{isAr ? '— اختر عضواً —' : '— Select a member —'}</option>
                {activeMembers
                  .filter((m) => m.merchantAccountMembershipId !== target?.activeManager?.merchantAccountMembershipId)
                  .map((m) => (
                    <option key={m.merchantAccountMembershipId} value={m.merchantAccountMembershipId}>
                      {m.displayName || m.email} ({m.email})
                    </option>
                  ))}
              </select>
              {activeMembers.length === 0 ? (
                <p className="text-[11px] text-muted-foreground">
                  {isAr
                    ? 'لا يوجد أعضاء نشطون. استخدم دعوة مدير بالبريد بدلاً من ذلك.'
                    : 'No active members. Invite a manager by email instead.'}
                </p>
              ) : null}
            </div>
            <div className="space-y-1.5">
              <Label htmlFor="company-mgr-reason">{isAr ? 'السبب (اختياري)' : 'Reason (optional)'}</Label>
              <Input
                id="company-mgr-reason"
                value={reason}
                onChange={(e) => setReason(e.target.value)}
                placeholder={isAr ? 'مثال: افتتاح فرع جديد' : 'e.g. New branch opening'}
                disabled={saving}
                maxLength={200}
              />
            </div>
            <DialogFooter>
              <Button type="button" variant="outline" onClick={() => setTarget(null)} disabled={saving}>
                {isAr ? 'إلغاء' : 'Cancel'}
              </Button>
              <Button type="submit" disabled={saving}>
                {saving
                  ? isAr ? 'جارٍ الحفظ...' : 'Saving...'
                  : target?.activeManager
                    ? isAr ? 'استبدال المدير' : 'Replace manager'
                    : isAr ? 'تعيين المدير' : 'Appoint manager'}
              </Button>
            </DialogFooter>
          </form>
        </DialogContent>
      </Dialog>
    </ConsolePanel>
  );
}
