import { useCallback, useEffect, useMemo, useState, type FormEvent } from 'react';
import type { ApiError } from '@/api/client';
import type { MerchantDeliveryZoneDto, PublicStoreIdentityDto } from '@/api/contracts';
import { merchantApi } from '@/api/endpoints';
import { useAppPreferences } from '@/lib/app-preferences';
import { formatNumber, getCurrencyMinorUnit, hasValidCurrencyPrecision } from '@/lib/format';
import { isAbortError, isConcurrencyConflictError, toApiError } from '../components/merchant-labels';

const ZONES_PAGE_SIZE = 20;

export function useMerchantDeliveryZonesData(slug: string, store?: PublicStoreIdentityDto | null) {
  const { isAr, locale } = useAppPreferences();
  const currencyCode = store?.currencyCode ?? null;

  const [zones, setZones] = useState<MerchantDeliveryZoneDto[] | null>(null);
  const [searchQuery, setSearchQuery] = useState('');
  const [statusFilter, setStatusFilter] = useState<'all' | 'enabled' | 'disabled'>('all');
  const [page, setPage] = useState(1);
  const [settledKey, setSettledKey] = useState('');
  const [loadError, setLoadError] = useState<ApiError | null>(null);
  const [mutationError, setMutationError] = useState<ApiError | null>(null);
  const [conflictError, setConflictError] = useState<ApiError | null>(null);
  const [notice, setNotice] = useState<string | null>(null);
  const [reloadTick, setReloadTick] = useState(0);

  const queryKey = `${slug}:${reloadTick}`;
  const loading = settledKey !== queryKey;
  const activeLoadError = settledKey === queryKey ? loadError : null;

  const [busyZoneIds, setBusyZoneIds] = useState<Record<string, boolean>>({});

  const [modalMode, setModalMode] = useState<'create' | 'edit' | null>(null);
  const [editingZone, setEditingZone] = useState<MerchantDeliveryZoneDto | null>(null);
  const [zoneName, setZoneName] = useState('');
  const [zoneFlatFee, setZoneFlatFee] = useState('');
  const [zoneIsEnabled, setZoneIsEnabled] = useState<'true' | 'false'>('true');
  const [validationError, setValidationError] = useState<string | null>(null);
  const [formApiError, setFormApiError] = useState<ApiError | null>(null);
  const [submitting, setSubmitting] = useState(false);

  const [deleteTarget, setDeleteTarget] = useState<MerchantDeliveryZoneDto | null>(null);
  const [deleting, setDeleting] = useState(false);
  const [deleteError, setDeleteError] = useState<ApiError | null>(null);

  const filteredZones = useMemo(() => {
    if (!zones) return [];
    const q = searchQuery.trim().toLowerCase();
    return zones
      .filter(z => {
        if (statusFilter === 'enabled' && !z.isEnabled) return false;
        if (statusFilter === 'disabled' && z.isEnabled) return false;
        if (!q) return true;
        return z.name.toLowerCase().includes(q);
      })
      .sort((a, b) => a.name.localeCompare(b.name, undefined, { sensitivity: 'base' }));
  }, [zones, searchQuery, statusFilter]);

  const totalPages = Math.max(1, Math.ceil(filteredZones.length / ZONES_PAGE_SIZE));
  const safePage = Math.min(page, totalPages);
  const pagedZones = useMemo(() => {
    const start = (safePage - 1) * ZONES_PAGE_SIZE;
    return filteredZones.slice(start, start + ZONES_PAGE_SIZE);
  }, [filteredZones, safePage]);

  const reloadZones = useCallback(() => {
    setReloadTick(t => t + 1);
  }, []);

  useEffect(() => {
    let ignore = false;
    const controller = new AbortController();

    merchantApi
      .getDeliveryZones(slug, controller.signal)
      .then(res => {
        if (ignore || controller.signal.aborted) return;
        setZones(Array.isArray(res) ? res : []);
        setLoadError(null);
        setSettledKey(queryKey);
      })
      .catch(err => {
        if (ignore || controller.signal.aborted || isAbortError(err)) return;
        setLoadError(toApiError(err, 'Failed to load delivery zones'));
        setSettledKey(queryKey);
      });

    return () => {
      ignore = true;
      controller.abort();
    };
  }, [slug, queryKey]);

  const setZoneBusy = (zoneId: string, busy: boolean) => {
    setBusyZoneIds(prev => {
      if (busy) return { ...prev, [zoneId]: true };
      const next = { ...prev };
      delete next[zoneId];
      return next;
    });
  };

  const openCreateModal = () => {
    setModalMode('create');
    setEditingZone(null);
    setZoneName('');
    setZoneFlatFee('');
    setZoneIsEnabled('true');
    setValidationError(null);
    setFormApiError(null);
  };

  const openEditModal = (zone: MerchantDeliveryZoneDto) => {
    setModalMode('edit');
    setEditingZone(zone);
    setZoneName(zone.name);
    setZoneFlatFee(String(zone.flatFee));
    setZoneIsEnabled(zone.isEnabled ? 'true' : 'false');
    setValidationError(null);
    setFormApiError(null);
  };

  const closeModal = () => {
    if (submitting) return;
    setModalMode(null);
    setEditingZone(null);
  };

  const handleToggleEnabled = async (zone: MerchantDeliveryZoneDto) => {
    if (busyZoneIds[zone.id]) return;
    setZoneBusy(zone.id, true);
    setMutationError(null);
    setConflictError(null);
    setNotice(null);

    try {
      const updated = await merchantApi.updateDeliveryZone(
        slug,
        zone.id,
        {
          name: zone.name,
          flatFee: zone.flatFee,
          isEnabled: !zone.isEnabled,
        },
        zone.version
      );
      setZones(prev =>
        prev ? prev.map(z => (z.id === updated.id ? updated : z)) : [updated]
      );
      setNotice(
        updated.isEnabled
          ? isAr
            ? `تم تفعيل منطقة التوصيل «${updated.name}».`
            : `Enabled delivery zone "${updated.name}".`
          : isAr
            ? `تم تعطيل منطقة التوصيل «${updated.name}».`
            : `Disabled delivery zone "${updated.name}".`
      );
    } catch (err) {
      const apiErr = toApiError(err, 'Failed to update delivery zone');
      if (isConcurrencyConflictError(apiErr)) {
        setConflictError(apiErr);
        reloadZones();
      } else {
        setMutationError(apiErr);
      }
    } finally {
      setZoneBusy(zone.id, false);
    }
  };

  const handleSubmit = async (e: FormEvent) => {
    e.preventDefault();
    if (submitting || !modalMode) return;

    const trimmedName = zoneName.trim();
    const trimmedFee = zoneFlatFee.trim();

    if (!trimmedName || trimmedName.length > 200) {
      setValidationError(
        isAr
          ? `اسم المنطقة مطلوب وبحد أقصى ${formatNumber(200, locale)} حرف.`
          : `Zone name is required and must be at most ${formatNumber(200, locale)} characters.`
      );
      return;
    }

    if (!hasValidCurrencyPrecision(trimmedFee, currencyCode)) {
      const minor = getCurrencyMinorUnit(currencyCode);
      setValidationError(
        minor !== null
          ? isAr
            ? `أدخل رسوم توصيل صالحة غير سالبة بدقة لا تتجاوز ${formatNumber(minor, locale)} خانات عشرية لعملة ${currencyCode}.`
            : `Enter a valid non-negative flat fee with at most ${formatNumber(minor, locale)} decimal places for ${currencyCode}.`
          : isAr
            ? 'أدخل رسوم توصيل رقمية صالحة غير سالبة.'
            : 'Enter a valid non-negative flat fee.'
      );
      return;
    }

    const parsedFee = Number(trimmedFee);
    if (!Number.isFinite(parsedFee) || parsedFee < 0) {
      setValidationError(
        isAr ? 'رسوم التوصيل لا يمكن أن تكون سالبة.' : 'Flat fee cannot be negative.'
      );
      return;
    }

    const isEnabled = zoneIsEnabled === 'true';

    setValidationError(null);
    setFormApiError(null);
    setConflictError(null);
    setSubmitting(true);
    setNotice(null);

    try {
      if (modalMode === 'create') {
        const created = await merchantApi.createDeliveryZone(slug, {
          name: trimmedName,
          flatFee: parsedFee,
          isEnabled,
        });
        setZones(prev =>
          prev
            ? [...prev, created].sort((a, b) => a.name.localeCompare(b.name))
            : [created]
        );
        setNotice(
          isAr
            ? `تم إنشاء منطقة التوصيل «${created.name}».`
            : `Created delivery zone "${created.name}".`
        );
        setModalMode(null);
      } else if (editingZone) {
        const updated = await merchantApi.updateDeliveryZone(
          slug,
          editingZone.id,
          {
            name: trimmedName,
            flatFee: parsedFee,
            isEnabled,
          },
          editingZone.version
        );
        setZones(prev =>
          prev ? prev.map(z => (z.id === updated.id ? updated : z)) : [updated]
        );
        setNotice(
          isAr
            ? `تم تحديث منطقة التوصيل «${updated.name}».`
            : `Updated delivery zone "${updated.name}".`
        );
        setModalMode(null);
        setEditingZone(null);
      }
    } catch (err) {
      const apiErr = toApiError(err, 'Failed to save delivery zone');
      if (isConcurrencyConflictError(apiErr)) {
        setConflictError(apiErr);
        setModalMode(null);
        setEditingZone(null);
        reloadZones();
      } else {
        setFormApiError(apiErr);
      }
    } finally {
      setSubmitting(false);
    }
  };

  const handleConfirmDelete = async () => {
    if (!deleteTarget || deleting) return;
    setDeleting(true);
    setDeleteError(null);
    try {
      await merchantApi.deleteDeliveryZone(slug, deleteTarget.id, deleteTarget.version);
      setZones(prev => (prev ? prev.filter(z => z.id !== deleteTarget.id) : prev));
      setNotice(
        isAr
          ? `تم حذف منطقة التوصيل «${deleteTarget.name}».`
          : `Deleted delivery zone "${deleteTarget.name}".`
      );
      setDeleteTarget(null);
    } catch (err) {
      const apiErr = toApiError(err, 'Failed to delete delivery zone');
      if (isConcurrencyConflictError(apiErr)) {
        setConflictError(apiErr);
        setDeleteTarget(null);
        reloadZones();
      } else {
        setDeleteError(apiErr);
      }
    } finally {
      setDeleting(false);
    }
  };

  return {
    isAr,
    locale,
    currencyCode,
    zones,
    searchQuery,
    setSearchQuery,
    statusFilter,
    setStatusFilter,
    safePage,
    totalPages,
    setPage,
    filteredZones,
    pagedZones,
    loading,
    activeLoadError,
    mutationError,
    conflictError,
    setConflictError,
    notice,
    setNotice,
    busyZoneIds,
    reloadZones,
    modalMode,
    zoneName,
    setZoneName,
    zoneFlatFee,
    setZoneFlatFee,
    zoneIsEnabled,
    setZoneIsEnabled,
    validationError,
    setValidationError,
    formApiError,
    submitting,
    openCreateModal,
    openEditModal,
    closeModal,
    handleToggleEnabled,
    handleSubmit,
    deleteTarget,
    setDeleteTarget,
    deleting,
    deleteError,
    setDeleteError,
    handleConfirmDelete,
  };
}
