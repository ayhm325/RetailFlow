import { useState, type FormEvent } from 'react';
import { Building2, ShieldCheck, Store } from 'lucide-react';
import { apiRequest } from '@/api/client';
import { Button } from '@/components/ui/button';
import { Card, CardContent, CardDescription, CardHeader, CardTitle } from '@/components/ui/card';
import { Input } from '@/components/ui/input';
import { Label } from '@/components/ui/label';
import { TotpCodeInput } from '@/features/auth/components/TotpCodeInput';
import { useAppPreferences } from '@/lib/app-preferences';
import { usePlatformConsoleTheme } from '@/lib/use-platform-console-theme';

export type PortalRoleKind = 'platform-admin' | 'company-owner' | 'store-member';

interface PortalLoginPageProps {
  onNavigate: (to: string) => void;
}

export function PortalLoginPage({ onNavigate }: PortalLoginPageProps) {
  usePlatformConsoleTheme();
  const { isAr } = useAppPreferences();

  const [roleKind, setRoleKind] = useState<PortalRoleKind>('store-member');
  const [slug, setSlug] = useState('');
  const [email, setEmail] = useState('');
  const [password, setPassword] = useState('');
  const [twoFactorCode, setTwoFactorCode] = useState('');
  const [submitting, setSubmitting] = useState(false);
  const [error, setError] = useState<string | null>(null);

  const needsSlug = roleKind !== 'platform-admin';

  async function handleSubmit(event: FormEvent) {
    event.preventDefault();
    setError(null);

    const trimmedEmail = email.trim();
    const trimmedSlug = slug.trim().toLowerCase();

    if (!trimmedEmail || !password) {
      setError(isAr ? 'أدخل البريد الإلكتروني وكلمة المرور.' : 'Enter your email and password.');
      return;
    }

    if (needsSlug && !trimmedSlug) {
      setError(
        roleKind === 'company-owner'
          ? isAr
            ? 'أدخل معرّف الشركة (Slug).'
            : 'Enter the company slug.'
          : isAr
            ? 'أدخل معرّف المتجر (Slug).'
            : 'Enter the store slug.',
      );
      return;
    }

    setSubmitting(true);
    try {
      const body = {
        email: trimmedEmail,
        password,
        twoFactorCode: twoFactorCode.trim() || null,
      };

      if (roleKind === 'platform-admin') {
        await apiRequest('/api/platform/auth/login', { method: 'POST', body });
        onNavigate('/platform');
        return;
      }

      if (roleKind === 'company-owner') {
        const result = await apiRequest<{ merchantAccountId?: string }>(
          `/api/companies/${encodeURIComponent(trimmedSlug)}/auth/login`,
          { method: 'POST', body },
        );
        const destination = result?.merchantAccountId
          ? `/company/${encodeURIComponent(result.merchantAccountId)}`
          : `/company/${encodeURIComponent(trimmedSlug)}`;
        onNavigate(destination);
        return;
      }

      await apiRequest(`/api/stores/${encodeURIComponent(trimmedSlug)}/merchant/auth/login`, {
        method: 'POST',
        body,
      });
      onNavigate(`/s/${encodeURIComponent(trimmedSlug)}/merchant/overview`);
    } catch (err) {
      setError(
        err instanceof Error && err.message
          ? err.message
          : isAr
            ? 'تعذّر تسجيل الدخول. تحقق من البيانات والدور المختار.'
            : 'Sign-in failed. Verify your credentials and selected role.',
      );
    } finally {
      setSubmitting(false);
    }
  }

  return (
    <main className="mx-auto flex min-h-[calc(100vh-88px)] max-w-lg items-center justify-center p-4 sm:p-6">
      <Card className="w-full overflow-hidden pt-0 shadow-[var(--shadow-raised)]">
        <CardHeader className="rf-admin-hero rounded-none border-0 border-b border-white/10 py-6">
          <span className="rf-admin-hero__eyebrow text-[11px] font-semibold tracking-wider uppercase">
            RetailFlow Portals
          </span>
          <CardTitle className="text-xl text-white">
            {isAr ? 'تسجيل دخول اللوحات الإدارية' : 'Portal Sign In'}
          </CardTitle>
          <CardDescription className="text-white/80">
            {isAr
              ? 'اختر نوع الحساب للوصول إلى لوحتك الخاصة. هذا المسار مخصص للإدارة فقط وليس للعملاء.'
              : 'Select your account type to open your dedicated dashboard. Customers sign in on each store page.'}
          </CardDescription>
        </CardHeader>

        <CardContent className="pt-5">
          <form onSubmit={handleSubmit} className="space-y-4">
            <div className="grid grid-cols-1 gap-2 sm:grid-cols-3" role="radiogroup" aria-label={isAr ? 'نوع الحساب' : 'Account type'}>
              <button
                type="button"
                role="radio"
                aria-checked={roleKind === 'platform-admin'}
                onClick={() => {
                  setRoleKind('platform-admin');
                  setError(null);
                }}
                className={`flex flex-col items-center gap-1 rounded-[var(--radius-control)] border px-3 py-2.5 text-xs font-medium transition ${
                  roleKind === 'platform-admin'
                    ? 'border-primary bg-primary/10 text-primary'
                    : 'border-border bg-card text-muted-foreground hover:text-foreground'
                }`}
              >
                <ShieldCheck className="h-4 w-4" />
                {isAr ? 'أدمن المنصة' : 'Platform Admin'}
              </button>

              <button
                type="button"
                role="radio"
                aria-checked={roleKind === 'company-owner'}
                onClick={() => {
                  setRoleKind('company-owner');
                  setError(null);
                }}
                className={`flex flex-col items-center gap-1 rounded-[var(--radius-control)] border px-3 py-2.5 text-xs font-medium transition ${
                  roleKind === 'company-owner'
                    ? 'border-primary bg-primary/10 text-primary'
                    : 'border-border bg-card text-muted-foreground hover:text-foreground'
                }`}
              >
                <Building2 className="h-4 w-4" />
                {isAr ? 'صاحب شركة' : 'Company Owner'}
              </button>

              <button
                type="button"
                role="radio"
                aria-checked={roleKind === 'store-member'}
                onClick={() => {
                  setRoleKind('store-member');
                  setError(null);
                }}
                className={`flex flex-col items-center gap-1 rounded-[var(--radius-control)] border px-3 py-2.5 text-xs font-medium transition ${
                  roleKind === 'store-member'
                    ? 'border-primary bg-primary/10 text-primary'
                    : 'border-border bg-card text-muted-foreground hover:text-foreground'
                }`}
              >
                <Store className="h-4 w-4" />
                {isAr ? 'مدير / موظف متجر' : 'Store Team'}
              </button>
            </div>

            {needsSlug && (
              <div className="space-y-1.5">
                <Label htmlFor="portal-slug">
                  {roleKind === 'company-owner'
                    ? isAr
                      ? 'معرّف الشركة (Company Slug)'
                      : 'Company Slug'
                    : isAr
                      ? 'معرّف المتجر (Store Slug)'
                      : 'Store Slug'}
                </Label>
                <Input
                  id="portal-slug"
                  dir="ltr"
                  value={slug}
                  onChange={e => setSlug(e.target.value)}
                  placeholder={roleKind === 'company-owner' ? 'abc-company' : 'my-store'}
                  autoComplete="organization"
                  required
                />
              </div>
            )}

            <div className="space-y-1.5">
              <Label htmlFor="portal-email">{isAr ? 'البريد الإلكتروني' : 'Email'}</Label>
              <Input
                id="portal-email"
                type="email"
                dir="ltr"
                value={email}
                onChange={e => setEmail(e.target.value)}
                autoComplete="email"
                required
              />
            </div>

            <div className="space-y-1.5">
              <Label htmlFor="portal-password">{isAr ? 'كلمة المرور' : 'Password'}</Label>
              <Input
                id="portal-password"
                type="password"
                dir="ltr"
                value={password}
                onChange={e => setPassword(e.target.value)}
                autoComplete="current-password"
                required
              />
            </div>

            <div className="space-y-2">
              <Label htmlFor="portal-totp-0">
                {isAr ? 'رمز المصادقة (TOTP)' : 'Authenticator Code (TOTP)'}
              </Label>
              <TotpCodeInput
                idPrefix="portal-totp"
                value={twoFactorCode}
                onChange={setTwoFactorCode}
                isAr={isAr}
                disabled={submitting}
                autoFocus={false}
              />
            </div>

            {error && (
              <p
                role="alert"
                className="rounded-[var(--radius-control)] border border-destructive/40 bg-destructive/10 px-3 py-2 text-sm text-destructive"
              >
                {error}
              </p>
            )}

            <Button type="submit" className="w-full" disabled={submitting}>
              {submitting
                ? isAr
                  ? 'جارٍ تسجيل الدخول...'
                  : 'Signing in...'
                : isAr
                  ? 'تسجيل الدخول'
                  : 'Sign In'}
            </Button>
          </form>
        </CardContent>
      </Card>
    </main>
  );
}
