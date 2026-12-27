import { useCallback, useEffect, useState, type FormEvent } from 'react';
import { Banknote, CheckCircle2, Lock, PlusCircle, RefreshCw } from 'lucide-react';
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
import { useAppPreferences } from '@/lib/app-preferences';
import { formatDateTime, formatMoneyAmount, formatNumber } from '@/lib/format';
import { isAbortError, toApiError } from './merchant-labels';
import { MerchantAnimatedCounter } from './shared/MerchantAnimatedCounter';
import { MerchantEmptyState } from './shared/MerchantEmptyState';
import { MerchantPageHeader } from './shared/MerchantPageHeader';
import { MERCHANT_THEME_COLORS } from './shared/merchant-theme-colors';

interface MerchantFinanceSectionProps {
  slug: string;
  onOverviewCountsChange?: (counts: {
    openSessionsCount: number;
    discrepancySessionsCount: number;
  }) => void;
}

export function MerchantFinanceSection({ slug, onOverviewCountsChange }: MerchantFinanceSectionProps) {
  const { isAr, locale } = useAppPreferences();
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
      : 3
    : 1;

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
          <div className="grid grid-cols-1 gap-3 sm:grid-cols-2 lg:grid-cols-5">
            <Card>
              <CardHeader className="pb-1">
                <CardDescription>{isAr ? 'المتوقع تحصيله (COD غير محصل)' : 'Expected Uncollected COD'}</CardDescription>
                <CardTitle className="text-xl">
                  <MerchantAnimatedCounter
                    value={overview.expectedCodUncollectedAmount}
                    currencyCode={currency}
                    locale={locale}
                    fontSize="1.35rem"
                    fontWeight={700}
                  />
                </CardTitle>
              </CardHeader>
            </Card>
            <Card>
              <CardHeader className="pb-1">
                <CardDescription>{isAr ? 'إجمالي سجل التحصيل الفعلي' : 'Ledger Collected Total'}</CardDescription>
                <CardTitle className="text-xl">
                  <MerchantAnimatedCounter
                    value={overview.totalLedgerCollectedAmount}
                    currencyCode={currency}
                    locale={locale}
                    fontSize="1.35rem"
                    fontWeight={700}
                  />
                </CardTitle>
              </CardHeader>
            </Card>
            <Card>
              <CardHeader className="pb-1">
                <CardDescription>{isAr ? 'محصّل بانتظار التسوية' : 'Unsettled Collected'}</CardDescription>
                <CardTitle className="text-xl">
                  <MerchantAnimatedCounter
                    value={overview.unsettledCollectedAmount}
                    currencyCode={currency}
                    locale={locale}
                    fontSize="1.35rem"
                    fontWeight={700}
                  />
                </CardTitle>
              </CardHeader>
            </Card>
            <Card>
              <CardHeader className="pb-1">
                <CardDescription>{isAr ? 'إجمالي المبالغ المسوّاة' : 'Total Settled'}</CardDescription>
                <CardTitle className="text-xl">
                  <MerchantAnimatedCounter
                    value={overview.totalSettledAmount}
                    currencyCode={currency}
                    locale={locale}
                    fontSize="1.35rem"
                    fontWeight={700}
                  />
                </CardTitle>
              </CardHeader>
            </Card>
            <Card>
              <CardHeader className="pb-1">
                <CardDescription>{isAr ? 'صافي فروقات التسوية' : 'Net Reconciliation Variance'}</CardDescription>
                <CardTitle className="text-xl tabular-nums">
                  {overview.netVarianceAmount >= 0 ? (
                    <MerchantAnimatedCounter
                      value={overview.netVarianceAmount}
                      currencyCode={currency}
                      locale={locale}
                      fontSize="1.35rem"
                      fontWeight={700}
                    />
                  ) : (
                    <span className="inline-flex items-baseline gap-1.5">
                      <span>{formatMoneyAmount(overview.netVarianceAmount, locale, currency)}</span>
                      <bdi dir="ltr" className="text-xs font-medium text-muted-foreground">
                        {currency}
                      </bdi>
                    </span>
                  )}
                </CardTitle>
              </CardHeader>
            </Card>
          </div>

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

          <div className="grid grid-cols-1 gap-4 lg:grid-cols-2">
            <Card>
              <CardHeader className="flex flex-wrap items-center justify-between gap-2">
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
                  <div className="flex flex-col gap-2 text-xs">
                    {sessions.map(s => (
                      <div key={s.id} className="flex flex-wrap items-center justify-between gap-2 rounded-[var(--radius-control)] border border-border p-2.5">
                        <div className="flex min-w-0 flex-col gap-0.5">
                          <div className="font-semibold text-foreground">
                            <bdi dir="ltr">{s.sessionReference}</bdi>
                          </div>
                          <div className="text-muted-foreground tabular-nums">
                            {isAr ? 'المتوقع: ' : 'Expected: '}
                            {formatMoneyAmount(s.expectedAmount, locale, s.currencyCode)}
                            {s.status !== CashSessionStatus.Open && (
                              <>
                                {' · '}
                                {isAr ? 'المحصّل: ' : 'Remitted: '}
                                {formatMoneyAmount(s.countedRemittedAmount, locale, s.currencyCode)}
                              </>
                            )}
                            {' · '}
                            {isAr
                              ? `${formatNumber(s.attachedEntriesCount, locale)} قيود`
                              : `${formatNumber(s.attachedEntriesCount, locale)} entries`}
                          </div>
                          {(s.closedAtUtc || s.varianceReason) && (
                            <div className="flex flex-wrap items-center gap-x-2 gap-y-0.5 text-[11px] text-muted-foreground">
                              {s.closedAtUtc && (
                                <span className="tabular-nums">
                                  {isAr ? 'أُغلقت: ' : 'Closed: '}
                                  {formatDateTime(new Date(s.closedAtUtc), locale)}
                                </span>
                              )}
                              {s.varianceReason && (
                                <span>
                                  {isAr ? 'سبب الفرق: ' : 'Variance reason: '}
                                  {s.varianceReason}
                                </span>
                              )}
                            </div>
                          )}
                        </div>
                        <div className="flex items-center gap-2">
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
                          {s.status === CashSessionStatus.Open && (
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
                          )}
                        </div>
                      </div>
                    ))}
                  </div>
                )}
              </CardContent>
            </Card>

            <Card>
              <CardHeader>
                <CardTitle className="text-sm">{isAr ? 'سجل قيود التحصيل والتسويات' : 'Immutable COD Collection Ledger'}</CardTitle>
              </CardHeader>
              <CardContent>
                {ledger.length === 0 ? (
                  <p className="text-xs text-muted-foreground">
                    {isAr ? 'لا توجد قيود تحصيل مسجلة بعد.' : 'No COD collection ledger entries yet.'}
                  </p>
                ) : (
                  <div className="flex flex-col gap-2 text-xs">
                    {ledger.map(entry => (
                      <div key={entry.id} className="flex flex-wrap items-center justify-between gap-2 border-b border-border/50 py-1.5">
                        <div className="min-w-0">
                          <div className="font-medium text-foreground">
                            <bdi dir="ltr">{entry.orderNumber}</bdi> · <bdi dir="ltr">{entry.collectionReference}</bdi>
                          </div>
                          <div className="text-[11px] text-muted-foreground">
                            {entry.entryType === CodLedgerEntryType.Collection
                              ? isAr ? 'تحصيل' : 'Collection'
                              : entry.entryType === CodLedgerEntryType.Adjustment
                                ? isAr ? 'تعديل' : 'Adjustment'
                                : isAr ? 'عكس قيد' : 'Reversal'}
                            {entry.reason ? ` — ${entry.reason}` : ''}
                          </div>
                          {(entry.entryType === CodLedgerEntryType.Adjustment ||
                            entry.entryType === CodLedgerEntryType.Reversal) &&
                            (entry.parentEntryId || entry.actorUserId) && (
                              <div className="flex flex-wrap items-center gap-x-2 gap-y-0.5 text-[11px] text-muted-foreground">
                                {entry.parentEntryId && (
                                  <span>
                                    {isAr ? 'القيد الأصلي: ' : 'Parent: '}
                                    <bdi dir="ltr" className="font-mono">{entry.parentEntryId}</bdi>
                                  </span>
                                )}
                                {entry.actorUserId && (
                                  <span>
                                    {isAr ? 'المنفّذ: ' : 'Actor: '}
                                    <bdi dir="ltr" className="font-mono">{entry.actorUserId}</bdi>
                                  </span>
                                )}
                              </div>
                            )}
                        </div>
                        <span className="font-semibold tabular-nums">
                          {formatMoneyAmount(entry.collectedAmount, locale, entry.currencyCode)}
                        </span>
                      </div>
                    ))}
                  </div>
                )}
              </CardContent>
            </Card>
          </div>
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
