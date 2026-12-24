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

const SCOPED_PLATFORM_ROLES = [
  'PlatformSuperAdmin',
  'PlatformOperations',
  'PlatformSupport',
  'PlatformSecurity',
] as const;

interface PlatformAdminAccessCardProps {
  isAr: boolean;
  locale: string;
  canManageRoles: boolean;
  currentAdminId?: string;
}

export function PlatformAdminAccessCard({
  isAr,
  locale,
  canManageRoles,
  currentAdminId,
}: PlatformAdminAccessCardProps) {
  const [admins, setAdmins] = useState<PlatformAdminAccountDto[]>([]);
  const [loading, setLoading] = useState(true);
  const [savingId, setSavingId] = useState<string | null>(null);
  const [draftRoles, setDraftRoles] = useState<Record<string, string[]>>({});
  const [statusMsg, setStatusMsg] = useState<string | null>(null);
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
        const initial: Record<string, string[]> = {};
        for (const a of list) {
          initial[a.id] = a.roles.filter(r =>
            (SCOPED_PLATFORM_ROLES as readonly string[]).includes(r)
          );
        }
        setDraftRoles(initial);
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

  const toggleRole = (adminId: string, role: string) => {
    setDraftRoles(prev => {
      const current = prev[adminId] ?? [];
      const next = current.includes(role)
        ? current.filter(r => r !== role)
        : [...current, role];
      return { ...prev, [adminId]: next };
    });
  };

  const handleSaveRoles = async (admin: PlatformAdminAccountDto) => {
    const selected = draftRoles[admin.id] ?? [];
    if (selected.length === 0) {
      setError(
        isAr
          ? 'يجب اختيار صلاحية منصة واحدة على الأقل.'
          : 'Select at least one scoped platform role.'
      );
      return;
    }
    setSavingId(admin.id);
    setError(null);
    setStatusMsg(null);
    try {
      await platformApi.updatePlatformAdminRoles(admin.id, { roles: selected });
      setStatusMsg(
        isAr
          ? `تم تحديث صلاحيات ${admin.email}.`
          : `Updated roles for ${admin.email}.`
      );
      await loadAdmins();
    } catch (err) {
      setError(err as ApiError);
    } finally {
      setSavingId(null);
    }
  };

  return (
    <Card>
      <CardHeader className="flex flex-wrap items-start justify-between gap-3">
        <div className="flex flex-col gap-1">
          <CardTitle className="flex items-center gap-2 text-base">
            <ShieldCheck className="size-4 text-primary" aria-hidden="true" />
            <span>{isAr ? 'صلاحيات الإدارة (RBAC)' : 'Admin Access & Roles'}</span>
          </CardTitle>
          <CardDescription>
            {isAr
              ? 'إدارة أدوار مسؤولي المنصة بمبدأ أقل الصلاحيات (حسابات PlatformAdmin الحالية تحتفظ بصلاحية PlatformSuperAdmin).'
              : 'Manage scoped platform admin roles with least privilege (legacy PlatformAdmin retains PlatformSuperAdmin access).'}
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

        {statusMsg && (
          <div className="rounded-[var(--radius-control)] border border-emerald-500/40 bg-[var(--ok-bg)] p-2.5 text-xs text-[var(--ok-ink)]">
            {statusMsg}
          </div>
        )}

        {!canManageRoles ? (
          <div className="flex items-center gap-2 rounded-[var(--radius-control)] border border-border bg-muted/40 p-3 text-xs text-muted-foreground">
            <ShieldAlert className="size-4 shrink-0" aria-hidden="true" />
            <span>
              {isAr
                ? 'إدارة أدوار مسؤولي المنصة متاحة لحسابات PlatformSuperAdmin فقط.'
                : 'Managing platform admin roles requires PlatformSuperAdmin permission.'}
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
            {admins.map(a => {
              const selected = draftRoles[a.id] ?? [];
              return (
                <div
                  key={a.id}
                  className="flex flex-col gap-2.5 rounded-[var(--radius-control)] border border-border p-3 text-xs"
                >
                  <div className="flex flex-wrap items-center justify-between gap-2">
                    <div className="flex flex-col gap-0.5">
                      <p className="font-semibold text-foreground">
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
                    <div className="flex flex-wrap items-center gap-1.5">
                      <Badge variant={a.isActive ? 'success' : 'destructive'}>
                        {a.isActive ? (isAr ? 'نشط' : 'Active') : isAr ? 'معطّل' : 'Inactive'}
                      </Badge>
                      <Badge variant={a.mfaEnabled ? 'outline' : 'warning'}>
                        {a.mfaEnabled ? 'MFA ON' : 'MFA OFF'}
                      </Badge>
                    </div>
                  </div>

                  <div className="flex flex-wrap items-center gap-2">
                    {SCOPED_PLATFORM_ROLES.map(role => {
                      const checked = selected.includes(role);
                      return (
                        <label
                          key={role}
                          className="inline-flex cursor-pointer items-center gap-1.5 rounded-[var(--radius-control)] border border-border px-2 py-1 text-[11px]"
                        >
                          <input
                            type="checkbox"
                            checked={checked}
                            onChange={() => toggleRole(a.id, role)}
                          />
                          <bdi dir="ltr">{role}</bdi>
                        </label>
                      );
                    })}
                    <Button
                      type="button"
                      size="sm"
                      variant="outline"
                      className="ms-auto shrink-0 whitespace-nowrap"
                      disabled={savingId === a.id || selected.length === 0}
                      onClick={() => void handleSaveRoles(a)}
                    >
                      {savingId === a.id
                        ? isAr ? 'جارٍ الحفظ...' : 'Saving...'
                        : isAr ? 'حفظ الأدوار' : 'Save Roles'}
                    </Button>
                  </div>
                </div>
              );
            })}
          </div>
        )}
      </CardContent>
    </Card>
  );
}
