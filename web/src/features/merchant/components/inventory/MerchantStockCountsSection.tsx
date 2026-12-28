import { useCallback, useEffect, useState } from 'react';
import { ClipboardList, Lock, PlusCircle, RefreshCw, ShieldCheck, Unlock } from 'lucide-react';
import type { ApiError } from '@/api/client';
import {
  StockCountLineStatus,
  StockCountStatus,
  VarianceReasonCode,
  type StockCountLineDto,
  type StockCountSessionDto,
} from '@/api/contracts';
import { merchantApi } from '@/api/endpoints';
import Stepper, { Step } from '@/components/effects/Stepper';
import { ApiErrorBanner } from '@/components/shared/ApiErrorBanner';
import { Badge } from '@/components/ui/badge';
import { Button } from '@/components/ui/button';
import { Card, CardContent, CardHeader, CardTitle } from '@/components/ui/card';
import { Input } from '@/components/ui/input';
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
import { formatDateTime, formatNumber } from '@/lib/format';
import { isAbortError, toApiError } from '../merchant-labels';
import { useCompactViewport } from '../use-compact-viewport';
import { MerchantAnimatedCounter } from '../shared/MerchantAnimatedCounter';
import { MerchantDataTable } from '../shared/MerchantDataTable';
import { MerchantEmptyState } from '../shared/MerchantEmptyState';
import { MerchantPageHeader } from '../shared/MerchantPageHeader';
import { MERCHANT_THEME_COLORS } from '../shared/merchant-theme-colors';

interface MerchantStockCountsSectionProps {
  slug: string;
}

export function MerchantStockCountsSection({ slug }: MerchantStockCountsSectionProps) {
  const { isAr, locale } = useAppPreferences();
  const isCompactViewport = useCompactViewport();
  const [sessions, setSessions] = useState<StockCountSessionDto[]>([]);
  const [activeSession, setActiveSession] = useState<StockCountSessionDto | null>(null);
  const [countInputs, setCountInputs] = useState<Record<string, string>>({});
  const [reasonInputs, setReasonInputs] = useState<Record<string, VarianceReasonCode>>({});
  const [noteInputs, setNoteInputs] = useState<Record<string, string>>({});
  const [rejectLines, setRejectLines] = useState<Record<string, boolean>>({});
  const [loading, setLoading] = useState(true);
  const [busy, setBusy] = useState(false);
  const [error, setError] = useState<ApiError | null>(null);

  const syncLineInputs = (session: StockCountSessionDto) => {
    const initCounts: Record<string, string> = {};
    const initReasons: Record<string, VarianceReasonCode> = {};
    const initNotes: Record<string, string> = {};
    session.lines.forEach(l => {
      initCounts[l.id] = String(l.countedOnHand ?? l.observedOnHand ?? l.snapshotOnHand);
      if (l.varianceReasonCode !== undefined && l.varianceReasonCode !== null) {
        initReasons[l.id] = l.varianceReasonCode;
      }
      if (l.decisionNote) {
        initNotes[l.id] = l.decisionNote;
      }
    });
    setCountInputs(initCounts);
    setReasonInputs(initReasons);
    setNoteInputs(initNotes);
    setRejectLines({});
  };

  const loadSessions = useCallback(
    async (signal?: AbortSignal) => {
      setLoading(true);
      setError(null);
      try {
        const res = await merchantApi.getStockCounts(slug, 1, 20, signal);
        if (!signal?.aborted) {
          setSessions(res.items);
          setActiveSession(prev =>
            prev ? res.items.find(s => s.id === prev.id) ?? res.items[0] ?? null : res.items[0] ?? null
          );
        }
      } catch (err) {
        if (signal?.aborted || isAbortError(err)) return;
        setError(toApiError(err, 'Failed to load stock counts'));
      } finally {
        if (!signal?.aborted) setLoading(false);
      }
    },
    [slug]
  );

  useEffect(() => {
    const controller = new AbortController();
    void Promise.resolve().then(() => {
      if (!controller.signal.aborted) return loadSessions(controller.signal);
      return undefined;
    });
    return () => controller.abort();
  }, [loadSessions]);

  const handleCreate = async (afterInventoryItemId?: string | null) => {
    setBusy(true);
    setError(null);
    try {
      const created = await merchantApi.createStockCount(slug, {
        afterInventoryItemId: afterInventoryItemId ?? undefined,
      });
      await loadSessions();
      setActiveSession(created);
      syncLineInputs(created);
    } catch (err) {
      setError(toApiError(err, 'Failed to create stock count session'));
    } finally {
      setBusy(false);
    }
  };

  const handleBeginLine = async (line: StockCountLineDto) => {
    if (!activeSession) return;
    setBusy(true);
    setError(null);
    try {
      const updated = await merchantApi.beginStockCountLine(
        slug,
        activeSession.id,
        line.id,
        activeSession.version
      );
      setActiveSession(updated);
      const updatedLine = updated.lines.find(l => l.id === line.id);
      if (updatedLine) {
        setCountInputs(prev => ({
          ...prev,
          [line.id]: String(updatedLine.observedOnHand ?? updatedLine.snapshotOnHand),
        }));
      }
      await loadSessions();
    } catch (err) {
      setError(toApiError(err, 'Failed to acquire physical count lock'));
    } finally {
      setBusy(false);
    }
  };

  const handleRenewLine = async (lineId: string) => {
    if (!activeSession) return;
    setBusy(true);
    setError(null);
    try {
      const updated = await merchantApi.renewStockCountLine(
        slug,
        activeSession.id,
        lineId,
        activeSession.version
      );
      setActiveSession(updated);
      await loadSessions();
    } catch (err) {
      setError(toApiError(err, 'Failed to renew count lock'));
    } finally {
      setBusy(false);
    }
  };

  const handleCancelLineLock = async (lineId: string) => {
    if (!activeSession) return;
    setBusy(true);
    setError(null);
    try {
      const updated = await merchantApi.cancelStockCountLine(
        slug,
        activeSession.id,
        lineId,
        activeSession.version
      );
      setActiveSession(updated);
      await loadSessions();
    } catch (err) {
      setError(toApiError(err, 'Failed to release count lock'));
    } finally {
      setBusy(false);
    }
  };

  const handleSubmitSingleLine = async (line: StockCountLineDto) => {
    if (!activeSession) return;
    const raw = countInputs[line.id] ?? String(line.observedOnHand ?? line.snapshotOnHand);
    const num = Number(raw);
    if (raw.trim() === '' || !Number.isFinite(num) || !Number.isInteger(num) || num < 0) {
      setError(
        toApiError(
          new Error(
            isAr
              ? `كمية غير صالحة للمنتج "${line.productName}".`
              : `Invalid count for "${line.productName}".`
          ),
          'Invalid physical count'
        )
      );
      return;
    }

    const baseline = line.observedOnHand ?? line.snapshotOnHand;
    const variance = num - baseline;
    const reasonCode = reasonInputs[line.id] ?? VarianceReasonCode.None;
    if (variance !== 0 && reasonCode === VarianceReasonCode.None) {
      setError(
        toApiError(
          new Error(
            isAr
              ? `يرجى اختيار سبب الفارق للمنتج "${line.productName}".`
              : `Please select a variance reason code for "${line.productName}".`
          ),
          'Variance reason required'
        )
      );
      return;
    }

    setBusy(true);
    setError(null);
    try {
      const updated = await merchantApi.submitStockCountLine(
        slug,
        activeSession.id,
        line.id,
        {
          countedOnHand: num,
          reasonCode: variance === 0 ? VarianceReasonCode.None : reasonCode,
          note: noteInputs[line.id]?.trim() || null,
        },
        activeSession.version
      );
      setActiveSession(updated);
      await loadSessions();
    } catch (err) {
      setError(toApiError(err, 'Failed to submit physical count'));
    } finally {
      setBusy(false);
    }
  };

  const handleReconcile = async () => {
    if (!activeSession) return;
    const decisions = activeSession.lines
      .filter(l => l.lineStatus === StockCountLineStatus.Counted || rejectLines[l.id])
      .map(l => {
        const approve = !rejectLines[l.id];
        return {
          lineId: l.id,
          approve,
          note: noteInputs[l.id]?.trim() || undefined,
        };
      });

    for (const d of decisions) {
      if (!d.approve && !d.note) {
        const target = activeSession.lines.find(l => l.id === d.lineId);
        setError(
          toApiError(
            new Error(
              isAr
                ? `يرجى كتابة سبب الرفض للمنتج "${target?.productName ?? ''}".`
                : `Rejection reason is required for "${target?.productName ?? ''}".`
            ),
            'Rejection reason required'
          )
        );
        return;
      }
    }

    setBusy(true);
    setError(null);
    try {
      const updated = await merchantApi.reconcileStockCount(
        slug,
        activeSession.id,
        decisions,
        activeSession.version
      );
      setActiveSession(updated);
      await loadSessions();
    } catch (err) {
      setError(toApiError(err, 'Failed to reconcile stock count'));
    } finally {
      setBusy(false);
    }
  };

  const handleCancelSession = async () => {
    if (!activeSession) return;
    setBusy(true);
    setError(null);
    try {
      const updated = await merchantApi.cancelStockCount(
        slug,
        activeSession.id,
        activeSession.version
      );
      setActiveSession(updated);
      await loadSessions();
    } catch (err) {
      setError(toApiError(err, 'Failed to cancel stock count'));
    } finally {
      setBusy(false);
    }
  };

  const statusLabel = (s: StockCountStatus) => {
    switch (s) {
      case StockCountStatus.Completed:
        return isAr ? 'مكتمل' : 'Completed';
      case StockCountStatus.CompletedWithExceptions:
        return isAr ? 'مكتمل باستثناءات' : 'Completed with Exceptions';
      case StockCountStatus.PendingReview:
        return isAr ? 'قيد المراجعة' : 'Pending Review';
      case StockCountStatus.Draft:
        return isAr ? 'مسودة' : 'Draft';
      case StockCountStatus.Cancelled:
        return isAr ? 'ملغي' : 'Cancelled';
      default:
        return isAr ? 'قيد الجرد' : 'Counting';
    }
  };

  const isTerminal =
    activeSession?.status === StockCountStatus.Completed ||
    activeSession?.status === StockCountStatus.CompletedWithExceptions ||
    activeSession?.status === StockCountStatus.Cancelled;

  const activeStep = activeSession
    ? activeSession.status === StockCountStatus.Completed ||
      activeSession.status === StockCountStatus.CompletedWithExceptions
      ? 4
      : activeSession.status === StockCountStatus.PendingReview
        ? 2
        : 1
    : 1;
  const totalLines = activeSession?.lines.length ?? 0;
  const totalSystemOnHand = activeSession?.lines.reduce((sum, l) => sum + (l.observedOnHand ?? l.snapshotOnHand), 0) ?? 0;
  const totalSystemReserved = activeSession?.lines.reduce((sum, l) => sum + (l.observedReserved ?? l.snapshotReserved), 0) ?? 0;

  return (
    <div className="space-y-5">
      <MerchantPageHeader
        eyebrow={isAr ? 'المخزون' : 'Inventory'}
        title={isAr ? 'جرد ومطابقة المخزون' : 'Stock Counting & Reconciliation'}
        description={
          isAr
            ? 'عدّ فعلي بقفل مؤقت لكل بند، وحفظ خط الأساس وقت المعاينة، ومطابقة آمنة مع المخزون الحي.'
            : 'Per-item counting locks, observation-time baselines, and concurrency-safe ledger reconciliation.'
        }
        leading={
          <span className="inline-flex size-10 items-center justify-center rounded-xl border border-[var(--merchant-primary)]/30 bg-[var(--merchant-primary-soft)] text-[var(--merchant-primary)]">
            <ClipboardList className="size-5" aria-hidden="true" />
          </span>
        }
        actions={
          <>
            <Button type="button" size="sm" variant="outline" onClick={() => void loadSessions()} disabled={loading}>
              <RefreshCw className={loading ? 'size-4 animate-spin' : 'size-4'} aria-hidden="true" />
              <span>{isAr ? 'تحديث' : 'Refresh'}</span>
            </Button>
            <Button type="button" size="sm" onClick={() => void handleCreate()} disabled={busy}>
              <PlusCircle className="size-4" aria-hidden="true" />
              <span>{isAr ? 'بدء جرد جديد' : 'Start Stock Count'}</span>
            </Button>
          </>
        }
      />

      {error && <ApiErrorBanner error={error} />}

      {loading ? (
        <div
          className="grid grid-cols-1 gap-4 lg:grid-cols-3"
          role="status"
          aria-label={isAr ? 'جارٍ تحميل جلسات الجرد...' : 'Loading stock count sessions...'}
        >
          <Skeleton className="h-56 w-full rounded-[var(--radius-card)]" />
          <Skeleton className="h-56 w-full rounded-[var(--radius-card)] lg:col-span-2" />
        </div>
      ) : sessions.length === 0 ? (
        <Card>
          <CardContent className="pt-6">
            <MerchantEmptyState
              icon={ClipboardList}
              title={isAr ? 'لا توجد جلسات جرد بعد' : 'No stock count sessions yet'}
              description={
                isAr
                  ? 'ابدأ جلسة جرد لحساب الكميات الفعلية ومطابقة أي فروقات مع المخزون.'
                  : 'Start a stock count session to verify physical quantities and reconcile variances.'
              }
            />
          </CardContent>
        </Card>
      ) : (
        <div className="grid grid-cols-1 gap-4 lg:grid-cols-3">
          <Card>
            <CardHeader>
              <CardTitle className="text-sm">{isAr ? 'جلسات الجرد' : 'Count Sessions'}</CardTitle>
            </CardHeader>
            <CardContent className="flex flex-col gap-2 text-xs">
              {sessions.map(s => (
                <button
                  key={s.id}
                  type="button"
                  onClick={() => {
                    setActiveSession(s);
                    syncLineInputs(s);
                  }}
                  className={`flex w-full items-center justify-between gap-2 rounded-[var(--radius-control)] border p-2.5 text-start ${
                    activeSession?.id === s.id ? 'border-primary bg-primary/5' : 'border-border'
                  }`}
                >
                  <span className="truncate font-semibold">
                    <bdi dir="ltr">{s.countReference}</bdi>
                  </span>
                  <Badge variant={s.status === StockCountStatus.Completed ? 'default' : 'secondary'}>
                    {statusLabel(s.status)}
                  </Badge>
                </button>
              ))}
            </CardContent>
          </Card>

          <Card className="lg:col-span-2">
            <CardHeader className="flex flex-row flex-wrap items-center justify-between gap-2">
              <div className="flex flex-col gap-1">
                <CardTitle className="text-[15px] font-semibold">
                  {activeSession?.countReference ? (
                    <bdi dir="ltr">{activeSession.countReference}</bdi>
                  ) : null}
                </CardTitle>
                {activeSession && typeof activeSession.totalEligibleItems === 'number' && activeSession.totalEligibleItems > 0 && (
                  <p className="text-[11px] text-muted-foreground tabular-nums">
                    {isAr
                      ? `التغطية: ${activeSession.includedItems ?? totalLines} من ${activeSession.totalEligibleItems} بند (المستبعد: ${activeSession.excludedItems ?? 0})`
                      : `Coverage: ${activeSession.includedItems ?? totalLines} of ${activeSession.totalEligibleItems} items (Excluded: ${activeSession.excludedItems ?? 0})`}
                  </p>
                )}
              </div>
              {activeSession && !isTerminal && (
                <div className="flex flex-wrap items-center gap-2">
                  {activeSession.nextCursorInventoryItemId && (
                    <Button
                      type="button"
                      size="sm"
                      variant="outline"
                      disabled={busy}
                      onClick={() => void handleCreate(activeSession.nextCursorInventoryItemId)}
                    >
                      {isAr ? 'جرد الدفعة التالية' : 'Count Next Batch'}
                    </Button>
                  )}
                  <Button type="button" size="sm" variant="outline" disabled={busy} onClick={() => void handleCancelSession()}>
                    {isAr ? 'إلغاء الجرد' : 'Cancel Session'}
                  </Button>
                  {activeSession.status === StockCountStatus.PendingReview && (
                    <Button type="button" size="sm" disabled={busy} onClick={() => void handleReconcile()}>
                      <ShieldCheck className="size-4" aria-hidden="true" />
                      <span>{isAr ? 'اعتماد وتطبيق التسوية' : 'Approve & Reconcile'}</span>
                    </Button>
                  )}
                </div>
              )}
            </CardHeader>
            <CardContent className="space-y-4 text-xs">
              {activeSession && (
                <div className="space-y-3 rounded-xl border border-border bg-[var(--merchant-background)]/65 p-3">
                  <Stepper
                    step={activeStep}
                    indicator="numbers"
                    orientation="horizontal"
                    transition="fade"
                    linear={true}
                    disableStepIndicators={true}
                    showFooter={false}
                    theme="light"
                    accentColor={MERCHANT_THEME_COLORS.primary}
                    frame={false}
                    radius={10}
                    width="100%"
                  >
                    <Step title={isAr ? 'قيد الجرد' : 'Counting'} />
                    <Step title={isAr ? 'مراجعة الفروقات' : 'Pending Review'} />
                    <Step title={isAr ? 'معتمد ومسوّى' : 'Reconciled'} />
                  </Stepper>
                  <div className="grid grid-cols-1 gap-2 pt-1 sm:grid-cols-3">
                    <div className="rounded-lg border border-border bg-card px-2.5 py-2">
                      <span className="block text-[11px] text-muted-foreground">{isAr ? 'البنود' : 'Lines'}</span>
                      <MerchantAnimatedCounter value={totalLines} locale={locale} fontSize="1rem" fontWeight={700} />
                    </div>
                    <div className="rounded-lg border border-border bg-card px-2.5 py-2">
                      <span className="block text-[11px] text-muted-foreground">{isAr ? 'الفعلي بالنظام' : 'System On Hand'}</span>
                      <MerchantAnimatedCounter value={totalSystemOnHand} locale={locale} fontSize="1rem" fontWeight={700} />
                    </div>
                    <div className="rounded-lg border border-border bg-card px-2.5 py-2">
                      <span className="block text-[11px] text-muted-foreground">{isAr ? 'المحجوز' : 'Reserved'}</span>
                      <MerchantAnimatedCounter value={totalSystemReserved} locale={locale} fontSize="1rem" fontWeight={700} />
                    </div>
                  </div>
                </div>
              )}
                  <MerchantDataTable
                    isCompactViewport={isCompactViewport}
                    desktopTable={
                      <Table className="text-xs">
                        <TableCaption className="sr-only">
                          {isAr ? 'بنود جلسة جرد المخزون' : 'Stock count session lines'}
                        </TableCaption>
                        <TableHeader>
                          <TableRow>
                            <TableHead>{isAr ? 'الصنف / SKU' : 'Item / SKU'}</TableHead>
                            <TableHead className="text-end">{isAr ? 'الأساس' : 'Baseline'}</TableHead>
                            <TableHead className="text-end">{isAr ? 'الفارق' : 'Variance'}</TableHead>
                            <TableHead className="text-end">{isAr ? 'الإجراء / العد الفعلي' : 'Action / Count'}</TableHead>
                          </TableRow>
                        </TableHeader>
                        <TableBody>
                          {activeSession?.lines.map(line => {
                            const baseline = line.observedOnHand ?? line.snapshotOnHand;
                            const parsedVal = Number(countInputs[line.id] ?? baseline);
                            const previewVariance = Number.isFinite(parsedVal) ? parsedVal - baseline : 0;
                            const displayVariance = line.varianceAtCount ?? (line.hasActiveLease ? previewVariance : null);
                            return (
                              <TableRow key={line.id}>
                                <TableCell className="align-top">
                                  <div className="flex flex-wrap items-center gap-1.5 font-medium text-foreground">
                                    <span>{line.productName}</span>
                                    {line.hasActiveLease && (
                                      <Badge variant="outline" className="gap-1 border-[var(--merchant-warning)] text-[var(--merchant-warning)]">
                                        <Lock className="size-3" aria-hidden="true" />
                                        <span>{isAr ? 'مقفل للعد' : 'Locked'}</span>
                                      </Badge>
                                    )}
                                    {line.lineStatus === StockCountLineStatus.Rejected && (
                                      <Badge variant="destructive">{isAr ? 'مرفوض' : 'Rejected'}</Badge>
                                    )}
                                  </div>
                                  {line.sku && (
                                    <div className="mt-0.5 text-[11px] text-[var(--merchant-text-muted)]">
                                      <bdi dir="ltr">{line.sku}</bdi>
                                    </div>
                                  )}
                                  {line.leaseExpiresAtUtc && line.hasActiveLease && (
                                    <div className="mt-0.5 text-[11px] text-[var(--merchant-warning)] tabular-nums">
                                      {isAr ? 'ينتهي القفل:' : 'Lock expires:'}{' '}
                                      {formatDateTime(new Date(line.leaseExpiresAtUtc), locale)}
                                    </div>
                                  )}
                                  {line.countObservedAtUtc && (
                                    <div className="mt-0.5 text-[11px] text-[var(--merchant-text-muted)] tabular-nums">
                                      {isAr ? 'وقت الرصد:' : 'Observed:'}{' '}
                                      {formatDateTime(new Date(line.countObservedAtUtc), locale)}
                                    </div>
                                  )}
                                  {line.appliedAdjustmentDelta !== null && (
                                    <div className="mt-0.5 text-[11px] text-[var(--merchant-text-muted)] tabular-nums">
                                      {isAr ? 'صافي التعديل المطبّق:' : 'Applied delta:'}{' '}
                                      <bdi
                                        dir="ltr"
                                        className={`font-semibold ${
                                          line.appliedAdjustmentDelta > 0
                                            ? 'text-[var(--merchant-success)]'
                                            : line.appliedAdjustmentDelta < 0
                                              ? 'text-[var(--merchant-danger)]'
                                              : 'text-foreground'
                                        }`}
                                      >
                                        {line.appliedAdjustmentDelta > 0 ? `+${line.appliedAdjustmentDelta}` : line.appliedAdjustmentDelta}
                                      </bdi>
                                    </div>
                                  )}
                                </TableCell>
                                <TableCell className="whitespace-nowrap text-end align-top tabular-nums">
                                  <div className="font-semibold">{formatNumber(baseline, locale)}</div>
                                  <div className="text-[11px] text-[var(--merchant-text-muted)]">
                                    {isAr
                                      ? `محجوز: ${formatNumber(line.observedReserved ?? line.snapshotReserved, locale)}`
                                      : `Res: ${formatNumber(line.observedReserved ?? line.snapshotReserved, locale)}`}
                                  </div>
                                </TableCell>
                                <TableCell className="whitespace-nowrap text-end align-top font-semibold tabular-nums">
                                  {displayVariance === null ? (
                                    <span className="text-[var(--merchant-text-muted)]">—</span>
                                  ) : (
                                    <bdi
                                      dir="ltr"
                                      className={
                                        displayVariance > 0
                                          ? 'text-[var(--merchant-success)]'
                                          : displayVariance < 0
                                            ? 'text-[var(--merchant-danger)]'
                                            : 'text-[var(--merchant-text-muted)]'
                                      }
                                    >
                                      {displayVariance > 0 ? `+${formatNumber(displayVariance, locale)}` : formatNumber(displayVariance, locale)}
                                    </bdi>
                                  )}
                                </TableCell>
                                <TableCell className="text-end align-top">
                                  {isTerminal || line.lineStatus === StockCountLineStatus.ApprovedApplied ? (
                                    <Badge variant="outline" className="tabular-nums">
                                      {isAr ? `الفعلي: ${line.countedOnHand ?? '-'}` : `Counted: ${line.countedOnHand ?? '-'}`}
                                    </Badge>
                                  ) : (
                                    <div className="flex flex-wrap items-center justify-end gap-1.5">
                                      {!line.hasActiveLease && (
                                        <Button type="button" size="sm" variant="outline" disabled={busy} onClick={() => void handleBeginLine(line)}>
                                          <Lock className="size-3" aria-hidden="true" />
                                          <span>{isAr ? 'بدء العد' : 'Begin Count'}</span>
                                        </Button>
                                      )}
                                      {line.hasActiveLease && (
                                        <>
                                          <Input
                                            type="number"
                                            min={0}
                                            aria-label={line.productName}
                                            className="h-8 w-20 text-xs tabular-nums"
                                            value={countInputs[line.id] ?? String(baseline)}
                                            onChange={e => setCountInputs(prev => ({ ...prev, [line.id]: e.target.value }))}
                                          />
                                          {previewVariance !== 0 && (
                                            <select
                                              aria-label={isAr ? 'سبب الفارق' : 'Variance reason'}
                                              value={reasonInputs[line.id] ?? VarianceReasonCode.None}
                                              onChange={e =>
                                                setReasonInputs(prev => ({
                                                  ...prev,
                                                  [line.id]: Number(e.target.value) as VarianceReasonCode,
                                                }))
                                              }
                                              className="h-8 rounded-[var(--radius-control)] border border-input bg-card px-2 text-xs"
                                            >
                                              <option value={VarianceReasonCode.None}>{isAr ? 'اختر السبب' : 'Reason...'}</option>
                                              <option value={VarianceReasonCode.Miscount}>{isAr ? 'خطأ عد سابق' : 'Miscount'}</option>
                                              <option value={VarianceReasonCode.Damaged}>{isAr ? 'تلف' : 'Damaged'}</option>
                                              <option value={VarianceReasonCode.Shrinkage}>{isAr ? 'عجز/فقدان' : 'Shrinkage'}</option>
                                              <option value={VarianceReasonCode.ReceivingCorrection}>{isAr ? 'تصحيح استلام' : 'Receiving Correction'}</option>
                                              <option value={VarianceReasonCode.Other}>{isAr ? 'أخرى' : 'Other'}</option>
                                            </select>
                                          )}
                                          <Button type="button" size="sm" variant="default" disabled={busy} onClick={() => void handleSubmitSingleLine(line)}>
                                            {isAr ? 'حفظ العد' : 'Save Count'}
                                          </Button>
                                          <Button type="button" size="sm" variant="ghost" disabled={busy} onClick={() => void handleRenewLine(line.id)}>
                                            {isAr ? 'تمديد' : 'Renew'}
                                          </Button>
                                          <Button
                                            type="button"
                                            size="sm"
                                            variant="ghost"
                                            aria-label={isAr ? `تحرير قفل ${line.productName}` : `Release lock for ${line.productName}`}
                                            disabled={busy}
                                            onClick={() => void handleCancelLineLock(line.id)}
                                          >
                                            <Unlock className="size-3" aria-hidden="true" />
                                          </Button>
                                        </>
                                      )}
                                      {!line.hasActiveLease && activeSession.status === StockCountStatus.PendingReview && line.lineStatus === StockCountLineStatus.Counted && (
                                        <>
                                          <Button
                                            type="button"
                                            size="sm"
                                            variant={rejectLines[line.id] ? 'destructive' : 'outline'}
                                            onClick={() => setRejectLines(prev => ({ ...prev, [line.id]: !prev[line.id] }))}
                                          >
                                            {rejectLines[line.id] ? (isAr ? 'مرفوض' : 'Rejected') : (isAr ? 'رفض البند' : 'Reject')}
                                          </Button>
                                          {rejectLines[line.id] && (
                                            <Input
                                              type="text"
                                              aria-label={isAr ? `سبب رفض ${line.productName}` : `Rejection reason for ${line.productName}`}
                                              placeholder={isAr ? 'سبب الرفض...' : 'Rejection reason...'}
                                              className="h-8 w-36 text-xs"
                                              value={noteInputs[line.id] ?? ''}
                                              onChange={e => setNoteInputs(prev => ({ ...prev, [line.id]: e.target.value }))}
                                            />
                                          )}
                                        </>
                                      )}
                                    </div>
                                  )}
                                </TableCell>
                              </TableRow>
                            );
                          })}
                        </TableBody>
                      </Table>
                    }
                    mobileCards={
                      <div className="space-y-2.5">
                        {activeSession?.lines.map(line => {
                          const baseline = line.observedOnHand ?? line.snapshotOnHand;
                          const parsedVal = Number(countInputs[line.id] ?? baseline);
                          const previewVariance = Number.isFinite(parsedVal) ? parsedVal - baseline : 0;
                          return (
                            <div
                              key={line.id}
                              className="space-y-2.5 rounded-[var(--radius-control)] border border-border bg-[var(--merchant-card-default)] p-3.5"
                            >
                              <div className="flex items-start justify-between gap-2">
                                <div className="min-w-0">
                                  <div className="font-medium text-foreground">{line.productName}</div>
                                  <div className="text-[11px] text-[var(--merchant-text-muted)] tabular-nums">
                                    {line.sku ? <><bdi dir="ltr">{line.sku}</bdi>{' · '}</> : null}
                                    {isAr ? `الأساس: ${formatNumber(baseline, locale)}` : `Baseline: ${formatNumber(baseline, locale)}`}
                                    {line.varianceAtCount !== null && (
                                      <>
                                        {' · '}
                                        <bdi
                                          dir="ltr"
                                          className={`font-semibold ${
                                            line.varianceAtCount > 0
                                              ? 'text-[var(--merchant-success)]'
                                              : line.varianceAtCount < 0
                                                ? 'text-[var(--merchant-danger)]'
                                                : ''
                                          }`}
                                        >
                                          {line.varianceAtCount > 0 ? `+${line.varianceAtCount}` : line.varianceAtCount}
                                        </bdi>
                                      </>
                                    )}
                                  </div>
                                </div>
                                {line.hasActiveLease && (
                                  <Badge variant="outline" className="shrink-0 gap-1 border-[var(--merchant-warning)] text-[var(--merchant-warning)]">
                                    <Lock className="size-3" aria-hidden="true" />
                                    <span>{isAr ? 'مقفل' : 'Locked'}</span>
                                  </Badge>
                                )}
                              </div>
                              {isTerminal || line.lineStatus === StockCountLineStatus.ApprovedApplied ? (
                                <Badge variant="outline" className="tabular-nums">
                                  {isAr ? `الفعلي: ${line.countedOnHand ?? '-'}` : `Counted: ${line.countedOnHand ?? '-'}`}
                                </Badge>
                              ) : (
                                <div className="flex flex-wrap items-center gap-2">
                                  {!line.hasActiveLease && (
                                    <Button type="button" size="sm" variant="outline" className="min-h-11 flex-1" disabled={busy} onClick={() => void handleBeginLine(line)}>
                                      <Lock className="size-3.5" aria-hidden="true" />
                                      <span>{isAr ? 'بدء العد' : 'Begin Count'}</span>
                                    </Button>
                                  )}
                                  {line.hasActiveLease && (
                                    <>
                                      <Input
                                        type="number"
                                        min={0}
                                        aria-label={line.productName}
                                        className="h-11 w-24 text-sm tabular-nums"
                                        value={countInputs[line.id] ?? String(baseline)}
                                        onChange={e => setCountInputs(prev => ({ ...prev, [line.id]: e.target.value }))}
                                      />
                                      {previewVariance !== 0 && (
                                        <select
                                          aria-label={isAr ? 'سبب الفارق' : 'Variance reason'}
                                          value={reasonInputs[line.id] ?? VarianceReasonCode.None}
                                          onChange={e =>
                                            setReasonInputs(prev => ({
                                              ...prev,
                                              [line.id]: Number(e.target.value) as VarianceReasonCode,
                                            }))
                                          }
                                          className="h-11 flex-1 rounded-[var(--radius-control)] border border-input bg-card px-2.5 text-sm"
                                        >
                                          <option value={VarianceReasonCode.None}>{isAr ? 'اختر السبب' : 'Reason...'}</option>
                                          <option value={VarianceReasonCode.Miscount}>{isAr ? 'خطأ عد سابق' : 'Miscount'}</option>
                                          <option value={VarianceReasonCode.Damaged}>{isAr ? 'تلف' : 'Damaged'}</option>
                                          <option value={VarianceReasonCode.Shrinkage}>{isAr ? 'عجز/فقدان' : 'Shrinkage'}</option>
                                          <option value={VarianceReasonCode.ReceivingCorrection}>{isAr ? 'تصحيح استلام' : 'Receiving Correction'}</option>
                                          <option value={VarianceReasonCode.Other}>{isAr ? 'أخرى' : 'Other'}</option>
                                        </select>
                                      )}
                                      <Button type="button" size="sm" className="min-h-11 flex-1" disabled={busy} onClick={() => void handleSubmitSingleLine(line)}>
                                        {isAr ? 'حفظ العد' : 'Save Count'}
                                      </Button>
                                      <Button
                                        type="button"
                                        size="sm"
                                        variant="ghost"
                                        className="min-h-11 min-w-11"
                                        aria-label={isAr ? `تحرير قفل ${line.productName}` : `Release lock for ${line.productName}`}
                                        disabled={busy}
                                        onClick={() => void handleCancelLineLock(line.id)}
                                      >
                                        <Unlock className="size-4" aria-hidden="true" />
                                      </Button>
                                    </>
                                  )}
                                </div>
                              )}
                            </div>
                          );
                        })}
                      </div>
                    }
                  />
            </CardContent>
          </Card>
        </div>
      )}
    </div>
  );
}
