import { useState, type FormEvent } from 'react';
import { CheckCircle2, UserCog } from 'lucide-react';
import type { ApiError } from '@/api/client';
import { ApiErrorBanner } from '@/components/shared/ApiErrorBanner';
import { Alert, AlertDescription } from '@/components/ui/alert';
import { Button } from '@/components/ui/button';
import { Card, CardContent, CardDescription, CardHeader, CardTitle } from '@/components/ui/card';
import { Input } from '@/components/ui/input';
import { Label } from '@/components/ui/label';
import {
  companyApi,
  type CompanyOverviewMemberDto,
  type CompanyOverviewStoreDto,
  type CompanyStoreManagerDto,
} from '../api/company-api';

export interface CompanyStoreManagerCardProps {
  isAr: boolean;
  merchantAccountId: string;
  stores: CompanyOverviewStoreDto[];
  members?: CompanyOverviewMemberDto[];
  onAppointed: (manager: CompanyStoreManagerDto) => void;
}

export function CompanyStoreManagerCard({
  isAr,
  merchantAccountId,
  stores,
  members = [],
  onAppointed,
}: CompanyStoreManagerCardProps) {
  const [storeId, setStoreId] = useState(stores[0]?.id ?? '');
  const [targetMembershipId, setTargetMembershipId] = useState('');
  const [previousStoreMembershipId, setPreviousStoreMembershipId] = useState(
    stores[0]?.activeManager?.storeMembershipId ?? ''
  );
  const [reason, setReason] = useState('');
  const [saving, setSaving] = useState(false);
  const [error, setError] = useState<ApiError | string | null>(null);
  const [success, setSuccess] = useState<string | null>(null);

  const handleSubmit = async (e: FormEvent) => {
    e.preventDefault();
    setError(null);
    setSuccess(null);

    const resolvedStoreId = storeId.trim();
    const resolvedTarget = targetMembershipId.trim();
    if (!resolvedStoreId || !resolvedTarget) {
      setError(
        isAr
          ? 'معرّف المتجر ومعرّف عضوية المدير المطلوب حقلان إلزاميان.'
          : 'Store ID and target membership ID are required.'
      );
      return;
    }

    setSaving(true);
    try {
      const result = await companyApi.appointOrReplaceStoreManager(
        merchantAccountId,
        resolvedStoreId,
        {
          targetMerchantAccountMembershipId: resolvedTarget,
          expectedPreviousStoreMembershipId: previousStoreMembershipId.trim() || null,
          reason: reason.trim() || undefined,
        }
      );
      onAppointed(result);
      setSuccess(
        isAr
          ? result.replacedStoreMembershipId
            ? 'تم استبدال مدير المتجر ذرياً بنجاح.'
            : 'تم تعيين مدير المتجر بنجاح.'
          : result.replacedStoreMembershipId
            ? 'StoreManager replaced atomically.'
            : 'StoreManager appointed successfully.'
      );
      setReason('');
    } catch (err) {
      setError(err as ApiError);
    } finally {
      setSaving(false);
    }
  };

  return (
    <Card className="border-border/70 shadow-[var(--shadow-card)]">
      <CardHeader>
        <div className="flex items-center gap-2.5">
          <span className="flex size-9 items-center justify-center rounded-[var(--radius-control)] bg-primary/10 text-primary">
            <UserCog className="size-4.5" aria-hidden="true" />
          </span>
          <div>
            <CardTitle className="text-base">
              {isAr ? 'تعيين أو استبدال مدير المتجر' : 'Appoint or Replace StoreManager'}
            </CardTitle>
            <CardDescription className="text-xs">
              {isAr
                ? 'مدير واحد نشط فقط لكل متجر؛ عند الاستبدال أدخل معرّف عضوية المدير الحالي.'
                : 'Strictly one active StoreManager per store; provide the previous StoreMembership ID to replace atomically.'}
            </CardDescription>
          </div>
        </div>
      </CardHeader>
      <CardContent>
        <form onSubmit={handleSubmit} className="space-y-4">
          {error ? <ApiErrorBanner error={error} /> : null}
          {success ? (
            <Alert className="border-emerald-500/30 bg-emerald-500/10 text-emerald-700 dark:text-emerald-300">
              <CheckCircle2 className="size-4" aria-hidden="true" />
              <AlertDescription>{success}</AlertDescription>
            </Alert>
          ) : null}

          <div className="grid gap-4 sm:grid-cols-2">
            <div className="space-y-1.5">
              <Label htmlFor="company-mgr-store">{isAr ? 'معرّف المتجر (Store ID)' : 'Store ID'}</Label>
              {stores.length > 0 ? (
                <select
                  id="company-mgr-store"
                  value={storeId}
                  onChange={(e) => {
                    const nextId = e.target.value;
                    setStoreId(nextId);
                    const selected = stores.find((s) => s.id === nextId);
                    setPreviousStoreMembershipId(selected?.activeManager?.storeMembershipId ?? '');
                  }}
                  disabled={saving}
                  className="flex h-9 w-full rounded-[var(--radius-control)] border border-input bg-background px-3 py-1 text-sm shadow-xs focus-visible:outline-none focus-visible:ring-2 focus-visible:ring-ring"
                >
                  {stores.map((s) => (
                    <option key={s.id} value={s.id}>
                      {s.name} ({s.slug})
                    </option>
                  ))}
                </select>
              ) : (
                <Input
                  id="company-mgr-store"
                  dir="ltr"
                  value={storeId}
                  onChange={(e) => {
                    const nextId = e.target.value;
                    setStoreId(nextId);
                    const selected = stores.find((s) => s.id === nextId);
                    setPreviousStoreMembershipId(selected?.activeManager?.storeMembershipId ?? '');
                  }}
                  placeholder="00000000-0000-0000-0000-000000000000"
                  disabled={saving}
                  required
                />
              )}
            </div>

            <div className="space-y-1.5">
              <Label htmlFor="company-mgr-target">
                {members.length > 0
                  ? isAr ? 'عضو الشركة (المدير الجديد)' : 'Company Member (New Manager)'
                  : isAr ? 'معرّف عضوية الحساب (Membership ID)' : 'Target Membership ID'}
              </Label>
              {members.length > 0 ? (
                <select
                  id="company-mgr-target"
                  value={targetMembershipId}
                  onChange={(e) => setTargetMembershipId(e.target.value)}
                  disabled={saving}
                  required
                  className="flex h-9 w-full rounded-[var(--radius-control)] border border-input bg-background px-3 py-1 text-sm shadow-xs focus-visible:outline-none focus-visible:ring-2 focus-visible:ring-ring"
                >
                  <option value="">
                    {isAr ? '— اختر عضواً من الشركة —' : '— Select a company member —'}
                  </option>
                  {members.map((m) => (
                    <option key={m.merchantAccountMembershipId} value={m.merchantAccountMembershipId}>
                      {m.displayName || m.email} ({m.email})
                    </option>
                  ))}
                </select>
              ) : (
                <Input
                  id="company-mgr-target"
                  dir="ltr"
                  value={targetMembershipId}
                  onChange={(e) => setTargetMembershipId(e.target.value)}
                  placeholder="00000000-0000-0000-0000-000000000000"
                  disabled={saving}
                  required
                />
              )}
            </div>
          </div>

          <div className="grid gap-4 sm:grid-cols-2">
            <div className="space-y-1.5">
              <Label htmlFor="company-mgr-prev">
                {isAr ? 'معرّف مدير المتجر السابق (للاستبدال فقط)' : 'Previous StoreMembership ID (replace only)'}
              </Label>
              <Input
                id="company-mgr-prev"
                dir="ltr"
                value={previousStoreMembershipId}
                onChange={(e) => setPreviousStoreMembershipId(e.target.value)}
                placeholder={isAr ? 'اختياري' : 'Optional'}
                disabled={saving}
              />
            </div>

            <div className="space-y-1.5">
              <Label htmlFor="company-mgr-reason">{isAr ? 'السبب' : 'Reason'}</Label>
              <Input
                id="company-mgr-reason"
                value={reason}
                onChange={(e) => setReason(e.target.value)}
                placeholder={isAr ? 'مثال: تعيين مدير فرع الإلكترونيات' : 'e.g. Appoint Electronics manager'}
                disabled={saving}
              />
            </div>
          </div>

          <Button type="submit" disabled={saving} className="gap-2">
            <UserCog className="size-4" aria-hidden="true" />
            {saving
              ? isAr ? 'جارٍ التعيين...' : 'Submitting...'
              : isAr ? 'تعيين / استبدال مدير المتجر' : 'Appoint / Replace StoreManager'}
          </Button>
        </form>
      </CardContent>
    </Card>
  );
}
