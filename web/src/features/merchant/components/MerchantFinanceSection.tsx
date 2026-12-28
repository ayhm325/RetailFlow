import { useCallback, useEffect, useMemo, useState, type FormEvent } from 'react';
import { Banknote, CheckCircle2, Lock, PlusCircle, RefreshCw, Search } from 'lucide-react';
import type { ApiError } from '@/api/client';
import { getUserFacingErrorMessage } from '@/api/error-messages';
import {
  CashSessionStatus,
  CodLedgerEntryType,
  type CashReconciliationSessionDto,
  type CodLedgerEntryDto,
  type FinancialOverviewDto,
} from '@/api/contracts';
import { merchantApi } from '@/api/endpoints';
import Stepper, { Step } from '@/components/effects/Stepper';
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
  Table,
  TableBody,
  TableCaption,
  TableCell,
  TableFooter,
  TableHead,
  TableHeader,
  TableRow,
} from '@/components/ui/table';
import { useAppPreferences } from '@/lib/app-preferences';
import { formatDateTime, formatMoneyAmount, formatNumber } from '@/lib/format';
import { isAbortError, toApiError } from './merchant-labels';
import { useCompactViewport } from './use-compact-viewport';
import { MerchantAnimatedCounter } from './shared/MerchantAnimatedCounter';
import { MerchantDataTable } from './shared/MerchantDataTable';
import { MerchantEmptyState } from './shared/MerchantEmptyState';
import { MerchantFilterToolbar } from './shared/MerchantFilterToolbar';
import { MerchantPageHeader } from './shared/MerchantPageHeader';
import { MobileFilterSheet } from './shared/MobileFilterSheet';
import { MERCHANT_THEME_COLORS } from './shared/merchant-theme-colors';
import { MerchantCategoryBar, RETAILFLOW_CHART_COLORS } from './shared/charts';

interface MerchantFinanceSectionProps {
  slug: string;
  onOverviewCountsChange?: (counts: {
    openSessionsCount: number;
    discrepancySessionsCount: number;
  }) => void;
}

export function MerchantFinanceSection({ slug, onOverviewCountsChange }: MerchantFinanceSectionProps) {
  const { isAr, locale } = useAppPreferences();
  const isCompactViewport = useCompactViewport();
  const [overview, setOverview] = useState<FinancialOverviewDto | null>(null);
  const [ledger, setLedger] = useState<CodLedgerEntryDto[]>([]);
  const [sessions, setSessions] = useState<CashReconciliationSessionDto[]>([]);
  const [loading, setLoading] = useState(true);
  const [error, setError] = useState<ApiError | null>(null);
  const [actionBusy, setActionBusy] = useState(false);

  const [closingSession, setClosingSession] = useState<CashReconciliationSessionDto | null>(null);
  const [countedAmount, setCountedAmount] = useState('');
  const [varianceReason, setVarianceReason] = useState('');
  const [closeError, setCloseError] = useState<string | null>(null);

  const [ledgerSearch, setLedgerSearch] = useState('');
  const [ledgerTypeFilter, setLedgerTypeFilter] = useState<'all' | CodLedgerEntryType>('all');
  const appliedMobileKey = `${slug}|${ledgerTypeFilter}`;
  const [mobileFiltersState, setMobileFiltersState] = useState<{ open: boolean; slug: string }>({
    open: false,
    slug,
  });
  const [mobileLedgerTypeDraftState, setMobileLedgerTypeDraftState] = useState<{
    baseKey: string;
    value: 'all' | CodLedgerEntryType;
  } | null>(null);
  const mobileFiltersOpen = mobileFiltersState.open && mobileFiltersState.slug === slug;
  const mobileLedgerTypeDraft =
    mobileLedgerTypeDraftState && mobileLedgerTypeDraftState.baseKey === appliedMobileKey
      ? mobileLedgerTypeDraftState.value
      : ledgerTypeFilter;

  const handleMobileFiltersOpenChange = (nextOpen: boolean) => {
    if (nextOpen) {
      setMobileLedgerTypeDraftState({ baseKey: appliedMobileKey, value: ledgerTypeFilter });
      setMobileFiltersState({ open: true, slug });
      return;
    }
    setMobileLedgerTypeDraftState(null);
    setMobileFiltersState({ open: false, slug });
  };

  const loadFinance = useCallback(
    async (signal?: AbortSignal) => {
      setLoading(true);
      setError(null);
      try {
        const [ov, led, ses] = await Promise.all([
          merchantApi.getFinancialOverview(slug, signal),
          merchantApi.getCodLedger(slug, { page: 1, pageSize: 20 }, signal),
          merchantApi.getCashSessions(slug, 1, 20, signal),
        ]);
        if (signal?.aborted) return;
        setOverview(ov);
        onOverviewCountsChange?.({
          openSessionsCount: ov.openSessionsCount,
          discrepancySessionsCount: ov.discrepancySessionsCount,
        });
        setLedger(led.items);
        setSessions(ses.items);
      } catch (err) {
        if (signal?.aborted || isAbortError(err)) return;
        setError(toApiError(err, 'Failed to load financial operations'));
      } finally {
        if (!signal?.aborted) setLoading(false);
      }
    },
    [slug, onOverviewCountsChange]
  );

  useEffect(() => {
    const controller = new AbortController();
    void Promise.resolve().then(() => {
      if (!controller.signal.aborted) {
        return loadFinance(controller.signal);
      }
      return undefined;
    });
    return () => controller.abort();
  }, [loadFinance]);

  const handleOpenSession = async () => {
    setActionBusy(true);
    setError(null);
    try {
      await merchantApi.openCashSession(slug, {});
      await loadFinance();
    } catch (err) {
      setError(toApiError(err, 'Failed to open cash reconciliation session'));
    } finally {
      setActionBusy(false);
    }
  };

  const handleCloseSession = async (e: FormEvent) => {
    e.preventDefault();
    if (!closingSession) return;
    const parsed = Number(countedAmount);
    if (!Number.isFinite(parsed) || parsed < 0) {
      setCloseError(isAr ? 'أدخل مبلغاً صحيحاً غير سالب.' : 'Enter a valid non-negative amount.');
      return;
    }

    const variance = parsed - closingSession.expectedAmount;
    if (variance !== 0 && !varianceReason.trim()) {
      setCloseError(
        isAr
          ? 'سبب الفرق إلزامي عند وجود فرق بين المبلغ المتوقع والمحصّل.'
          : 'Variance reason is required when counted/remitted differs from expected.'
      );
      return;
    }

    setActionBusy(true);
    setCloseError(null);
    try {
      await merchantApi.closeCashSession(
        slug,
        closingSession.id,
        { countedRemittedAmount: parsed, varianceReason: varianceReason.trim() || undefined },
        closingSession.version
      );
      setClosingSession(null);
      await loadFinance();
    } catch (err) {
      setCloseError(
        getUserFacingErrorMessage(
          toApiError(err, isAr ? 'تعذر إغلاق الجلسة.' : 'Failed to close session.'),
          isAr
        )
      );
    } finally {
      setActionBusy(false);
    }
  };

  const currency = overview?.currencyCode ?? 'JOD';
  const latestSession = sessions[0] ?? null;
  const reconciliationStep = latestSession
    ? latestSession.status === CashSessionStatus.Open
      ? latestSession.attachedEntriesCount > 0
        ? 2
        : 1
      : 4
    : 1;

  const filteredLedger = useMemo(() => {
    const q = ledgerSearch.trim().toLowerCase();
    return ledger.filter(entry => {
      if (ledgerTypeFilter !== 'all' && entry.entryType !== ledgerTypeFilter) {
        return false;
      }
      if (!q) return true;
      return (
        entry.orderNumber.toLowerCase().includes(q) ||
        entry.collectionReference.toLowerCase().includes(q) ||
        (entry.reason ?? '').toLowerCase().includes(q)
      );
    });
  }, [ledger, ledgerSearch, ledgerTypeFilter]);

  const filteredLedgerTotal = useMemo(
    () => filteredLedger.reduce((sum, entry) => sum + entry.collectedAmount, 0),
    [filteredLedger]
  );

  const activeFilterCount = ledgerTypeFilter === 'all' ? 0 : 1;

  return (
    <div className="space-y-5">
      <MerchantPageHeader
        eyebrow={isAr ? 'المالية' : 'Finance'}
        title={isAr ? 'العمليات المالية ومطابقة الدفع عند الاستلام' : 'Financial Operations & COD Reconciliation'}
        description={
          isAr
            ? 'سجل تحصيل COD غير قابل للتعديل، وجلسات الإغلاق اليومي والمطابقة.'
            : 'Immutable COD collection ledger, corrective entries, and day-close cash reconciliation sessions.'
        }
        leading={
          <span className="inline-flex size-10 items-center justify-center rounded-xl border border-[var(--merchant-primary)]/30 bg-[var(--merchant-primary-soft)] text-[var(--merchant-primary)]">
            <Banknote className="size-5" aria-hidden="true" />
          </span>
        }
        actions={
          <>
            <Button type="button" size="sm" variant="outline" onClick={() => void loadFinance()} disabled={loading}>
              <RefreshCw className="size-4" aria-hidden="true" />
              <span>{isAr ? 'تحديث' : 'Refresh'}</span>
            </Button>
            <Button
              type="button"
              size="sm"
              disabled={actionBusy || !overview || overview.unsettledCollectedAmount <= 0}
              onClick={() => void handleOpenSession()}
            >
              <PlusCircle className="size-4" aria-hidden="true" />
              <span>{isAr ? 'فتح جلسة مطابقة' : 'Open Reconciliation Session'}</span>
            </Button>
          </>
        }
      />

      {error && (
        <div className="space-y-2">
          <ApiErrorBanner error={error} />
          <Button type="button" size="sm" variant="outline" onClick={() => void loadFinance()}>
            {isAr ? 'إعادة المحاولة' : 'Retry'}
          </Button>
        </div>
      )}

      {loading ? (
        <Card>
          <CardContent className="py-10 text-center text-sm text-muted-foreground" role="status">
            {isAr ? 'جاري تحميل البيانات المالية...' : 'Loading financial operations...'}
          </CardContent>
        </Card>
      ) : overview ? (
        <>
          {/* Grouped Financial Summary — balanced mobile 2×2 + primary readout */}
          <section
            aria-label={isAr ? 'ملخص الأرصدة المالية' : 'Financial summary'}
            className="overflow-hidden rounded-[var(--radius-card)] border border-border bg-[var(--merchant-card-default)] shadow-[var(--shadow-card)]"
          >
            <div className="flex flex-wrap items-center justify-between gap-2 border-b border-border/70 px-4 py-2.5 sm:px-5">
              <span className="text-xs font-semibold text-[var(--merchant-text-secondary)]">
                {isAr ? 'ملخص التحصيل والتسوية' : 'Collection & Reconciliation Summary'}
              </span>
              <span className="inline-flex items-center gap-1.5 text-[11px] font-medium text-[var(--merchant-text-muted)] tabular-nums">
                <bdi dir="ltr">{currency}</bdi>
                <span>·</span>
                <span>
                  {isAr
                    ? `${formatNumber(overview.openSessionsCount, locale)} جلسة مفتوحة`
                    : `${formatNumber(overview.openSessionsCount, locale)} open sessions`}
                </span>
              </span>
            </div>
            <div className="grid grid-cols-2 divide-y divide-border/70 lg:grid-cols-6 lg:divide-y-0">
              {/* Primary headline metric */}
              <div className="col-span-2 flex flex-col justify-between gap-1 bg-[var(--merchant-surface-elevated)]/50 p-4 sm:p-5 lg:col-span-2 lg:border-e lg:border-border/70">
                <span className="text-xs font-medium text-[var(--merchant-text-secondary)]">
                  {isAr ? 'إجمالي سجل التحصيل الفعلي' : 'Ledger Collected Total'}
                </span>
                <div className="text-2xl font-bold tracking-tight text-foreground tabular-nums">
                  <MerchantAnimatedCounter
                    value={overview.totalLedgerCollectedAmount}
                    currencyCode={currency}
                    locale={locale}
                    fontSize="1.5rem"
                    fontWeight={700}
                  />
                </div>
                <span className="text-[11px] text-[var(--merchant-text-muted)]">
                  {isAr ? 'مجموع القيود المسجلة في الدفتر' : 'Sum of immutable COD ledger entries'}
                </span>
              </div>

              {/* Secondary metrics in compact 2×2 on mobile */}
              <div className="border-e border-border/70 p-3.5 sm:p-4 lg:col-span-1">
                <p className="text-[11px] font-medium text-[var(--merchant-text-muted)]">
                  {isAr ? 'المتوقع تحصيله (غير محصل)' : 'Expected Uncollected COD'}
                </p>
                <div className="mt-1.5 text-base font-bold text-foreground tabular-nums sm:text-lg">
                  <MerchantAnimatedCounter
                    value={overview.expectedCodUncollectedAmount}
                    currencyCode={currency}
                    locale={locale}
                    fontSize="1.05rem"
                    fontWeight={700}
                  />
                </div>
              </div>

              <div className="p-3.5 sm:p-4 lg:col-span-1 lg:border-e lg:border-border/70">
                <p className="text-[11px] font-medium text-[var(--merchant-text-muted)]">
                  {isAr ? 'محصّل بانتظار التسوية' : 'Unsettled Collected'}
                </p>
                <div className="mt-1.5 text-base font-bold text-foreground tabular-nums sm:text-lg">
                  <MerchantAnimatedCounter
                    value={overview.unsettledCollectedAmount}
                    currencyCode={currency}
                    locale={locale}
                    fontSize="1.05rem"
                    fontWeight={700}
                  />
                </div>
              </div>

              <div className="border-e border-border/70 p-3.5 sm:p-4 lg:col-span-1">
                <p className="text-[11px] font-medium text-[var(--merchant-text-muted)]">
                  {isAr ? 'إجمالي المبالغ المسوّاة' : 'Total Settled'}
                </p>
                <div className="mt-1.5 text-base font-bold text-foreground tabular-nums sm:text-lg">
                  <MerchantAnimatedCounter
                    value={overview.totalSettledAmount}
                    currencyCode={currency}
                    locale={locale}
                    fontSize="1.05rem"
                    fontWeight={700}
                  />
                </div>
              </div>

              <div className="p-3.5 sm:p-4 lg:col-span-1">
                <p className="text-[11px] font-medium text-[var(--merchant-text-muted)]">
                  {isAr ? 'صافي فروقات التسوية' : 'Net Reconciliation Variance'}
                </p>
                <div
                  className={`mt-1.5 text-base font-bold tabular-nums sm:text-lg ${
                    overview.netVarianceAmount < 0
                      ? 'text-[var(--merchant-danger)]'
                      : overview.netVarianceAmount > 0
                        ? 'text-[var(--merchant-success)]'
                        : 'text-foreground'
                  }`}
                >
                  {overview.netVarianceAmount >= 0 ? (
                    <MerchantAnimatedCounter
                      value={overview.netVarianceAmount}
                      currencyCode={currency}
                      locale={locale}
                      fontSize="1.05rem"
                      fontWeight={700}
                    />
                  ) : (
                    <span className="inline-flex items-baseline gap-1">
                      <bdi dir="ltr">{formatMoneyAmount(overview.netVarianceAmount, locale, currency)}</bdi>
                      <bdi dir="ltr" className="text-[11px] font-medium text-[var(--merchant-text-muted)]">
                        {currency}
                      </bdi>
                    </span>
                  )}
                </div>
              </div>
            </div>

            <div className="border-t border-border/70 bg-[var(--merchant-surface-secondary)]/35 px-4 py-3 sm:px-5">
              <MerchantCategoryBar
                segments={[
                  {
                    key: 'settled',
                    label: isAr ? 'مسوّى' : 'Settled',
                    value: overview.totalSettledAmount,
                    color: RETAILFLOW_CHART_COLORS.emerald,
                    formattedValue: formatMoneyAmount(overview.totalSettledAmount, locale, currency),
                  },
                  {
                    key: 'unsettled',
                    label: isAr ? 'محصّل بانتظار التسوية' : 'Unsettled Collected',
                    value: overview.unsettledCollectedAmount,
                    color: RETAILFLOW_CHART_COLORS.warm,
                    formattedValue: formatMoneyAmount(overview.unsettledCollectedAmount, locale, currency),
                  },
                  {
                    key: 'uncollected',
                    label: isAr ? 'متوقع غير محصّل' : 'Expected Uncollected',
                    value: overview.expectedCodUncollectedAmount,
                    color: RETAILFLOW_CHART_COLORS.info,
                    formattedValue: formatMoneyAmount(overview.expectedCodUncollectedAmount, locale, currency),
                  },
                ]}
                locale={locale}
                isAr={isAr}
                ariaLabel={
                  isAr
                    ? 'توزيع أرصدة التحصيل والتسوية'
                    : 'COD collection and settlement distribution'
                }
              />
            </div>
          </section>

          {latestSession && (
            <Card>
              <CardHeader className="pb-2">
                <CardTitle className="text-[15px] font-semibold">
                  {isAr ? 'مسار تسوية الجلسة' : 'COD Reconciliation Progression'}{' '}
                  <bdi dir="ltr">{`(${latestSession.sessionReference})`}</bdi>
                </CardTitle>
              </CardHeader>
              <CardContent>
                <Stepper
                  step={reconciliationStep}
                  indicator="numbers"
                  orientation="horizontal"
                  transition="fade"
                  linear={true}
                  disableStepIndicators={true}
                  showFooter={false}
                  theme="light"
                  accentColor={MERCHANT_THEME_COLORS.primary}
                  frame={false}
                  radius={12}
                  width="100%"
                >
                  <Step title={isAr ? 'فتح الجلسة' : 'Session Opened'} />
                  <Step title={isAr ? 'ربط قيود التحصيل' : 'Ledger Entries Attached'} />
                  <Step
                    title={
                      latestSession.status === CashSessionStatus.ClosedWithVariance
                        ? (isAr ? 'مغلقة بفرق' : 'Closed with Variance')
                        : (isAr ? 'مطابقة ومغلقة' : 'Reconciled & Closed')
                    }
                  />
                </Stepper>
              </CardContent>
            </Card>
          )}

          <div className="grid grid-cols-1 gap-4 xl:grid-cols-12 xl:items-start">
            <Card className="xl:col-span-5">
              <CardHeader className="flex flex-wrap items-center justify-between gap-2 pb-3">
                <CardTitle className="text-sm">{isAr ? 'جلسات التسوية والمطابقة' : 'Cash Reconciliation Sessions'}</CardTitle>
                <div className="flex flex-wrap items-center gap-1.5">
                  <Badge variant="secondary" className="tabular-nums">
                    {isAr
                      ? `مفتوحة: ${formatNumber(overview.openSessionsCount, locale)}`
                      : `Open: ${formatNumber(overview.openSessionsCount, locale)}`}
                  </Badge>
                  {overview.discrepancySessionsCount > 0 && (
                    <Badge
                      variant="outline"
                      className="border-[var(--err-ink)]/35 bg-[var(--err-bg)] text-[var(--err-ink)] tabular-nums"
                    >
                      {isAr
                        ? `فروقات: ${formatNumber(overview.discrepancySessionsCount, locale)}`
                        : `Discrepancies: ${formatNumber(overview.discrepancySessionsCount, locale)}`}
                    </Badge>
                  )}
                </div>
              </CardHeader>
              <CardContent>
                {sessions.length === 0 ? (
                  <MerchantEmptyState
                    icon={CheckCircle2}
                    title={isAr ? 'لا توجد جلسات مطابقة' : 'No reconciliation sessions'}
                    description={
                      isAr
                        ? 'افتح جلسة مطابقة لربط قيود التحصيل وإغلاق العهدة.'
                        : 'Open a session to reconcile unsettled COD ledger entries.'
                    }
                  />
                ) : (
                  <MerchantDataTable
                    isCompactViewport={isCompactViewport}
                    desktopTable={
                      <Table className="text-xs">
                        <TableCaption className="sr-only">
                          {isAr ? 'جلسات التسوية والمطابقة' : 'Cash reconciliation sessions'}
                        </TableCaption>
                        <TableHeader>
                          <TableRow>
                            <TableHead>{isAr ? 'الجلسة' : 'Session'}</TableHead>
                            <TableHead className="text-end">{isAr ? 'المتوقع' : 'Expected'}</TableHead>
                            <TableHead className="text-center">{isAr ? 'الحالة' : 'Status'}</TableHead>
                            <TableHead className="text-end">{isAr ? 'إجراء' : 'Action'}</TableHead>
                          </TableRow>
                        </TableHeader>
                        <TableBody>
                          {sessions.map(s => (
                            <TableRow key={s.id}>
                              <TableCell className="align-top">
                                <div className="font-semibold text-foreground">
                                  <bdi dir="ltr">{s.sessionReference}</bdi>
                                </div>
                                <div className="mt-0.5 text-[11px] text-[var(--merchant-text-muted)] tabular-nums">
                                  {isAr
                                    ? `${formatNumber(s.attachedEntriesCount, locale)} قيود`
                                    : `${formatNumber(s.attachedEntriesCount, locale)} entries`}
                                  {s.closedAtUtc ? ` · ${formatDateTime(new Date(s.closedAtUtc), locale)}` : ''}
                                </div>
                                {s.varianceReason && (
                                  <div className="mt-0.5 text-[11px] text-[var(--merchant-danger)]">
                                    {isAr ? 'سبب الفرق: ' : 'Variance reason: '}
                                    {s.varianceReason}
                                  </div>
                                )}
                              </TableCell>
                              <TableCell className="whitespace-nowrap text-end align-top font-semibold tabular-nums">
                                <bdi dir="ltr">{formatMoneyAmount(s.expectedAmount, locale, s.currencyCode)}</bdi>
                                {s.status !== CashSessionStatus.Open && (
                                  <div className="mt-0.5 text-[11px] font-normal text-[var(--merchant-text-muted)]">
                                    {isAr ? 'المحصّل: ' : 'Remitted: '}
                                    <bdi dir="ltr">{formatMoneyAmount(s.countedRemittedAmount, locale, s.currencyCode)}</bdi>
                                  </div>
                                )}
                              </TableCell>
                              <TableCell className="text-center align-top">
                                <Badge
                                  variant={
                                    s.status === CashSessionStatus.ClosedWithVariance
                                      ? 'destructive'
                                      : s.status === CashSessionStatus.Closed
                                        ? 'default'
                                        : 'secondary'
                                  }
                                >
                                  {s.status === CashSessionStatus.Open
                                    ? isAr ? 'مفتوحة' : 'Open'
                                    : s.status === CashSessionStatus.Closed
                                      ? isAr ? 'مغلقة متطابقة' : 'Closed (Matched)'
                                      : isAr ? 'مغلقة بفرق' : 'Closed (Variance)'}
                                </Badge>
                              </TableCell>
                              <TableCell className="text-end align-top">
                                {s.status === CashSessionStatus.Open ? (
                                  <Button
                                    type="button"
                                    size="sm"
                                    variant="outline"
                                    onClick={() => {
                                      setClosingSession(s);
                                      setCountedAmount(String(s.expectedAmount));
                                      setVarianceReason('');
                                      setCloseError(null);
                                    }}
                                  >
                                    <Lock className="size-3.5" aria-hidden="true" />
                                    <span>{isAr ? 'إغلاق' : 'Close'}</span>
                                  </Button>
                                ) : (
                                  <span className="text-[11px] text-[var(--merchant-text-muted)]">—</span>
                                )}
                              </TableCell>
                            </TableRow>
                          ))}
                        </TableBody>
                      </Table>
                    }
                    mobileCards={
                      <div className="flex flex-col gap-2 text-xs">
                        {sessions.map(s => (
                          <div
                            key={s.id}
                            className="flex flex-col gap-2 rounded-[var(--radius-control)] border border-border bg-[var(--merchant-card-default)] p-3.5"
                          >
                            <div className="flex items-start justify-between gap-2">
                              <div className="min-w-0">
                                <div className="font-semibold text-foreground">
                                  <bdi dir="ltr">{s.sessionReference}</bdi>
                                </div>
                                <div className="mt-0.5 text-[11px] text-[var(--merchant-text-muted)] tabular-nums">
                                  {isAr
                                    ? `${formatNumber(s.attachedEntriesCount, locale)} قيود`
                                    : `${formatNumber(s.attachedEntriesCount, locale)} entries`}
                                  {s.closedAtUtc ? ` · ${formatDateTime(new Date(s.closedAtUtc), locale)}` : ''}
                                </div>
                              </div>
                              <Badge
                                variant={
                                  s.status === CashSessionStatus.ClosedWithVariance
                                    ? 'destructive'
                                    : s.status === CashSessionStatus.Closed
                                      ? 'default'
                                      : 'secondary'
                                }
                              >
                                {s.status === CashSessionStatus.Open
                                  ? isAr ? 'مفتوحة' : 'Open'
                                  : s.status === CashSessionStatus.Closed
                                    ? isAr ? 'مغلقة متطابقة' : 'Closed (Matched)'
                                    : isAr ? 'مغلقة بفرق' : 'Closed (Variance)'}
                              </Badge>
                            </div>
                            <div className="flex flex-wrap items-center justify-between gap-2 border-t border-border/60 pt-2">
                              <div className="text-[var(--merchant-text-secondary)] tabular-nums">
                                {isAr ? 'المتوقع: ' : 'Expected: '}
                                <bdi dir="ltr" className="font-semibold text-foreground">
                                  {formatMoneyAmount(s.expectedAmount, locale, s.currencyCode)}
                                </bdi>
                              </div>
                              {s.status === CashSessionStatus.Open && (
                                <Button
                                  type="button"
                                  size="sm"
                                  variant="outline"
                                  className="min-h-11 px-4"
                                  onClick={() => {
                                    setClosingSession(s);
                                    setCountedAmount(String(s.expectedAmount));
                                    setVarianceReason('');
                                    setCloseError(null);
                                  }}
                                >
                                  <Lock className="size-3.5" aria-hidden="true" />
                                  <span>{isAr ? 'إغلاق' : 'Close'}</span>
                                </Button>
                              )}
                            </div>
                            {s.varianceReason && (
                              <div className="text-[11px] text-[var(--merchant-danger)]">
                                {isAr ? 'سبب الفرق: ' : 'Variance reason: '}
                                {s.varianceReason}
                              </div>
                            )}
                          </div>
                        ))}
                      </div>
                    }
                  />
                )}
              </CardContent>
            </Card>

            <Card className="xl:col-span-7">
              <CardHeader className="space-y-3 pb-3">
                <div className="flex flex-wrap items-center justify-between gap-2">
                  <CardTitle className="text-sm">{isAr ? 'سجل قيود التحصيل والتسويات' : 'Immutable COD Collection Ledger'}</CardTitle>
                  <CardDescription className="tabular-nums">
                    {isAr
                      ? `${formatNumber(filteredLedger.length, locale)} قيد`
                      : `${formatNumber(filteredLedger.length, locale)} entries`}
                  </CardDescription>
                </div>
                <MerchantFilterToolbar
                  search={
                    <div className="relative">
                      <Search
                        className="pointer-events-none absolute top-1/2 start-3 size-4 -translate-y-1/2 text-[var(--merchant-text-muted)]"
                        aria-hidden="true"
                      />
                      <Input
                        value={ledgerSearch}
                        onChange={e => setLedgerSearch(e.target.value)}
                        placeholder={isAr ? 'بحث برقم الطلب أو المرجع...' : 'Search order or reference...'}
                        aria-label={isAr ? 'بحث في سجل التحصيل' : 'Search COD ledger'}
                        className="h-11 ps-9 text-xs md:h-9"
                      />
                    </div>
                  }
                  desktopFilters={
                    <select
                      aria-label={isAr ? 'نوع القيد' : 'Entry type'}
                      value={ledgerTypeFilter}
                      onChange={e =>
                        setLedgerTypeFilter(
                          e.target.value === 'all' ? 'all' : (Number(e.target.value) as CodLedgerEntryType)
                        )
                      }
                      className="h-9 rounded-[var(--radius-control)] border border-input bg-card px-2.5 text-xs"
                    >
                      <option value="all">{isAr ? 'كل الأنواع' : 'All types'}</option>
                      <option value={CodLedgerEntryType.Collection}>{isAr ? 'تحصيل' : 'Collection'}</option>
                      <option value={CodLedgerEntryType.Adjustment}>{isAr ? 'تعديل' : 'Adjustment'}</option>
                      <option value={CodLedgerEntryType.Reversal}>{isAr ? 'عكس قيد' : 'Reversal'}</option>
                    </select>
                  }
                  activeFilterCount={activeFilterCount}
                  filterLabel={isAr ? 'الفلاتر' : 'Filter Ledger'}
                  onOpenMobileFilters={() => handleMobileFiltersOpenChange(true)}
                />
              </CardHeader>
              <CardContent>
                {filteredLedger.length === 0 ? (
                  <MerchantEmptyState
                    icon={Banknote}
                    title={isAr ? 'لا توجد قيود مطابقة' : 'No matching ledger entries'}
                    description={
                      ledger.length === 0
                        ? (isAr ? 'لا توجد قيود تحصيل مسجلة بعد.' : 'No COD collection ledger entries yet.')
                        : (isAr ? 'جرّب تغيير البحث أو نوع القيد.' : 'Try adjusting your search or entry type filter.')
                    }
                  />
                ) : (
                  <MerchantDataTable
                    isCompactViewport={isCompactViewport}
                    desktopTable={
                      <Table className="text-xs">
                        <TableCaption className="sr-only">
                          {isAr ? 'سجل قيود التحصيل والتسويات' : 'COD collection ledger'}
                        </TableCaption>
                        <TableHeader>
                          <TableRow>
                            <TableHead>{isAr ? 'الطلب / المرجع' : 'Order / Reference'}</TableHead>
                            <TableHead>{isAr ? 'النوع والتفاصيل' : 'Type & Notes'}</TableHead>
                            <TableHead className="text-end">{isAr ? 'المبلغ' : 'Amount'}</TableHead>
                          </TableRow>
                        </TableHeader>
                        <TableBody>
                          {filteredLedger.map(entry => (
                            <TableRow key={entry.id}>
                              <TableCell className="align-top">
                                <div className="font-semibold text-foreground">
                                  <bdi dir="ltr">{entry.orderNumber}</bdi>
                                </div>
                                <div className="mt-0.5 text-[11px] text-[var(--merchant-text-muted)]">
                                  <bdi dir="ltr">{entry.collectionReference}</bdi>
                                </div>
                              </TableCell>
                              <TableCell className="align-top">
                                <Badge variant="outline" className="text-[11px]">
                                  {entry.entryType === CodLedgerEntryType.Collection
                                    ? isAr ? 'تحصيل' : 'Collection'
                                    : entry.entryType === CodLedgerEntryType.Adjustment
                                      ? isAr ? 'تعديل' : 'Adjustment'
                                      : isAr ? 'عكس قيد' : 'Reversal'}
                                </Badge>
                                {entry.reason && (
                                  <p className="mt-1 text-[11px] text-[var(--merchant-text-secondary)]">
                                    {entry.reason}
                                  </p>
                                )}
                                {(entry.entryType === CodLedgerEntryType.Adjustment ||
                                  entry.entryType === CodLedgerEntryType.Reversal) &&
                                  (entry.parentEntryId || entry.actorUserId) && (
                                    <div className="mt-0.5 flex flex-wrap items-center gap-x-2 gap-y-0.5 text-[11px] text-[var(--merchant-text-muted)]">
                                      {entry.parentEntryId && (
                                        <span>
                                          {isAr ? 'القيد الأصلي: ' : 'Parent: '}
                                          <bdi dir="ltr">{entry.parentEntryId}</bdi>
                                        </span>
                                      )}
                                      {entry.actorUserId && (
                                        <span>
                                          {isAr ? 'المنفّذ: ' : 'Actor: '}
                                          <bdi dir="ltr">{entry.actorUserId}</bdi>
                                        </span>
                                      )}
                                    </div>
                                  )}
                              </TableCell>
                              <TableCell className="whitespace-nowrap text-end align-top font-semibold tabular-nums">
                                <bdi dir="ltr">{formatMoneyAmount(entry.collectedAmount, locale, entry.currencyCode)}</bdi>{' '}
                                <bdi dir="ltr" className="text-[11px] font-medium text-[var(--merchant-text-muted)]">
                                  {entry.currencyCode}
                                </bdi>
                              </TableCell>
                            </TableRow>
                          ))}
                        </TableBody>
                        <TableFooter>
                          <TableRow className="bg-[var(--merchant-surface-elevated)]/70 font-semibold">
                            <TableCell colSpan={2}>
                              {isAr ? 'مجموع القيود المعروضة' : 'Displayed entries total'}
                            </TableCell>
                            <TableCell className="whitespace-nowrap text-end tabular-nums">
                              <bdi dir="ltr">{formatMoneyAmount(filteredLedgerTotal, locale, currency)}</bdi>{' '}
                              <bdi dir="ltr" className="text-[11px] font-medium text-[var(--merchant-text-muted)]">
                                {currency}
                              </bdi>
                            </TableCell>
                          </TableRow>
                        </TableFooter>
                      </Table>
                    }
                    mobileCards={
                      <div className="flex flex-col gap-2 text-xs">
                        {filteredLedger.map(entry => (
                          <div
                            key={entry.id}
                            className="flex flex-col gap-1.5 rounded-[var(--radius-control)] border border-border bg-[var(--merchant-card-default)] p-3.5"
                          >
                            <div className="flex items-start justify-between gap-2">
                              <div className="min-w-0">
                                <div className="font-semibold text-foreground">
                                  <bdi dir="ltr">{entry.orderNumber}</bdi>
                                </div>
                                <div className="truncate text-[11px] text-[var(--merchant-text-muted)]">
                                  <bdi dir="ltr">{entry.collectionReference}</bdi>
                                </div>
                              </div>
                              <span className="shrink-0 font-bold text-foreground tabular-nums">
                                <bdi dir="ltr">{formatMoneyAmount(entry.collectedAmount, locale, entry.currencyCode)}</bdi>
                              </span>
                            </div>
                            <div className="flex flex-wrap items-center gap-2 text-[11px] text-[var(--merchant-text-secondary)]">
                              <Badge variant="outline" className="text-[11px]">
                                {entry.entryType === CodLedgerEntryType.Collection
                                  ? isAr ? 'تحصيل' : 'Collection'
                                  : entry.entryType === CodLedgerEntryType.Adjustment
                                    ? isAr ? 'تعديل' : 'Adjustment'
                                    : isAr ? 'عكس قيد' : 'Reversal'}
                              </Badge>
                              {entry.reason && <span>{entry.reason}</span>}
                            </div>
                          </div>
                        ))}
                        <div className="flex items-center justify-between rounded-[var(--radius-control)] border border-border bg-[var(--merchant-surface-elevated)]/70 px-3.5 py-2.5 text-xs font-semibold">
                          <span>{isAr ? 'مجموع القيود المعروضة' : 'Displayed entries total'}</span>
                          <span className="tabular-nums">
                            <bdi dir="ltr">{formatMoneyAmount(filteredLedgerTotal, locale, currency)}</bdi>{' '}
                            <bdi dir="ltr" className="text-[11px] font-medium text-[var(--merchant-text-muted)]">
                              {currency}
                            </bdi>
                          </span>
                        </div>
                      </div>
                    }
                  />
                )}
              </CardContent>
            </Card>
          </div>

          <MobileFilterSheet
            open={mobileFiltersOpen}
            onOpenChange={handleMobileFiltersOpenChange}
            title={isAr ? 'تصفية سجل التحصيل' : 'Filter COD Ledger'}
            applyLabel={isAr ? 'تطبيق' : 'Apply'}
            resetLabel={isAr ? 'إعادة ضبط' : 'Reset'}
            closeOnReset={false}
            onReset={() =>
              setMobileLedgerTypeDraftState({ baseKey: appliedMobileKey, value: 'all' })
            }
            onApply={() => {
              const nextValue = mobileLedgerTypeDraft;
              setMobileLedgerTypeDraftState(null);
              if (nextValue !== ledgerTypeFilter) {
                setLedgerTypeFilter(nextValue);
              }
            }}
          >
            <div className="space-y-1.5">
              <Label htmlFor="mobile-ledger-type" className="text-xs font-medium">
                {isAr ? 'نوع القيد' : 'Entry type'}
              </Label>
              <select
                id="mobile-ledger-type"
                value={mobileLedgerTypeDraft}
                onChange={e =>
                  setMobileLedgerTypeDraftState({
                    baseKey: appliedMobileKey,
                    value:
                      e.target.value === 'all'
                        ? 'all'
                        : (Number(e.target.value) as CodLedgerEntryType),
                  })
                }
                className="h-11 w-full rounded-[var(--radius-control)] border border-input bg-card px-3 text-sm"
              >
                <option value="all">{isAr ? 'كل الأنواع' : 'All types'}</option>
                <option value={CodLedgerEntryType.Collection}>{isAr ? 'تحصيل' : 'Collection'}</option>
                <option value={CodLedgerEntryType.Adjustment}>{isAr ? 'تعديل' : 'Adjustment'}</option>
                <option value={CodLedgerEntryType.Reversal}>{isAr ? 'عكس قيد' : 'Reversal'}</option>
              </select>
            </div>
          </MobileFilterSheet>
        </>
      ) : null}

      <Dialog open={closingSession !== null} onOpenChange={open => !open && setClosingSession(null)}>
        <DialogContent>
          <DialogHeader>
            <DialogTitle>{isAr ? 'إغلاق جلسة المطابقة' : 'Close Cash Reconciliation Session'}</DialogTitle>
            <DialogDescription>
              {closingSession
                ? `${closingSession.sessionReference} — ${isAr ? 'المبلغ المتوقع:' : 'Expected:'} ${formatMoneyAmount(closingSession.expectedAmount, locale, closingSession.currencyCode)}`
                : ''}
            </DialogDescription>
          </DialogHeader>
          <form onSubmit={e => void handleCloseSession(e)} className="space-y-3">
            <div className="space-y-1">
              <Label htmlFor="finance-counted">{isAr ? 'المبلغ الفعلي المسلّم' : 'Counted / Remitted Amount'}</Label>
              <Input
                id="finance-counted"
                type="number"
                step="0.001"
                value={countedAmount}
                onChange={e => setCountedAmount(e.target.value)}
                required
              />
            </div>
            <div className="space-y-1">
              <Label htmlFor="finance-variance-reason">{isAr ? 'سبب الفرق (عند عدم التطابق)' : 'Variance Reason (if non-zero)'}</Label>
              <Input
                id="finance-variance-reason"
                value={varianceReason}
                onChange={e => setVarianceReason(e.target.value)}
                maxLength={500}
              />
            </div>
            {closeError && <p className="text-xs text-destructive">{closeError}</p>}
            <DialogFooter>
              <Button type="button" variant="outline" onClick={() => setClosingSession(null)}>
                {isAr ? 'إلغاء' : 'Cancel'}
              </Button>
              <Button type="submit" disabled={actionBusy}>
                {isAr ? 'تأكيد الإغلاق' : 'Confirm Close'}
              </Button>
            </DialogFooter>
          </form>
        </DialogContent>
      </Dialog>
    </div>
  );
}
