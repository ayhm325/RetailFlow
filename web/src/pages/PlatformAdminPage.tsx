import { useEffect, useState, type FormEvent } from 'react';
import type { ApiError } from '@/api/client';
import { AppRole, StoreType, type AuthenticatedUserDto } from '@/api/contracts';
import { platformApi } from '@/api/endpoints';
import { ApiErrorBanner } from '@/components/shared/ApiErrorBanner';
import { Badge } from '@/components/ui/badge';
import { Button } from '@/components/ui/button';
import { Card, CardContent, CardDescription, CardHeader, CardTitle } from '@/components/ui/card';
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
  const [statusMsg, setStatusMsg] = useState<string | null>(null);
  const [error, setError] = useState<ApiError | string | null>(null);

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
      setStatusMsg(`${isAr ? 'تم إنشاء المتجر:' : 'Created store:'} ${created.slug} (${created.id})`);
      setStoreName('');
      setStoreSlug('');
    } catch (err) {
      setError(err as ApiError);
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
        <div className="rounded-[var(--radius-control)] border border-ok-ink/25 bg-ok-bg px-4 py-2.5 text-sm font-semibold text-ok-ink">
          <bdi dir="ltr">{statusMsg}</bdi>
        </div>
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
              <Button type="submit" className="w-full">
                {isAr ? 'إنشاء المتجر' : 'Create Store'}
              </Button>
            </form>
          </CardContent>
        </Card>

        <Card>
          <CardHeader>
            <CardTitle>{isAr ? 'إجراءات حالة المتجر' : 'Store Lifecycle Actions'}</CardTitle>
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
                disabled={!targetStoreId.trim()}
                onClick={async () => {
                  await platformApi.approveStore(targetStoreId.trim());
                  setStatusMsg(isAr ? 'تمت الموافقة على المتجر.' : 'Store approved.');
                }}
              >
                {isAr ? 'اعتماد' : 'Approve'}
              </Button>
              <Button
                size="sm"
                variant="outline"
                disabled={!targetStoreId.trim()}
                onClick={async () => {
                  await platformApi.suspendStore(targetStoreId.trim());
                  setStatusMsg(isAr ? 'تم تعليق المتجر.' : 'Store suspended.');
                }}
              >
                {isAr ? 'تعليق' : 'Suspend'}
              </Button>
              <Button
                size="sm"
                variant="destructive"
                disabled={!targetStoreId.trim()}
                onClick={async () => {
                  await platformApi.rejectStore(targetStoreId.trim());
                  setStatusMsg(isAr ? 'تم رفض المتجر.' : 'Store rejected.');
                }}
              >
                {isAr ? 'رفض' : 'Reject'}
              </Button>
            </div>
          </CardContent>
        </Card>
      </div>
    </main>
  );
}
