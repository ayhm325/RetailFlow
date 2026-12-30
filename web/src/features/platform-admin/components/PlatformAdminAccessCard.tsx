import { useCallback, useEffect, useState } from 'react';
import { RefreshCw, ShieldAlert, ShieldCheck } from 'lucide-react';
import type { ApiError } from '@/api/client';
import type { PlatformAdminAccountDto } from '@/api/contracts';
import { platformApi } from '@/api/endpoints';
import { ApiErrorBanner } from '@/components/shared/ApiErrorBanner';
import { Badge } from '@/components/ui/badge';
import { Button } from '@/components/ui/button';
import { Card, CardContent, CardDescription, CardHeader, CardTitle } from '@/components/ui/card';
import { Skeleton } from '@/components/ui/skeleton';
import { formatDateTime } from '@/lib/format';

interface PlatformAdminAccessCardProps {
  isAr: boolean;
  locale: string;
  canManageRoles: boolean;
  currentAdminId?: string;
}

function getInitials(fullName: string): string {
  const parts = fullName.trim().split(/\s+/).filter(Boolean);
  return parts.slice(0, 2).map(part => part.charAt(0)).join('').toUpperCase() || '?';
}

export function PlatformAdminAccessCard({
  isAr,
  locale,
  canManageRoles,
  currentAdminId,
}: PlatformAdminAccessCardProps) {
  const [admins, setAdmins] = useState<PlatformAdminAccountDto[]>([]);
  const [loading, setLoading] = useState(true);
  const [error, setError] = useState<ApiError | string | null>(null);

  const loadAdmins = useCallback(async (signal?: AbortSignal) => {
    if (typeof platformApi.listPlatformAdmins !== 'function' || !canManageRoles) {
      setLoading(false);
      return;
    }
    setLoading(true);
    setError(null);
    try {
      const list = await platformApi.listPlatformAdmins(signal);
      if (!signal?.aborted && Array.isArray(list)) {
        setAdmins(list);
      }
    } catch (err) {
      if (!signal?.aborted) setError(err as ApiError);
    } finally {
      if (!signal?.aborted) setLoading(false);
    }
  }, [canManageRoles]);

  useEffect(() => {
    const controller = new AbortController();
    void Promise.resolve().then(() => {
      if (!controller.signal.aborted) {
        return loadAdmins(controller.signal);
      }
      return undefined;
    });
    return () => controller.abort();
  }, [loadAdmins]);

  return (
    <Card>
      <CardHeader className="flex flex-wrap items-start justify-between gap-3">
        <div className="flex flex-col gap-1">
          <CardTitle className="flex items-center gap-2 text-base">
            <span className="rf-admin-card-icon rf-admin-card-icon--slate" aria-hidden="true">
              <ShieldCheck />
            </span>
            <span>{isAr ? 'حسابات إدارة المنصة' : 'Platform Admin Accounts'}</span>
          </CardTitle>
          <CardDescription>
            {isAr
              ? 'PlatformAdmin هو دور إدارة المنصة الشامل الوحيد. تم إيقاف تعديل الأدوار المقيدة نهائياً.'
              : 'PlatformAdmin is the sole comprehensive platform role. Scoped platform role mutation is permanently disabled.'}
          </CardDescription>
        </div>
        {canManageRoles && (
          <Button
            type="button"
            size="sm"
            variant="outline"
            disabled={loading}
            onClick={() => void loadAdmins()}
          >
            <RefreshCw className={loading ? 'size-3.5 animate-spin' : 'size-3.5'} aria-hidden="true" />
            <span>{isAr ? 'تحديث' : 'Refresh'}</span>
          </Button>
        )}
      </CardHeader>

      <CardContent className="flex flex-col gap-3">
        <ApiErrorBanner error={error} />

        {!canManageRoles ? (
          <div className="flex items-center gap-2 rounded-[var(--radius-control)] border border-border bg-muted/40 p-3 text-xs text-muted-foreground">
            <ShieldAlert className="size-4 shrink-0" aria-hidden="true" />
            <span>
              {isAr
                ? 'عرض حسابات إدارة المنصة متاح لحسابات PlatformAdmin فقط.'
                : 'Viewing platform admin accounts requires PlatformAdmin permission.'}
            </span>
          </div>
        ) : loading && admins.length === 0 ? (
          <div className="flex flex-col gap-2" role="status">
            <Skeleton className="h-16 w-full" />
            <Skeleton className="h-16 w-full" />
          </div>
        ) : admins.length === 0 ? (
          <p className="text-xs text-muted-foreground">
            {isAr ? 'لا توجد حسابات إدارة محمّلة.' : 'No platform admin accounts loaded.'}
          </p>
        ) : (
          <div className="flex flex-col gap-2.5">
            {admins.map(a => (
              <div
                key={a.id}
                className="rf-admin-account-row flex flex-wrap items-center justify-between gap-3 rounded-[var(--radius-control)] border border-border p-3 text-xs"
              >
                <div className="flex min-w-0 items-center gap-3">
                <span className="rf-admin-avatar" aria-hidden="true">
                  {getInitials(a.fullName)}
                </span>
                <div className="flex min-w-0 flex-col gap-0.5">
                  <p className="text-sm font-semibold text-foreground">
                    {a.fullName}{' '}
                    {currentAdminId === a.id && (
                      <span className="text-[11px] font-normal text-muted-foreground">
                        ({isAr ? 'أنت' : 'You'})
                      </span>
                    )}
                  </p>
                  <p className="text-muted-foreground">
                    <bdi dir="ltr">{a.email}</bdi> ·{' '}
                    <span className="tabular-nums">
                      {formatDateTime(new Date(a.createdAtUtc), locale)}
                    </span>
                  </p>
                </div>
                </div>
                <div className="flex flex-wrap items-center gap-1.5">
                  <Badge variant="outline">PlatformAdmin</Badge>
                  <Badge variant={a.isActive ? 'success' : 'destructive'}>
                    {a.isActive ? (isAr ? 'نشط' : 'Active') : isAr ? 'معطّل' : 'Inactive'}
                  </Badge>
                  <Badge variant={a.mfaEnabled ? 'outline' : 'warning'}>
                    {a.mfaEnabled ? 'MFA ON' : 'MFA OFF'}
                  </Badge>
                </div>
              </div>
            ))}
          </div>
        )}
      </CardContent>
    </Card>
  );
}
