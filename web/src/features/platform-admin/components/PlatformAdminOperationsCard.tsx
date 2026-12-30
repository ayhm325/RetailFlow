import { useCallback, useEffect, useState } from 'react';
import { Activity, Database, Mail, RefreshCw, Shield } from 'lucide-react';
import type { ApiError } from '@/api/client';
import type { PlatformOperationsHealthDto } from '@/api/contracts';
import { platformApi } from '@/api/endpoints';
import { ApiErrorBanner } from '@/components/shared/ApiErrorBanner';
import { Badge } from '@/components/ui/badge';
import { Button } from '@/components/ui/button';
import { Card, CardContent, CardDescription, CardHeader, CardTitle } from '@/components/ui/card';
import { Skeleton } from '@/components/ui/skeleton';
import { formatDateTime, formatNumber } from '@/lib/format';

interface PlatformAdminOperationsCardProps {
  isAr: boolean;
  locale: string;
}

function getStatusVariant(status: string): 'success' | 'warning' | 'destructive' {
  if (status === 'Healthy') return 'success';
  if (status === 'Degraded') return 'warning';
  return 'destructive';
}

function getStatusLabel(status: string, isAr: boolean): string {
  if (status === 'Healthy') return isAr ? 'سليم' : 'Healthy';
  if (status === 'Degraded') return isAr ? 'متدهور' : 'Degraded';
  return isAr ? 'غير سليم' : 'Unhealthy';
}

function getComponentIcon(name: string) {
  const lower = name.toLowerCase();
  if (lower.includes('sql') || lower.includes('db') || lower.includes('database')) return Database;
  if (lower.includes('email') || lower.includes('outbox')) return Mail;
  if (lower.includes('redis') || lower.includes('rate')) return Shield;
  return Activity;
}

export function PlatformAdminOperationsCard({ isAr, locale }: PlatformAdminOperationsCardProps) {
  const [health, setHealth] = useState<PlatformOperationsHealthDto | null>(null);
  const [loading, setLoading] = useState(true);
  const [error, setError] = useState<ApiError | string | null>(null);

  const loadHealth = useCallback(async (signal?: AbortSignal) => {
    if (typeof platformApi.getOperationsHealth !== 'function') {
      setLoading(false);
      return;
    }
    setLoading(true);
    setError(null);
    try {
      const data = await platformApi.getOperationsHealth(signal);
      if (!signal?.aborted) {
        setHealth(data && Array.isArray(data.components) ? data : null);
      }
    } catch (err) {
      if (!signal?.aborted) setError(err as ApiError);
    } finally {
      if (!signal?.aborted) setLoading(false);
    }
  }, []);

  useEffect(() => {
    const controller = new AbortController();
    void Promise.resolve().then(() => {
      if (!controller.signal.aborted) {
        return loadHealth(controller.signal);
      }
      return undefined;
    });
    return () => controller.abort();
  }, [loadHealth]);

  return (
    <Card>
      <CardHeader className="flex flex-wrap items-start justify-between gap-3">
        <div className="flex flex-col gap-1">
          <CardTitle className="flex flex-wrap items-center gap-2 text-base">
            <span className="rf-admin-card-icon rf-admin-card-icon--emerald" aria-hidden="true">
              <Activity />
            </span>
            <span>{isAr ? 'صحة النظام والتشغيل' : 'System Operations & Health'}</span>
            {health && (
              <Badge variant={getStatusVariant(health.status)} className="rf-admin-live-badge">
                {getStatusLabel(health.status, isAr)}
              </Badge>
            )}
          </CardTitle>
          <CardDescription>
            {isAr
              ? 'ملخص تشغيلي آمن للقراءة فقط (بدون سلاسل اتصال أو أسرار أو تتبع أخطاء).'
              : 'Safe read-only diagnostics (never exposes connection strings, secrets, or stack traces).'}
          </CardDescription>
        </div>
        <Button
          type="button"
          size="sm"
          variant="outline"
          disabled={loading}
          onClick={() => void loadHealth()}
        >
          <RefreshCw className={loading ? 'size-3.5 animate-spin' : 'size-3.5'} aria-hidden="true" />
          <span>{isAr ? 'تحديث' : 'Refresh'}</span>
        </Button>
      </CardHeader>

      <CardContent className="flex flex-col gap-4">
        <ApiErrorBanner error={error} />

        {loading && !health ? (
          <div className="grid grid-cols-1 gap-3 sm:grid-cols-3" role="status" aria-label={isAr ? 'جارٍ فحص صحة النظام...' : 'Checking system health...'}>
            <Skeleton className="h-24 w-full" />
            <Skeleton className="h-24 w-full" />
            <Skeleton className="h-24 w-full" />
          </div>
        ) : health ? (
          <>
            <div className="flex flex-wrap items-center gap-x-4 gap-y-1 text-xs text-muted-foreground">
              <span>
                {isAr ? 'البيئة:' : 'Environment:'}{' '}
                <bdi dir="ltr" className="font-medium text-foreground">{health.environmentName}</bdi>
              </span>
              <span>
                {isAr ? 'الإصدار:' : 'API Version:'}{' '}
                <bdi dir="ltr" className="font-mono font-medium text-foreground tabular-nums">{health.apiVersion}</bdi>
              </span>
              <span className="tabular-nums">
                {isAr ? 'آخر فحص:' : 'Last checked:'}{' '}
                {formatDateTime(new Date(health.checkedAtUtc), locale)}
              </span>
            </div>

            <div className="grid grid-cols-1 gap-3 sm:grid-cols-2 lg:grid-cols-3">
              {health.components.map(comp => {
                const Icon = getComponentIcon(comp.name);
                const latencyRatio = Math.min(1, Math.max(0.06, comp.durationMs / 500));
                const latencyColor =
                  comp.durationMs >= 500
                    ? 'var(--destructive)'
                    : comp.durationMs >= 150
                      ? 'var(--warn-ink)'
                      : 'var(--ok-ink)';
                return (
                  <div
                    key={comp.name}
                    data-status={comp.status}
                    className="rf-admin-health-tile flex flex-col gap-2 rounded-[var(--radius-control)] border border-border p-3 text-xs"
                  >
                    <div className="flex items-center justify-between gap-2">
                      <span className="flex min-w-0 items-center gap-2 font-semibold text-foreground">
                        <span className="rf-admin-health-tile__icon" aria-hidden="true">
                          <Icon />
                        </span>
                        <bdi dir="ltr" className="truncate">{comp.name}</bdi>
                      </span>
                      <Badge variant={getStatusVariant(comp.status)} className="shrink-0 text-[10px]">
                        {getStatusLabel(comp.status, isAr)}
                      </Badge>
                    </div>
                    {comp.description && (
                      <p className="text-[11px] text-muted-foreground">{comp.description}</p>
                    )}
                    <div className="space-y-1">
                      <p className="flex items-center justify-between gap-2 text-[11px] text-muted-foreground tabular-nums">
                        <span>{isAr ? 'زمن الاستجابة' : 'Latency'}</span>
                        <bdi dir="ltr" className="text-sm font-bold text-foreground">
                          {formatNumber(comp.durationMs, locale)} ms
                        </bdi>
                      </p>
                      <div className="h-1.5 w-full overflow-hidden rounded-full bg-well" aria-hidden="true">
                        <div
                          className="h-full w-full origin-left rounded-full transition-transform duration-300 rtl:origin-right motion-reduce:transition-none"
                          style={{
                            transform: `scaleX(${latencyRatio})`,
                            backgroundColor: latencyColor,
                          }}
                        />
                      </div>
                    </div>
                  </div>
                );
              })}

              <div
                data-status={health.emailOutbox.failedCount > 0 ? 'attention' : 'stable'}
                className="rf-admin-health-tile flex flex-col gap-2 rounded-[var(--radius-control)] border border-border p-3 text-xs"
              >
                <div className="flex items-center justify-between gap-2">
                  <span className="flex items-center gap-2 font-semibold text-foreground">
                    <span className="rf-admin-health-tile__icon" aria-hidden="true">
                      <Mail />
                    </span>
                    <span>{isAr ? 'صندوق إرسال البريد' : 'Email Outbox Summary'}</span>
                  </span>
                  <Badge variant={health.emailOutbox.failedCount > 0 ? 'warning' : 'success'} className="text-[10px]">
                    {health.emailOutbox.failedCount > 0
                      ? isAr ? 'يحتاج متابعة' : 'Attention'
                      : isAr ? 'مستقر' : 'Stable'}
                  </Badge>
                </div>
                <div className="flex flex-wrap items-center gap-x-4 gap-y-1 text-[11px] text-muted-foreground tabular-nums">
                  <span>
                    {isAr ? 'معلّق:' : 'Pending:'}{' '}
                    <strong className="text-foreground">{formatNumber(health.emailOutbox.pendingCount, locale)}</strong>
                  </span>
                  <span>
                    {isAr ? 'فاشل:' : 'Failed:'}{' '}
                    <strong className={health.emailOutbox.failedCount > 0 ? 'text-destructive' : 'text-foreground'}>
                      {formatNumber(health.emailOutbox.failedCount, locale)}
                    </strong>
                  </span>
                </div>
                {health.emailOutbox.oldestPendingAtUtc && (
                  <p className="text-[11px] text-muted-foreground tabular-nums">
                    {isAr ? 'أقدم معلّق:' : 'Oldest pending:'}{' '}
                    {formatDateTime(new Date(health.emailOutbox.oldestPendingAtUtc), locale)}
                  </p>
                )}
              </div>
            </div>
          </>
        ) : null}
      </CardContent>
    </Card>
  );
}
