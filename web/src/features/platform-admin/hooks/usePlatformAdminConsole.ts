import { useCallback, useEffect, useState, type FormEvent } from 'react';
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

export function usePlatformAdminConsole(
  isAr: boolean,
  onNavigate?: (to: string) => void,
  onAuthStateChange?: (signedIn: boolean) => void
) {
  const [admin, setAdmin] = useState<AuthenticatedUserDto | null>(null);
  const [authChecking, setAuthChecking] = useState(true);

  const [overview, setOverview] = useState<PlatformOverviewDto | null>(null);
  const [overviewLoading, setOverviewLoading] = useState(false);
  const [storesPage, setStoresPage] = useState<PagedPlatformStoresDto | null>(null);
  const [storesLoading, setStoresLoading] = useState(false);
  const [searchTerm, setSearchTerm] = useState('');
  const [debouncedSearchTerm, setDebouncedSearchTerm] = useState('');
  const [statusFilter, setStatusFilter] = useState<string>('all');
  const [typeFilter, setTypeFilter] = useState<string>('all');
  const [noOwnerFilterOnly, setNoOwnerFilterOnly] = useState(false);
  const [sortBy, setSortBy] = useState<NonNullable<PlatformStoreListQuery['sort']>>('created_desc');
  const [page, setPage] = useState(1);

  const [selectedStoreId, setSelectedStoreId] = useState<string | null>(null);
  const [storeDrawerOpen, setStoreDrawerOpen] = useState(false);
  const [activeTenantTab, setActiveTenantTab] = useState<'overview' | 'owners' | 'lifecycle' | 'audit'>('overview');
  const [storeDetails, setStoreDetails] = useState<PlatformStoreDetailsDto | null>(null);
  const [detailsLoading, setDetailsLoading] = useState(false);

  const [inviteEmail, setInviteEmail] = useState('');
  const [inviting, setInviting] = useState(false);
  const [invitationActionId, setInvitationActionId] = useState<string | null>(null);
  const [revokeConfirm, setRevokeConfirm] = useState<PlatformMerchantInvitationDto | null>(null);
  const [deactivateConfirm, setDeactivateConfirm] = useState<PlatformMerchantAccountDto | null>(null);
  const [deactivateBusy, setDeactivateBusy] = useState(false);
  const [reactivateConfirm, setReactivateConfirm] = useState<PlatformMerchantAccountDto | null>(null);
  const [reactivateBusy, setReactivateBusy] = useState(false);
  const [lifecycleConfirm, setLifecycleConfirm] = useState<'approve' | 'reactivate' | 'suspend' | 'reject' | null>(null);
  const [lifecycleBusy, setLifecycleBusy] = useState(false);
  const [editStoreType, setEditStoreType] = useState<StoreType | null>(null);
  const [updatingStoreType, setUpdatingStoreType] = useState(false);
  const [copiedId, setCopiedId] = useState(false);
  const [auditRefreshKey, setAuditRefreshKey] = useState(0);
  const [statusMsg, setStatusMsg] = useState<string | null>(null);
  const [error, setError] = useState<ApiError | string | null>(null);

  useEffect(() => {
    onAuthStateChange?.(Boolean(admin));
    return () => {
      onAuthStateChange?.(false);
    };
  }, [admin, onAuthStateChange]);

  useEffect(() => {
    if (!authChecking && !admin) {
      onNavigate?.('/');
    }
  }, [authChecking, admin, onNavigate]);

  useEffect(() => {
    const controller = new AbortController();
    platformApi
      .me(controller.signal)
      .then((u) => {
        if (!controller.signal.aborted && u.role === AppRole.PlatformAdmin) {
          setAdmin(u);
        }
      })
      .catch(() => {
        if (!controller.signal.aborted) setAdmin(null);
      })
      .finally(() => {
        if (!controller.signal.aborted) setAuthChecking(false);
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
          signal
        );
        if (!signal?.aborted) {
          setStoresPage(data);
          setSelectedStoreId((prev) => prev ?? data.items[0]?.id ?? null);
        }
      } catch (err) {
        if (!signal?.aborted) setError(err as ApiError);
      } finally {
        if (!signal?.aborted) setStoresLoading(false);
      }
    },
    [page, searchTerm, statusFilter, typeFilter, sortBy]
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
      .then((data) => {
        if (!controller.signal.aborted) setOverview(data);
      })
      .catch((err) => {
        if (!controller.signal.aborted) setError(err as ApiError);
      });
    return () => controller.abort();
  }, [admin]);

  useEffect(() => {
    const timer = window.setTimeout(() => setDebouncedSearchTerm(searchTerm), 300);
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
        controller.signal
      )
      .then((data) => {
        if (!controller.signal.aborted) {
          setStoresPage(data);
          setSelectedStoreId((prev) => prev ?? data.items[0]?.id ?? null);
        }
      })
      .catch((err) => {
        if (!controller.signal.aborted) setError(err as ApiError);
      });
    return () => controller.abort();
  }, [admin, page, debouncedSearchTerm, statusFilter, typeFilter, sortBy]);

  useEffect(() => {
    if (!admin || admin.mfaRequiredForPlatformAccess || !selectedStoreId) return;
    const controller = new AbortController();
    platformApi
      .getStoreDetails(selectedStoreId, controller.signal)
      .then((details) => {
        if (!controller.signal.aborted) setStoreDetails(details);
      })
      .catch((err) => {
        if (!controller.signal.aborted) setError(err as ApiError);
      });
    return () => controller.abort();
  }, [admin, selectedStoreId]);

  const refreshAll = async (focusStoreId?: string) => {
    const targetId = focusStoreId ?? selectedStoreId;
    setAuditRefreshKey((k) => k + 1);
    await Promise.all([
      loadOverview(),
      loadStores(),
      targetId ? loadStoreDetails(targetId) : Promise.resolve(),
    ]);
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
              : 'Store temporarily suspended.'
        );
      } else {
        await platformApi.rejectStore(storeDetails.id, reason ?? '');
        setStatusMsg(
          isAr
            ? 'تم رفض المتجر وإلغاء أي دعوات معلقة مرتبطة به.'
            : 'Store rejected and any pending invitations revoked.'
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
      const updated = await platformApi.updateStore(storeDetails.id, { storeType: targetType });
      setStoreDetails(updated);
      setEditStoreType(null);
      setStatusMsg(
        isAr
          ? `تم تحديث نوع المتجر إلى ${targetType === StoreType.OnlineOnly ? 'إلكتروني فقط' : 'فعلي'}.`
          : `Store type updated to ${targetType === StoreType.OnlineOnly ? 'OnlineOnly' : 'Physical'}.`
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
          : `Merchant invitation queued for ${inv.intendedEmail}.`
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
          : `Invitation resent to ${invitation.intendedEmail}.`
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
          : `Invitation for ${revokeConfirm.intendedEmail} revoked.`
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
          : `Merchant account ${deactivateConfirm.email} deactivated.`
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
          : `Merchant account ${reactivateConfirm.email} reactivated.`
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
      // Clipboard may be unavailable.
    }
  };

  return {
    admin,
    setAdmin,
    authChecking,
    overview,
    overviewLoading,
    storesPage,
    storesLoading,
    searchTerm,
    setSearchTerm,
    statusFilter,
    setStatusFilter,
    typeFilter,
    setTypeFilter,
    noOwnerFilterOnly,
    setNoOwnerFilterOnly,
    sortBy,
    setSortBy,
    page,
    setPage,
    selectedStoreId,
    setSelectedStoreId,
    storeDrawerOpen,
    setStoreDrawerOpen,
    activeTenantTab,
    setActiveTenantTab,
    storeDetails,
    detailsLoading,
    inviteEmail,
    setInviteEmail,
    inviting,
    invitationActionId,
    revokeConfirm,
    setRevokeConfirm,
    deactivateConfirm,
    setDeactivateConfirm,
    deactivateBusy,
    reactivateConfirm,
    setReactivateConfirm,
    reactivateBusy,
    lifecycleConfirm,
    setLifecycleConfirm,
    lifecycleBusy,
    editStoreType,
    setEditStoreType,
    updatingStoreType,
    copiedId,
    auditRefreshKey,
    statusMsg,
    error,
    refreshAll,
    executeLifecycleAction,
    handleSaveStoreType,
    handleInviteMerchant,
    handleResendInvitation,
    executeRevokeInvitation,
    executeDeactivateMerchant,
    executeReactivateMerchant,
    handleCopyStoreId,
  };
}
