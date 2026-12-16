import { useCallback, useEffect, useState } from 'react';
import { ClipboardList, PlusCircle, RefreshCw, ShieldCheck } from 'lucide-react';
import type { ApiError } from '@/api/client';
import { StockCountStatus, type StockCountSessionDto } from '@/api/contracts';
import { merchantApi } from '@/api/endpoints';
import { ApiErrorBanner } from '@/components/shared/ApiErrorBanner';
import { Badge } from '@/components/ui/badge';
import { Button } from '@/components/ui/button';
import { Card, CardContent, CardDescription, CardHeader, CardTitle } from '@/components/ui/card';
import { Input } from '@/components/ui/input';
import { useAppPreferences } from '@/lib/app-preferences';
import { isAbortError, toApiError } from './merchant-labels';
import { MerchantEmptyState } from './shared/MerchantEmptyState';

interface MerchantStockCountsSectionProps {
  slug: string;
}

export function MerchantStockCountsSection({ slug }: MerchantStockCountsSectionProps) {
  const { isAr } = useAppPreferences();
  const [sessions, setSessions] = useState<StockCountSessionDto[]>([]);
  const [activeSession, setActiveSession] = useState<StockCountSessionDto | null>(null);
  const [countInputs, setCountInputs] = useState<Record<string, string>>({});
  const [loading, setLoading] = useState(true);
  const [busy, setBusy] = useState(false);
  const [error, setError] = useState<ApiError | null>(null);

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

  const handleCreateCount = async () => {
    setBusy(true);
    setError(null);
    try {
      const created = await merchantApi.createStockCount(slug, {});
      setActiveSession(created);
      const init: Record<string, string> = {};
      created.lines.forEach(l => {
        init[l.id] = String(l.countedOnHand ?? l.snapshotOnHand);
      });
      setCountInputs(init);
      await loadSessions();
    } catch (err) {
      setError(toApiError(err, 'Failed to create stock count'));
    } finally {
      setBusy(false);
    }
  };

  const handleSubmitCounts = async () => {
    if (!activeSession) return;
    setBusy(true);
    setError(null);
    try {
      const updated = await merchantApi.submitStockCounts(
        slug,
        activeSession.id,
        activeSession.lines.map(l => ({
          lineId: l.id,
          countedOnHand: Math.max(0, Number(countInputs[l.id] ?? l.snapshotOnHand) || 0),
        })),
        activeSession.version
      );
      setActiveSession(updated);
      await loadSessions();
    } catch (err) {
      setError(toApiError(err, 'Failed to submit physical counts'));
    } finally {
      setBusy(false);
    }
  };

  const handleReconcile = async () => {
    if (!activeSession) return;
    setBusy(true);
    setError(null);
    try {
      const updated = await merchantApi.reconcileStockCount(
        slug,
        activeSession.id,
        activeSession.lines.map(l => ({ lineId: l.id, approve: true })),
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

  return (
    <div className="space-y-4">
      <Card>
        <CardHeader className="flex flex-col gap-3 sm:flex-row sm:items-center sm:justify-between">
          <div>
            <CardTitle className="flex items-center gap-2 text-lg">
              <ClipboardList className="size-5 text-primary" aria-hidden="true" />
              <span>{isAr ? 'جرد ومطابقة المخزون' : 'Stock Counting & Reconciliation'}</span>
            </CardTitle>
            <CardDescription>
              {isAr
                ? 'تسجيل الجرد الفعلي وحساب الفروقات وتطبيق التسويات مع حماية الحجوزات النشطة.'
                : 'Physical inventory counting, variance review, and concurrency-safe ledger reconciliation.'}
            </CardDescription>
          </div>
          <div className="flex flex-wrap items-center gap-2">
            <Button type="button" size="sm" variant="outline" onClick={() => void loadSessions()} disabled={loading}>
              <RefreshCw className="size-4" aria-hidden="true" />
              <span>{isAr ? 'تحديث' : 'Refresh'}</span>
            </Button>
            <Button type="button" size="sm" disabled={busy} onClick={() => void handleCreateCount()}>
              <PlusCircle className="size-4" aria-hidden="true" />
              <span>{isAr ? 'بدء جرد جديد' : 'Start Stock Count'}</span>
            </Button>
          </div>
        </CardHeader>
      </Card>

      {error && (
        <div className="space-y-2">
          <ApiErrorBanner error={error} />
          <Button type="button" size="sm" variant="outline" onClick={() => void loadSessions()}>
            {isAr ? 'إعادة المحاولة' : 'Retry'}
          </Button>
        </div>
      )}

      {loading ? (
        <Card>
          <CardContent className="py-10 text-center text-sm text-muted-foreground" role="status">
            {isAr ? 'جاري تحميل جلسات الجرد...' : 'Loading stock counts...'}
          </CardContent>
        </Card>
      ) : sessions.length === 0 ? (
        <Card>
          <CardContent className="pt-6">
            <MerchantEmptyState
              icon={ClipboardList}
              title={isAr ? 'لا توجد جلسات جرد' : 'No stock count sessions'}
              description={
                isAr
                  ? 'ابدأ جلسة جرد لمطابقة الكميات الفعلية مع النظام.'
                  : 'Start a stock count session to record physical counts and reconcile variances.'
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
            <CardContent className="space-y-2 text-xs">
              {sessions.map(s => (
                <button
                  key={s.id}
                  type="button"
                  onClick={() => {
                    setActiveSession(s);
                    const init: Record<string, string> = {};
                    s.lines.forEach(l => {
                      init[l.id] = String(l.countedOnHand ?? l.snapshotOnHand);
                    });
                    setCountInputs(init);
                  }}
                  className={`flex w-full items-center justify-between rounded-[var(--radius-control)] border p-2.5 text-start ${
                    activeSession?.id === s.id ? 'border-primary bg-primary/5' : 'border-border'
                  }`}
                >
                  <span className="font-semibold">{s.countReference}</span>
                  <Badge variant={s.status === StockCountStatus.Completed ? 'default' : 'secondary'}>
                    {s.status === StockCountStatus.Completed
                      ? isAr ? 'مكتمل' : 'Completed'
                      : s.status === StockCountStatus.PendingReview
                        ? isAr ? 'قيد المراجعة' : 'Pending Review'
                        : isAr ? 'قيد الجرد' : 'Counting'}
                  </Badge>
                </button>
              ))}
            </CardContent>
          </Card>

          <Card className="lg:col-span-2">
            <CardHeader className="flex flex-row items-center justify-between">
              <CardTitle className="text-sm">
                {activeSession?.countReference}
              </CardTitle>
              {activeSession && activeSession.status !== StockCountStatus.Completed && (
                <div className="flex items-center gap-2">
                  <Button type="button" size="sm" variant="outline" disabled={busy} onClick={() => void handleSubmitCounts()}>
                    {isAr ? 'حفظ الكميات الفعلية' : 'Submit Counts'}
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
            <CardContent className="space-y-2 text-xs">
              {activeSession?.lines.map(line => (
                <div key={line.id} className="flex flex-wrap items-center justify-between gap-2 border-b border-border/50 py-2">
                  <div>
                    <div className="font-medium text-foreground">{line.productName}</div>
                    <div className="text-muted-foreground">
                      {isAr ? `النظام: ${line.snapshotOnHand} (محجوز: ${line.snapshotReserved})` : `System: ${line.snapshotOnHand} (Reserved: ${line.snapshotReserved})`}
                      {line.varianceAtCount !== null && (
                        <> · {isAr ? `الفرق: ${line.varianceAtCount}` : `Variance: ${line.varianceAtCount}`}</>
                      )}
                    </div>
                  </div>
                  {activeSession.status === StockCountStatus.Completed ? (
                    <Badge variant="outline">
                      {isAr ? `الفعلي: ${line.countedOnHand ?? '-'}` : `Counted: ${line.countedOnHand ?? '-'}`}
                    </Badge>
                  ) : (
                    <Input
                      type="number"
                      min={0}
                      aria-label={line.productName}
                      className="h-8 w-24 text-xs"
                      value={countInputs[line.id] ?? String(line.countedOnHand ?? line.snapshotOnHand)}
                      onChange={e => setCountInputs(prev => ({ ...prev, [line.id]: e.target.value }))}
                    />
                  )}
                </div>
              ))}
            </CardContent>
          </Card>
        </div>
      )}
    </div>
  );
}
