import { useState, type FormEvent } from 'react';
import { CheckCircle2, PlusCircle, Store } from 'lucide-react';
import type { ApiError } from '@/api/client';
import { StoreType } from '@/api/contracts';
import { ApiErrorBanner } from '@/components/shared/ApiErrorBanner';
import { Alert, AlertDescription } from '@/components/ui/alert';
import { Button } from '@/components/ui/button';
import { Card, CardContent, CardDescription, CardHeader, CardTitle } from '@/components/ui/card';
import { Input } from '@/components/ui/input';
import { Label } from '@/components/ui/label';
import { companyApi, type CompanyStoreDto } from '../api/company-api';

export interface CompanyCreateStoreCardProps {
  isAr: boolean;
  merchantAccountId: string;
  onCreated: (store: CompanyStoreDto) => void;
}

export function CompanyCreateStoreCard({
  isAr,
  merchantAccountId,
  onCreated,
}: CompanyCreateStoreCardProps) {
  const [name, setName] = useState('');
  const [slug, setSlug] = useState('');
  const [storeType, setStoreType] = useState<StoreType>(StoreType.OnlineOnly);
  const [currencyCode, setCurrencyCode] = useState('JOD');
  const [timeZoneId, setTimeZoneId] = useState('Asia/Amman');
  const [saving, setSaving] = useState(false);
  const [error, setError] = useState<ApiError | string | null>(null);
  const [success, setSuccess] = useState<string | null>(null);

  const handleSubmit = async (e: FormEvent) => {
    e.preventDefault();
    setError(null);
    setSuccess(null);

    if (!name.trim() || !slug.trim()) {
      setError(isAr ? 'اسم المتجر والرابط المختصر مطلوبان.' : 'Store name and slug are required.');
      return;
    }

    setSaving(true);
    try {
      const created = await companyApi.createPendingStore(merchantAccountId, {
        name: name.trim(),
        slug: slug.trim().toLowerCase(),
        storeType,
        currencyCode: currencyCode.trim().toUpperCase() || 'JOD',
        timeZoneId: timeZoneId.trim() || 'Asia/Amman',
        deliveryEnabled: true,
        pickupEnabled: storeType !== StoreType.OnlineOnly,
      });
      onCreated(created);
      setName('');
      setSlug('');
      setSuccess(
        isAr
          ? `تم إنشاء المتجر "${created.name}" وهو الآن بانتظار موافقة مسؤول المنصة.`
          : `Store "${created.name}" created and is pending Platform Admin approval.`
      );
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
            <Store className="size-4.5" aria-hidden="true" />
          </span>
          <div>
            <CardTitle className="text-base">
              {isAr ? 'إنشاء متجر جديد' : 'Create New Store'}
            </CardTitle>
            <CardDescription className="text-xs">
              {isAr
                ? 'يبدأ المتجر بحالة بانتظار الموافقة حتى يفعّله مسؤول المنصة.'
                : 'New stores start in Pending Approval until activated by a Platform Admin.'}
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
              <Label htmlFor="company-store-name">{isAr ? 'اسم المتجر' : 'Store Name'}</Label>
              <Input
                id="company-store-name"
                value={name}
                onChange={(e) => setName(e.target.value)}
                placeholder={isAr ? 'مثال: إلكترونيات ABC' : 'e.g. ABC Electronics'}
                disabled={saving}
                required
              />
            </div>
            <div className="space-y-1.5">
              <Label htmlFor="company-store-slug">{isAr ? 'الرابط المختصر (Slug)' : 'Slug'}</Label>
              <Input
                id="company-store-slug"
                dir="ltr"
                value={slug}
                onChange={(e) => setSlug(e.target.value)}
                placeholder="abc-electronics"
                disabled={saving}
                required
              />
            </div>
          </div>

          <div className="grid gap-4 sm:grid-cols-3">
            <div className="space-y-1.5">
              <Label htmlFor="company-store-type">{isAr ? 'نوع المتجر' : 'Store Type'}</Label>
              <select
                id="company-store-type"
                value={storeType}
                onChange={(e) => setStoreType(Number(e.target.value) as StoreType)}
                disabled={saving}
                className="flex h-9 w-full rounded-[var(--radius-control)] border border-input bg-background px-3 py-1 text-sm shadow-xs focus-visible:outline-none focus-visible:ring-2 focus-visible:ring-ring"
              >
                <option value={StoreType.OnlineOnly}>{isAr ? 'أونلاين فقط' : 'Online Only'}</option>
                <option value={StoreType.Physical}>{isAr ? 'محل فعلي' : 'Physical Store'}</option>
              </select>
            </div>
            <div className="space-y-1.5">
              <Label htmlFor="company-store-currency">{isAr ? 'العملة' : 'Currency'}</Label>
              <Input
                id="company-store-currency"
                dir="ltr"
                value={currencyCode}
                onChange={(e) => setCurrencyCode(e.target.value)}
                maxLength={3}
                disabled={saving}
              />
            </div>
            <div className="space-y-1.5">
              <Label htmlFor="company-store-tz">{isAr ? 'المنطقة الزمنية' : 'Time Zone'}</Label>
              <Input
                id="company-store-tz"
                dir="ltr"
                value={timeZoneId}
                onChange={(e) => setTimeZoneId(e.target.value)}
                disabled={saving}
              />
            </div>
          </div>

          <Button type="submit" disabled={saving} className="gap-2">
            <PlusCircle className="size-4" aria-hidden="true" />
            {saving
              ? isAr ? 'جارٍ الإنشاء...' : 'Creating...'
              : isAr ? 'إنشاء المتجر (بانتظار الموافقة)' : 'Create Store (Pending Approval)'}
          </Button>
        </form>
      </CardContent>
    </Card>
  );
}
