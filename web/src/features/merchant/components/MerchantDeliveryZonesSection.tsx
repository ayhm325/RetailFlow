import { useCallback, useEffect, useMemo, useState, type FormEvent } from 'react';
import { Edit3, MapPin, Plus, RefreshCw, Search, SearchX, Trash2, X } from 'lucide-react';
import type { ApiError } from '@/api/client';
import type { MerchantDeliveryZoneDto, PublicStoreIdentityDto } from '@/api/contracts';
import { merchantApi } from '@/api/endpoints';
import { ApiErrorBanner } from '@/components/shared/ApiErrorBanner';
import { Badge } from '@/components/ui/badge';
import { Button } from '@/components/ui/button';
import {
  Card,
  CardContent,
} from '@/components/ui/card';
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
import { NumericInput } from '@/components/ui/numeric-input';
import {
  Select,
  SelectContent,
  SelectItem,
  SelectTrigger,
  SelectValue,
} from '@/components/ui/select';
import { Skeleton } from '@/components/ui/skeleton';
import {
  Table,
  TableBody,
  TableCaption,
  TableCell,
  TableHead,
  TableHeader,
  TableRow,
} from '@/components/ui/table';
import { useAppPreferences } from '@/lib/app-preferences';
import {
  formatDateTime,
  formatMoneyAmount,
  formatNumber,
  getCurrencyMinorUnit,
  hasValidCurrencyPrecision,
} from '@/lib/format';
import {
  ConcurrencyConflictBanner,
  OperationNoticeBanner,
  SectionErrorState,
} from './MerchantFeedbackBanners';
import { isAbortError, isConcurrencyConflictError, toApiError } from './merchant-labels';
import { useCompactViewport } from './use-compact-viewport';
import { MerchantActiveFilterChips, type ActiveFilterChip } from './shared/MerchantActiveFilterChips';
import { MerchantEmptyState } from './shared/MerchantEmptyState';
import { MerchantPageHeader } from './shared/MerchantPageHeader';
import { MerchantPagination } from './shared/MerchantPagination';

export function MerchantDeliveryZonesSection({
  slug,
  store,
  onNavigate,
}: {
  slug: string;
  store?: PublicStoreIdentityDto | null;
  onNavigate: (to: string) => void;
}) {
  const { isAr, locale } = useAppPreferences();
  const isCompactViewport = useCompactViewport();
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

  const ZONES_PAGE_SIZE = 20;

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

  const renderZoneActions = (zone: MerchantDeliveryZoneDto) => {
    const isBusy = Boolean(busyZoneIds[zone.id]);

    return (
      <div className="flex flex-wrap items-center gap-1">
        <Button
          size="sm"
          variant="outline"
          className="min-h-8 px-2.5 text-xs"
          specularProps={{ webgl: false }}
          disabled={isBusy}
          onClick={() => openEditModal(zone)}
        >
          <Edit3 className="size-3.5" aria-hidden="true" />
          <span>{isAr ? 'تعديل' : 'Edit'}</span>
        </Button>
        <Button
          size="sm"
          variant={zone.isEnabled ? 'secondary' : 'default'}
          className="min-h-8 px-2.5 text-xs"
          specularProps={{ webgl: false }}
          disabled={isBusy}
          onClick={() => void handleToggleEnabled(zone)}
        >
          {zone.isEnabled
            ? isAr
              ? 'تعطيل'
              : 'Disable'
            : isAr
              ? 'تفعيل'
              : 'Enable'}
        </Button>
        <Button
          size="sm"
          variant="outline"
          className="min-h-8 px-2 text-xs"
          specularProps={{ webgl: false }}
          disabled={isBusy}
          aria-label={isAr ? `حذف ${zone.name}` : `Delete ${zone.name}`}
          onClick={() => {
            setDeleteError(null);
            setDeleteTarget(zone);
          }}
        >
          <Trash2 className="size-3.5 text-destructive" aria-hidden="true" />
        </Button>
      </div>
    );
  };

  return (
    <div className="space-y-4">
      <ConcurrencyConflictBanner
        error={conflictError}
        onDismiss={() => setConflictError(null)}
        onRetryRefresh={reloadZones}
      />
      <OperationNoticeBanner message={notice} onDismiss={() => setNotice(null)} />
      {mutationError && <ApiErrorBanner error={mutationError} />}

      <MerchantPageHeader
        eyebrow={isAr ? 'العمليات والتوصيل' : 'Operations & Delivery'}
        title={isAr ? 'مناطق التوصيل' : 'Delivery Zones'}
        description={
          isAr
            ? 'إدارة نطاقات التوصيل والرسوم الثابتة لكل منطقة وحالة تفعيلها في صفحة الدفع.'
            : 'Configure store delivery zones, flat fees, and enabled availability at checkout.'
        }
        actions={
          <>
            <Button size="sm" variant="outline" onClick={reloadZones} disabled={loading}>
              <RefreshCw className="size-3.5" aria-hidden="true" />
              <span>{isAr ? 'تحديث' : 'Refresh'}</span>
            </Button>
            <Button size="sm" effect="specular" onClick={openCreateModal}>
              <Plus className="size-3.5" aria-hidden="true" />
              <span>{isAr ? 'منطقة جديدة' : 'New Zone'}</span>
            </Button>
          </>
        }
      />

      <Card>
        <CardContent className="space-y-4 pt-6">
          {activeLoadError && !zones ? (
            <SectionErrorState
              error={activeLoadError}
              slug={slug}
              onRetry={reloadZones}
              onNavigate={onNavigate}
            />
          ) : loading && !zones ? (
            <div role="status" aria-live="polite" className="space-y-3">
              <span className="sr-only">
                {isAr ? 'جارٍ تحميل مناطق التوصيل...' : 'Loading delivery zones...'}
              </span>
              <Skeleton className="h-12 w-full" />
              <Skeleton className="h-12 w-full" />
              <Skeleton className="h-12 w-full" />
            </div>
          ) : !zones || zones.length === 0 ? (
            <MerchantEmptyState
              variant="no-data"
              headingLevel="h2"
              icon={MapPin}
              title={isAr ? 'لا توجد مناطق توصيل مضافة بعد.' : 'No delivery zones configured yet.'}
              description={
                isAr
                  ? 'أضف منطقة توصيل برسوم ثابتة ليتمكن العملاء من اختيار التوصيل عند إتمام الطلب.'
                  : 'Create at least one enabled delivery zone so customers can place delivery orders.'
              }
              primaryAction={{
                label: isAr ? 'إضافة منطقة توصيل' : 'Create Delivery Zone',
                icon: Plus,
                onClick: openCreateModal,
              }}
            />
          ) : (
            <>
              {activeLoadError && <ApiErrorBanner error={activeLoadError} />}

              <div className="space-y-2.5 px-4 sm:px-6">
              <div className="flex flex-wrap items-center justify-between gap-3">
                <div className="flex flex-wrap items-center gap-2 flex-1">
                  <div className="relative min-w-[200px] flex-1 sm:max-w-xs">
                    <Search
                      className="pointer-events-none absolute top-1/2 size-4 -translate-y-1/2 text-muted-foreground start-3"
                      aria-hidden="true"
                    />
                    <Input
                      type="search"
                      value={searchQuery}
                      onChange={e => {
                        setSearchQuery(e.target.value);
                        setPage(1);
                      }}
                      placeholder={isAr ? 'ابحث باسم المنطقة...' : 'Search by zone name...'}
                      aria-label={isAr ? 'بحث في مناطق التوصيل' : 'Search delivery zones'}
                      className="ps-9"
                    />
                  </div>
                  <Select
                    dir={isAr ? 'rtl' : 'ltr'}
                    value={statusFilter}
                    onValueChange={val => {
                      setStatusFilter(val as 'all' | 'enabled' | 'disabled');
                      setPage(1);
                    }}
                  >
                    <SelectTrigger
                      aria-label={isAr ? 'تصفية حسب الحالة' : 'Filter by status'}
                      className="w-[140px]"
                    >
                      <SelectValue />
                    </SelectTrigger>
                    <SelectContent>
                      <SelectItem value="all">{isAr ? 'كل الحالات' : 'All statuses'}</SelectItem>
                      <SelectItem value="enabled">{isAr ? 'مفعّلة' : 'Enabled'}</SelectItem>
                      <SelectItem value="disabled">{isAr ? 'معطّلة' : 'Disabled'}</SelectItem>
                    </SelectContent>
                  </Select>
                </div>
                <div className="flex items-center gap-2 text-xs text-muted-foreground">
                  <span>
                    {isAr
                      ? `${formatNumber(filteredZones.length, locale)} من ${formatNumber(zones.length, locale)} منطقة`
                      : `${formatNumber(filteredZones.length, locale)} of ${formatNumber(zones.length, locale)} zones`}
                  </span>
                  {(searchQuery.trim() || statusFilter !== 'all') && (
                    <Button
                      type="button"
                      size="icon"
                      variant="outline"
                      aria-label={isAr ? 'مسح البحث' : 'Clear search'}
                      onClick={() => {
                        setSearchQuery('');
                        setStatusFilter('all');
                        setPage(1);
                      }}
                    >
                      <X className="size-4" aria-hidden="true" />
                    </Button>
                  )}
                </div>
              </div>

              <MerchantActiveFilterChips
                chips={[
                  ...(searchQuery.trim()
                    ? [
                        {
                          key: 'q',
                          label: isAr ? 'بحث' : 'Search',
                          value: searchQuery.trim(),
                          onRemove: () => {
                            setSearchQuery('');
                            setPage(1);
                          },
                        } satisfies ActiveFilterChip,
                      ]
                    : []),
                  ...(statusFilter !== 'all'
                    ? [
                        {
                          key: 'status',
                          label: isAr ? 'الحالة' : 'Status',
                          value:
                            statusFilter === 'enabled'
                              ? isAr
                                ? 'مفعّلة'
                                : 'Enabled'
                              : isAr
                                ? 'معطّلة'
                                : 'Disabled',
                          onRemove: () => {
                            setStatusFilter('all');
                            setPage(1);
                          },
                        } satisfies ActiveFilterChip,
                      ]
                    : []),
                ]}
                onClearAll={() => {
                  setSearchQuery('');
                  setStatusFilter('all');
                  setPage(1);
                }}
              />
              </div>

              {filteredZones.length === 0 ? (
                <MerchantEmptyState
                  variant="no-results"
                  headingLevel="h2"
                  icon={SearchX}
                  title={isAr ? 'لا توجد مناطق توصيل مطابقة.' : 'No delivery zones match your filters.'}
                  description={isAr ? 'جرّب اسمًا آخر أو امسح عوامل التصفية.' : 'Try another name or clear the active filters.'}
                  primaryAction={{
                    label: isAr ? 'مسح الفلاتر' : 'Clear filters',
                    onClick: () => {
                      setSearchQuery('');
                      setStatusFilter('all');
                      setPage(1);
                    },
                  }}
                />
              ) : !isCompactViewport ? (
                <div>
                  <Table>
                  <TableCaption className="sr-only">
                    {isAr ? 'جدول مناطق التوصيل' : 'Delivery zones table'}
                  </TableCaption>
                  <TableHeader>
                    <TableRow>
                      <TableHead>{isAr ? 'المنطقة' : 'Zone'}</TableHead>
                      <TableHead>{isAr ? 'الرسوم الثابتة' : 'Flat Fee'}</TableHead>
                      <TableHead>{isAr ? 'الطلبات' : 'Orders'}</TableHead>
                      <TableHead>{isAr ? 'الحالة' : 'Status'}</TableHead>
                      <TableHead>{isAr ? 'تاريخ الإنشاء' : 'Created'}</TableHead>
                      <TableHead>{isAr ? 'الإجراءات' : 'Actions'}</TableHead>
                    </TableRow>
                  </TableHeader>
                  <TableBody>
                    {pagedZones.map(zone => (
                      <TableRow key={zone.id}>
                        <TableCell className="font-semibold text-foreground">
                          {zone.name}
                        </TableCell>
                        <TableCell className="font-medium">
                          {formatMoneyAmount(zone.flatFee, locale, currencyCode)}
                          {currencyCode ? (
                            <>
                              {' '}
                              <bdi dir="ltr">{currencyCode}</bdi>
                            </>
                          ) : null}
                        </TableCell>
                        <TableCell className="tabular-nums text-xs text-muted-foreground">
                          {formatNumber(zone.orderCount ?? 0, locale)}
                        </TableCell>
                        <TableCell>
                          <Badge variant={zone.isEnabled ? 'success' : 'neutral'}>
                            {zone.isEnabled
                              ? isAr
                                ? 'مفعّلة'
                                : 'Enabled'
                              : isAr
                                ? 'معطّلة'
                                : 'Disabled'}
                          </Badge>
                        </TableCell>
                        <TableCell className="text-xs text-muted-foreground">
                          {zone.createdAtUtc
                            ? formatDateTime(new Date(zone.createdAtUtc), locale, {
                                dateStyle: 'medium',
                              })
                            : '—'}
                        </TableCell>
                        <TableCell>{renderZoneActions(zone)}</TableCell>
                      </TableRow>
                    ))}
                  </TableBody>
                </Table>
              </div>
              ) : (
              <div className="space-y-3">
                {pagedZones.map(zone => (
                  <div
                    key={zone.id}
                    className="rounded-[var(--radius-card)] border border-border bg-well/40 p-4 space-y-3"
                  >
                    <div className="flex items-start justify-between gap-2">
                      <div>
                        <div className="font-semibold text-foreground">{zone.name}</div>
                        <div className="text-xs text-muted-foreground">
                          {zone.createdAtUtc
                            ? formatDateTime(new Date(zone.createdAtUtc), locale, {
                                dateStyle: 'medium',
                              })
                            : null}
                          {' · '}
                          {isAr
                            ? `${formatNumber(zone.orderCount ?? 0, locale)} طلب`
                            : `${formatNumber(zone.orderCount ?? 0, locale)} orders`}
                        </div>
                      </div>
                      <Badge variant={zone.isEnabled ? 'success' : 'neutral'}>
                        {zone.isEnabled
                          ? isAr
                            ? 'مفعّلة'
                            : 'Enabled'
                          : isAr
                            ? 'معطّلة'
                            : 'Disabled'}
                      </Badge>
                    </div>

                    <div className="flex flex-wrap items-center justify-between gap-2">
                      <div className="text-sm font-semibold text-foreground">
                        {formatMoneyAmount(zone.flatFee, locale, currencyCode)}
                        {currencyCode ? (
                          <>
                            {' '}
                            <bdi dir="ltr">{currencyCode}</bdi>
                          </>
                        ) : null}
                      </div>
                      {renderZoneActions(zone)}
                    </div>
                  </div>
                ))}
              </div>
              )}

              <div className="px-4 sm:px-6">
                <MerchantPagination
                  page={safePage}
                  totalPages={totalPages}
                  totalCount={filteredZones.length}
                  onPageChange={nextPage => setPage(Math.min(totalPages, Math.max(1, nextPage)))}
                />
              </div>
            </>
          )}
        </CardContent>
      </Card>

      {/* Create / Edit Delivery Zone Dialog */}
      <Dialog
        open={Boolean(modalMode)}
        onOpenChange={open => {
          if (!open) closeModal();
        }}
      >
        <DialogContent className="rf-merchant-portal max-h-[90vh] overflow-y-auto">
          <DialogHeader>
            <DialogTitle>
              {modalMode === 'edit'
                ? isAr
                  ? 'تعديل منطقة التوصيل'
                  : 'Edit Delivery Zone'
                : isAr
                  ? 'إضافة منطقة توصيل'
                  : 'Create Delivery Zone'}
            </DialogTitle>
            <DialogDescription>
              {isAr
                ? 'حدد اسم المنطقة، الرسوم الثابتة وفق دقة عملة المتجر، وحالة إتاحتها للعملاء.'
                : 'Configure the zone name, flat delivery fee matching store currency precision, and enabled status.'}
            </DialogDescription>
          </DialogHeader>

          <form onSubmit={handleSubmit} className="space-y-3.5" noValidate>
            {formApiError && <ApiErrorBanner error={formApiError} />}

            <div className="space-y-1.5">
              <Label htmlFor="mZoneName">
                {isAr ? 'اسم المنطقة' : 'Zone Name'}
              </Label>
              <Input
                id="mZoneName"
                value={zoneName}
                onChange={e => setZoneName(e.target.value)}
                maxLength={200}
                disabled={submitting}
                required
              />
            </div>

            <div className="grid grid-cols-1 gap-3 sm:grid-cols-2">
              <div className="space-y-1.5">
                <Label htmlFor="mZoneFee">
                  {isAr ? 'رسوم التوصيل الثابتة' : 'Flat Fee'}
                  {currencyCode ? ` (${currencyCode})` : ''}
                </Label>
                <NumericInput
                  id="mZoneFee"
                  value={zoneFlatFee}
                  onValueChange={val => {
                    setZoneFlatFee(val);
                    if (validationError) setValidationError(null);
                  }}
                  disabled={submitting}
                  aria-invalid={Boolean(validationError)}
                  placeholder="0.00"
                />
              </div>

              <div className="space-y-1.5">
                <Label htmlFor="mZoneEnabled">
                  {isAr ? 'حالة المنطقة' : 'Zone Status'}
                </Label>
                <Select
                  dir={isAr ? 'rtl' : 'ltr'}
                  value={zoneIsEnabled}
                  onValueChange={val => setZoneIsEnabled(val as 'true' | 'false')}
                  disabled={submitting}
                >
                  <SelectTrigger id="mZoneEnabled" className="w-full">
                    <SelectValue />
                  </SelectTrigger>
                  <SelectContent>
                    <SelectItem value="true">{isAr ? 'مفعّلة' : 'Enabled'}</SelectItem>
                    <SelectItem value="false">{isAr ? 'معطّلة' : 'Disabled'}</SelectItem>
                  </SelectContent>
                </Select>
              </div>
            </div>

            {validationError && (
              <p role="alert" className="text-xs font-medium text-destructive">
                {validationError}
              </p>
            )}

            <p className="rounded-[var(--radius-control)] border border-border bg-well/50 px-3 py-2 text-xs text-muted-foreground">
              {isAr
                ? 'ملاحظة: تسري التغييرات على رسوم التوصيل أو حالة المنطقة على طلبات إتمام الشراء (Checkout) القادمة فقط.'
                : 'Note: Changes to delivery fees or zone status apply to upcoming checkouts only.'}
            </p>

            <DialogFooter>
              <Button
                type="button"
                variant="outline"
                disabled={submitting}
                onClick={closeModal}
              >
                {isAr ? 'إلغاء' : 'Cancel'}
              </Button>
              <Button type="submit" disabled={submitting}>
                {submitting
                  ? isAr
                    ? 'جارٍ الحفظ...'
                    : 'Saving...'
                  : modalMode === 'edit'
                    ? isAr
                      ? 'حفظ التعديلات'
                      : 'Save Changes'
                    : isAr
                      ? 'إنشاء المنطقة'
                      : 'Create Zone'}
              </Button>
            </DialogFooter>
          </form>
        </DialogContent>
      </Dialog>

      {/* Delete Delivery Zone Confirmation Dialog */}
      <Dialog
        open={Boolean(deleteTarget)}
        onOpenChange={open => {
          if (!open && !deleting) {
            setDeleteTarget(null);
            setDeleteError(null);
          }
        }}
      >
        <DialogContent className="rf-merchant-portal max-h-[90vh] overflow-y-auto">
          <DialogHeader>
            <DialogTitle>{isAr ? 'حذف منطقة التوصيل' : 'Delete Delivery Zone'}</DialogTitle>
            <DialogDescription>
              {deleteTarget && (deleteTarget.orderCount ?? 0) > 0
                ? isAr
                  ? `لا يمكن حذف «${deleteTarget.name}» لأنها مرتبطة بطلبات سابقة (${formatNumber(deleteTarget.orderCount ?? 0, locale)}). قم بتعطيلها بدلاً من الحذف لإيقاف ظهورها في الدفع الجديد.`
                  : `"${deleteTarget.name}" cannot be deleted because it is referenced by ${formatNumber(deleteTarget.orderCount ?? 0, locale)} existing order(s). Disable it instead to exclude it from new checkouts.`
                : isAr
                  ? `هل أنت متأكد من حذف منطقة التوصيل «${deleteTarget?.name ?? ''}»؟ لا يمكن التراجع عن هذا الإجراء.`
                  : `Are you sure you want to delete "${deleteTarget?.name ?? ''}"? This action cannot be undone.`}
            </DialogDescription>
          </DialogHeader>
          {deleteError && <ApiErrorBanner error={deleteError} />}
          <DialogFooter>
            <Button
              type="button"
              variant="outline"
              disabled={deleting}
              onClick={() => {
                setDeleteTarget(null);
                setDeleteError(null);
              }}
            >
              {isAr ? 'إلغاء' : 'Cancel'}
            </Button>
            <Button
              type="button"
              variant="destructive"
              disabled={deleting || !deleteTarget || (deleteTarget.orderCount ?? 0) > 0}
              onClick={async () => {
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
              }}
            >
              {deleting ? (isAr ? 'جارٍ الحذف...' : 'Deleting...') : isAr ? 'تأكيد الحذف' : 'Confirm Delete'}
            </Button>
          </DialogFooter>
        </DialogContent>
      </Dialog>
    </div>
  );
}
