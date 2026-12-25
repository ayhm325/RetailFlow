import { AlertCircle } from 'lucide-react';
import type { ApiError } from '@/api/client';
import { describeError } from '@/api/error-messages';
import { useAppPreferences } from '@/lib/app-preferences';

export function ApiErrorBanner({ error }: { error: ApiError | string | null }) {
  const { isAr } = useAppPreferences();
  if (!error) return null;

  const { message, details, referenceId } = describeError(error, isAr);

  return (
    <div
      role="alert"
      className="rf-specular-subtle flex items-start gap-2.5 rounded-[var(--radius-control)] border border-destructive/40 bg-destructive/10 p-3.5 text-sm text-foreground"
    >
      <AlertCircle className="mt-0.5 size-4 shrink-0 text-destructive" aria-hidden="true" />
      <div className="min-w-0 space-y-1">
        <p className="font-semibold">{message}</p>

        {details.length > 0 && (
          <ul className="list-inside list-disc text-xs text-destructive">
            {details.map((detail) => (
              <li key={detail}>{detail}</li>
            ))}
          </ul>
        )}

        {referenceId && (
          <p className="text-[11px] text-muted-foreground">
            {isAr ? 'رقم المرجع للدعم الفني:' : 'Support reference:'}{' '}
            <bdi dir="ltr" className="select-all">{referenceId}</bdi>
          </p>
        )}
      </div>
    </div>
  );
}
