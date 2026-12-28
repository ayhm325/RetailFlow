import { useCallback, useEffect, useRef, useState, type CSSProperties, type FormEvent } from 'react';
import '@fontsource/readex-pro/arabic-400.css';
import '@fontsource/readex-pro/arabic-500.css';
import '@fontsource/readex-pro/arabic-600.css';
import '@fontsource/readex-pro/arabic-700.css';
import '@fontsource/readex-pro/latin-400.css';
import '@fontsource/readex-pro/latin-500.css';
import '@fontsource/readex-pro/latin-600.css';
import '@fontsource/readex-pro/latin-700.css';
import {
  CheckCircle2,
  History,
  LayoutDashboard,
  LogOut,
  PlusCircle,
  RefreshCw,
  Settings,
  ShieldCheck,
  Store as StoreIcon,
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
import { LanguageToggle } from '@/app/components/header/AppHeaderActions';
import { ApiErrorBanner } from '@/components/shared/ApiErrorBanner';
import PillNav from '@/components/effects/PillNav';
import { Alert, AlertDescription } from '@/components/ui/alert';
import { Button } from '@/components/ui/button';
import { ToastProvider, ToastViewport } from '@/components/ui/toast';
import { useAppPreferences } from '@/lib/app-preferences';
import { PlatformAdminAccessCard } from '../components/PlatformAdminAccessCard';
import { PlatformAdminAuditLogCard } from '../components/PlatformAdminAuditLogCard';
import { PlatformAdminAuthCard } from '../components/PlatformAdminAuthCard';
import { PlatformAdminConfirmDialogs } from '../components/PlatformAdminConfirmDialogs';
import { PlatformAdminCreateStoreCard } from '../components/PlatformAdminCreateStoreCard';
import { PlatformAdminHero } from '../components/PlatformAdminHero';
import { PlatformAdminMfaEnrollment } from '../components/PlatformAdminMfaEnrollment';
import { PlatformAdminOperationsCard } from '../components/PlatformAdminOperationsCard';
import {
  PlatformAdminOverviewMetrics,
  type PlatformOverviewMetricAction,
} from '../components/PlatformAdminOverviewMetrics';
import { PlatformAdminStoreDetailsCard } from '../components/PlatformAdminStoreDetailsCard';
import { PlatformAdminStoreDirectoryCard } from '../components/PlatformAdminStoreDirectoryCard';
import { PlatformAdminStoreInvitationsCard } from '../components/PlatformAdminStoreInvitationsCard';
import { getPlatformStoreLifecycleCapabilities } from '../view-models/platform-admin.view-model';
import { usePlatformConsoleTheme } from '@/lib/use-platform-console-theme';

export type PlatformSectionId = 'all' | 'stores' | 'provision' | 'audit' | 'operations' | 'access';

const PLATFORM_SECTIONS = new Set<PlatformSectionId>([
  'all',
  'stores',
  'provision',
  'audit',
  'operations',
  'access',
]);

function resolvePlatformSection(raw?: string): PlatformSectionId {
  const clean = (raw ?? 'all').trim().toLowerCase() as PlatformSectionId;
  if (raw === 'overview') return 'all';
  return PLATFORM_SECTIONS.has(clean) ? clean : 'all';
}

export interface PlatformAdminPageProps {
  section?: string;
  onNavigate?: (to: string) => void;
  onAuthStateChange?: (signedIn: boolean) => void;
}

export function PlatformAdminPage({
  section,
  onNavigate,
  onAuthStateChange,
}: PlatformAdminPageProps = {}) {
  const { isAr, locale, toggleLang } = useAppPreferences();
  const [localSection, setLocalSection] = useState<PlatformSectionId>(() => resolvePlatformSection(section));
  const activeSection: PlatformSectionId = section ? resolvePlatformSection(section) : localSection;
  const selectSection = (next: PlatformSectionId) => {
    setLocalSection(next);
    if (onNavigate) {
      onNavigate(next === 'all' ? '/platform' : `/platform/${next}`);
    }
  };
  const [admin, setAdmin] = useState<AuthenticatedUserDto | null>(null);
  useEffect(() => {
    onAuthStateChange?.(Boolean(admin));
    return () => {
      onAuthStateChange?.(false);
    };
  }, [admin, onAuthStateChange]);
  const [email, setEmail] = useState('');
  const [password, setPassword] = useState('');
  const [twoFactorCode, setTwoFactorCode] = useState('');
  const [twoFactorVerified, setTwoFactorVerified] = useState(false);
  const [authMode, setAuthMode] = useState<'login' | 'forgot'>('login');
  const [forgotEmail, setForgotEmail] = useState('');
  const [forgotLoading, setForgotLoading] = useState(false);
  const [forgotSubmitted, setForgotSubmitted] = useState(false);
  const [forgotMessage, setForgotMessage] = useState<string | null>(null);
  const [forgotError, setForgotError] = useState<ApiError | string | null>(null);

  // Dashboard Overview & Store Directory
  const [overview, setOverview] = useState<PlatformOverviewDto | null>(null);
  const [overviewLoading, setOverviewLoading] = useState(false);
  const [storesPage, setStoresPage] = useState<PagedPlatformStoresDto | null>(null);
  const [storesLoading, setStoresLoading] = useState(false);
  const [searchTerm, setSearchTerm] = useState('');
  const [debouncedSearchTerm, setDebouncedSearchTerm] = useState('');
  const [statusFilter, setStatusFilter] = useState<string>('all');
  const [typeFilter, setTypeFilter] = useState<string>('all');
  const [noOwnerFilterOnly, setNoOwnerFilterOnly] = useState(false);
  const [activeTenantTab, setActiveTenantTab] = useState<'overview' | 'owners' | 'lifecycle' | 'audit'>('overview');
  const directorySectionRef = useRef<HTMLDivElement | null>(null);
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
  const [reactivateConfirm, setReactivateConfirm] = useState<PlatformMerchantAccountDto | null>(null);
  const [reactivateBusy, setReactivateBusy] = useState(false);
  const [lifecycleConfirm, setLifecycleConfirm] = useState<'approve' | 'reactivate' | 'suspend' | 'reject' | null>(
    null,
  );
  const [lifecycleBusy, setLifecycleBusy] = useState(false);
  const [editStoreType, setEditStoreType] = useState<StoreType | null>(null);
  const [updatingStoreType, setUpdatingStoreType] = useState(false);
  const [copiedId, setCopiedId] = useState(false);
  const [auditRefreshKey, setAuditRefreshKey] = useState(0);
  const [statusMsg, setStatusMsg] = useState<string | null>(null);
  const [error, setError] = useState<ApiError | string | null>(null);

  usePlatformConsoleTheme();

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
    const timer = window.setTimeout(() => {
      setDebouncedSearchTerm(searchTerm);
    }, 300);
    return () => window.clearTimeout(timer);
  }, [searchTerm]);

  useEffect(() => {
    if (!admin || admin.mfaRequiredForPlatformAccess) return;
    const controller = new AbortController();
    platformApi
      .listStores(
        {
          page,
          pageSize: 10,
          search: debouncedSearchTerm.trim() || undefined,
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
  }, [admin, page, debouncedSearchTerm, statusFilter, typeFilter, sortBy]);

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
    setAuditRefreshKey(k => k + 1);
    await Promise.all([
      loadOverview(),
      loadStores(),
      targetId ? loadStoreDetails(targetId) : Promise.resolve(),
    ]);
  };

  const handleLogin = async (e: FormEvent) => {
    e.preventDefault();
    setError(null);
    setTwoFactorVerified(false);
    try {
      const user = await platformApi.login({
        email,
        password,
        twoFactorCode: twoFactorCode || undefined,
      });
      if (twoFactorCode.trim().length > 0) {
        setTwoFactorVerified(true);
        await new Promise(resolve => window.setTimeout(resolve, 650));
      }
      setTwoFactorVerified(false);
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
        !isAr && res.message
          ? res.message
          : isAr
            ? 'إذا كان هذا البريد مؤهلاً، فسيتم إرسال تعليمات إعادة تعيين كلمة المرور.'
            : 'If this email is eligible, password reset instructions will be sent.',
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

  const executeLifecycleAction = async (reason?: string, suspensionKind?: 1 | 2) => {
    if (!lifecycleConfirm || !storeDetails) return;
    setError(null);
    setStatusMsg(null);
    setLifecycleBusy(true);
    try {
      if (lifecycleConfirm === 'approve') {
        await platformApi.approveStore(storeDetails.id);
        setStatusMsg(isAr ? 'تم اعتماد المتجر بنجاح.' : 'Store approved and activated.');
      } else if (lifecycleConfirm === 'reactivate') {
        await platformApi.reactivateStore(storeDetails.id, reason);
        setStatusMsg(isAr ? 'تمت إعادة تفعيل المتجر بنجاح.' : 'Store reactivated.');
      } else if (lifecycleConfirm === 'suspend') {
        const kind = suspensionKind ?? 1;
        await platformApi.suspendStore(storeDetails.id, reason ?? '', kind);
        setStatusMsg(
          kind === 2
            ? isAr
              ? 'تم التعليق الأمني للمتجر وإلغاء الدعوات وجلسات العملاء.'
              : 'Store security-suspended; pending invitations revoked and customer sessions invalidated.'
            : isAr
              ? 'تم التعليق المؤقت للمتجر.'
              : 'Store temporarily suspended.',
        );
      } else {
        await platformApi.rejectStore(storeDetails.id, reason ?? '');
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

  const handleSaveStoreType = async () => {
    if (!storeDetails) return;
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

  const executeDeactivateMerchant = async (reason: string) => {
    if (!storeDetails || !deactivateConfirm) return;
    setError(null);
    setStatusMsg(null);
    setDeactivateBusy(true);
    try {
      await platformApi.deactivateMerchantOwner(storeDetails.id, deactivateConfirm.userId, reason);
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

  const executeReactivateMerchant = async () => {
    if (!storeDetails || !reactivateConfirm) return;
    setError(null);
    setStatusMsg(null);
    setReactivateBusy(true);
    try {
      await platformApi.reactivateMerchantOwner(storeDetails.id, reactivateConfirm.userId);
      setStatusMsg(
        isAr
          ? `تمت إعادة تفعيل حساب التاجر ${reactivateConfirm.email}.`
          : `Merchant account ${reactivateConfirm.email} reactivated.`,
      );
      setReactivateConfirm(null);
      await refreshAll(storeDetails.id);
    } catch (err) {
      setError(err as ApiError);
    } finally {
      setReactivateBusy(false);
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
      <PlatformAdminAuthCard
        isAr={isAr}
        authMode={authMode}
        error={error}
        email={email}
        password={password}
        twoFactorCode={twoFactorCode}
        twoFactorStatus={twoFactorVerified ? 'success' : error ? 'error' : 'idle'}
        forgotEmail={forgotEmail}
        forgotLoading={forgotLoading}
        forgotSubmitted={forgotSubmitted}
        forgotMessage={forgotMessage}
        forgotError={forgotError}
        onEmailChange={setEmail}
        onPasswordChange={setPassword}
        onTwoFactorCodeChange={setTwoFactorCode}
        onForgotEmailChange={setForgotEmail}
        onLogin={handleLogin}
        onForgotPassword={handleForgotPassword}
        onSwitchToForgot={() => {
          setError(null);
          setForgotError(null);
          setForgotSubmitted(false);
          setForgotMessage(null);
          setAuthMode('forgot');
        }}
        onBackToLogin={() => {
          setForgotError(null);
          setAuthMode('login');
        }}
      />
    );
  }

  if (admin.mfaRequiredForPlatformAccess) {
    return <PlatformAdminMfaEnrollment isAr={isAr} onAdminUpdated={setAdmin} />;
  }

  const totalPages = storesPage ? Math.max(1, Math.ceil(storesPage.totalCount / storesPage.pageSize)) : 1;
  const { canApprove, canSuspend, canReject, canInviteMerchant } =
    getPlatformStoreLifecycleCapabilities(storeDetails?.status);

  const handleMetricClick = (action: PlatformOverviewMetricAction) => {
    setPage(1);
    if (action === 'all') {
      setSearchTerm('');
      setDebouncedSearchTerm('');
      setStatusFilter('all');
      setTypeFilter('all');
      setNoOwnerFilterOnly(false);
    } else if (action === 'active') {
      setStatusFilter('2');
      setNoOwnerFilterOnly(false);
    } else if (action === 'pending') {
      setStatusFilter('1');
      setNoOwnerFilterOnly(false);
    } else if (action === 'suspended') {
      setStatusFilter('3');
      setNoOwnerFilterOnly(false);
    } else if (action === 'rejected') {
      setStatusFilter('4');
      setNoOwnerFilterOnly(false);
    } else if (action === 'noOwner') {
      setStatusFilter('all');
      setNoOwnerFilterOnly(true);
    }
    if (typeof directorySectionRef.current?.scrollIntoView === 'function') {
      directorySectionRef.current.scrollIntoView({ behavior: 'smooth', block: 'start' });
    }
  };

  const activeMetricKey: PlatformOverviewMetricAction | null = noOwnerFilterOnly
    ? 'noOwner'
    : statusFilter === '1'
      ? 'pending'
      : statusFilter === '2'
        ? 'active'
        : statusFilter === '3'
          ? 'suspended'
          : statusFilter === '4'
            ? 'rejected'
            : statusFilter === 'all' && !searchTerm.trim() && typeFilter === 'all'
              ? 'all'
              : null;

  const displayedStoresPage = storesPage && noOwnerFilterOnly
    ? {
        ...storesPage,
        items: storesPage.items.filter(s => s.activeMerchantCount === 0),
      }
    : storesPage;

  const selectedStoreOutsideFilter = Boolean(
    selectedStoreId &&
      displayedStoresPage &&
      !displayedStoresPage.items.some(s => s.id === selectedStoreId) &&
      (debouncedSearchTerm.trim() || statusFilter !== 'all' || typeFilter !== 'all' || noOwnerFilterOnly),
  );

  const navItems: Array<{ id: PlatformSectionId; label: string; href: string; icon: typeof LayoutDashboard }> = [
    { id: 'all', label: isAr ? 'نظرة عامة' : 'Overview', href: '/platform', icon: LayoutDashboard },
    { id: 'stores', label: isAr ? 'دليل المتاجر' : 'Stores Directory', href: '/platform/stores', icon: StoreIcon },
    { id: 'provision', label: isAr ? 'متجر جديد' : 'Provision Store', href: '/platform/provision', icon: PlusCircle },
    { id: 'audit', label: isAr ? 'سجل التدقيق' : 'Audit Log', href: '/platform/audit', icon: History },
    { id: 'operations', label: isAr ? 'العمليات' : 'Operations', href: '/platform/operations', icon: Settings },
    { id: 'access', label: isAr ? 'المشرفون والصلاحيات' : 'Access & Admins', href: '/platform/access', icon: ShieldCheck },
  ];

  const activeNavHref = activeSection === 'all' ? '/platform' : `/platform/${activeSection}`;

  const showAll = activeSection === 'all';
  const showStores = showAll || activeSection === 'stores';
  const showProvision = showAll || activeSection === 'provision';
  const showAudit = showAll || activeSection === 'audit';
  const showOperations = showAll || activeSection === 'operations';
  const showAccess = showAll || activeSection === 'access';

  return (
    <ToastProvider swipeDirection={isAr ? 'left' : 'right'}>
    <div
      className="flex min-h-screen w-full flex-col"
      style={{
        background:
          'linear-gradient(180deg, #C7D2FE 0%, #E0E7FF 22%, #F1F5FF 55%, #FFFFFF 100%)',
      }}
    >
      {/* Fixed floating PillNav glass navbar that stays visible while scrolling */}
      <div className="pointer-events-none fixed inset-x-0 top-0 z-40">
        <div className="mx-auto w-full max-w-[90rem] px-3 pt-3 sm:px-6 sm:pt-4 lg:px-8">
          <header className="pointer-events-auto flex w-full items-center justify-between gap-2.5">
          <div className="min-w-0 flex-1">
            <PillNav
              logo={<StoreIcon className="size-4" aria-hidden="true" />}
              logoAlt={isAr ? 'نظرة عامة' : 'Overview'}
              logoHref="/platform"
              onLogoClick={event => {
                event.preventDefault();
                selectSection('all');
              }}
              items={navItems.map(item => {
                const Icon = item.icon;
                return {
                  label: item.label,
                  href: item.href,
                  icon: <Icon aria-hidden="true" />,
                  ariaLabel: item.label,
                };
              })}
              activeHref={activeNavHref}
              onItemClick={(_item, index, event) => {
                const target = navItems[index];
                if (!target) return;
                event.preventDefault();
                selectSection(target.id);
              }}
              theme="dark"
              barColor="rgba(34, 18, 72, 0.58)"
              layout="split"
              size="md"
              surface="glass"
              itemStyle="pill"
              hoverEffect="fill"
              indicator="dot"
              bounce={0.3}
              stretch={0.5}
              collapse="auto"
              intro
              ariaLabel={isAr ? 'أقسام وحدة تحكم المنصة' : 'Platform console sections'}
              openMenuLabel={isAr ? 'فتح القائمة' : 'Open menu'}
              closeMenuLabel={isAr ? 'إغلاق القائمة' : 'Close menu'}
              className="w-full justify-start"
              style={
                {
                  '--pn-tile':
                    'linear-gradient(180deg, rgba(72, 40, 148, 0.72) 0%, rgba(44, 24, 96, 0.85) 100%)',
                  '--pn-tile-rim':
                    'inset 0 0 0 1px rgba(199, 203, 255, 0.14), inset 0 1px 0 rgba(255, 255, 255, 0.16), 0 4px 10px -4px rgba(10, 6, 28, 0.7)',
                } as CSSProperties
              }
            />
          </div>

          {/* End Actions: Language, Refresh, Sign Out */}
          <div
            className="flex h-11 shrink-0 items-center gap-1 rounded-full border border-white/10 bg-[rgba(34,18,72,0.58)] px-1.5 text-[#f4f4f5] shadow-[0_22px_44px_-20px_rgba(0,0,0,0.8),0_6px_16px_-8px_rgba(0,0,0,0.5)] backdrop-blur-xl [&_button]:text-[#f4f4f5] [&_button:hover]:bg-white/10"
          >
            <LanguageToggle
              id="btnPlatformLang"
              isAr={isAr}
              onToggle={toggleLang}
            />
            <Button
              type="button"
              variant="ghost"
              size="icon"
              className="size-8 rounded-full"
              onClick={() => void refreshAll()}
              disabled={overviewLoading || storesLoading}
              aria-label={isAr ? 'تحديث' : 'Refresh'}
              title={isAr ? 'تحديث' : 'Refresh'}
            >
              <RefreshCw
                className={overviewLoading || storesLoading ? 'size-4 animate-spin' : 'size-4'}
                aria-hidden="true"
              />
            </Button>
            <Button
              type="button"
              variant="ghost"
              size="sm"
              className="h-8 gap-1.5 rounded-full px-2.5 text-xs font-semibold text-rose-300! hover:bg-rose-500/20! hover:text-rose-200! sm:px-3"
              onClick={() => platformApi.logout().then(() => setAdmin(null))}
              aria-label={isAr ? 'تسجيل الخروج' : 'Sign Out'}
            >
              <LogOut className="size-4 shrink-0" aria-hidden="true" />
              <span className="hidden md:inline">{isAr ? 'تسجيل الخروج' : 'Sign Out'}</span>
            </Button>
          </div>
          </header>
        </div>
      </div>

      {/* Full-width Hero banner */}
      <PlatformAdminHero isAr={isAr} adminEmail={admin.email} />

    <main className="mx-auto w-full max-w-[90rem] min-w-0 flex-1 space-y-5 px-3 py-5 sm:px-6 lg:px-8">

      <ApiErrorBanner error={error} />

      {statusMsg && (
        <Alert variant="success" role="status">
          <CheckCircle2 className="size-4 shrink-0" aria-hidden="true" />
          <AlertDescription className="text-ok-ink">{statusMsg}</AlertDescription>
        </Alert>
      )}

      {showAll && (
        <PlatformAdminOverviewMetrics
          overview={overview}
          loading={overviewLoading}
          isAr={isAr}
          locale={locale}
          activeFilterKey={activeMetricKey}
          onMetricClick={handleMetricClick}
        />
      )}

      {showStores && (
      <div ref={directorySectionRef} className="scroll-mt-4 flex flex-col gap-2">
        {noOwnerFilterOnly && (
          <Alert variant="warning" className="flex flex-wrap items-center justify-between gap-2 px-3 py-2 text-xs">
            <AlertDescription className="text-xs text-warn-ink">
              {isAr
                ? 'عرض المتاجر التي لا تملك تاجراً نشطاً ضمن الصفحة الحالية.'
                : 'Showing stores without an active Merchant Owner on the current page.'}
            </AlertDescription>
            <Button
              type="button"
              size="sm"
              variant="outline"
              onClick={() => setNoOwnerFilterOnly(false)}
            >
              {isAr ? 'إلغاء الفلتر' : 'Clear Filter'}
            </Button>
          </Alert>
        )}
        <PlatformAdminStoreDirectoryCard
          isAr={isAr}
          locale={locale}
          searchTerm={searchTerm}
          statusFilter={statusFilter}
          typeFilter={typeFilter}
          sortBy={sortBy}
          page={page}
          totalPages={totalPages}
          storesPage={displayedStoresPage}
          storesLoading={storesLoading}
          selectedStoreId={selectedStoreId}
          onSearchTermChange={value => {
            setSearchTerm(value);
            setPage(1);
          }}
          onStatusFilterChange={value => {
            setStatusFilter(value);
            setNoOwnerFilterOnly(false);
            setPage(1);
          }}
          onTypeFilterChange={value => {
            setTypeFilter(value);
            setPage(1);
          }}
          onSortByChange={value => {
            setSortBy(value);
            setPage(1);
          }}
          onPageChange={setPage}
          onSelectStore={id => {
            setSelectedStoreId(id);
            setActiveTenantTab('overview');
          }}
        />
      </div>
      )}

      {showStores && selectedStoreId && (
        <section aria-label={isAr ? 'مساحة عمل المتجر المحدد' : 'Selected store workspace'} className="flex flex-col gap-4">
          {selectedStoreOutsideFilter && (
            <div
              role="status"
              className="flex flex-wrap items-center justify-between gap-2 rounded-[var(--radius-control)] border border-border bg-muted/40 px-3 py-2 text-xs text-muted-foreground"
            >
              <span>
                {isAr
                  ? 'المتجر المحدد حالياً خارج نتائج الفلتر الحالي.'
                  : 'The currently selected store is outside the active filter results.'}
              </span>
              <Button
                type="button"
                size="sm"
                variant="outline"
                onClick={() => setSelectedStoreId(displayedStoresPage?.items[0]?.id ?? null)}
              >
                {isAr ? 'مسح التحديد' : 'Reset Selection'}
              </Button>
            </div>
          )}

          <div
            role="tablist"
            aria-label={isAr ? 'تبويبات تفاصيل المتجر' : 'Store 360 tabs'}
            className="flex flex-wrap items-center gap-1.5 border-b border-border pb-2"
          >
            {(
              [
                { id: 'overview', label: isAr ? 'نظرة عامة' : 'Overview' },
                { id: 'owners', label: isAr ? 'الملاك والدعوات' : 'Owners & Invitations' },
                { id: 'lifecycle', label: isAr ? 'دورة الحياة' : 'Lifecycle' },
                { id: 'audit', label: isAr ? 'سجل النشاط' : 'Audit Activity' },
              ] as const
            ).map(tab => {
              const active = activeTenantTab === tab.id;
              return (
                <button
                  key={tab.id}
                  type="button"
                  role="tab"
                  aria-selected={active}
                  onClick={() => setActiveTenantTab(tab.id)}
                  className={`rounded-[var(--radius-control)] px-3 py-1.5 text-xs font-semibold transition-colors focus-visible:outline-2 focus-visible:outline-offset-2 focus-visible:outline-[var(--ring)] ${
                    active
                      ? 'bg-primary text-primary-foreground'
                      : 'text-muted-foreground hover:bg-muted hover:text-foreground'
                  }`}
                >
                  {tab.label}
                </button>
              );
            })}
          </div>

          <div role="tabpanel">
            {activeTenantTab === 'overview' && (
              <div className="grid grid-cols-1 gap-6 lg:grid-cols-2">
                <PlatformAdminStoreDetailsCard
                  isAr={isAr}
                  locale={locale}
                  detailsLoading={detailsLoading}
                  storeDetails={storeDetails}
                  copiedId={copiedId}
                  canApprove={canApprove}
                  canSuspend={canSuspend}
                  canReject={canReject}
                  lifecycleBusy={lifecycleBusy}
                  editStoreType={editStoreType}
                  updatingStoreType={updatingStoreType}
                  onCopyStoreId={id => void handleCopyStoreId(id)}
                  onLifecycleAction={setLifecycleConfirm}
                  onEditStoreTypeChange={setEditStoreType}
                  onSaveStoreType={() => void handleSaveStoreType()}
                />

                <PlatformAdminStoreInvitationsCard
                  isAr={isAr}
                  locale={locale}
                  storeDetails={storeDetails}
                  canInviteMerchant={canInviteMerchant}
                  inviteEmail={inviteEmail}
                  inviting={inviting}
                  invitationActionId={invitationActionId}
                  onInviteEmailChange={setInviteEmail}
                  onInviteMerchant={handleInviteMerchant}
                  onResendInvitation={inv => void handleResendInvitation(inv)}
                  onRevokeInvitation={setRevokeConfirm}
                  onDeactivateMerchant={setDeactivateConfirm}
                  onReactivateMerchant={setReactivateConfirm}
                />
              </div>
            )}

            {activeTenantTab === 'owners' && (
              <PlatformAdminStoreInvitationsCard
                isAr={isAr}
                locale={locale}
                storeDetails={storeDetails}
                canInviteMerchant={canInviteMerchant}
                inviteEmail={inviteEmail}
                inviting={inviting}
                invitationActionId={invitationActionId}
                onInviteEmailChange={setInviteEmail}
                onInviteMerchant={handleInviteMerchant}
                onResendInvitation={inv => void handleResendInvitation(inv)}
                onRevokeInvitation={setRevokeConfirm}
                onDeactivateMerchant={setDeactivateConfirm}
                onReactivateMerchant={setReactivateConfirm}
              />
            )}

            {activeTenantTab === 'lifecycle' && (
              <PlatformAdminStoreDetailsCard
                isAr={isAr}
                locale={locale}
                detailsLoading={detailsLoading}
                storeDetails={storeDetails}
                copiedId={copiedId}
                canApprove={canApprove}
                canSuspend={canSuspend}
                canReject={canReject}
                lifecycleBusy={lifecycleBusy}
                editStoreType={editStoreType}
                updatingStoreType={updatingStoreType}
                onCopyStoreId={id => void handleCopyStoreId(id)}
                onLifecycleAction={setLifecycleConfirm}
                onEditStoreTypeChange={setEditStoreType}
                onSaveStoreType={() => void handleSaveStoreType()}
              />
            )}

            {activeTenantTab === 'audit' && (
              <PlatformAdminAuditLogCard
                isAr={isAr}
                locale={locale}
                stores={storesPage?.items ?? []}
                refreshKey={auditRefreshKey}
                defaultStoreId={selectedStoreId}
              />
            )}
          </div>
        </section>
      )}

      {showProvision && (
        <PlatformAdminCreateStoreCard
          isAr={isAr}
          storeName={storeName}
          storeSlug={storeSlug}
          currencyCode={currencyCode}
          timeZoneId={timeZoneId}
          storeType={storeType}
          deliveryEnabled={deliveryEnabled}
          pickupEnabled={pickupEnabled}
          creatingStore={creatingStore}
          onStoreNameChange={setStoreName}
          onStoreSlugChange={setStoreSlug}
          onCurrencyCodeChange={setCurrencyCode}
          onTimeZoneIdChange={setTimeZoneId}
          onStoreTypeChange={nextType => {
            setStoreType(nextType);
            if (nextType === StoreType.OnlineOnly) {
              setPickupEnabled(false);
            }
          }}
          onDeliveryEnabledChange={setDeliveryEnabled}
          onPickupEnabledChange={setPickupEnabled}
          onSubmit={handleCreateStore}
        />
      )}

      <PlatformAdminConfirmDialogs
        isAr={isAr}
        storeDetails={storeDetails}
        lifecycleConfirm={lifecycleConfirm}
        lifecycleBusy={lifecycleBusy}
        revokeConfirm={revokeConfirm}
        invitationActionId={invitationActionId}
        deactivateConfirm={deactivateConfirm}
        deactivateBusy={deactivateBusy}
        reactivateConfirm={reactivateConfirm}
        reactivateBusy={reactivateBusy}
        onCloseLifecycle={() => setLifecycleConfirm(null)}
        onConfirmLifecycle={(reason, kind) => void executeLifecycleAction(reason, kind)}
        onCloseRevoke={() => setRevokeConfirm(null)}
        onConfirmRevoke={() => void executeRevokeInvitation()}
        onCloseDeactivate={() => setDeactivateConfirm(null)}
        onConfirmDeactivate={reason => void executeDeactivateMerchant(reason)}
        onCloseReactivate={() => setReactivateConfirm(null)}
        onConfirmReactivate={() => void executeReactivateMerchant()}
      />

      {showAudit && (
        <PlatformAdminAuditLogCard
          isAr={isAr}
          locale={locale}
          stores={storesPage?.items ?? []}
          refreshKey={auditRefreshKey}
        />
      )}

      {showOperations && <PlatformAdminOperationsCard isAr={isAr} locale={locale} />}

      {showAccess && (
        <PlatformAdminAccessCard
          isAr={isAr}
          locale={locale}
          canManageRoles={admin.role === AppRole.PlatformAdmin}
          currentAdminId={admin.userId}
        />
      )}

    </main>
    </div>
    <ToastViewport />
    </ToastProvider>
  );
}
