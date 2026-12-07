import { useEffect, useState, type FormEvent } from 'react';
import { AlertTriangle, CheckCircle2, ExternalLink, Info, ShieldCheck, UserPlus } from 'lucide-react';
import type { ApiError } from '@/api/client';
import {
  AppRole,
  StoreType,
  type AuthenticatedUserDto,
  type PlatformStoreDto,
} from '@/api/contracts';
import { platformApi } from '@/api/endpoints';
import { ApiErrorBanner } from '@/components/shared/ApiErrorBanner';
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
import { Input } from '@/components/ui/input';
import { Label } from '@/components/ui/label';
import {
  Select,
  SelectContent,
  SelectItem,
  SelectTrigger,
  SelectValue,
} from '@/components/ui/select';
import { useAppPreferences } from '@/lib/app-preferences';

export function PlatformAdminPage() {
  const { isAr } = useAppPreferences();
  const [admin, setAdmin] = useState<AuthenticatedUserDto | null>(null);
  const [email, setEmail] = useState('');
  const [password, setPassword] = useState('');
  const [twoFactorCode, setTwoFactorCode] = useState('');
  const [authMode, setAuthMode] = useState<'login' | 'forgot'>('login');
  const [forgotEmail, setForgotEmail] = useState('');
  const [forgotLoading, setForgotLoading] = useState(false);
  const [forgotSubmitted, setForgotSubmitted] = useState(false);
  const [forgotMessage, setForgotMessage] = useState<string | null>(null);
  const [forgotError, setForgotError] = useState<ApiError | string | null>(null);
  const [storeName, setStoreName] = useState('');
  const [storeSlug, setStoreSlug] = useState('');
  const [currencyCode, setCurrencyCode] = useState('');
  const [timeZoneId, setTimeZoneId] = useState('');
  const [storeType, setStoreType] = useState<StoreType>(StoreType.Physical);
  const [deliveryEnabled, setDeliveryEnabled] = useState(true);
  const [pickupEnabled, setPickupEnabled] = useState(false);
  const [targetStoreId, setTargetStoreId] = useState('');
  const [creatingStore, setCreatingStore] = useState(false);
  const [provisionedStore, setProvisionedStore] = useState<PlatformStoreDto | null>(null);
  const [assignedOwner, setAssignedOwner] = useState<AuthenticatedUserDto | null>(null);
  const [ownerEmail, setOwnerEmail] = useState('');
  const [ownerDisplayName, setOwnerDisplayName] = useState('');
  const [ownerPassword, setOwnerPassword] = useState('');
  const [assigningOwner, setAssigningOwner] = useState(false);
  const [ownerAssignedSlug, setOwnerAssignedSlug] = useState<string | null>(null);
  const [lifecycleConfirm, setLifecycleConfirm] = useState<'approve' | 'suspend' | 'reject' | null>(null);
  const [lifecycleBusy, setLifecycleBusy] = useState(false);
  const [statusMsg, setStatusMsg] = useState<string | null>(null);
  const [error, setError] = useState<ApiError | string | null>(null);

  const GUID_RE = /^[0-9a-f]{8}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{12}$/i;

  function getPlatformStoreStatusLabel(status: number, ar: boolean): string {
    switch (status) {
      case 1:
        return ar ? 'بانتظار الاعتماد' : 'Pending Approval';
      case 2:
        return ar ? 'نشط (معتمد)' : 'Active (Approved)';
      case 3:
        return ar ? 'معلّق' : 'Suspended';
      case 4:
        return ar ? 'مرفوض' : 'Rejected';
      default:
        return ar ? 'غير معروف' : 'Unknown';
    }
  }

  useEffect(() => {
    const controller = new AbortController();
    platformApi
      .me(controller.signal)
      .then(u => {
        if (!controller.signal.aborted && u.role === AppRole.PlatformAdmin) setAdmin(u);
      })
      .catch(() => {
        if (!controller.signal.aborted) setAdmin(null);
      });
    return () => controller.abort();
  }, []);

  const handleLogin = async (e: FormEvent) => {
    e.preventDefault();
    setError(null);
    try {
      const u = await platformApi.login({
        email: email.trim(),
        password,
        twoFactorCode: twoFactorCode.trim() || undefined,
      });
      setAdmin(u);
    } catch (err) {
      setError(err as ApiError);
    }
  };

  const handleForgotPassword = async (e: FormEvent) => {
    e.preventDefault();
    setForgotError(null);
    const trimmed = forgotEmail.trim();
    if (!trimmed || !/^[^\s@]+@[^\s@]+\.[^\s@]+$/.test(trimmed)) {
      setForgotError(
        isAr ? 'يرجى إدخال بريد إلكتروني صالح.' : 'Please enter a valid email address.'
      );
      return;
    }

    setForgotLoading(true);
    try {
      const res = await platformApi.forgotPassword({ email: trimmed });
      setForgotSubmitted(true);
      setForgotMessage(
        res.message ||
          (isAr
            ? 'إذا كان البريد الإلكتروني مسجلاً، فسيتم إرسال رابط إعادة التعيين.'
            : 'If an account matches that email, a password reset link has been sent.')
      );
    } catch (err) {
      setForgotError(err as ApiError);
    } finally {
      setForgotLoading(false);
    }
  };

  const handleCreateStore = async (e: FormEvent) => {
    e.preventDefault();
    setError(null);
    setStatusMsg(null);

    const trimmedName = storeName.trim();
    const trimmedSlug = storeSlug.trim().toLowerCase();
    const trimmedCurrency = currencyCode.trim().toUpperCase();
    const trimmedTz = timeZoneId.trim();
    const effectivePickup = storeType === StoreType.OnlineOnly ? false : pickupEnabled;

    if (!trimmedName || !trimmedSlug || !/^[A-Z]{3}$/.test(trimmedCurrency) || !trimmedTz) {
      setError(
        isAr
          ? 'جميع الحقول مطلوبة: الاسم، المعرف (Slug)، رمز العملة من 3 أحرف، والمنطقة الزمنية (TimeZoneId).'
          : 'Name, slug, 3-letter currency code, and TimeZoneId are required.'
      );
      return;
    }

    if (storeType === StoreType.OnlineOnly && pickupEnabled) {
      setError(
        isAr
          ? 'المتاجر الإلكترونية فقط (OnlineOnly) لا يمكنها تفعيل الاستلام من المتجر.'
          : 'OnlineOnly stores cannot enable pickup.'
      );
      return;
    }

    setCreatingStore(true);
    try {
      const created = await platformApi.createStore({
        name: trimmedName,
        slug: trimmedSlug,
        currencyCode: trimmedCurrency,
        storeType,
        timeZoneId: trimmedTz,
        deliveryEnabled,
        pickupEnabled: effectivePickup,
      });
      setTargetStoreId(created.id);
      setProvisionedStore(created);
      setAssignedOwner(null);
      setOwnerAssignedSlug(null);
      setStatusMsg(`${isAr ? 'تم إنشاء المتجر:' : 'Created store:'} ${created.slug} (${created.id})`);
      setStoreName('');
      setStoreSlug('');
    } catch (err) {
      setError(err as ApiError);
    } finally {
      setCreatingStore(false);
    }
  };

  const handleAssignOwner = async (e: FormEvent) => {
    e.preventDefault();
    if (assigningOwner) return;
    const id = targetStoreId.trim();
    if (!GUID_RE.test(id)) {
      setError(isAr ? 'معرّف المتجر (GUID) غير صالح.' : 'Invalid Store ID (GUID).');
      return;
    }
    if (!ownerEmail.trim() || !ownerDisplayName.trim() || !ownerPassword) return;
    setAssigningOwner(true);
    setError(null);
    setStatusMsg(null);
    try {
      const createdOwner = await platformApi.assignMerchantOwner(id, {
        email: ownerEmail.trim(),
        displayName: ownerDisplayName.trim(),
        password: ownerPassword,
      });
      // Immediately clear sensitive password from memory/input
      setOwnerPassword('');
      setOwnerEmail('');
      setOwnerDisplayName('');
      setAssignedOwner(createdOwner);
      if (provisionedStore && provisionedStore.id === id) {
        setOwnerAssignedSlug(provisionedStore.slug);
      }
      setStatusMsg(
        isAr
          ? `تم إنشاء حساب مالك المتجر (${createdOwner.email}) بحالة بريد غير مؤكّد (EmailConfirmed = false).`
          : `Merchant owner account (${createdOwner.email}) created with EmailConfirmed = false.`
      );
    } catch (err) {
      setError(err as ApiError);
    } finally {
      setAssigningOwner(false);
    }
  };

  const handleLifecycleAction = async () => {
    if (!lifecycleConfirm || lifecycleBusy) return;
    const id = targetStoreId.trim();
    if (!GUID_RE.test(id)) {
      setError(isAr ? 'معرّف المتجر (GUID) غير صالح.' : 'Invalid Store ID (GUID).');
      setLifecycleConfirm(null);
      return;
    }
    setLifecycleBusy(true);
    setError(null);
    setStatusMsg(null);
    try {
      if (lifecycleConfirm === 'approve') {
        await platformApi.approveStore(id);
        setStatusMsg(isAr ? 'تمت الموافقة على المتجر.' : 'Store approved.');
        setProvisionedStore(prev => (prev && prev.id === id ? { ...prev, status: 2 } : prev));
      } else if (lifecycleConfirm === 'suspend') {
        await platformApi.suspendStore(id);
        setStatusMsg(isAr ? 'تم تعليق المتجر.' : 'Store suspended.');
        setProvisionedStore(prev => (prev && prev.id === id ? { ...prev, status: 3 } : prev));
      } else {
        await platformApi.rejectStore(id);
        setStatusMsg(isAr ? 'تم رفض المتجر.' : 'Store rejected.');
        setProvisionedStore(prev => (prev && prev.id === id ? { ...prev, status: 4 } : prev));
      }
      setLifecycleConfirm(null);
    } catch (err) {
      setError(err as ApiError);
      setLifecycleConfirm(null);
    } finally {
      setLifecycleBusy(false);
    }
  };

  if (!admin) {
    if (authMode === 'forgot') {
      return (
        <main className="mx-auto flex min-h-[calc(100vh-72px)] max-w-md items-center justify-center p-4 sm:p-6">
          <Card className="w-full">
            <CardHeader>
              <CardTitle>
                {isAr ? 'إعادة تعيين كلمة مرور المنصة' : 'Platform Password Reset'}
              </CardTitle>
              <CardDescription>/api/platform/auth/forgot-password</CardDescription>
            </CardHeader>
            <CardContent className="space-y-4">
              <ApiErrorBanner error={forgotError} />
              {forgotSubmitted ? (
                <div className="space-y-3">
                  <div
                    role="status"
                    className="rounded-md border border-[var(--border)] bg-[var(--muted)]/40 p-3 text-sm"
                  >
                    {forgotMessage}
                  </div>
                  <Button
                    type="button"
                    variant="outline"
                    className="w-full"
                    onClick={() => {
                      setAuthMode('login');
                      setForgotError(null);
                      setForgotSubmitted(false);
                      setForgotMessage(null);
                    }}
                  >
                    {isAr ? 'العودة إلى تسجيل الدخول' : 'Back to Sign In'}
                  </Button>
                </div>
              ) : (
                <form onSubmit={handleForgotPassword} className="space-y-3" noValidate>
                  <div className="space-y-1">
                    <Label htmlFor="platForgotEmail">
                      {isAr ? 'البريد الإلكتروني' : 'Email'}
                    </Label>
                    <Input
                      id="platForgotEmail"
                      type="email"
                      dir="ltr"
                      value={forgotEmail}
                      onChange={e => setForgotEmail(e.target.value)}
                      disabled={forgotLoading}
                      required
                    />
                  </div>
                  <Button
                    type="submit"
                    effect="specular"
                    className="w-full"
                    disabled={forgotLoading}
                  >
                    {forgotLoading
                      ? isAr
                        ? 'جارٍ الإرسال...'
                        : 'Sending...'
                      : isAr
                        ? 'إرسال رابط إعادة التعيين'
                        : 'Send Reset Link'}
                  </Button>
                  <Button
                    type="button"
                    variant="outline"
                    className="w-full"
                    disabled={forgotLoading}
                    onClick={() => {
                      setAuthMode('login');
                      setForgotError(null);
                    }}
                  >
                    {isAr ? 'العودة إلى تسجيل الدخول' : 'Back to Sign In'}
                  </Button>
                </form>
              )}
            </CardContent>
          </Card>
        </main>
      );
    }

    return (
      <main className="mx-auto flex min-h-[calc(100vh-72px)] max-w-md items-center justify-center p-4 sm:p-6">
        <Card className="w-full">
          <CardHeader>
            <CardTitle>{isAr ? 'دخول مسؤول المنصة' : 'Platform Admin Sign In'}</CardTitle>
            <CardDescription>/api/platform/auth/login</CardDescription>
          </CardHeader>
          <CardContent className="space-y-4">
            <ApiErrorBanner error={error} />
            <form onSubmit={handleLogin} className="space-y-3">
              <div className="space-y-1">
                <Label htmlFor="platEmail">{isAr ? 'البريد الإلكتروني' : 'Email'}</Label>
                <Input id="platEmail" type="email" dir="ltr" value={email} onChange={e => setEmail(e.target.value)} required />
              </div>
              <div className="space-y-1">
                <Label htmlFor="platPass">{isAr ? 'كلمة المرور' : 'Password'}</Label>
                <Input id="platPass" type="password" dir="ltr" value={password} onChange={e => setPassword(e.target.value)} required />
              </div>
              <div className="space-y-1">
                <Label htmlFor="plat2fa">{isAr ? 'رمز 2FA' : '2FA Code'}</Label>
                <Input id="plat2fa" dir="ltr" value={twoFactorCode} onChange={e => setTwoFactorCode(e.target.value)} />
              </div>
              <Button type="submit" effect="specular" className="w-full">
                {isAr ? 'دخول' : 'Sign In'}
              </Button>
              <div className="text-center">
                <Button
                  type="button"
                  variant="link"
                  size="sm"
                  onClick={() => {
                    setAuthMode('forgot');
                    setError(null);
                    setForgotError(null);
                    setForgotSubmitted(false);
                    setForgotMessage(null);
                    if (email.trim() && !forgotEmail) {
                      setForgotEmail(email.trim());
                    }
                  }}
                >
                  {isAr ? 'نسيت كلمة المرور؟' : 'Forgot password?'}
                </Button>
              </div>
            </form>
          </CardContent>
        </Card>
      </main>
    );
  }

  return (
    <main className="mx-auto max-w-4xl space-y-6 p-4 sm:p-6">
      <div className="flex items-center justify-between">
        <div className="flex items-center gap-2">
          <h1 className="text-xl font-bold">{isAr ? 'وحدة تحكم المنصة' : 'Platform Console'}</h1>
          <Badge variant="secondary">{admin.displayName}</Badge>
        </div>
        <Button
          size="sm"
          variant="outline"
          onClick={async () => {
            await platformApi.logout();
            setAdmin(null);
          }}
        >
          {isAr ? 'تسجيل الخروج' : 'Sign Out'}
        </Button>
      </div>

      <ApiErrorBanner error={error} />
      {statusMsg && (
        <div
          role="status"
          className="rounded-[var(--radius-control)] border border-ok-ink/25 bg-ok-bg px-4 py-2.5 text-sm font-semibold text-ok-ink"
        >
          <bdi dir="ltr">{statusMsg}</bdi>
        </div>
      )}

      <Card>
        <CardHeader>
          <CardTitle className="flex items-center gap-2 text-base">
            <ShieldCheck className="size-4 text-primary" aria-hidden="true" />
            <span>{isAr ? 'نظرة عامة على قدرات المنصة' : 'Platform Overview & Capability Boundaries'}</span>
          </CardTitle>
          <CardDescription>
            {isAr
              ? `مسجّل الدخول: ${admin.email}`
              : `Signed in as ${admin.email}`}
          </CardDescription>
        </CardHeader>
        <CardContent className="flex flex-wrap gap-2 text-xs">
          <Badge variant="success">{isAr ? 'تجهيز المتاجر: متاح' : 'Store Provisioning: Available'}</Badge>
          <Badge variant="success">{isAr ? 'تغيير الحالة (GUID): متاح' : 'Manual Lifecycle (GUID): Available'}</Badge>
          <Badge variant="warning">
            {isAr ? 'تعيين المالك: يتطلب قرار سياسة الدعوة' : 'Owner Assignment: Onboarding Policy Pending'}
          </Badge>
          <Badge variant="outline">
            {isAr ? 'قائمة المتاجر والمستخدمين: عقد Backend غير متوفر' : 'Store/User Queue: Missing Backend Contract'}
          </Badge>
        </CardContent>
      </Card>

      {provisionedStore && (
        <Card className="border-primary/40">
          <CardHeader>
            <div className="flex flex-wrap items-center justify-between gap-2">
              <CardTitle className="flex items-center gap-2 text-base">
                <CheckCircle2 className="size-4 text-ok-ink" aria-hidden="true" />
                <span>{isAr ? 'نتيجة تجهيز المتجر' : 'Store Provisioning Summary'}</span>
              </CardTitle>
              <Badge variant={provisionedStore.status === 2 ? 'success' : 'warning'}>
                {getPlatformStoreStatusLabel(provisionedStore.status, isAr)}
              </Badge>
            </div>
          </CardHeader>
          <CardContent className="grid grid-cols-1 gap-2 text-xs sm:grid-cols-2">
            <div>
              <span className="text-muted-foreground">{isAr ? 'الاسم:' : 'Name:'}</span>{' '}
              <span className="font-semibold">{provisionedStore.name}</span>
            </div>
            <div>
              <span className="text-muted-foreground">Slug:</span>{' '}
              <bdi dir="ltr" className="font-mono font-semibold">{provisionedStore.slug}</bdi>
            </div>
            <div className="sm:col-span-2">
              <span className="text-muted-foreground">Store ID:</span>{' '}
              <bdi dir="ltr" className="font-mono">{provisionedStore.id}</bdi>
            </div>
            <div className="sm:col-span-2 flex flex-wrap gap-2 pt-1">
              <Badge variant={assignedOwner ? 'success' : 'warning'}>
                {assignedOwner
                  ? isAr
                    ? `تم تعيين المالك: ${assignedOwner.email}`
                    : `Owner Assigned: ${assignedOwner.email}`
                  : isAr
                    ? 'لم يتم تعيين مالك المتجر بعد'
                    : 'Merchant Owner Not Yet Assigned'}
              </Badge>
              {provisionedStore.status === 1 && (
                <Badge variant="outline">
                  {isAr ? 'الإجراء التالي: اعتماد المتجر وتعيين المالك' : 'Next Action: Approve store & assign owner'}
                </Badge>
              )}
            </div>
          </CardContent>
        </Card>
      )}

      <div className="grid grid-cols-1 gap-6 md:grid-cols-2">
        <Card>
          <CardHeader>
            <CardTitle>{isAr ? 'إنشاء متجر جديد' : 'Provision Store'}</CardTitle>
          </CardHeader>
          <CardContent>
            <form onSubmit={handleCreateStore} className="space-y-3">
              <div className="space-y-1">
                <Label htmlFor="pStoreName">{isAr ? 'اسم المتجر' : 'Store Name'}</Label>
                <Input id="pStoreName" value={storeName} onChange={e => setStoreName(e.target.value)} required />
              </div>
              <div className="space-y-1">
                <Label htmlFor="pStoreSlug">Slug</Label>
                <Input id="pStoreSlug" dir="ltr" value={storeSlug} onChange={e => setStoreSlug(e.target.value)} required />
              </div>
              <div className="grid grid-cols-2 gap-3">
                <div className="space-y-1">
                  <Label htmlFor="pCurr">{isAr ? 'العملة (ISO)' : 'Currency (ISO)'}</Label>
                  <Input
                    id="pCurr"
                    dir="ltr"
                    placeholder="JOD"
                    value={currencyCode}
                    onChange={e => setCurrencyCode(e.target.value)}
                    required
                  />
                </div>
                <div className="space-y-1">
                  <Label>{isAr ? 'النوع' : 'Type'}</Label>
                  <Select
                    value={String(storeType)}
                    onValueChange={v => {
                      const next = Number(v) as StoreType;
                      setStoreType(next);
                      if (next === StoreType.OnlineOnly) setPickupEnabled(false);
                    }}
                  >
                    <SelectTrigger aria-label={isAr ? 'نوع المتجر' : 'Store Type'}>
                      <SelectValue />
                    </SelectTrigger>
                    <SelectContent>
                      <SelectItem value={String(StoreType.Physical)}>{isAr ? 'فعلي' : 'Physical'}</SelectItem>
                      <SelectItem value={String(StoreType.OnlineOnly)}>{isAr ? 'إلكتروني' : 'Online Only'}</SelectItem>
                    </SelectContent>
                  </Select>
                </div>
              </div>
              <div className="space-y-1">
                <Label htmlFor="pTimeZone">{isAr ? 'المنطقة الزمنية (TimeZoneId)' : 'TimeZoneId'}</Label>
                <Input
                  id="pTimeZone"
                  dir="ltr"
                  placeholder="Asia/Amman"
                  value={timeZoneId}
                  onChange={e => setTimeZoneId(e.target.value)}
                  required
                />
              </div>
              <div className="flex flex-wrap gap-4 pt-1 text-sm">
                <label className="inline-flex cursor-pointer items-center gap-2">
                  <input
                    id="pDeliveryEnabled"
                    type="checkbox"
                    checked={deliveryEnabled}
                    onChange={e => setDeliveryEnabled(e.target.checked)}
                  />
                  <span>{isAr ? 'تفعيل التوصيل' : 'Delivery Enabled'}</span>
                </label>
                <label className="inline-flex cursor-pointer items-center gap-2">
                  <input
                    id="pPickupEnabled"
                    type="checkbox"
                    checked={storeType === StoreType.OnlineOnly ? false : pickupEnabled}
                    disabled={storeType === StoreType.OnlineOnly}
                    onChange={e => setPickupEnabled(e.target.checked)}
                  />
                  <span>{isAr ? 'تفعيل الاستلام من المتجر' : 'Pickup Enabled'}</span>
                </label>
              </div>
              <Button type="submit" className="w-full" disabled={creatingStore}>
                {creatingStore
                  ? isAr
                    ? 'جارٍ الإنشاء...'
                    : 'Creating Store...'
                  : isAr
                    ? 'إنشاء المتجر'
                    : 'Create Store'}
              </Button>
            </form>
          </CardContent>
        </Card>

        <Card>
          <CardHeader>
            <CardTitle>{isAr ? 'إدارة دورة حياة المتجر (يدوي بالـ GUID)' : 'Store Lifecycle Management (Manual ID Fallback)'}</CardTitle>
            <CardDescription>
              {isAr
                ? 'استخدم معرّف المتجر (GUID) لعدم توفر قائمة استعلام المتاجر في Backend.'
                : 'Manual Store ID workflow because no platform store-list GET endpoint exists.'}
            </CardDescription>
          </CardHeader>
          <CardContent className="space-y-3">
            <div className="space-y-1">
              <Label htmlFor="pTargetStoreId">{isAr ? 'معرف المتجر (GUID)' : 'Store ID (GUID)'}</Label>
              <Input
                id="pTargetStoreId"
                dir="ltr"
                value={targetStoreId}
                onChange={e => setTargetStoreId(e.target.value)}
              />
            </div>
            <div className="flex flex-wrap gap-2">
              <Button
                size="sm"
                disabled={!targetStoreId.trim() || lifecycleBusy}
                onClick={() => setLifecycleConfirm('approve')}
              >
                {isAr ? 'اعتماد' : 'Approve'}
              </Button>
              <Button
                size="sm"
                variant="outline"
                disabled={!targetStoreId.trim() || lifecycleBusy}
                onClick={() => setLifecycleConfirm('suspend')}
              >
                {isAr ? 'تعليق' : 'Suspend'}
              </Button>
              <Button
                size="sm"
                variant="destructive"
                disabled={!targetStoreId.trim() || lifecycleBusy}
                onClick={() => setLifecycleConfirm('reject')}
              >
                {isAr ? 'رفض' : 'Reject'}
              </Button>
            </div>
          </CardContent>
        </Card>
      </div>

      <div className="grid grid-cols-1 gap-6 md:grid-cols-2">
        <Card>
          <CardHeader>
            <CardTitle className="flex items-center gap-2 text-base">
              <UserPlus className="size-4 text-primary" aria-hidden="true" />
              <span>{isAr ? 'تعيين مالك المتجر وتسليمه' : 'Assign Merchant Owner & Handoff'}</span>
            </CardTitle>
            <CardDescription>
              {isAr
                ? 'المسار الحالي يقبل بيانات الدخول الأولية دون إرسال دعوة تلقائية (EmailConfirmed = false).'
                : 'Current route accepts admin-supplied credentials and sets EmailConfirmed = false without sending an invitation.'}
            </CardDescription>
          </CardHeader>
          <CardContent className="space-y-3">
            <div
              role="note"
              className="flex items-start gap-2 rounded-[var(--radius-control)] border border-warn-ink/30 bg-warn-bg px-3 py-2 text-xs text-warn-ink"
            >
              <AlertTriangle className="mt-0.5 size-4 shrink-0" aria-hidden="true" />
              <span>
                {isAr
                  ? 'قرار منتج/أمني معلق: هل يعتمد التشغيل كلمات مرور ينشئها مسؤول المنصة أم تدفق دعوة/إعادة تعيين؟ لا تُخزّن كلمة المرور ولا تُعرض بعد الإرسال.'
                  : 'Pending security/product decision: admin-created credentials vs invitation/reset onboarding flow. Credentials are never retained or displayed after submission.'}
              </span>
            </div>
            <form onSubmit={handleAssignOwner} className="space-y-3">
              <div className="space-y-1">
                <Label htmlFor="pOwnerEmail">{isAr ? 'بريد المالك' : 'Owner Email'}</Label>
                <Input
                  id="pOwnerEmail"
                  type="email"
                  dir="ltr"
                  value={ownerEmail}
                  onChange={e => setOwnerEmail(e.target.value)}
                  required
                />
              </div>
              <div className="space-y-1">
                <Label htmlFor="pOwnerDisplayName">{isAr ? 'اسم العرض' : 'Display Name'}</Label>
                <Input
                  id="pOwnerDisplayName"
                  value={ownerDisplayName}
                  onChange={e => setOwnerDisplayName(e.target.value)}
                  required
                />
              </div>
              <div className="space-y-1">
                <Label htmlFor="pOwnerPassword">{isAr ? 'كلمة المرور الأولية' : 'Initial Password'}</Label>
                <Input
                  id="pOwnerPassword"
                  type="password"
                  autoComplete="new-password"
                  value={ownerPassword}
                  onChange={e => setOwnerPassword(e.target.value)}
                  required
                />
              </div>
              <Button
                type="submit"
                className="w-full"
                disabled={assigningOwner || !targetStoreId.trim()}
              >
                {assigningOwner
                  ? isAr
                    ? 'جارٍ التعيين...'
                    : 'Assigning Owner...'
                  : isAr
                    ? 'تعيين مالك المتجر'
                    : 'Assign Merchant Owner'}
              </Button>
            </form>

            {assignedOwner && ownerAssignedSlug && (
              <div className="space-y-2 rounded-[var(--radius-control)] border border-ok-ink/25 bg-ok-bg p-3 text-xs">
                <p className="font-semibold text-ok-ink">
                  {isAr
                    ? `تم تعيين المالك (${assignedOwner.displayName}) — يجب تأكيد البريد وتسجيل الدخول بشكل مستقل.`
                    : `Owner assigned (${assignedOwner.displayName}) — email confirmation and independent merchant sign-in are still required.`}
                </p>
                <a
                  href={`/s/${encodeURIComponent(ownerAssignedSlug)}/merchant`}
                  className="inline-flex items-center gap-1 font-semibold text-primary underline"
                >
                  <span>{isAr ? 'الانتقال إلى رابط لوحة التاجر' : 'Open Merchant Workspace Route'}</span>
                  <ExternalLink className="size-3.5" aria-hidden="true" />
                </a>
              </div>
            )}
          </CardContent>
        </Card>

        <Card>
          <CardHeader>
            <CardTitle className="flex items-center gap-2 text-base">
              <Info className="size-4 text-primary" aria-hidden="true" />
              <span>{isAr ? 'قائمة المتاجر وإدارة المستخدمين' : 'Store Queue & User Administration'}</span>
            </CardTitle>
          </CardHeader>
          <CardContent className="space-y-2 text-sm text-muted-foreground">
            <p>
              {isAr
                ? 'تم فحص PlatformAdminEndpoints.cs: لا يوجد GET /api/platform/stores ولا GET /api/platform/users. لا يُعرض جدول وهمي أو بحث صوري.'
                : 'Verified in PlatformAdminEndpoints.cs: neither GET /api/platform/stores nor GET /api/platform/users exists. No mock queue or uncontrolled deactivation shortcut is exposed.'}
            </p>
            <div className="flex flex-wrap gap-2">
              <Badge variant="outline">
                {isAr ? 'معلق: عقد قائمة المتاجر' : 'Blocked: Store List GET Contract'}
              </Badge>
              <Badge variant="outline">
                {isAr ? 'معلق: عقد قائمة المستخدمين' : 'Blocked: User List GET Contract'}
              </Badge>
            </div>
          </CardContent>
        </Card>
      </div>

      <Dialog open={Boolean(lifecycleConfirm)} onOpenChange={open => !open && !lifecycleBusy && setLifecycleConfirm(null)}>
        <DialogContent>
          <DialogHeader>
            <DialogTitle>
              {lifecycleConfirm === 'approve'
                ? isAr
                  ? 'تأكيد اعتماد المتجر'
                  : 'Confirm Store Approval'
                : lifecycleConfirm === 'suspend'
                  ? isAr
                    ? 'تأكيد تعليق المتجر'
                    : 'Confirm Store Suspension'
                  : isAr
                    ? 'تأكيد رفض المتجر'
                    : 'Confirm Store Rejection'}
            </DialogTitle>
            <DialogDescription>
              <bdi dir="ltr">{targetStoreId.trim()}</bdi>
            </DialogDescription>
          </DialogHeader>
          <DialogFooter>
            <Button variant="outline" disabled={lifecycleBusy} onClick={() => setLifecycleConfirm(null)}>
              {isAr ? 'تراجع' : 'Cancel'}
            </Button>
            <Button
              variant={lifecycleConfirm === 'reject' ? 'destructive' : 'default'}
              disabled={lifecycleBusy}
              onClick={() => void handleLifecycleAction()}
            >
              {lifecycleBusy
                ? isAr
                  ? 'جارٍ التنفيذ...'
                  : 'Processing...'
                : isAr
                  ? 'تأكيد الإجراء'
                  : 'Confirm'}
            </Button>
          </DialogFooter>
        </DialogContent>
      </Dialog>
    </main>
  );
}
