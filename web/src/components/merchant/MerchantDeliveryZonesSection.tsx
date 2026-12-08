import { useCallback, useEffect, useState, type FormEvent } from 'react';
import { Edit3, Plus, RefreshCw } from 'lucide-react';
import type { ApiError } from '@/api/client';
import type { MerchantDeliveryZoneDto, PublicStoreIdentityDto } from '@/api/contracts';
import { merchantApi } from '@/api/endpoints';
import { ApiErrorBanner } from '@/components/shared/ApiErrorBanner';
import { Badge } from '@/components/ui/badge';
import { Button } from '@/components/ui/button';
import {
  Card,
  CardContent,
  CardDescription,
  CardHeader,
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
      <div className="flex flex-wrap items-center gap-1.5">
        <Button
          size="sm"
          variant="outline"
          disabled={isBusy}
          onClick={() => openEditModal(zone)}
        >
          <Edit3 className="size-3.5" aria-hidden="true" />
          <span>{isAr ? 'تعديل' : 'Edit'}</span>
        </Button>
        <Button
          size="sm"
          variant={zone.isEnabled ? 'secondary' : 'default'}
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

      <Card>
        <CardHeader className="flex flex-col gap-3 sm:flex-row sm:items-center sm:justify-between">
          <div>
            <h1 className="text-xl font-bold tracking-tight text-foreground">
              {isAr ? 'مناطق التوصيل' : 'Delivery Zones'}
            </h1>
            <CardDescription>
              {isAr
                ? 'إدارة نطاقات التوصيل والرسوم الثابتة لكل منطقة وحالة تفعيلها في صفحة الدفع.'
                : 'Configure store delivery zones, flat fees, and enabled availability at checkout.'}
            </CardDescription>
          </div>

          <div className="flex flex-wrap items-center gap-2">
            <Button size="sm" variant="outline" onClick={reloadZones} disabled={loading}>
              <RefreshCw className="size-3.5" aria-hidden="true" />
              <span>{isAr ? 'تحديث' : 'Refresh'}</span>
            </Button>
            <Button size="sm" effect="specular" onClick={openCreateModal}>
              <Plus className="size-3.5" aria-hidden="true" />
              <span>{isAr ? 'منطقة جديدة' : 'New Zone'}</span>
            </Button>
          </div>
        </CardHeader>

        <CardContent className="space-y-4">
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
            <div className="space-y-3 rounded-[var(--radius-control)] border border-dashed border-border bg-well/45 px-4 py-10 text-center">
              <p className="text-base font-semibold text-foreground">
                {isAr ? 'لا توجد مناطق توصيل مضافة بعد.' : 'No delivery zones configured yet.'}
              </p>
              <p className="text-sm text-muted-foreground">
                {isAr
                  ? 'أضف منطقة توصيل برسوم ثابتة ليتمكن العملاء من اختيار التوصيل عند إتمام الطلب.'
                  : 'Create at least one enabled delivery zone so customers can place delivery orders.'}
              </p>
              <Button size="sm" onClick={openCreateModal}>
                {isAr ? 'إضافة منطقة توصيل' : 'Create Delivery Zone'}
              </Button>
            </div>
          ) : (
            <>
              {activeLoadError && <ApiErrorBanner error={activeLoadError} />}

              {!isCompactViewport ? (
                <div>
                  <Table>
                  <TableCaption className="sr-only">
                    {isAr ? 'جدول مناطق التوصيل' : 'Delivery zones table'}
                  </TableCaption>
                  <TableHeader>
                    <TableRow>
                      <TableHead>{isAr ? 'المنطقة' : 'Zone'}</TableHead>
                      <TableHead>{isAr ? 'الرسوم الثابتة' : 'Flat Fee'}</TableHead>
                      <TableHead>{isAr ? 'الحالة' : 'Status'}</TableHead>
                      <TableHead>{isAr ? 'تاريخ الإنشاء' : 'Created'}</TableHead>
                      <TableHead>{isAr ? 'الإجراءات' : 'Actions'}</TableHead>
                    </TableRow>
                  </TableHeader>
                  <TableBody>
                    {zones.map(zone => (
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
                        <TableCell>
                          <Badge variant={zone.isEnabled ? 'success' : 'outline'}>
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
                {zones.map(zone => (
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
                        </div>
                      </div>
                      <Badge variant={zone.isEnabled ? 'success' : 'outline'}>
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
        <DialogContent>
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
    </div>
  );
}
