import { useCallback, useEffect, useState, type FormEvent } from 'react';
import {
  Ban,
  Building2,
  CheckCircle2,
  ExternalLink,
  Mail,
  PlusCircle,
  RefreshCw,
  RotateCcw,
  Store as StoreIcon,
} from 'lucide-react';
import type { ApiError } from '@/api/client';
import { platformApi } from '@/api/endpoints';
import { ApiErrorBanner } from '@/components/shared/ApiErrorBanner';
import { Alert, AlertDescription } from '@/components/ui/alert';
import { Badge } from '@/components/ui/badge';
import { Button } from '@/components/ui/button';
import { Card, CardContent, CardDescription, CardHeader, CardTitle } from '@/components/ui/card';
import { Input } from '@/components/ui/input';
import { Label } from '@/components/ui/label';
import {
  platformCompaniesApi,
  type PlatformMerchantAccountDetailDto,
  type PlatformMerchantAccountSummaryDto,
} from '../api/platform-companies.api';

function isStatusActive(status: number | string): boolean {
  return status === 1 || status === 'Active';
}

function isStatusSuspended(status: number | string): boolean {
  return status === 2 || status === 3 || status === 'Suspended';
}

function isStorePending(status: number | string): boolean {
  return status === 0 || status === 1 || status === 'PendingApproval';
}

function isStoreActive(status: number | string): boolean {
  return status === 2 || status === 'Active';
}

export interface PlatformAdminCompaniesCardProps {
  isAr: boolean;
}

export function PlatformAdminCompaniesCard({ isAr }: PlatformAdminCompaniesCardProps) {
  const [companies, setCompanies] = useState<PlatformMerchantAccountSummaryDto[]>([]);
  const [loading, setLoading] = useState(true);
  const [selectedId, setSelectedId] = useState<string | null>(null);
  const [detail, setDetail] = useState<PlatformMerchantAccountDetailDto | null>(null);
  const [detailLoading, setDetailLoading] = useState(false);

  const [newName, setNewName] = useState('');
  const [newSlug, setNewSlug] = useState('');
  const [newLogoUrl, setNewLogoUrl] = useState('');
  const [newOwnerEmail, setNewOwnerEmail] = useState('');
  const [creating, setCreating] = useState(false);

  const [lifecycleReason, setLifecycleReason] = useState('');
  const [acting, setActing] = useState(false);
  const [error, setError] = useState<ApiError | string | null>(null);
  const [success, setSuccess] = useState<string | null>(null);

  const loadCompanies = useCallback(async () => {
    setLoading(true);
    try {
      const items = await platformCompaniesApi.list();
      setCompanies(Array.isArray(items) ? items : []);
    } catch (err) {
      setError(err as ApiError);
    } finally {
      setLoading(false);
    }
  }, []);

  const loadDetail = useCallback(async (id: string) => {
    setDetailLoading(true);
    try {
      const data = await platformCompaniesApi.getById(id);
      setDetail(data);
    } catch (err) {
      setError(err as ApiError);
    } finally {
      setDetailLoading(false);
    }
  }, []);

  useEffect(() => {
    let active = true;
    platformCompaniesApi
      .list()
      .then(items => {
        if (!active) return;
        setCompanies(Array.isArray(items) ? items : []);
      })
      .catch(err => {
        if (!active) return;
        setError(err as ApiError);
      })
      .finally(() => {
        if (active) setLoading(false);
      });
    return () => {
      active = false;
    };
  }, []);

  const handleSelect = (id: string) => {
    setSelectedId(id);
    setError(null);
    setSuccess(null);
    void loadDetail(id);
  };

  const handleCreate = async (e: FormEvent) => {
    e.preventDefault();
    setError(null);
    setSuccess(null);

    const email = newOwnerEmail.trim();
    if (!email) {
      setError(isAr ? 'البريد الإلكتروني للمالك الرئيسي مطلوب.' : 'Founding Owner email is required.');
      return;
    }

    setCreating(true);
    try {
      const created = await platformCompaniesApi.create({
        name: newName.trim() || null,
        slug: newSlug.trim() || null,
        logoUrl: newLogoUrl.trim() || null,
        foundingOwnerEmail: email,
        reason: 'Created via Platform Admin Console',
      });
      setNewName('');
      setNewSlug('');
      setNewLogoUrl('');
      setNewOwnerEmail('');
      setSelectedId(created.id);
      setDetail(created);
      setSuccess(
        created.foundingOwnerMembershipId
          ? isAr
            ? `تم إنشاء الشركة "${created.name}" وتعيين المالك الرئيسي مباشرة.`
            : `Company "${created.name}" created with Founding Owner assigned.`
          : isAr
            ? `تم إنشاء الشركة "${created.name}" وإرسال دعوة للمالك الرئيسي عبر البريد.`
            : `Company "${created.name}" created and Founding Owner invitation queued.`
      );
      await loadCompanies();
    } catch (err) {
      setError(err as ApiError);
    } finally {
      setCreating(false);
    }
  };

  const requireReason = (): string | null => {
    const trimmed = lifecycleReason.trim();
    if (trimmed.length < 5) {
      setError(isAr ? 'يرجى إدخال سبب (5 أحرف على الأقل).' : 'Please provide a reason (at least 5 characters).');
      return null;
    }
    return trimmed;
  };

  const handleCompanyLifecycle = async (action: 'suspend' | 'reactivate') => {
    if (!detail) return;
    setError(null);
    setSuccess(null);
    const reason = requireReason();
    if (!reason) return;

    setActing(true);
    try {
      const updated = action === 'suspend'
        ? await platformCompaniesApi.suspend(detail.id, reason)
        : await platformCompaniesApi.reactivate(detail.id, reason);
      setDetail(updated);
      setLifecycleReason('');
      setSuccess(
        action === 'suspend'
          ? isAr ? `تم تعليق الشركة "${updated.name}" بالكامل.` : `Company "${updated.name}" suspended.`
          : isAr ? `تم إعادة تفعيل الشركة "${updated.name}".` : `Company "${updated.name}" reactivated.`
      );
      await loadCompanies();
    } catch (err) {
      setError(err as ApiError);
    } finally {
      setActing(false);
    }
  };

  const handleStoreAction = async (storeId: string, action: 'approve' | 'suspend' | 'reactivate') => {
    if (!detail) return;
    setError(null);
    setSuccess(null);

    let reason = '';
    if (action !== 'approve') {
      const valid = requireReason();
      if (!valid) return;
      reason = valid;
    }

    setActing(true);
    try {
      if (action === 'approve') {
        await platformApi.approveStore(storeId);
      } else if (action === 'suspend') {
        await platformApi.suspendStore(storeId, reason, 1);
      } else {
        await platformApi.reactivateStore(storeId, reason);
      }
      setLifecycleReason('');
      setSuccess(
        action === 'approve'
          ? isAr ? 'تمت الموافقة على المتجر وتفعيله.' : 'Store approved and activated.'
          : action === 'suspend'
            ? isAr ? 'تم تعليق المتجر بنجاح.' : 'Store suspended.'
            : isAr ? 'تم إعادة تفعيل المتجر.' : 'Store reactivated.'
      );
      await Promise.all([loadDetail(detail.id), loadCompanies()]);
    } catch (err) {
      setError(err as ApiError);
    } finally {
      setActing(false);
    }
  };

  return (
    <div className="space-y-6">
      {/* Create Company Card */}
      <Card className="border-border/70 shadow-[var(--shadow-card)]">
        <CardHeader>
          <div className="flex items-center justify-between gap-2">
            <div className="flex items-center gap-2.5">
              <span className="flex size-9 items-center justify-center rounded-[var(--radius-control)] bg-primary/10 text-primary">
                <Building2 className="size-4.5" aria-hidden="true" />
              </span>
              <div>
                <CardTitle className="text-base">
                  {isAr ? 'إنشاء شركة جديدة (حساب أب)' : 'Create Company (MerchantAccount)'}
                </CardTitle>
                <CardDescription className="text-xs">
                  {isAr
                    ? 'يُولّد اسم افتراضي تلقائياً إذا تُرك فارغاً، ويُعيّن المالك الرئيسي مباشرة أو تُرسل له دعوة عبر البريد.'
                    : 'Generates a default name if omitted; assigns an existing user immediately or queues an email invitation.'}
                </CardDescription>
              </div>
            </div>
            <Button type="button" variant="outline" size="sm" onClick={() => void loadCompanies()} disabled={loading}>
              <RefreshCw className={`size-3.5 ${loading ? 'animate-spin' : ''}`} aria-hidden="true" />
              <span className="ms-1.5">{isAr ? 'تحديث' : 'Refresh'}</span>
            </Button>
          </div>
        </CardHeader>
        <CardContent>
          <form onSubmit={handleCreate} className="space-y-4">
            {error ? <ApiErrorBanner error={error} /> : null}
            {success ? (
              <Alert className="border-emerald-500/30 bg-emerald-500/10 text-emerald-700 dark:text-emerald-300">
                <CheckCircle2 className="size-4" aria-hidden="true" />
                <AlertDescription>{success}</AlertDescription>
              </Alert>
            ) : null}

            <div className="grid gap-4 sm:grid-cols-2">
              <div className="space-y-1.5">
                <Label htmlFor="pa-company-name">
                  {isAr ? 'اسم الشركة (اختياري)' : 'Company Name (optional)'}
                </Label>
                <Input
                  id="pa-company-name"
                  value={newName}
                  onChange={(e) => setNewName(e.target.value)}
                  placeholder={isAr ? 'يُولّد تلقائياً: Company-XXXXXX' : 'Auto: Company-XXXXXX'}
                  disabled={creating}
                />
              </div>
              <div className="space-y-1.5">
                <Label htmlFor="pa-company-owner-email">
                  {isAr ? 'بريد المالك الرئيسي (Prime Owner Email)' : 'Founding Owner Email'}
                </Label>
                <Input
                  id="pa-company-owner-email"
                  type="email"
                  dir="ltr"
                  value={newOwnerEmail}
                  onChange={(e) => setNewOwnerEmail(e.target.value)}
                  placeholder="owner@company.com"
                  disabled={creating}
                  required
                />
              </div>
              <div className="space-y-1.5">
                <Label htmlFor="pa-company-slug">
                  {isAr ? 'معرّف الشركة (Slug — اختياري)' : 'Company Slug (optional)'}
                </Label>
                <Input
                  id="pa-company-slug"
                  dir="ltr"
                  value={newSlug}
                  onChange={(e) => setNewSlug(e.target.value)}
                  placeholder="abc-company"
                  disabled={creating}
                />
              </div>
              <div className="space-y-1.5">
                <Label htmlFor="pa-company-logo">
                  {isAr ? 'رابط الشعار (Logo URL — اختياري)' : 'Logo URL (optional)'}
                </Label>
                <Input
                  id="pa-company-logo"
                  type="url"
                  dir="ltr"
                  value={newLogoUrl}
                  onChange={(e) => setNewLogoUrl(e.target.value)}
                  placeholder="https://example.com/logo.png"
                  disabled={creating}
                />
              </div>
            </div>

            <Button type="submit" disabled={creating} className="gap-2">
              <PlusCircle className="size-4" aria-hidden="true" />
              {creating
                ? isAr ? 'جارٍ الإنشاء...' : 'Creating...'
                : isAr ? 'إنشاء الشركة وإرسال الدعوة' : 'Create Company & Assign / Invite Owner'}
            </Button>
          </form>
        </CardContent>
      </Card>

      {/* Companies Directory + Selected Company Detail */}
      <div className="grid gap-6 lg:grid-cols-5">
        <Card className="border-border/70 shadow-[var(--shadow-card)] lg:col-span-2">
          <CardHeader>
            <CardTitle className="text-base">
              {isAr ? 'دليل الشركات' : 'Companies Directory'} ({companies.length})
            </CardTitle>
          </CardHeader>
          <CardContent className="space-y-2">
            {loading ? (
              <p className="text-sm text-muted-foreground">{isAr ? 'جارٍ التحميل...' : 'Loading...'}</p>
            ) : companies.length === 0 ? (
              <p className="text-sm text-muted-foreground">{isAr ? 'لا توجد شركات مسجّلة بعد.' : 'No companies yet.'}</p>
            ) : (
              companies.map((c) => {
                const active = isStatusActive(c.status);
                const selected = c.id === selectedId;
                return (
                  <button
                    key={c.id}
                    type="button"
                    onClick={() => handleSelect(c.id)}
                    className={`w-full rounded-[var(--radius-control)] border p-3 text-start transition-colors ${
                      selected
                        ? 'border-primary bg-primary/5'
                        : 'border-border hover:bg-muted/50'
                    }`}
                  >
                    <div className="flex items-center justify-between gap-2">
                      <span className="truncate text-sm font-semibold">{c.name}</span>
                      <Badge variant={active ? 'default' : 'destructive'} className="shrink-0 text-[10px]">
                        {active ? (isAr ? 'نشطة' : 'Active') : (isAr ? 'معلّقة' : 'Suspended')}
                      </Badge>
                    </div>
                    <div className="mt-1.5 flex flex-wrap items-center gap-x-3 gap-y-1 text-xs text-muted-foreground">
                      <span>{isAr ? `المتاجر: ${c.storeCount}` : `Stores: ${c.storeCount}`}</span>
                      {c.pendingStoreCount > 0 ? (
                        <span className="text-amber-600 dark:text-amber-400">
                          {isAr ? `بانتظار الموافقة: ${c.pendingStoreCount}` : `Pending: ${c.pendingStoreCount}`}
                        </span>
                      ) : null}
                      {c.foundingOwner?.email ? (
                        <span className="inline-flex items-center gap-1">
                          <Mail className="size-3" aria-hidden="true" />
                          <bdi dir="ltr">{c.foundingOwner.email}</bdi>
                        </span>
                      ) : null}
                    </div>
                  </button>
                );
              })
            )}
          </CardContent>
        </Card>

        <Card className="border-border/70 shadow-[var(--shadow-card)] lg:col-span-3">
          <CardHeader>
            <CardTitle className="text-base">
              {detail
                ? detail.name
                : isAr ? 'تفاصيل الشركة والمتاجر' : 'Company & Stores Details'}
            </CardTitle>
            <CardDescription className="text-xs">
              {isAr
                ? 'يمكنك تعليق/إعادة تفعيل الشركة بالكامل أو الموافقة/تعليق/إعادة تفعيل متجر واحد.'
                : 'Suspend or reactivate the entire company, or approve/suspend/reactivate any individual store.'}
            </CardDescription>
          </CardHeader>
          <CardContent className="space-y-4">
            {!selectedId ? (
              <p className="text-sm text-muted-foreground">
                {isAr ? 'اختر شركة من القائمة لعرض متاجرها وإدارتها.' : 'Select a company from the directory to manage its stores.'}
              </p>
            ) : detailLoading || !detail ? (
              <p className="text-sm text-muted-foreground">{isAr ? 'جارٍ تحميل التفاصيل...' : 'Loading details...'}</p>
            ) : (
              <>
                {/* Company lifecycle controls */}
                <div className="space-y-3 rounded-[var(--radius-control)] border border-border bg-muted/20 p-3">
                  <div className="flex flex-wrap items-center justify-between gap-2">
                    <div className="text-xs text-muted-foreground">
                      <span className="font-semibold text-foreground">{isAr ? 'المالك الرئيسي: ' : 'Founding Owner: '}</span>
                      {detail.foundingOwner?.email ? (
                        <bdi dir="ltr">{detail.foundingOwner.email}</bdi>
                      ) : detail.pendingFoundingOwnerInvitationId ? (
                        <span className="text-amber-600 dark:text-amber-400">
                          {isAr ? 'دعوة معلّقة بانتظار القبول' : 'Pending invitation'}
                        </span>
                      ) : (
                        <span>{isAr ? 'غير معيّن' : 'Not designated'}</span>
                      )}
                    </div>
                    <a
                      href={`/company/${encodeURIComponent(detail.id)}`}
                      className="inline-flex items-center gap-1 text-xs font-medium text-primary hover:underline"
                    >
                      <ExternalLink className="size-3" aria-hidden="true" />
                      {isAr ? 'رابط لوحة الشركة' : 'Company Console'}
                    </a>
                  </div>

                  <div className="flex flex-col gap-2 sm:flex-row sm:items-end">
                    <div className="flex-1 space-y-1">
                      <Label htmlFor="pa-lifecycle-reason" className="text-xs">
                        {isAr ? 'سبب التعليق / إعادة التفعيل (5 أحرف على الأقل)' : 'Reason (min 5 chars for suspend/reactivate)'}
                      </Label>
                      <Input
                        id="pa-lifecycle-reason"
                        value={lifecycleReason}
                        onChange={(e) => setLifecycleReason(e.target.value)}
                        placeholder={isAr ? 'مثال: مراجعة امتثال' : 'e.g. Compliance review'}
                        disabled={acting}
                      />
                    </div>
                    {isStatusActive(detail.status) ? (
                      <Button
                        type="button"
                        variant="destructive"
                        size="sm"
                        disabled={acting}
                        onClick={() => void handleCompanyLifecycle('suspend')}
                        className="gap-1.5"
                      >
                        <Ban className="size-3.5" aria-hidden="true" />
                        {isAr ? 'تعليق الشركة كاملة' : 'Suspend Company'}
                      </Button>
                    ) : (
                      <Button
                        type="button"
                        variant="default"
                        size="sm"
                        disabled={acting}
                        onClick={() => void handleCompanyLifecycle('reactivate')}
                        className="gap-1.5"
                      >
                        <RotateCcw className="size-3.5" aria-hidden="true" />
                        {isAr ? 'إعادة تفعيل الشركة' : 'Reactivate Company'}
                      </Button>
                    )}
                  </div>
                </div>

                {/* Stores inside the company */}
                <div className="space-y-2">
                  <h3 className="flex items-center gap-1.5 text-sm font-semibold">
                    <StoreIcon className="size-4 text-primary" aria-hidden="true" />
                    {isAr ? `متاجر الشركة (${detail.stores.length})` : `Company Stores (${detail.stores.length})`}
                  </h3>
                  {detail.stores.length === 0 ? (
                    <p className="text-sm text-muted-foreground">
                      {isAr ? 'لا توجد متاجر داخل هذه الشركة بعد.' : 'No stores in this company yet.'}
                    </p>
                  ) : (
                    <ul className="divide-y divide-border rounded-[var(--radius-control)] border border-border">
                      {detail.stores.map((s) => (
                        <li key={s.id} className="flex flex-wrap items-center justify-between gap-2 p-3">
                          <div>
                            <p className="text-sm font-medium">{s.name}</p>
                            <p className="font-mono text-xs text-muted-foreground">
                              <bdi dir="ltr">{s.slug}</bdi>
                            </p>
                          </div>
                          <div className="flex flex-wrap items-center gap-2">
                            <Badge variant={isStoreActive(s.status) ? 'default' : 'outline'} className="text-[10px]">
                              {isStoreActive(s.status)
                                ? isAr ? 'نشط' : 'Active'
                                : isStorePending(s.status)
                                  ? isAr ? 'بانتظار الموافقة' : 'Pending'
                                  : isAr ? 'معلّق' : 'Suspended'}
                            </Badge>
                            {isStorePending(s.status) ? (
                              <Button
                                type="button"
                                size="sm"
                                disabled={acting}
                                onClick={() => void handleStoreAction(s.id, 'approve')}
                              >
                                {isAr ? 'موافقة وتفعيل' : 'Approve'}
                              </Button>
                            ) : null}
                            {isStoreActive(s.status) ? (
                              <Button
                                type="button"
                                variant="destructive"
                                size="sm"
                                disabled={acting}
                                onClick={() => void handleStoreAction(s.id, 'suspend')}
                              >
                                {isAr ? 'تعليق المتجر' : 'Suspend'}
                              </Button>
                            ) : null}
                            {isStatusSuspended(s.status) && !isStorePending(s.status) ? (
                              <Button
                                type="button"
                                variant="outline"
                                size="sm"
                                disabled={acting}
                                onClick={() => void handleStoreAction(s.id, 'reactivate')}
                              >
                                {isAr ? 'إعادة تفعيل' : 'Reactivate'}
                              </Button>
                            ) : null}
                          </div>
                        </li>
                      ))}
                    </ul>
                  )}
                </div>
              </>
            )}
          </CardContent>
        </Card>
      </div>
    </div>
  );
}
