import { useEffect, useState, type FormEvent } from 'react';
import { CheckCircle2, KeyRound, ShieldCheck } from 'lucide-react';
import type { ApiError } from '@/api/client';
import type { AuthenticatedUserDto } from '@/api/contracts';
import { storeAuthApi } from '@/api/endpoints';
import { ApiErrorBanner } from '@/components/shared/ApiErrorBanner';
import { Badge } from '@/components/ui/badge';
import { Button } from '@/components/ui/button';
import { Card, CardContent, CardDescription, CardHeader, CardTitle } from '@/components/ui/card';
import { Input } from '@/components/ui/input';
import { Label } from '@/components/ui/label';
import { PasswordInput } from '@/components/ui/password-input';
import { useAppPreferences } from '@/lib/app-preferences';
import { usePlatformConsoleTheme } from '@/lib/use-platform-console-theme';

interface AcceptInvitationPageProps {
  slug: string;
  onNavigate: (path: string) => void;
}

function readTokenFromHash(): string {
  if (typeof window === 'undefined') return '';
  const rawHash = window.location.hash.startsWith('#')
    ? window.location.hash.slice(1)
    : window.location.hash;
  if (!rawHash) return '';
  const params = new URLSearchParams(rawHash);
  return params.get('token')?.trim() ?? '';
}

export function AcceptInvitationPage({ slug, onNavigate }: AcceptInvitationPageProps) {
  const { isAr } = useAppPreferences();
  usePlatformConsoleTheme();
  const [token, setToken] = useState<string>(() => readTokenFromHash());
  const [displayName, setDisplayName] = useState('');
  const [password, setPassword] = useState('');
  const [submitting, setSubmitting] = useState(false);
  const [error, setError] = useState<ApiError | string | null>(null);
  const [acceptedUser, setAcceptedUser] = useState<AuthenticatedUserDto | null>(null);

  useEffect(() => {
    if (typeof window !== 'undefined' && window.location.hash) {
      window.history.replaceState(null, '', `${window.location.pathname}${window.location.search}`);
    }
  }, []);

  const handleSubmit = async (e: FormEvent) => {
    e.preventDefault();
    setError(null);

    if (!token.trim()) {
      setError(
        isAr
          ? 'رمز الدعوة مفقود. افتح الرابط المرسل إلى بريدك الإلكتروني.'
          : 'Invitation token is missing. Open the invitation link sent to your email.',
      );
      return;
    }

    if (!displayName.trim()) {
      setError(isAr ? 'الاسم الكامل مطلوب.' : 'Display name is required.');
      return;
    }

    if (password.length < 15) {
      setError(
        isAr
          ? 'كلمة المرور يجب أن تكون 15 حرفاً على الأقل.'
          : 'Password must be at least 15 characters.',
      );
      return;
    }

    setSubmitting(true);
    try {
      const user = await storeAuthApi.acceptInvitation(slug, {
        token: token.trim(),
        displayName: displayName.trim(),
        password,
      });
      setToken('');
      setPassword('');
      setAcceptedUser(user);
    } catch (err) {
      setError(err as ApiError);
    } finally {
      setSubmitting(false);
    }
  };

  return (
    <main className="mx-auto flex min-h-[calc(100vh-88px)] max-w-lg items-center justify-center px-4 py-10">
      <Card className="w-full overflow-hidden pt-0 shadow-[var(--shadow-raised)]">
        <CardHeader className="rf-admin-hero rounded-none border-0 border-b border-white/10 py-6">
          <div className="flex items-center justify-between gap-2">
            <CardTitle className="flex items-center gap-2 text-lg text-white">
              <KeyRound className="size-4 text-emerald-200" aria-hidden="true" />
              <span>{isAr ? 'قبول دعوة مالك المتجر' : 'Accept Merchant Owner Invitation'}</span>
            </CardTitle>
            <Badge variant="outline" className="rf-admin-hero__chip">
              <bdi dir="ltr">{slug}</bdi>
            </Badge>
          </div>
          <CardDescription className="rf-admin-hero__muted">
            {isAr
              ? 'عيّن اسم العرض وكلمة المرور الخاصة بك لتفعيل حساب التاجر المرتبط بهذا المتجر فقط.'
              : 'Set your display name and password to activate your store-scoped Merchant Owner account.'}
          </CardDescription>
        </CardHeader>
        <CardContent className="space-y-4 pt-5">
          <ApiErrorBanner error={error} />

          {acceptedUser ? (
            <div className="space-y-4">
              <div className="flex items-start gap-2 rounded-[var(--radius-control)] border border-emerald-500/40 bg-[var(--ok-bg)] p-3 text-sm text-[var(--ok-ink)]">
                <CheckCircle2 className="mt-0.5 size-4 shrink-0" aria-hidden="true" />
                <div>
                  <p className="font-semibold">
                    {isAr ? 'تم تفعيل حساب مالك المتجر بنجاح.' : 'Merchant Owner account activated.'}
                  </p>
                  <p className="mt-1 text-xs">
                    <bdi dir="ltr">{acceptedUser.email}</bdi>
                  </p>
                </div>
              </div>
              <Button
                type="button"
                effect="specular"
                className="w-full"
                onClick={() => onNavigate(`/s/${encodeURIComponent(slug)}/auth`)}
              >
                {isAr ? 'الانتقال لتسجيل الدخول' : 'Continue to Sign In'}
              </Button>
            </div>
          ) : (
            <form onSubmit={handleSubmit} className="space-y-4">
              {!token && (
                <div className="space-y-1.5">
                  <Label htmlFor="inviteToken">
                    {isAr ? 'رمز الدعوة' : 'Invitation Token'}
                  </Label>
                  <Input
                    id="inviteToken"
                    dir="ltr"
                    value={token}
                    onChange={e => setToken(e.target.value)}
                    placeholder={isAr ? 'الصق رمز الدعوة هنا' : 'Paste invitation token'}
                    required
                  />
                </div>
              )}

              <div className="space-y-1.5">
                <Label htmlFor="inviteDisplayName">
                  {isAr ? 'الاسم الكامل' : 'Display Name'}
                </Label>
                <Input
                  id="inviteDisplayName"
                  value={displayName}
                  onChange={e => setDisplayName(e.target.value)}
                  maxLength={150}
                  required
                />
              </div>

              <div className="space-y-1.5">
                <Label htmlFor="invitePassword">
                  {isAr ? 'كلمة المرور (15 حرفاً على الأقل)' : 'Password (min 15 characters)'}
                </Label>
                <PasswordInput
                  id="invitePassword"
                  dir="ltr"
                  autoComplete="new-password"
                  value={password}
                  onChange={e => setPassword(e.target.value)}
                  required
                />
              </div>

              <div className="flex items-start gap-2 rounded-[var(--radius-control)] border border-border/70 bg-muted/40 p-2.5 text-xs text-muted-foreground">
                <ShieldCheck className="mt-0.5 size-3.5 shrink-0 text-primary" aria-hidden="true" />
                <span>
                  {isAr
                    ? 'يتم تعيين الدور ومعرّف المتجر من الخادم فقط بعد التحقق من صلاحية الدعوة.'
                    : 'Role and store scope are enforced by the server from your invitation.'}
                </span>
              </div>

              <Button type="submit" effect="specular" className="w-full" disabled={submitting}>
                {submitting
                  ? isAr
                    ? 'جارٍ تفعيل الحساب...'
                    : 'Activating Account...'
                  : isAr
                    ? 'قبول الدعوة وتفعيل الحساب'
                    : 'Accept Invitation & Activate Account'}
              </Button>
            </form>
          )}
        </CardContent>
      </Card>
    </main>
  );
}
