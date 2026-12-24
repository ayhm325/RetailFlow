import { useCallback, useEffect, useState } from 'react';
import { Download, RefreshCw, ShieldCheck } from 'lucide-react';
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
  TableCell,
  TableHead,
  TableHeader,
  TableRow,
} from '@/components/ui/table';
import { formatDateTime, formatNumber } from '@/lib/format';

const AUDIT_ACTIONS = [
  'StoreCreated',
  'StoreUpdated',
  'StoreApproved',
  'StoreReactivated',
  'StoreRejected',
  'StoreSuspended',
  'MerchantInvitationCreated',
  'MerchantInvitationResent',
  'MerchantInvitationRevoked',
  'MerchantOwnerDeactivated',
  'MerchantOwnerReactivated',
  'PlatformAdminDeactivated',
  'UserDeactivated',
  'LegacyMerchantOwnerCreated',
] as const;

function sanitizeCsvCell(value: string | null | undefined): string {
  const raw = value ?? '';
  const neutralized = /^[=+\-@\t\r]/.test(raw) ? `'${raw}` : raw;
  return `"${neutralized.replace(/"/g, '""')}"`;
}

interface PlatformAdminAuditLogCardProps {
  isAr: boolean;
  locale: string;
  stores: PlatformStoreListItemDto[];
  refreshKey?: number;
}

export function PlatformAdminAuditLogCard({
  isAr,
  locale,
  stores,
  refreshKey = 0,
}: PlatformAdminAuditLogCardProps) {
  const [data, setData] = useState<PagedPlatformAuditLogsDto | null>(null);
  const [loading, setLoading] = useState(true);
  const [error, setError] = useState<ApiError | string | null>(null);
  const [actionFilter, setActionFilter] = useState<string>('all');
  const [storeFilter, setStoreFilter] = useState<string>('all');
  const [actorFilter, setActorFilter] = useState('');
  const [fromDate, setFromDate] = useState('');
  const [toDate, setToDate] = useState('');
  const [page, setPage] = useState(1);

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
            action: actionFilter === 'all' ? undefined : actionFilter,
            targetStoreId: storeFilter === 'all' ? undefined : storeFilter,
            actorEmail: actorFilter.trim() || undefined,
            fromUtc: fromDate ? new Date(`${fromDate}T00:00:00Z`).toISOString() : undefined,
            toUtc: toDate ? new Date(`${toDate}T23:59:59Z`).toISOString() : undefined,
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
    [actionFilter, storeFilter, actorFilter, fromDate, toDate, page]
  );

  const handleExportCsv = () => {
    if (!data || data.items.length === 0) return;
    const header = [
      'TimestampUtc',
      'Action',
      'ActorEmail',
      'ActorUserId',
      'TargetStoreSlug',
      'TargetStoreId',
      'Summary',
      'Reason',
      'CorrelationId',
      'IpAddress',
    ];
    const rows = data.items.map(entry =>
      [
        sanitizeCsvCell(entry.createdAtUtc),
        sanitizeCsvCell(entry.action),
        sanitizeCsvCell(entry.actorEmail),
        sanitizeCsvCell(entry.actorUserId),
        sanitizeCsvCell(entry.targetStoreSlug),
        sanitizeCsvCell(entry.targetStoreId),
        sanitizeCsvCell(entry.summary),
        sanitizeCsvCell(entry.reason),
        sanitizeCsvCell(entry.correlationId),
        sanitizeCsvCell(entry.ipAddress),
      ].join(',')
    );
    const csvContent = `\uFEFF${[header.join(','), ...rows].join('\r\n')}`;
    const blob = new Blob([csvContent], { type: 'text/csv;charset=utf-8;' });
    const url = URL.createObjectURL(blob);
    const link = document.createElement('a');
    link.href = url;
    link.download = `platform-audit-log-${new Date().toISOString().slice(0, 10)}.csv`;
    document.body.appendChild(link);
    link.click();
    link.remove();
    URL.revokeObjectURL(url);
  };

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

  const totalPages = data ? Math.max(1, Math.ceil(data.totalCount / data.pageSize)) : 1;

  return (
    <Card>
      <CardHeader className="flex flex-wrap items-start justify-between gap-3">
        <div className="flex flex-col gap-1">
          <CardTitle className="flex items-center gap-2 text-base">
            <ShieldCheck className="size-4 text-primary" aria-hidden="true" />
            <span>{isAr ? 'سجل تدقيق المنصة' : 'Platform Audit Log'}</span>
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
            disabled={!data || data.items.length === 0}
            onClick={handleExportCsv}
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
        <div className="grid grid-cols-1 gap-3 sm:grid-cols-2 lg:grid-cols-5">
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
                {stores.map(store => (
                  <SelectItem key={store.id} value={store.id}>
                    {store.name} (<bdi dir="ltr">{store.slug}</bdi>)
                  </SelectItem>
                ))}
              </SelectContent>
            </Select>
          </div>

          <div className="flex flex-col gap-1">
            <Label htmlFor="auditActorFilter">{isAr ? 'بريد المنفّذ' : 'Actor Email'}</Label>
            <Input
              id="auditActorFilter"
              type="text"
              dir="ltr"
              value={actorFilter}
              placeholder="admin@..."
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
          <div className="rounded-[var(--radius-control)] border border-dashed border-border p-6 text-center text-sm">
            <p className="font-medium text-foreground">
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
            <div className="hidden overflow-x-auto md:block">
              <Table>
                <TableHeader>
                  <TableRow>
                    <TableHead>{isAr ? 'الوقت' : 'Timestamp'}</TableHead>
                    <TableHead>{isAr ? 'الإجراء' : 'Action'}</TableHead>
                    <TableHead>{isAr ? 'المنفّذ' : 'Actor'}</TableHead>
                    <TableHead>{isAr ? 'المتجر' : 'Target Store'}</TableHead>
                    <TableHead>{isAr ? 'الملخص' : 'Summary'}</TableHead>
                  </TableRow>
                </TableHeader>
                <TableBody>
                  {data.items.map(entry => (
                    <TableRow key={entry.id}>
                      <TableCell className="whitespace-nowrap text-xs tabular-nums">
                        {formatDateTime(new Date(entry.createdAtUtc), locale)}
                      </TableCell>
                      <TableCell>
                        <Badge variant="outline" className="font-mono text-[11px]">
                          <bdi dir="ltr">{entry.action}</bdi>
                        </Badge>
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
                        {entry.targetStoreSlug ? (
                          <bdi dir="ltr">{entry.targetStoreSlug}</bdi>
                        ) : entry.targetStoreId ? (
                          <bdi dir="ltr" className="font-mono text-[11px]">{entry.targetStoreId}</bdi>
                        ) : (
                          <span className="text-muted-foreground">—</span>
                        )}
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
            </div>

            <div className="flex flex-col gap-2.5 md:hidden">
              {data.items.map(entry => (
                <div
                  key={entry.id}
                  className="flex flex-col gap-1.5 rounded-[var(--radius-control)] border border-border p-3 text-xs"
                >
                  <div className="flex flex-wrap items-center justify-between gap-2">
                    <Badge variant="outline" className="font-mono text-[10px]">
                      <bdi dir="ltr">{entry.action}</bdi>
                    </Badge>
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
                  disabled={page <= 1 || loading}
                  onClick={() => setPage(p => Math.max(1, p - 1))}
                >
                  {isAr ? 'السابق' : 'Previous'}
                </Button>
                <Button
                  type="button"
                  size="sm"
                  variant="outline"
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
