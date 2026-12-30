import { useCallback, useEffect, useState } from 'react';
import { Download, RefreshCw, ScrollText, Search, ShieldCheck } from 'lucide-react';
import type { ApiError } from '@/api/client';
import type { PagedPlatformAuditLogsDto, PlatformStoreListItemDto } from '@/api/contracts';
import { platformApi } from '@/api/endpoints';
import { ApiErrorBanner } from '@/components/shared/ApiErrorBanner';
import { Badge } from '@/components/ui/badge';
import { Button } from '@/components/ui/button';
import { Card, CardContent, CardDescription, CardHeader, CardTitle } from '@/components/ui/card';
import { Input } from '@/components/ui/input';
import { Label } from '@/components/ui/label';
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
import { formatDateTime, formatNumber } from '@/lib/format';
import { useCompactViewport } from '@/lib/use-compact-viewport';
import { TableScrollContainer } from '@/components/shared/TableScrollContainer';

const AUDIT_ACTIONS = [
  'StoreCreated',
  'StoreUpdated',
  'StoreApproved',
  'StoreReactivated',
  'StoreRejected',
  'StoreSuspended',
  'StoreTemporarilySuspended',
  'StoreSecuritySuspended',
  'MerchantInvitationCreated',
  'MerchantInvitationResent',
  'MerchantInvitationRevoked',
  'MerchantOwnerDeactivated',
  'MerchantOwnerReactivated',
  'PlatformAdminDeactivated',
  'UserDeactivated',
  'LegacyMerchantOwnerCreated',
] as const;

const TARGET_TYPES = ['Store', 'MerchantUser', 'PlatformUser', 'Invitation'] as const;
const OUTCOMES = ['Succeeded', 'Rejected', 'Failed'] as const;

interface PlatformAdminAuditLogCardProps {
  isAr: boolean;
  locale: string;
  stores: PlatformStoreListItemDto[];
  refreshKey?: number;
  defaultStoreId?: string;
}

export function PlatformAdminAuditLogCard({
  isAr,
  locale,
  stores,
  refreshKey = 0,
  defaultStoreId,
}: PlatformAdminAuditLogCardProps) {
  const isCompactViewport = useCompactViewport();
  const [data, setData] = useState<PagedPlatformAuditLogsDto | null>(null);
  const [loading, setLoading] = useState(true);
  const [exporting, setExporting] = useState(false);
  const [error, setError] = useState<ApiError | string | null>(null);
  const [storeOptions, setStoreOptions] = useState<PlatformStoreListItemDto[]>(stores);
  const [actionFilter, setActionFilter] = useState<string>('all');
  const [storeFilter, setStoreFilter] = useState<string>(defaultStoreId ?? 'all');
  const [targetTypeFilter, setTargetTypeFilter] = useState<string>('all');
  const [outcomeFilter, setOutcomeFilter] = useState<string>('all');
  const [actorFilter, setActorFilter] = useState('');
  const [searchTerm, setSearchTerm] = useState('');
  const [fromDate, setFromDate] = useState('');
  const [toDate, setToDate] = useState('');
  const [page, setPage] = useState(1);

  // Fetch an independent store options list so filtering works regardless of Directory pagination.
  useEffect(() => {
    if (defaultStoreId) return;
    if (typeof platformApi.listStores !== 'function') return;
    const controller = new AbortController();
    void platformApi
      .listStores({ page: 1, pageSize: 50, sort: 'name_asc' }, controller.signal)
      .then(res => {
        if (!controller.signal.aborted && res && Array.isArray(res.items) && res.items.length > 0) {
          setStoreOptions(res.items);
        }
      })
      .catch(() => {
        // Fallback to passed stores prop if independent lookup fails.
      });
    return () => controller.abort();
  }, [defaultStoreId, refreshKey]);

  const effectiveStoreOptions = storeOptions.length > 0 ? storeOptions : stores;

  const buildQuery = useCallback(
    () => ({
      action: actionFilter === 'all' ? undefined : actionFilter,
      targetStoreId: storeFilter === 'all' ? undefined : storeFilter,
      targetType: targetTypeFilter === 'all' ? undefined : targetTypeFilter,
      outcome: outcomeFilter === 'all' ? undefined : outcomeFilter,
      actorEmail: actorFilter.trim() || undefined,
      search: searchTerm.trim() || undefined,
      fromUtc: fromDate ? new Date(`${fromDate}T00:00:00Z`).toISOString() : undefined,
      toUtc: toDate ? new Date(`${toDate}T23:59:59Z`).toISOString() : undefined,
    }),
    [actionFilter, storeFilter, targetTypeFilter, outcomeFilter, actorFilter, searchTerm, fromDate, toDate]
  );

  const loadLogs = useCallback(
    async (signal?: AbortSignal) => {
      if (typeof platformApi.listAuditLogs !== 'function') {
        setLoading(false);
        return;
      }
      setLoading(true);
      setError(null);
      try {
        const res = await platformApi.listAuditLogs(
          {
            ...buildQuery(),
            page,
            pageSize: 15,
          },
          signal
        );
        if (!signal?.aborted) {
          setData(res && Array.isArray(res.items) ? res : null);
        }
      } catch (err) {
        if (!signal?.aborted) setError(err as ApiError);
      } finally {
        if (!signal?.aborted) setLoading(false);
      }
    },
    [buildQuery, page]
  );

  useEffect(() => {
    const controller = new AbortController();
    void Promise.resolve().then(() => {
      if (!controller.signal.aborted) {
        return loadLogs(controller.signal);
      }
      return undefined;
    });
    return () => controller.abort();
  }, [loadLogs, refreshKey]);

  const handleExportCsv = async () => {
    if (typeof platformApi.exportAuditLogsCsv !== 'function') return;
    setExporting(true);
    setError(null);
    try {
      const blob = await platformApi.exportAuditLogsCsv(buildQuery());
      const url = URL.createObjectURL(blob);
      const link = document.createElement('a');
      link.href = url;
      link.download = `platform-audit-log-${new Date().toISOString().slice(0, 10)}.csv`;
      document.body.appendChild(link);
      link.click();
      link.remove();
      URL.revokeObjectURL(url);
    } catch (err) {
      setError(err as ApiError);
    } finally {
      setExporting(false);
    }
  };

  const totalPages = data ? Math.max(1, Math.ceil(data.totalCount / data.pageSize)) : 1;

  return (
    <Card>
      <CardHeader className="flex flex-wrap items-start justify-between gap-3">
        <div className="flex flex-col gap-1">
          <CardTitle className="flex items-center gap-2 text-base">
            <span className="rf-admin-card-icon rf-admin-card-icon--violet" aria-hidden="true">
              <ShieldCheck />
            </span>
            <span>{isAr ? 'سجل تدقيق المنصة والأدلة' : 'Platform Audit & Evidence Center'}</span>
          </CardTitle>
          <CardDescription>
            {isAr
              ? 'سجل دائم للعمليات الإدارية الحساسة (بدون أسرار أو رموز مصادقة).'
              : 'Persistent record of sensitive administrative operations (never stores secrets or tokens).'}
          </CardDescription>
        </div>
        <div className="flex flex-wrap items-center gap-2">
          <Button
            type="button"
            size="sm"
            variant="outline"
            disabled={exporting || loading}
            onClick={() => void handleExportCsv()}
          >
            <Download className="size-3.5" aria-hidden="true" />
            <span>{isAr ? 'تصدير CSV' : 'Download CSV'}</span>
          </Button>
          <Button
            type="button"
            size="sm"
            variant="outline"
            disabled={loading}
            onClick={() => void loadLogs()}
          >
            <RefreshCw className={loading ? 'size-3.5 animate-spin' : 'size-3.5'} aria-hidden="true" />
            <span>{isAr ? 'تحديث' : 'Refresh'}</span>
          </Button>
        </div>
      </CardHeader>

      <CardContent className="flex flex-col gap-4">
        <div className="rf-admin-filter-bar grid grid-cols-1 gap-3 sm:grid-cols-2 lg:grid-cols-4">
          <div className="flex flex-col gap-1">
            <Label htmlFor="auditSearchInput">{isAr ? 'بحث' : 'Search'}</Label>
            <div className="rf-admin-search">
            <Search aria-hidden="true" />
            <Input
              id="auditSearchInput"
              type="text"
              value={searchTerm}
              placeholder={isAr ? 'المنفّذ، المتجر، السبب، الملخص...' : 'Actor, store, reason, summary...'}
              className="border-input bg-card shadow-xs"
              onChange={e => {
                setSearchTerm(e.target.value);
                setPage(1);
              }}
            />
            </div>
          </div>

          <div className="flex flex-col gap-1">
            <Label htmlFor="auditActionFilter">{isAr ? 'الإجراء' : 'Action'}</Label>
            <Select
              dir={isAr ? 'rtl' : 'ltr'}
              value={actionFilter}
              onValueChange={val => {
                setActionFilter(val);
                setPage(1);
              }}
            >
              <SelectTrigger id="auditActionFilter" className="w-full">
                <SelectValue />
              </SelectTrigger>
              <SelectContent>
                <SelectItem value="all">{isAr ? 'جميع الإجراءات' : 'All Actions'}</SelectItem>
                {AUDIT_ACTIONS.map(action => (
                  <SelectItem key={action} value={action}>
                    <bdi dir="ltr">{action}</bdi>
                  </SelectItem>
                ))}
              </SelectContent>
            </Select>
          </div>

          <div className="flex flex-col gap-1">
            <Label htmlFor="auditTargetTypeFilter">{isAr ? 'نوع الهدف' : 'Target Type'}</Label>
            <Select
              dir={isAr ? 'rtl' : 'ltr'}
              value={targetTypeFilter}
              onValueChange={val => {
                setTargetTypeFilter(val);
                setPage(1);
              }}
            >
              <SelectTrigger id="auditTargetTypeFilter" className="w-full">
                <SelectValue />
              </SelectTrigger>
              <SelectContent>
                <SelectItem value="all">{isAr ? 'جميع الأنواع' : 'All Target Types'}</SelectItem>
                {TARGET_TYPES.map(t => (
                  <SelectItem key={t} value={t}>
                    <bdi dir="ltr">{t}</bdi>
                  </SelectItem>
                ))}
              </SelectContent>
            </Select>
          </div>

          <div className="flex flex-col gap-1">
            <Label htmlFor="auditOutcomeFilter">{isAr ? 'النتيجة' : 'Outcome'}</Label>
            <Select
              dir={isAr ? 'rtl' : 'ltr'}
              value={outcomeFilter}
              onValueChange={val => {
                setOutcomeFilter(val);
                setPage(1);
              }}
            >
              <SelectTrigger id="auditOutcomeFilter" className="w-full">
                <SelectValue />
              </SelectTrigger>
              <SelectContent>
                <SelectItem value="all">{isAr ? 'جميع النتائج' : 'All Outcomes'}</SelectItem>
                {OUTCOMES.map(o => (
                  <SelectItem key={o} value={o}>
                    <bdi dir="ltr">{o}</bdi>
                  </SelectItem>
                ))}
              </SelectContent>
            </Select>
          </div>

          {!defaultStoreId && (
            <div className="flex flex-col gap-1">
              <Label htmlFor="auditStoreFilter">{isAr ? 'المتجر' : 'Store'}</Label>
              <Select
                dir={isAr ? 'rtl' : 'ltr'}
                value={storeFilter}
                onValueChange={val => {
                  setStoreFilter(val);
                  setPage(1);
                }}
              >
                <SelectTrigger id="auditStoreFilter" className="w-full">
                  <SelectValue />
                </SelectTrigger>
                <SelectContent>
                  <SelectItem value="all">{isAr ? 'جميع المتاجر' : 'All Stores'}</SelectItem>
                  {effectiveStoreOptions.map(store => (
                    <SelectItem key={store.id} value={store.id}>
                      {store.name} (<bdi dir="ltr">{store.slug}</bdi>)
                    </SelectItem>
                  ))}
                </SelectContent>
              </Select>
            </div>
          )}

          <div className="flex flex-col gap-1">
            <Label htmlFor="auditActorFilter">{isAr ? 'بريد المنفّذ' : 'Actor Email'}</Label>
            <Input
              id="auditActorFilter"
              type="text"
              dir="ltr"
              value={actorFilter}
              placeholder="admin@..."
              className="border-input bg-card shadow-xs"
              onChange={e => {
                setActorFilter(e.target.value);
                setPage(1);
              }}
            />
          </div>

          <div className="flex flex-col gap-1">
            <Label htmlFor="auditFromDate">{isAr ? 'من تاريخ' : 'From Date'}</Label>
            <Input
              id="auditFromDate"
              type="date"
              value={fromDate}
              className="border-input bg-card shadow-xs"
              onChange={e => {
                setFromDate(e.target.value);
                setPage(1);
              }}
            />
          </div>

          <div className="flex flex-col gap-1">
            <Label htmlFor="auditToDate">{isAr ? 'إلى تاريخ' : 'To Date'}</Label>
            <Input
              id="auditToDate"
              type="date"
              value={toDate}
              className="border-input bg-card shadow-xs"
              onChange={e => {
                setToDate(e.target.value);
                setPage(1);
              }}
            />
          </div>
        </div>

        <ApiErrorBanner error={error} />

        {loading && !data ? (
          <div className="flex flex-col gap-2" role="status" aria-label={isAr ? 'جارٍ تحميل سجل التدقيق...' : 'Loading audit logs...'}>
            <Skeleton className="h-10 w-full" />
            <Skeleton className="h-10 w-full" />
            <Skeleton className="h-10 w-full" />
          </div>
        ) : !data || data.items.length === 0 ? (
          <div className="rf-admin-empty text-sm">
            <span className="rf-admin-empty__icon" aria-hidden="true">
              <ScrollText />
            </span>
            <p className="font-semibold text-foreground">
              {isAr ? 'لا توجد سجلات تدقيق مطابقة' : 'No matching audit log entries'}
            </p>
            <p className="mt-1 text-xs text-muted-foreground">
              {isAr
                ? 'ستظهر هنا العمليات الإدارية مثل اعتماد المتاجر وإرسال الدعوات.'
                : 'Administrative operations such as store approvals and invitations will appear here.'}
            </p>
          </div>
        ) : (
          <>
            {!isCompactViewport ? (
            <TableScrollContainer>
              <Table>
                <TableCaption className="sr-only">
                  {isAr ? 'سجل تدقيق المنصة' : 'Platform audit log'}
                </TableCaption>
                <TableHeader>
                  <TableRow>
                    <TableHead>{isAr ? 'الوقت' : 'Timestamp'}</TableHead>
                    <TableHead>{isAr ? 'الإجراء والنتيجة' : 'Action & Outcome'}</TableHead>
                    <TableHead>{isAr ? 'المنفّذ' : 'Actor'}</TableHead>
                    <TableHead>{isAr ? 'الهدف' : 'Target'}</TableHead>
                    <TableHead>{isAr ? 'الملخص والتتبع' : 'Summary & Trace'}</TableHead>
                  </TableRow>
                </TableHeader>
                <TableBody>
                  {data.items.map(entry => (
                    <TableRow key={entry.id}>
                      <TableCell className="whitespace-nowrap text-xs tabular-nums">
                        {formatDateTime(new Date(entry.createdAtUtc), locale)}
                      </TableCell>
                      <TableCell>
                        <div className="flex flex-col items-start gap-1 text-start">
                          <Badge variant="outline" className="w-fit font-mono text-[11px]">
                            <bdi dir="ltr">{entry.action}</bdi>
                          </Badge>
                          {entry.outcome && (
                            <Badge
                              variant={
                                entry.outcome === 'Failed'
                                  ? 'destructive'
                                  : entry.outcome === 'Rejected'
                                    ? 'warning'
                                    : 'success'
                              }
                              className="w-fit text-[10px]"
                            >
                              <bdi dir="ltr">{entry.outcome}</bdi>
                            </Badge>
                          )}
                        </div>
                      </TableCell>
                      <TableCell className="text-xs">
                        {entry.actorEmail ? (
                          <bdi dir="ltr">{entry.actorEmail}</bdi>
                        ) : entry.actorUserId ? (
                          <bdi dir="ltr" className="font-mono text-[11px]">{entry.actorUserId}</bdi>
                        ) : (
                          <span className="text-muted-foreground">—</span>
                        )}
                      </TableCell>
                      <TableCell className="text-xs">
                        <div className="flex flex-col items-start gap-0.5 text-start">
                          {entry.targetType && (
                            <span className="text-[10px] font-medium text-muted-foreground">
                              <bdi dir="ltr">{entry.targetType}</bdi>
                            </span>
                          )}
                          {entry.targetStoreSlug ? (
                            <bdi dir="ltr">{entry.targetStoreSlug}</bdi>
                          ) : entry.targetId ? (
                            <bdi dir="ltr" className="font-mono text-[11px]">{entry.targetId}</bdi>
                          ) : (
                            <span className="text-muted-foreground">—</span>
                          )}
                        </div>
                      </TableCell>
                      <TableCell className="text-xs text-muted-foreground">
                        <div className="flex flex-col gap-0.5">
                          <span className="text-foreground">{entry.summary}</span>
                          {entry.reason && (
                            <span className="text-[11px] text-muted-foreground">
                              {isAr ? 'السبب:' : 'Reason:'} {entry.reason}
                            </span>
                          )}
                          {entry.correlationId && (
                            <span className="text-[11px] text-muted-foreground">
                              {isAr ? 'التتبع:' : 'Trace:'}{' '}
                              <bdi dir="ltr" className="font-mono">{entry.correlationId}</bdi>
                            </span>
                          )}
                        </div>
                      </TableCell>
                    </TableRow>
                  ))}
                </TableBody>
              </Table>
            </TableScrollContainer>
            ) : (
            <div className="flex flex-col gap-2.5">
              {data.items.map(entry => (
                <div
                  key={entry.id}
                  className="flex flex-col gap-1.5 rounded-[var(--radius-control)] border border-border p-3 text-xs"
                >
                  <div className="flex flex-wrap items-center justify-between gap-2">
                    <div className="flex flex-wrap items-center gap-1.5">
                      <Badge variant="outline" className="font-mono text-[10px]">
                        <bdi dir="ltr">{entry.action}</bdi>
                      </Badge>
                      {entry.outcome && (
                        <Badge
                          variant={
                            entry.outcome === 'Failed'
                              ? 'destructive'
                              : entry.outcome === 'Rejected'
                                ? 'warning'
                                : 'success'
                          }
                          className="text-[10px]"
                        >
                          <bdi dir="ltr">{entry.outcome}</bdi>
                        </Badge>
                      )}
                    </div>
                    <span className="text-[11px] text-muted-foreground tabular-nums">
                      {formatDateTime(new Date(entry.createdAtUtc), locale)}
                    </span>
                  </div>
                  <p className="text-foreground">{entry.summary}</p>
                  {entry.reason && (
                    <p className="text-[11px] text-muted-foreground">
                      {isAr ? 'السبب:' : 'Reason:'} {entry.reason}
                    </p>
                  )}
                  {entry.correlationId && (
                    <p className="text-[11px] text-muted-foreground">
                      {isAr ? 'التتبع:' : 'Trace:'}{' '}
                      <bdi dir="ltr" className="font-mono">{entry.correlationId}</bdi>
                    </p>
                  )}
                  <p className="text-[11px] text-muted-foreground">
                    {isAr ? 'المنفّذ:' : 'Actor:'}{' '}
                    <bdi dir="ltr">{entry.actorEmail ?? entry.actorUserId ?? '—'}</bdi>
                    {entry.targetType ? (
                      <>
                        {' · '}
                        <bdi dir="ltr">{entry.targetType}</bdi>
                      </>
                    ) : null}
                    {entry.targetStoreSlug ? (
                      <>
                        {' · '}
                        <bdi dir="ltr">{entry.targetStoreSlug}</bdi>
                      </>
                    ) : null}
                  </p>
                </div>
              ))}
            </div>
            )}

            <div className="flex flex-wrap items-center justify-between gap-2 pt-2 text-xs text-muted-foreground">
              <span className="tabular-nums">
                {isAr
                  ? `صفحة ${formatNumber(page, locale)} من ${formatNumber(totalPages, locale)} (الإجمالي ${formatNumber(data.totalCount, locale)})`
                  : `Page ${formatNumber(page, locale)} of ${formatNumber(totalPages, locale)} (Total ${formatNumber(data.totalCount, locale)})`}
              </span>
              <div className="flex gap-2">
                <Button
                  type="button"
                  size="sm"
                  variant="outline"
                  className="min-h-11 min-w-11 sm:min-h-9 sm:min-w-0"
                  disabled={page <= 1 || loading}
                  onClick={() => setPage(p => Math.max(1, p - 1))}
                >
                  {isAr ? 'السابق' : 'Previous'}
                </Button>
                <Button
                  type="button"
                  size="sm"
                  variant="outline"
                  className="min-h-11 min-w-11 sm:min-h-9 sm:min-w-0"
                  disabled={page >= totalPages || loading}
                  onClick={() => setPage(p => p + 1)}
                >
                  {isAr ? 'التالي' : 'Next'}
                </Button>
              </div>
            </div>
          </>
        )}
      </CardContent>
    </Card>
  );
}
