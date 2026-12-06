import { ApiError } from '@/api/client';
import { Badge } from '@/components/ui/badge';
import { useAppPreferences } from '@/lib/app-preferences';

export function ApiErrorBanner({ error }: { error: ApiError | string | null }) {
  const { isAr } = useAppPreferences();
  if (!error) return null;

  const message = typeof error === 'string' ? error : error.detail || error.message;
  const code = error instanceof ApiError ? error.code : undefined;
  const traceId = error instanceof ApiError ? error.traceId : undefined;
  const status = error instanceof ApiError && error.status ? error.status : undefined;
  const fieldErrors = error instanceof ApiError ? error.errors : undefined;

  return (
    <div
      role="alert"
      className="rf-specular-subtle rounded-[var(--radius-control)] border border-destructive/40 bg-destructive/10 p-3.5 text-sm text-foreground"
    >
      <div className="flex flex-wrap items-center gap-2">
        <Badge variant="destructive">
          {status ? `${isAr ? 'خطأ' : 'Error'} ${status}` : isAr ? 'تنبيه' : 'Alert'}
        </Badge>
        {code && (
          <Badge variant="outline">
            <bdi dir="ltr">{code}</bdi>
          </Badge>
        )}
        <span className="font-semibold">{message}</span>
      </div>

      {fieldErrors && (
        <ul className="mt-2 list-inside list-disc text-xs text-destructive">
          {Object.entries(fieldErrors).map(([field, msgs]) => (
            <li key={field}>
              <bdi dir="ltr">{field}</bdi>: {msgs.join('، ')}
            </li>
          ))}
        </ul>
      )}

      {traceId && (
        <p className="mt-1.5 text-xs text-muted-foreground">
          {isAr ? 'معرف التتبع:' : 'Trace ID:'} <bdi dir="ltr">{traceId}</bdi>
        </p>
      )}
    </div>
  );
}
