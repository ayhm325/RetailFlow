import { useCallback, useEffect, useState, type FormEvent } from 'react';
import {
  AlertTriangle,
  CheckCircle2,
  Copy,
  ExternalLink,
  MailPlus,
  RefreshCw,
  ShieldCheck,
  Store as StoreIcon,
  UserMinus,
} from 'lucide-react';
import type { ApiError } from '@/api/client';
import {
  AppRole,
  StoreType,
  type AuthenticatedUserDto,
  type PagedPlatformStoresDto,
  type PlatformMerchantAccountDto,
  type PlatformMerchantInvitationDto,
  type PlatformOverviewDto,
  type PlatformStoreDetailsDto,
  type PlatformStoreListQuery,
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
import { PasswordInput } from '@/components/ui/password-input';
import {
  Select,
  SelectContent,
  SelectItem,
  SelectTrigger,
  SelectValue,
} from '@/components/ui/select';
import { Skeleton } from '@/components/ui/skeleton';
import { useAppPreferences } from '@/lib/app-preferences';
import { formatDateTime, formatNumber } from '@/lib/format';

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

function getInvitationStatusLabel(status: string, ar: boolean): string {
  switch (status) {
    case 'Pending':
      return ar ? 'معلّقة' : 'Pending';
    case 'Accepted':
      return ar ? 'مقبولة' : 'Accepted';
    case 'Expired':
      return ar ? 'منتهية' : 'Expired';
    case 'Revoked':
      return ar ? 'ملغاة' : 'Revoked';
    default:
      return status;
  }
}

export function PlatformAdminPage() {
  const { isAr, locale } = useAppPreferences();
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

  // PlatformAdmin TOTP MFA Enrollment (when mfaRequiredForPlatformAccess === true)
  const [mfaCurrentPassword, setMfaCurrentPassword] = useState('');
  const [mfaSetup, setMfaSetup] = useState<{ sharedKey: string; authenticatorUri: string } | null>(null);
  const [mfaCode, setMfaCode] = useState('');
  const [mfaBusy, setMfaBusy] = useState(false);
  const [mfaRecoveryCodes, setMfaRecoveryCodes] = useState<string[] | null>(null);

  // Dashboard Overview & Store Directory
  const [overview, setOverview] = useState<PlatformOverviewDto | null>(null);
  const [overviewLoading, setOverviewLoading] = useState(false);
  const [storesPage, setStoresPage] = useState<PagedPlatformStoresDto | null>(null);
  const [storesLoading, setStoresLoading] = useState(false);
  const [searchTerm, setSearchTerm] = useState('');
  const [statusFilter, setStatusFilter] = useState<string>('all');
  const [typeFilter, setTypeFilter] = useState<string>('all');
  const [sortBy, setSortBy] = useState<NonNullable<PlatformStoreListQuery['sort']>>('created_desc');
  const [page, setPage] = useState(1);

  // Selected Store Details & Merchant Management
  const [selectedStoreId, setSelectedStoreId] = useState<string | null>(null);
  const [storeDetails, setStoreDetails] = useState<PlatformStoreDetailsDto | null>(null);
  const [detailsLoading, setDetailsLoading] = useState(false);

  // Create Store Form
  const [storeName, setStoreName] = useState('');
  const [storeSlug, setStoreSlug] = useState('');
  const [currencyCode, setCurrencyCode] = useState('JOD');
  const [timeZoneId, setTimeZoneId] = useState('Asia/Amman');
  const [storeType, setStoreType] = useState<StoreType>(StoreType.Physical);
  const [deliveryEnabled, setDeliveryEnabled] = useState(true);
  const [pickupEnabled, setPickupEnabled] = useState(false);
  const [creatingStore, setCreatingStore] = useState(false);

  // Invitations & Account Actions
  const [inviteEmail, setInviteEmail] = useState('');
  const [inviting, setInviting] = useState(false);
  const [invitationActionId, setInvitationActionId] = useState<string | null>(null);
  const [revokeConfirm, setRevokeConfirm] = useState<PlatformMerchantInvitationDto | null>(null);
  const [deactivateConfirm, setDeactivateConfirm] = useState<PlatformMerchantAccountDto | null>(null);
  const [deactivateBusy, setDeactivateBusy] = useState(false);
  const [lifecycleConfirm, setLifecycleConfirm] = useState<'approve' | 'suspend' | 'reject' | null>(
    null,
  );
  const [lifecycleBusy, setLifecycleBusy] = useState(false);
  const [editStoreType, setEditStoreType] = useState<StoreType | null>(null);
  const [updatingStoreType, setUpdatingStoreType] = useState(false);
  const [copiedId, setCopiedId] = useState(false);
  const [statusMsg, setStatusMsg] = useState<string | null>(null);
  const [error, setError] = useState<ApiError | string | null>(null);

  useEffect(() => {
    const controller = new AbortController();
    platformApi
      .me(controller.signal)
      .then(u => {
        if (!controller.signal.aborted && u.role === AppRole.PlatformAdmin) {
          setAdmin(u);
        }
      })
      .catch(() => {
        if (!controller.signal.aborted) setAdmin(null);
      });
    return () => controller.abort();
  }, []);

  const loadOverview = useCallback(async (signal?: AbortSignal) => {
    setOverviewLoading(true);
    try {
      const data = await platformApi.getOverview(signal);
      if (!signal?.aborted) setOverview(data);
    } catch (err) {
      if (!signal?.aborted) setError(err as ApiError);
    } finally {
      if (!signal?.aborted) setOverviewLoading(false);
    }
  }, []);

  const loadStores = useCallback(
    async (signal?: AbortSignal) => {
      setStoresLoading(true);
      try {
        const data = await platformApi.listStores(
          {
            page,
            pageSize: 10,
            search: searchTerm.trim() || undefined,
            status: statusFilter === 'all' ? null : Number(statusFilter),
            storeType: typeFilter === 'all' ? null : (Number(typeFilter) as StoreType),
            sort: sortBy,
          },
          signal,
        );
        if (!signal?.aborted) {
          setStoresPage(data);
          setSelectedStoreId(prev => prev ?? data.items[0]?.id ?? null);
        }
      } catch (err) {
        if (!signal?.aborted) setError(err as ApiError);
      } finally {
        if (!signal?.aborted) setStoresLoading(false);
      }
    },
    [page, searchTerm, statusFilter, typeFilter, sortBy],
  );

  const loadStoreDetails = useCallback(async (storeId: string, signal?: AbortSignal) => {
    setDetailsLoading(true);
    try {
      const details = await platformApi.getStoreDetails(storeId, signal);
      if (!signal?.aborted) setStoreDetails(details);
    } catch (err) {
      if (!signal?.aborted) setError(err as ApiError);
    } finally {
      if (!signal?.aborted) setDetailsLoading(false);
    }
  }, []);

  useEffect(() => {
    if (!admin || admin.mfaRequiredForPlatformAccess) return;
    const controller = new AbortController();
    platformApi
      .getOverview(controller.signal)
      .then(data => {
        if (!controller.signal.aborted) setOverview(data);
      })
      .catch(err => {
        if (!controller.signal.aborted) setError(err as ApiError);
      });
    return () => controller.abort();
  }, [admin]);

  useEffect(() => {
    if (!admin || admin.mfaRequiredForPlatformAccess) return;
    const controller = new AbortController();
    platformApi
      .listStores(
        {
          page,
          pageSize: 10,
          search: searchTerm.trim() || undefined,
          status: statusFilter === 'all' ? null : Number(statusFilter),
          storeType: typeFilter === 'all' ? null : (Number(typeFilter) as StoreType),
          sort: sortBy,
        },
        controller.signal,
      )
      .then(data => {
        if (!controller.signal.aborted) {
          setStoresPage(data);
          setSelectedStoreId(prev => prev ?? data.items[0]?.id ?? null);
        }
      })
      .catch(err => {
        if (!controller.signal.aborted) setError(err as ApiError);
      });
    return () => controller.abort();
  }, [admin, page, searchTerm, statusFilter, typeFilter, sortBy]);

  useEffect(() => {
    if (!admin || admin.mfaRequiredForPlatformAccess || !selectedStoreId) return;
    const controller = new AbortController();
    platformApi
      .getStoreDetails(selectedStoreId, controller.signal)
      .then(details => {
        if (!controller.signal.aborted) setStoreDetails(details);
      })
      .catch(err => {
        if (!controller.signal.aborted) setError(err as ApiError);
      });
    return () => controller.abort();
  }, [admin, selectedStoreId]);

  const refreshAll = async (focusStoreId?: string) => {
    const targetId = focusStoreId ?? selectedStoreId;
    await Promise.all([
      loadOverview(),
      loadStores(),
      targetId ? loadStoreDetails(targetId) : Promise.resolve(),
    ]);
  };

  const handleLogin = async (e: FormEvent) => {
    e.preventDefault();
    setError(null);
    try {
      const user = await platformApi.login({
        email,
        password,
        twoFactorCode: twoFactorCode || undefined,
      });
      setAdmin(user);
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
        isAr ? 'أدخل بريداً إلكترونياً صالحاً.' : 'Please enter a valid email address.',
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
            ? 'إذا كان هذا البريد مؤهلاً، فسيتم إرسال تعليمات إعادة تعيين كلمة المرور.'
            : 'If this email is eligible, password reset instructions will be sent.'),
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
    const trimmedTimeZone = timeZoneId.trim();

    if (!trimmedName || !trimmedSlug) {
      setError(isAr ? 'اسم المتجر والرابط المختصر مطلوبان.' : 'Store name and slug are required.');
      return;
    }
    if (!trimmedCurrency || trimmedCurrency.length !== 3) {
      setError(isAr ? 'رمز العملة يجب أن يكون 3 أحرف.' : 'Currency code must be 3 characters.');
      return;
    }
    if (!trimmedTimeZone) {
      setError(isAr ? 'المنطقة الزمنية مطلوبة.' : 'TimeZoneId is required.');
      return;
    }

    setCreatingStore(true);
    try {
      const created = await platformApi.createStore({
        name: trimmedName,
        slug: trimmedSlug,
        storeType,
        currencyCode: trimmedCurrency,
        timeZoneId: trimmedTimeZone,
        deliveryEnabled,
        pickupEnabled: storeType === StoreType.OnlineOnly ? false : pickupEnabled,
      });
      setSelectedStoreId(created.id);
      setEditStoreType(null);
      setStoreName('');
      setStoreSlug('');
      setStatusMsg(
        isAr
          ? `تم إنشاء المتجر (${created.name}) بحالة بانتظار الاعتماد. الخطوة التالية: اعتماد المتجر.`
          : `Store "${created.name}" created in Pending Approval status. Next: approve the store.`,
      );
      await refreshAll(created.id);
    } catch (err) {
      setError(err as ApiError);
    } finally {
      setCreatingStore(false);
    }
  };

  const executeLifecycleAction = async () => {
    if (!lifecycleConfirm || !storeDetails) return;
    setError(null);
    setStatusMsg(null);
    setLifecycleBusy(true);
    try {
      if (lifecycleConfirm === 'approve') {
        await platformApi.approveStore(storeDetails.id);
        setStatusMsg(isAr ? 'تم اعتماد/تفعيل المتجر بنجاح.' : 'Store approved and activated.');
      } else if (lifecycleConfirm === 'suspend') {
        await platformApi.suspendStore(storeDetails.id);
        setStatusMsg(isAr ? 'تم تعليق المتجر.' : 'Store suspended.');
      } else {
        await platformApi.rejectStore(storeDetails.id);
        setStatusMsg(
          isAr
            ? 'تم رفض المتجر وإلغاء أي دعوات معلقة مرتبطة به.'
            : 'Store rejected and any pending invitations revoked.',
        );
      }
      setLifecycleConfirm(null);
      await refreshAll(storeDetails.id);
    } catch (err) {
      setError(err as ApiError);
    } finally {
      setLifecycleBusy(false);
    }
  };

  const handleInviteMerchant = async (e: FormEvent) => {
    e.preventDefault();
    if (!storeDetails) return;
    setError(null);
    setStatusMsg(null);

    const trimmed = inviteEmail.trim();
    if (!trimmed || !/^[^\s@]+@[^\s@]+\.[^\s@]+$/.test(trimmed)) {
      setError(isAr ? 'أدخل بريداً إلكترونياً صالحاً للتاجر.' : 'Enter a valid merchant email.');
      return;
    }

    setInviting(true);
    try {
      const inv = await platformApi.inviteMerchantOwner(storeDetails.id, { email: trimmed });
      setInviteEmail('');
      setStatusMsg(
        isAr
          ? `تم إنشاء دعوة التاجر للبريد ${inv.intendedEmail} وجدولة إرسالها عبر البريد.`
          : `Merchant invitation queued for ${inv.intendedEmail}.`,
      );
      await refreshAll(storeDetails.id);
    } catch (err) {
      setError(err as ApiError);
    } finally {
      setInviting(false);
    }
  };

  const handleResendInvitation = async (invitation: PlatformMerchantInvitationDto) => {
    if (!storeDetails) return;
    setError(null);
    setStatusMsg(null);
    setInvitationActionId(invitation.id);
    try {
      await platformApi.resendMerchantInvitation(storeDetails.id, invitation.id);
      setStatusMsg(
        isAr
          ? `تمت إعادة إرسال الدعوة إلى ${invitation.intendedEmail}.`
          : `Invitation resent to ${invitation.intendedEmail}.`,
      );
      await refreshAll(storeDetails.id);
    } catch (err) {
      setError(err as ApiError);
    } finally {
      setInvitationActionId(null);
    }
  };

  const executeRevokeInvitation = async () => {
    if (!storeDetails || !revokeConfirm) return;
    setError(null);
    setStatusMsg(null);
    setInvitationActionId(revokeConfirm.id);
    try {
      await platformApi.revokeMerchantInvitation(storeDetails.id, revokeConfirm.id);
      setStatusMsg(
        isAr
          ? `تم إلغاء دعوة ${revokeConfirm.intendedEmail}.`
          : `Invitation for ${revokeConfirm.intendedEmail} revoked.`,
      );
      setRevokeConfirm(null);
      await refreshAll(storeDetails.id);
    } catch (err) {
      setError(err as ApiError);
    } finally {
      setInvitationActionId(null);
    }
  };

  const executeDeactivateMerchant = async () => {
    if (!storeDetails || !deactivateConfirm) return;
    setError(null);
    setStatusMsg(null);
    setDeactivateBusy(true);
    try {
      await platformApi.deactivateUser(deactivateConfirm.userId);
      setStatusMsg(
        isAr
          ? `تم تعطيل حساب التاجر ${deactivateConfirm.email}.`
          : `Merchant account ${deactivateConfirm.email} deactivated.`,
      );
      setDeactivateConfirm(null);
      await refreshAll(storeDetails.id);
    } catch (err) {
      setError(err as ApiError);
    } finally {
      setDeactivateBusy(false);
    }
  };

  const handleCopyStoreId = async (id: string) => {
    try {
      await navigator.clipboard.writeText(id);
      setCopiedId(true);
      window.setTimeout(() => setCopiedId(false), 1800);
    } catch {
      // Clipboard may be unavailable in restricted contexts.
    }
  };

  if (!admin) {
    return (
      <main className="mx-auto max-w-md px-4 py-10">
        <Card>
          <CardHeader>
            <CardTitle className="flex items-center gap-2 text-lg">
              <ShieldCheck className="size-4 text-primary" aria-hidden="true" />
              <span>
                {authMode === 'forgot'
                  ? isAr
                    ? 'إعادة تعيين كلمة مرور المنصة'
                    : 'Platform Password Reset'
                  : isAr
                    ? 'دخول إدارة المنصة'
                    : 'Platform Admin Sign In'}
              </span>
            </CardTitle>
            <CardDescription>
              {isAr
                ? 'يتطلب هذا القسم صلاحية PlatformAdmin والمصادقة الثنائية TOTP.'
                : 'Requires PlatformAdmin role and TOTP multi-factor verification.'}
            </CardDescription>
          </CardHeader>
          <CardContent className="space-y-4">
            {authMode === 'login' ? (
              <>
                <ApiErrorBanner error={error} />
                <form onSubmit={handleLogin} className="space-y-4">
                  <div className="space-y-1.5">
                    <Label htmlFor="platEmail">{isAr ? 'البريد الإلكتروني' : 'Email'}</Label>
                    <Input
                      id="platEmail"
                      type="email"
                      dir="ltr"
                      value={email}
                      onChange={e => setEmail(e.target.value)}
                      required
                    />
                  </div>
                  <div className="space-y-1.5">
                    <Label htmlFor="platPass">{isAr ? 'كلمة المرور' : 'Password'}</Label>
                    <PasswordInput
                      id="platPass"
                      dir="ltr"
                      value={password}
                      onChange={e => setPassword(e.target.value)}
                      required
                    />
                  </div>
                  <div className="space-y-1.5">
                    <Label htmlFor="platTotp">{isAr ? 'رمز المصادقة (TOTP)' : 'TOTP Code'}</Label>
                    <Input
                      id="platTotp"
                      dir="ltr"
                      value={twoFactorCode}
                      onChange={e => setTwoFactorCode(e.target.value)}
                      placeholder="123456"
                    />
                  </div>
                  <Button type="submit" effect="specular" className="w-full">
                    {isAr ? 'دخول إدارة المنصة' : 'Sign In to Platform'}
                  </Button>
                </form>
                <div className="text-center">
                  <button
                    type="button"
                    onClick={() => {
                      setError(null);
                      setForgotError(null);
                      setForgotSubmitted(false);
                      setForgotMessage(null);
                      setAuthMode('forgot');
                    }}
                    className="text-xs font-medium text-primary underline underline-offset-4 hover:text-primary/80"
                  >
                    {isAr ? 'نسيت كلمة المرور؟' : 'Forgot password?'}
                  </button>
                </div>
              </>
            ) : (
              <>
                <ApiErrorBanner error={forgotError} />
                {forgotSubmitted && forgotMessage ? (
                  <div className="space-y-3 rounded-[var(--radius-control)] border border-emerald-500/40 bg-[var(--ok-bg)] p-3 text-sm text-[var(--ok-ink)]">
                    <div className="flex items-start gap-2">
                      <CheckCircle2 className="mt-0.5 size-4 shrink-0" aria-hidden="true" />
                      <span>{forgotMessage}</span>
                    </div>
                  </div>
                ) : null}
                <form onSubmit={handleForgotPassword} noValidate className="space-y-4">
                  <div className="space-y-1.5">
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
                  <Button type="submit" effect="specular" className="w-full" disabled={forgotLoading}>
                    {forgotLoading
                      ? isAr
                        ? 'جارٍ الإرسال...'
                        : 'Sending...'
                      : isAr
                        ? 'إرسال رابط إعادة التعيين'
                        : 'Send Reset Link'}
                  </Button>
                </form>
                <div className="text-center">
                  <button
                    type="button"
                    onClick={() => {
                      setForgotError(null);
                      setAuthMode('login');
                    }}
                    className="text-xs font-medium text-muted-foreground underline underline-offset-4 hover:text-foreground"
                  >
                    {isAr ? 'العودة لتسجيل الدخول' : 'Back to Sign In'}
                  </button>
                </div>
              </>
            )}
          </CardContent>
        </Card>
      </main>
    );
  }

  if (admin.mfaRequiredForPlatformAccess) {
    const handleBeginMfa = async (e: FormEvent) => {
      e.preventDefault();
      setError(null);
      setMfaBusy(true);
      try {
        const res = await platformApi.setupTwoFactor({ currentPassword: mfaCurrentPassword });
        setMfaCurrentPassword('');
        setMfaSetup({ sharedKey: res.sharedKey, authenticatorUri: res.authenticatorUri });
      } catch (err) {
        setError(err as ApiError);
      } finally {
        setMfaBusy(false);
      }
    };

    const handleEnableMfa = async (e: FormEvent) => {
      e.preventDefault();
      setError(null);
      setMfaBusy(true);
      try {
        const res = await platformApi.enableTwoFactor({ code: mfaCode.trim() });
        setMfaRecoveryCodes(res.recoveryCodes);
        setMfaCode('');
        const refreshed = await platformApi.me();
        setAdmin(refreshed);
      } catch (err) {
        setError(err as ApiError);
      } finally {
        setMfaBusy(false);
      }
    };

    return (
      <main className="mx-auto max-w-lg px-4 py-10">
        <Card>
          <CardHeader>
            <CardTitle className="flex items-center gap-2 text-lg">
              <ShieldCheck className="size-4 text-primary" aria-hidden="true" />
              <span>{isAr ? 'تفعيل المصادقة الثنائية (TOTP) للمنصة' : 'Platform Admin MFA Enrollment'}</span>
            </CardTitle>
            <CardDescription>
              {isAr
                ? 'حساب PlatformAdmin يتطلب تفعيل TOTP قبل الوصول إلى لوحة التحكم.'
                : 'PlatformAdmin accounts must enroll TOTP MFA before accessing the console.'}
            </CardDescription>
          </CardHeader>
          <CardContent className="space-y-4">
            <ApiErrorBanner error={error} />
            {mfaRecoveryCodes ? (
              <div className="space-y-3 rounded-[var(--radius-control)] border border-emerald-500/40 bg-[var(--ok-bg)] p-3 text-xs text-[var(--ok-ink)]">
                <p className="font-semibold">
                  {isAr ? 'تم تفعيل TOTP. احفظ رموز الاسترداد:' : 'MFA enabled. Save your recovery codes:'}
                </p>
                <div dir="ltr" className="grid grid-cols-2 gap-1 font-mono">
                  {mfaRecoveryCodes.map(c => (
                    <span key={c}>{c}</span>
                  ))}
                </div>
              </div>
            ) : !mfaSetup ? (
              <form onSubmit={handleBeginMfa} className="space-y-4">
                <div className="space-y-1.5">
                  <Label htmlFor="mfaCurrPass">{isAr ? 'كلمة المرور الحالية' : 'Current Password'}</Label>
                  <PasswordInput
                    id="mfaCurrPass"
                    dir="ltr"
                    value={mfaCurrentPassword}
                    onChange={e => setMfaCurrentPassword(e.target.value)}
                    required
                  />
                </div>
                <Button type="submit" effect="specular" className="w-full" disabled={mfaBusy}>
                  {isAr ? 'بدء إعداد TOTP' : 'Begin TOTP Setup'}
                </Button>
              </form>
            ) : (
              <form onSubmit={handleEnableMfa} className="space-y-4">
                <div className="space-y-1.5 rounded-[var(--radius-control)] border border-border bg-muted/40 p-3 text-xs">
                  <p className="font-semibold">{isAr ? 'المفتاح السري لتطبيق المصادقة:' : 'Authenticator Shared Key:'}</p>
                  <p dir="ltr" className="break-all font-mono text-foreground">{mfaSetup.sharedKey}</p>
                </div>
                <div className="space-y-1.5">
                  <Label htmlFor="mfaVerifyCode">{isAr ? 'رمز التحقق (6 أرقام)' : 'Verification Code (6 digits)'}</Label>
                  <Input
                    id="mfaVerifyCode"
                    dir="ltr"
                    value={mfaCode}
                    onChange={e => setMfaCode(e.target.value)}
                    placeholder="123456"
                    required
                  />
                </div>
                <Button type="submit" effect="specular" className="w-full" disabled={mfaBusy}>
                  {isAr ? 'تأكيد وتفعيل MFA' : 'Verify & Enable MFA'}
                </Button>
              </form>
            )}
            <Button
              type="button"
              variant="outline"
              size="sm"
              className="w-full"
              onClick={() => platformApi.logout().then(() => setAdmin(null))}
            >
              {isAr ? 'تسجيل الخروج' : 'Sign Out'}
            </Button>
          </CardContent>
        </Card>
      </main>
    );
  }

  const totalPages = storesPage ? Math.max(1, Math.ceil(storesPage.totalCount / storesPage.pageSize)) : 1;
  const canApprove = storeDetails?.status === 1 || storeDetails?.status === 3;
  const canSuspend = storeDetails?.status === 2;
  const canReject = storeDetails?.status === 1;
  const canInviteMerchant = storeDetails?.status === 2;

  return (
    <main className="mx-auto max-w-7xl space-y-6 px-4 py-6 sm:px-6 lg:px-8">
      <div className="flex flex-wrap items-center justify-between gap-3">
        <div>
          <h1 className="text-2xl font-bold text-foreground">
            {isAr ? 'وحدة تحكم إدارة المنصة' : 'Platform Admin Console'}
          </h1>
          <p className="text-sm text-muted-foreground">
            {isAr
              ? 'إدارة المتاجر، مراجعة دورة الاعتماد، ودعوة ملاك المتاجر بأمان.'
              : 'Manage stores, lifecycle approvals, and secure Merchant Owner invitations.'}
          </p>
        </div>
        <div className="flex flex-wrap items-center gap-2">
          <Badge variant="outline">
            <bdi dir="ltr">{admin.email}</bdi>
          </Badge>
          <Button
            type="button"
            variant="outline"
            size="sm"
            onClick={() => void refreshAll()}
            disabled={overviewLoading || storesLoading}
          >
            <RefreshCw className="size-3.5" aria-hidden="true" />
            <span>{isAr ? 'تحديث' : 'Refresh'}</span>
          </Button>
          <Button variant="outline" size="sm" onClick={() => platformApi.logout().then(() => setAdmin(null))}>
            {isAr ? 'تسجيل الخروج' : 'Sign Out'}
          </Button>
        </div>
      </div>

      <ApiErrorBanner error={error} />

      {statusMsg && (
        <div className="flex items-start gap-2 rounded-[var(--radius-control)] border border-emerald-500/40 bg-[var(--ok-bg)] p-3 text-sm text-[var(--ok-ink)]">
          <CheckCircle2 className="mt-0.5 size-4 shrink-0" aria-hidden="true" />
          <span>{statusMsg}</span>
        </div>
      )}

      {/* 1. Dashboard Overview Metrics */}
      <section aria-label={isAr ? 'ملخص المنصة' : 'Platform Overview'}>
        {overviewLoading && !overview ? (
          <div className="grid grid-cols-2 gap-3 sm:grid-cols-4">
            {Array.from({ length: 4 }).map((_, i) => (
              <Skeleton key={i} className="h-20 w-full" />
            ))}
          </div>
        ) : overview ? (
          <div className="grid grid-cols-2 gap-3 sm:grid-cols-4">
            <Card>
              <CardContent className="p-4">
                <p className="text-xs text-muted-foreground">{isAr ? 'إجمالي المتاجر' : 'Total Stores'}</p>
                <p className="mt-1 text-2xl font-bold tabular-nums">{formatNumber(overview.totalStores, locale)}</p>
              </CardContent>
            </Card>
            <Card>
              <CardContent className="p-4">
                <p className="text-xs text-muted-foreground">{isAr ? 'المتاجر النشطة' : 'Active Stores'}</p>
                <p className="mt-1 text-2xl font-bold tabular-nums text-[var(--ok-ink)]">
                  {formatNumber(overview.activeStores, locale)}
                </p>
              </CardContent>
            </Card>
            <Card>
              <CardContent className="p-4">
                <p className="text-xs text-muted-foreground">{isAr ? 'بانتظار الاعتماد' : 'Pending Approval'}</p>
                <p className="mt-1 text-2xl font-bold tabular-nums text-[var(--warn-ink)]">
                  {formatNumber(overview.pendingApprovalStores, locale)}
                </p>
              </CardContent>
            </Card>
            <Card>
              <CardContent className="p-4">
                <p className="text-xs text-muted-foreground">{isAr ? 'دعوات معلّقة' : 'Pending Invitations'}</p>
                <p className="mt-1 text-2xl font-bold tabular-nums">
                  {formatNumber(overview.pendingInvitations, locale)}
                </p>
              </CardContent>
            </Card>
            <Card>
              <CardContent className="p-4">
                <p className="text-xs text-muted-foreground">{isAr ? 'متاجر معلّقة' : 'Suspended Stores'}</p>
                <p className="mt-1 text-xl font-semibold tabular-nums">
                  {formatNumber(overview.suspendedStores, locale)}
                </p>
              </CardContent>
            </Card>
            <Card>
              <CardContent className="p-4">
                <p className="text-xs text-muted-foreground">{isAr ? 'متاجر مرفوضة' : 'Rejected Stores'}</p>
                <p className="mt-1 text-xl font-semibold tabular-nums">
                  {formatNumber(overview.rejectedStores, locale)}
                </p>
              </CardContent>
            </Card>
            <Card>
              <CardContent className="p-4">
                <p className="text-xs text-muted-foreground">{isAr ? 'إجمالي المنتجات' : 'Total Products'}</p>
                <p className="mt-1 text-xl font-semibold tabular-nums">
                  {formatNumber(overview.totalProducts, locale)}
                </p>
              </CardContent>
            </Card>
            <Card>
              <CardContent className="p-4">
                <p className="text-xs text-muted-foreground">
                  {isAr ? 'متاجر بلا تاجر نشط' : 'Without Active Merchant'}
                </p>
                <p className="mt-1 text-xl font-semibold tabular-nums">
                  {formatNumber(overview.storesWithoutActiveMerchantOwner, locale)}
                </p>
              </CardContent>
            </Card>
          </div>
        ) : null}
      </section>

      {/* 2. Store Management Directory */}
      <Card>
        <CardHeader>
          <CardTitle className="flex items-center gap-2 text-base">
            <StoreIcon className="size-4 text-primary" aria-hidden="true" />
            <span>{isAr ? 'دليل المتاجر' : 'Store Management Directory'}</span>
          </CardTitle>
          <CardDescription>
            {isAr
              ? 'ابحث وصفّ المتاجر واختر متجراً لإدارة حالته وملاك المتجر المرتبطين به.'
              : 'Search, filter, and select any store to manage lifecycle and merchant invitations.'}
          </CardDescription>
        </CardHeader>
        <CardContent className="space-y-4">
          <div className="grid grid-cols-1 gap-3 sm:grid-cols-2 lg:grid-cols-4">
            <div className="space-y-1">
              <Label htmlFor="storeSearch">{isAr ? 'بحث' : 'Search'}</Label>
              <Input
                id="storeSearch"
                value={searchTerm}
                onChange={e => {
                  setSearchTerm(e.target.value);
                  setPage(1);
                }}
                placeholder={isAr ? 'الاسم، الرابط، البريد، أو المعرف' : 'Name, slug, email, or ID'}
              />
            </div>
            <div className="space-y-1">
              <Label htmlFor="storeStatusFilter">{isAr ? 'الحالة' : 'Status'}</Label>
              <Select
                value={statusFilter}
                onValueChange={v => {
                  setStatusFilter(v);
                  setPage(1);
                }}
              >
                <SelectTrigger id="storeStatusFilter" className="w-full" aria-label={isAr ? 'تصفية الحالة' : 'Filter by status'}>
                  <SelectValue />
                </SelectTrigger>
                <SelectContent>
                  <SelectItem value="all">{isAr ? 'الكل' : 'All Statuses'}</SelectItem>
                  <SelectItem value="1">{isAr ? 'بانتظار الاعتماد' : 'Pending Approval'}</SelectItem>
                  <SelectItem value="2">{isAr ? 'نشط' : 'Active'}</SelectItem>
                  <SelectItem value="3">{isAr ? 'معلّق' : 'Suspended'}</SelectItem>
                  <SelectItem value="4">{isAr ? 'مرفوض' : 'Rejected'}</SelectItem>
                </SelectContent>
              </Select>
            </div>
            <div className="space-y-1">
              <Label htmlFor="storeTypeFilter">{isAr ? 'النوع' : 'Type'}</Label>
              <Select
                value={typeFilter}
                onValueChange={v => {
                  setTypeFilter(v);
                  setPage(1);
                }}
              >
                <SelectTrigger id="storeTypeFilter" className="w-full" aria-label={isAr ? 'تصفية النوع' : 'Filter by type'}>
                  <SelectValue />
                </SelectTrigger>
                <SelectContent>
                  <SelectItem value="all">{isAr ? 'الكل' : 'All Types'}</SelectItem>
                  <SelectItem value={String(StoreType.Physical)}>{isAr ? 'متجر فعلي' : 'Physical'}</SelectItem>
                  <SelectItem value={String(StoreType.OnlineOnly)}>{isAr ? 'إلكتروني فقط' : 'OnlineOnly'}</SelectItem>
                </SelectContent>
              </Select>
            </div>
            <div className="space-y-1">
              <Label htmlFor="storeSort">{isAr ? 'الترتيب' : 'Sort'}</Label>
              <Select
                value={sortBy}
                onValueChange={v => {
                  setSortBy(v as NonNullable<PlatformStoreListQuery['sort']>);
                  setPage(1);
                }}
              >
                <SelectTrigger id="storeSort" className="w-full" aria-label={isAr ? 'ترتيب المتاجر' : 'Sort stores'}>
                  <SelectValue />
                </SelectTrigger>
                <SelectContent>
                  <SelectItem value="created_desc">{isAr ? 'الأحدث أولاً' : 'Newest First'}</SelectItem>
                  <SelectItem value="created_asc">{isAr ? 'الأقدم أولاً' : 'Oldest First'}</SelectItem>
                  <SelectItem value="name_asc">{isAr ? 'الاسم (أ-ي)' : 'Name (A-Z)'}</SelectItem>
                  <SelectItem value="name_desc">{isAr ? 'الاسم (ي-أ)' : 'Name (Z-A)'}</SelectItem>
                  <SelectItem value="status_asc">{isAr ? 'حسب الحالة' : 'By Status'}</SelectItem>
                </SelectContent>
              </Select>
            </div>
          </div>

          {storesLoading && !storesPage ? (
            <Skeleton className="h-36 w-full" />
          ) : !storesPage || storesPage.items.length === 0 ? (
            <div className="rounded-[var(--radius-control)] border border-dashed border-border p-6 text-center text-sm">
              <p className="font-medium text-foreground">
                {isAr ? 'لا توجد متاجر مطابقة' : 'No matching stores'}
              </p>
              <p className="mt-1 text-xs text-muted-foreground">
                {isAr
                  ? 'جرّب تغيير معايير البحث أو أنشئ متجراً جديداً أدناه.'
                  : 'Adjust search filters or create a new store below.'}
              </p>
            </div>
          ) : (
            <>
              <div className="hidden overflow-x-auto md:block">
                <table className="w-full border-collapse text-start text-sm">
                  <thead>
                    <tr className="border-b border-border text-xs text-muted-foreground">
                      <th className="py-2 pe-3 text-start font-medium">{isAr ? 'المتجر' : 'Store'}</th>
                      <th className="py-2 pe-3 text-start font-medium">{isAr ? 'الرابط' : 'Slug'}</th>
                      <th className="py-2 pe-3 text-start font-medium">{isAr ? 'النوع' : 'Type'}</th>
                      <th className="py-2 pe-3 text-start font-medium">{isAr ? 'العملة' : 'Currency'}</th>
                      <th className="py-2 pe-3 text-start font-medium">{isAr ? 'الحالة' : 'Status'}</th>
                      <th className="py-2 pe-3 text-start font-medium">{isAr ? 'التاجر' : 'Merchant Owner'}</th>
                      <th className="py-2 pe-3 text-start font-medium">{isAr ? 'المنتجات' : 'Products'}</th>
                      <th className="py-2 pe-3 text-start font-medium">{isAr ? 'تاريخ الإنشاء' : 'Created'}</th>
                      <th className="py-2 text-end font-medium">{isAr ? 'إجراء' : 'Action'}</th>
                    </tr>
                  </thead>
                  <tbody>
                    {storesPage.items.map(s => (
                      <tr
                        key={s.id}
                        className={`border-b border-border/60 ${
                          selectedStoreId === s.id ? 'bg-primary/5' : ''
                        }`}
                      >
                        <td className="py-2.5 pe-3 font-medium">{s.name}</td>
                        <td className="py-2.5 pe-3 text-xs">
                          <bdi dir="ltr">{s.slug}</bdi>
                        </td>
                        <td className="py-2.5 pe-3 text-xs">
                          {s.storeType === StoreType.OnlineOnly
                            ? isAr
                              ? 'إلكتروني'
                              : 'OnlineOnly'
                            : isAr
                              ? 'فعلي'
                              : 'Physical'}
                        </td>
                        <td className="py-2.5 pe-3 text-xs">
                          <bdi dir="ltr">{s.currencyCode}</bdi>
                        </td>
                        <td className="py-2.5 pe-3">
                          <Badge variant={s.status === 2 ? 'success' : s.status === 4 ? 'destructive' : 'warning'}>
                            {getPlatformStoreStatusLabel(s.status, isAr)}
                          </Badge>
                        </td>
                        <td className="py-2.5 pe-3 text-xs">
                          {s.primaryMerchantEmail ? (
                            <bdi dir="ltr">{s.primaryMerchantEmail}</bdi>
                          ) : (
                            <span className="text-muted-foreground">
                              {isAr ? 'غير معيّن' : 'Unassigned'}
                            </span>
                          )}
                        </td>
                        <td className="py-2.5 pe-3 tabular-nums">
                          {formatNumber(s.productCount, locale)}
                        </td>
                        <td className="py-2.5 pe-3 text-xs tabular-nums">
                          {formatDateTime(new Date(s.createdAtUtc), locale)}
                        </td>
                        <td className="py-2.5 text-end">
                          <Button
                            type="button"
                            size="sm"
                            variant={selectedStoreId === s.id ? 'default' : 'outline'}
                            onClick={() => setSelectedStoreId(s.id)}
                          >
                            {isAr ? 'إدارة' : 'Manage'}
                          </Button>
                        </td>
                      </tr>
                    ))}
                  </tbody>
                </table>
              </div>

              <div className="space-y-3 md:hidden">
                {storesPage.items.map(s => (
                  <div
                    key={s.id}
                    className="space-y-2 rounded-[var(--radius-control)] border border-border p-3 text-sm"
                  >
                    <div className="flex items-center justify-between gap-2">
                      <span className="font-semibold">{s.name}</span>
                      <Badge variant={s.status === 2 ? 'success' : s.status === 4 ? 'destructive' : 'warning'}>
                        {getPlatformStoreStatusLabel(s.status, isAr)}
                      </Badge>
                    </div>
                    <p className="text-xs text-muted-foreground">
                      <bdi dir="ltr">{s.slug}</bdi> · <bdi dir="ltr">{s.currencyCode}</bdi> ·{' '}
                      {formatNumber(s.productCount, locale)} {isAr ? 'منتج' : 'products'}
                    </p>
                    <Button
                      type="button"
                      size="sm"
                      variant={selectedStoreId === s.id ? 'default' : 'outline'}
                      className="w-full"
                      onClick={() => setSelectedStoreId(s.id)}
                    >
                      {isAr ? 'إدارة المتجر' : 'Manage Store'}
                    </Button>
                  </div>
                ))}
              </div>

              <div className="flex items-center justify-between gap-2 pt-2 text-xs text-muted-foreground">
                <span>
                  {isAr
                    ? `صفحة ${formatNumber(page, locale)} من ${formatNumber(totalPages, locale)} (الإجمالي ${formatNumber(storesPage.totalCount, locale)})`
                    : `Page ${formatNumber(page, locale)} of ${formatNumber(totalPages, locale)} (Total ${formatNumber(storesPage.totalCount, locale)})`}
                </span>
                <div className="flex gap-2">
                  <Button
                    type="button"
                    size="sm"
                    variant="outline"
                    disabled={page <= 1 || storesLoading}
                    onClick={() => setPage(p => Math.max(1, p - 1))}
                  >
                    {isAr ? 'السابق' : 'Previous'}
                  </Button>
                  <Button
                    type="button"
                    size="sm"
                    variant="outline"
                    disabled={page >= totalPages || storesLoading}
                    onClick={() => setPage(p => p + 1)}
                  >
                    {isAr ? 'التالي' : 'Next'}
                  </Button>
                </div>
              </div>
            </>
          )}
        </CardContent>
      </Card>

      {/* 3. Selected Store Details, Lifecycle & Merchant Invitations */}
      {selectedStoreId && (
        <div className="grid grid-cols-1 gap-6 lg:grid-cols-2">
          <Card>
            <CardHeader>
              <CardTitle className="text-base">
                {isAr ? 'تفاصيل المتجر ودورة الحياة' : 'Store Details & Lifecycle'}
              </CardTitle>
              <CardDescription>
                {isAr
                  ? 'مراجعة الإعدادات وتنفيذ انتقالات الحالة المعتمدة من الخادم.'
                  : 'Inspect configuration and run validated store lifecycle transitions.'}
              </CardDescription>
            </CardHeader>
            <CardContent className="space-y-4">
              {detailsLoading && !storeDetails ? (
                <Skeleton className="h-44 w-full" />
              ) : storeDetails ? (
                <>
                  <div className="space-y-2 rounded-[var(--radius-control)] border border-border/70 bg-muted/30 p-3 text-sm">
                    <div className="flex flex-wrap items-center justify-between gap-2">
                      <span className="font-semibold">{storeDetails.name}</span>
                      <Badge
                        variant={
                          storeDetails.status === 2
                            ? 'success'
                            : storeDetails.status === 4
                              ? 'destructive'
                              : 'warning'
                        }
                      >
                        {getPlatformStoreStatusLabel(storeDetails.status, isAr)}
                      </Badge>
                    </div>
                    <div className="flex flex-wrap items-center gap-2 text-xs text-muted-foreground">
                      <span>
                        {isAr ? 'المعرّف:' : 'ID:'} <bdi dir="ltr">{storeDetails.id}</bdi>
                      </span>
                      <Button
                        type="button"
                        variant="ghost"
                        size="sm"
                        className="h-6 px-2 text-xs"
                        onClick={() => void handleCopyStoreId(storeDetails.id)}
                      >
                        <Copy className="size-3" aria-hidden="true" />
                        <span>{copiedId ? (isAr ? 'تم النسخ' : 'Copied') : isAr ? 'نسخ' : 'Copy'}</span>
                      </Button>
                    </div>
                    <p className="text-xs text-muted-foreground">
                      {isAr ? 'الرابط:' : 'Slug:'} <bdi dir="ltr">{storeDetails.slug}</bdi> ·{' '}
                      {isAr ? 'العملة:' : 'Currency:'}{' '}
                      <bdi dir="ltr">{storeDetails.currencyCode}</bdi> ·{' '}
                      {isAr ? 'المنطقة الزمنية:' : 'Timezone:'}{' '}
                      <bdi dir="ltr">{storeDetails.timeZoneId}</bdi>
                    </p>
                    <p className="text-xs text-muted-foreground">
                      {isAr ? 'التصنيفات:' : 'Categories:'}{' '}
                      <span className="tabular-nums">{formatNumber(storeDetails.categoryCount, locale)}</span>{' '}
                      · {isAr ? 'المنتجات:' : 'Products:'}{' '}
                      <span className="tabular-nums">{formatNumber(storeDetails.productCount, locale)}</span>
                    </p>
                    <div className="flex flex-wrap gap-2 pt-1">
                      <a
                        href={`/s/${encodeURIComponent(storeDetails.slug)}`}
                        className="inline-flex items-center gap-1 text-xs font-medium text-primary underline underline-offset-4"
                      >
                        <span>{isAr ? 'فتح الواجهة العامة' : 'Open Storefront'}</span>
                        <ExternalLink className="size-3" aria-hidden="true" />
                      </a>
                      <a
                        href={`/s/${encodeURIComponent(storeDetails.slug)}/merchant`}
                        className="inline-flex items-center gap-1 text-xs font-medium text-primary underline underline-offset-4"
                      >
                        <span>{isAr ? 'بوابة التاجر' : 'Merchant Workspace'}</span>
                        <ExternalLink className="size-3" aria-hidden="true" />
                      </a>
                    </div>
                  </div>

                  <div className="flex flex-wrap gap-2">
                    <Button
                      type="button"
                      size="sm"
                      disabled={!canApprove || lifecycleBusy}
                      onClick={() => setLifecycleConfirm('approve')}
                    >
                      {storeDetails.status === 3
                        ? isAr
                          ? 'إعادة تفعيل المتجر'
                          : 'Reactivate Store'
                        : isAr
                          ? 'اعتماد المتجر'
                          : 'Approve Store'}
                    </Button>
                    <Button
                      type="button"
                      size="sm"
                      variant="outline"
                      disabled={!canSuspend || lifecycleBusy}
                      onClick={() => setLifecycleConfirm('suspend')}
                    >
                      {isAr ? 'تعليق المتجر' : 'Suspend Store'}
                    </Button>
                    <Button
                      type="button"
                      size="sm"
                      variant="destructive"
                      disabled={!canReject || lifecycleBusy}
                      onClick={() => setLifecycleConfirm('reject')}
                    >
                      {isAr ? 'رفض المتجر' : 'Reject Store'}
                    </Button>
                  </div>

                  <div className="space-y-2 border-t border-border/70 pt-3">
                    <Label htmlFor="editStoreType">
                      {isAr ? 'تعديل نوع المتجر' : 'Change Store Type'}
                    </Label>
                    <div className="flex flex-col gap-2 sm:flex-row sm:items-center">
                      <Select
                        value={String(editStoreType ?? storeDetails.storeType)}
                        onValueChange={v => setEditStoreType(Number(v) as StoreType)}
                      >
                        <SelectTrigger
                          id="editStoreType"
                          className="w-full"
                          aria-label={isAr ? 'تعديل نوع المتجر' : 'Change Store Type'}
                        >
                          <SelectValue />
                        </SelectTrigger>
                        <SelectContent>
                          <SelectItem value={String(StoreType.Physical)}>
                            {isAr ? 'متجر فعلي (Physical)' : 'Physical'}
                          </SelectItem>
                          <SelectItem value={String(StoreType.OnlineOnly)}>
                            {isAr ? 'إلكتروني فقط (OnlineOnly)' : 'OnlineOnly'}
                          </SelectItem>
                        </SelectContent>
                      </Select>
                      <Button
                        type="button"
                        size="sm"
                        variant="outline"
                        disabled={
                          updatingStoreType ||
                          (editStoreType ?? storeDetails.storeType) === storeDetails.storeType
                        }
                        onClick={async () => {
                          const targetType = editStoreType ?? storeDetails.storeType;
                          setError(null);
                          setStatusMsg(null);
                          setUpdatingStoreType(true);
                          try {
                            const updated = await platformApi.updateStore(storeDetails.id, {
                              storeType: targetType,
                            });
                            setStoreDetails(updated);
                            setEditStoreType(null);
                            setStatusMsg(
                              isAr
                                ? `تم تحديث نوع المتجر إلى ${targetType === StoreType.OnlineOnly ? 'إلكتروني فقط' : 'فعلي'}.`
                                : `Store type updated to ${targetType === StoreType.OnlineOnly ? 'OnlineOnly' : 'Physical'}.`,
                            );
                            await refreshAll(storeDetails.id);
                          } catch (err) {
                            setError(err as ApiError);
                          } finally {
                            setUpdatingStoreType(false);
                          }
                        }}
                      >
                        {updatingStoreType
                          ? isAr
                            ? 'جارٍ الحفظ...'
                            : 'Saving...'
                          : isAr
                            ? 'حفظ النوع'
                            : 'Save Type'}
                      </Button>
                    </div>
                  </div>
                </>
              ) : null}
            </CardContent>
          </Card>

          <Card>
            <CardHeader>
              <CardTitle className="flex items-center gap-2 text-base">
                <MailPlus className="size-4 text-primary" aria-hidden="true" />
                <span>{isAr ? 'إدارة ملاك المتجر والدعوات' : 'Merchant Owners & Invitations'}</span>
              </CardTitle>
              <CardDescription>
                {isAr
                  ? 'ادعُ مالك المتجر عبر البريد الإلكتروني ليعيّن كلمة مروره بنفسه بدون تمرير كلمات مرور من الإدارة.'
                  : 'Invite Merchant Owners by email so they set their own credentials through the invitation flow.'}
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

                  <form onSubmit={handleInviteMerchant} className="flex flex-col gap-2 sm:flex-row sm:items-end">
                    <div className="flex-1 space-y-1.5">
                      <Label htmlFor="inviteMerchantEmail">
                        {isAr ? 'بريد مالك المتجر' : 'Merchant Email'}
                      </Label>
                      <Input
                        id="inviteMerchantEmail"
                        type="email"
                        dir="ltr"
                        value={inviteEmail}
                        onChange={e => setInviteEmail(e.target.value)}
                        placeholder="owner@store.example"
                        disabled={!canInviteMerchant || inviting}
                        required
                      />
                    </div>
                    <Button
                      type="submit"
                      effect="specular"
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
                                    onClick={() => void handleResendInvitation(inv)}
                                  >
                                    {isAr ? 'إعادة إرسال' : 'Resend'}
                                  </Button>
                                  <Button
                                    type="button"
                                    size="sm"
                                    variant="destructive"
                                    disabled={invitationActionId === inv.id}
                                    onClick={() => setRevokeConfirm(inv)}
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
                              {m.isActive && (
                                <Button
                                  type="button"
                                  size="sm"
                                  variant="outline"
                                  onClick={() => setDeactivateConfirm(m)}
                                >
                                  <UserMinus className="size-3.5" aria-hidden="true" />
                                  <span>{isAr ? 'تعطيل' : 'Deactivate'}</span>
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
        </div>
      )}

      {/* 4. Create Store Provisioning Form */}
      <Card>
        <CardHeader>
          <CardTitle className="text-base">{isAr ? 'إنشاء متجر جديد' : 'Create Store'}</CardTitle>
          <CardDescription>
            {isAr
              ? 'ينشأ المتجر بحالة بانتظار الاعتماد دون اعتماد تلقائي أو إنشاء تاجر مسبقاً.'
              : 'Creates a store in PendingApproval status without auto-approving or creating users.'}
          </CardDescription>
        </CardHeader>
        <CardContent>
          <form onSubmit={handleCreateStore} className="grid grid-cols-1 gap-4 sm:grid-cols-2 lg:grid-cols-3">
            <div className="space-y-1.5">
              <Label htmlFor="storeName">{isAr ? 'اسم المتجر' : 'Store Name'}</Label>
              <Input
                id="storeName"
                value={storeName}
                onChange={e => setStoreName(e.target.value)}
                required
              />
            </div>
            <div className="space-y-1.5">
              <Label htmlFor="storeSlug">{isAr ? 'الرابط المختصر' : 'Store Slug'}</Label>
              <Input
                id="storeSlug"
                dir="ltr"
                value={storeSlug}
                onChange={e => setStoreSlug(e.target.value)}
                required
              />
            </div>
            <div className="space-y-1.5">
              <Label htmlFor="currencyCode">{isAr ? 'رمز العملة' : 'Currency Code'}</Label>
              <Input
                id="currencyCode"
                dir="ltr"
                value={currencyCode}
                onChange={e => setCurrencyCode(e.target.value)}
                maxLength={3}
                required
              />
            </div>
            <div className="space-y-1.5">
              <Label htmlFor="timeZoneId">{isAr ? 'المنطقة الزمنية (IANA)' : 'TimeZoneId (IANA)'}</Label>
              <Input
                id="timeZoneId"
                dir="ltr"
                value={timeZoneId}
                onChange={e => setTimeZoneId(e.target.value)}
                required
              />
            </div>
            <div className="space-y-1.5">
              <Label htmlFor="storeType">{isAr ? 'نوع المتجر' : 'Store Type'}</Label>
              <Select
                value={String(storeType)}
                onValueChange={v => {
                  const nextType = Number(v) as StoreType;
                  setStoreType(nextType);
                  if (nextType === StoreType.OnlineOnly) {
                    setPickupEnabled(false);
                  }
                }}
              >
                <SelectTrigger id="storeType" className="w-full" aria-label={isAr ? 'نوع المتجر' : 'Store Type'}>
                  <SelectValue />
                </SelectTrigger>
                <SelectContent>
                  <SelectItem value={String(StoreType.Physical)}>
                    {isAr ? 'متجر فعلي (Physical)' : 'Physical'}
                  </SelectItem>
                  <SelectItem value={String(StoreType.OnlineOnly)}>
                    {isAr ? 'إلكتروني فقط (OnlineOnly)' : 'OnlineOnly'}
                  </SelectItem>
                </SelectContent>
              </Select>
            </div>
            <div className="flex flex-wrap items-center gap-4 pt-6 text-sm">
              <label className="flex items-center gap-2">
                <input
                  type="checkbox"
                  checked={deliveryEnabled}
                  onChange={e => setDeliveryEnabled(e.target.checked)}
                />
                <span>{isAr ? 'تفعيل التوصيل' : 'Delivery Enabled'}</span>
              </label>
              <label className="flex items-center gap-2">
                <input
                  type="checkbox"
                  checked={storeType === StoreType.OnlineOnly ? false : pickupEnabled}
                  disabled={storeType === StoreType.OnlineOnly}
                  onChange={e => setPickupEnabled(e.target.checked)}
                />
                <span>{isAr ? 'تفعيل الاستلام' : 'Pickup Enabled'}</span>
              </label>
            </div>
            <div className="sm:col-span-2 lg:col-span-3">
              <Button type="submit" effect="specular" disabled={creatingStore}>
                {creatingStore
                  ? isAr
                    ? 'جارٍ الإنشاء...'
                    : 'Creating Store...'
                  : isAr
                    ? 'إنشاء المتجر'
                    : 'Create Store'}
              </Button>
            </div>
          </form>
        </CardContent>
      </Card>

      {/* Confirmation Dialogs */}
      <Dialog open={lifecycleConfirm !== null} onOpenChange={open => !open && setLifecycleConfirm(null)}>
        <DialogContent>
          <DialogHeader>
            <DialogTitle>
              {lifecycleConfirm === 'approve'
                ? isAr
                  ? 'تأكيد اعتماد / تفعيل المتجر'
                  : 'Confirm Store Approval / Reactivation'
                : lifecycleConfirm === 'suspend'
                  ? isAr
                    ? 'تأكيد تعليق المتجر'
                    : 'Confirm Store Suspension'
                  : isAr
                    ? 'تأكيد رفض المتجر'
                    : 'Confirm Store Rejection'}
            </DialogTitle>
            <DialogDescription>
              {storeDetails ? `${storeDetails.name} (${storeDetails.slug})` : ''}
            </DialogDescription>
          </DialogHeader>
          <DialogFooter>
            <Button
              type="button"
              variant="outline"
              onClick={() => setLifecycleConfirm(null)}
              disabled={lifecycleBusy}
            >
              {isAr ? 'إلغاء' : 'Cancel'}
            </Button>
            <Button
              type="button"
              variant={lifecycleConfirm === 'reject' ? 'destructive' : 'default'}
              onClick={() => void executeLifecycleAction()}
              disabled={lifecycleBusy}
            >
              {isAr ? 'تأكيد' : 'Confirm'}
            </Button>
          </DialogFooter>
        </DialogContent>
      </Dialog>

      <Dialog open={revokeConfirm !== null} onOpenChange={open => !open && setRevokeConfirm(null)}>
        <DialogContent>
          <DialogHeader>
            <DialogTitle>{isAr ? 'تأكيد إلغاء الدعوة' : 'Confirm Invitation Revocation'}</DialogTitle>
            <DialogDescription>
              {revokeConfirm ? revokeConfirm.intendedEmail : ''}
            </DialogDescription>
          </DialogHeader>
          <DialogFooter>
            <Button type="button" variant="outline" onClick={() => setRevokeConfirm(null)}>
              {isAr ? 'تراجع' : 'Cancel'}
            </Button>
            <Button
              type="button"
              variant="destructive"
              disabled={invitationActionId !== null}
              onClick={() => void executeRevokeInvitation()}
            >
              {isAr ? 'إلغاء الدعوة' : 'Revoke Invitation'}
            </Button>
          </DialogFooter>
        </DialogContent>
      </Dialog>

      <Dialog open={deactivateConfirm !== null} onOpenChange={open => !open && setDeactivateConfirm(null)}>
        <DialogContent>
          <DialogHeader>
            <DialogTitle>{isAr ? 'تأكيد تعطيل حساب التاجر' : 'Confirm Account Deactivation'}</DialogTitle>
            <DialogDescription>
              {deactivateConfirm ? `${deactivateConfirm.displayName} (${deactivateConfirm.email})` : ''}
            </DialogDescription>
          </DialogHeader>
          <DialogFooter>
            <Button type="button" variant="outline" onClick={() => setDeactivateConfirm(null)}>
              {isAr ? 'إلغاء' : 'Cancel'}
            </Button>
            <Button
              type="button"
              variant="destructive"
              disabled={deactivateBusy}
              onClick={() => void executeDeactivateMerchant()}
            >
              {isAr ? 'تعطيل الحساب' : 'Deactivate Account'}
            </Button>
          </DialogFooter>
        </DialogContent>
      </Dialog>
    </main>
  );
}
