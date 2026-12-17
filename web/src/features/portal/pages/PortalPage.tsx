import { useState, type FormEvent } from 'react';
import { ArrowLeft, ArrowRight, LayoutDashboard, LockKeyhole, ShieldCheck, Store } from 'lucide-react';
import { Button } from '@/components/ui/button';
import { Card, CardContent, CardDescription, CardHeader, CardTitle } from '@/components/ui/card';
import { Input } from '@/components/ui/input';
import { Label } from '@/components/ui/label';
import { useAppPreferences } from '@/lib/app-preferences';
import { usePlatformConsoleTheme } from '@/lib/use-platform-console-theme';

export function PortalPage({ onNavigate }: { onNavigate: (to: string) => void }) {
  const { isAr } = useAppPreferences();
  const [slug, setSlug] = useState('');
  const [error, setError] = useState<string | null>(null);
  usePlatformConsoleTheme();
  const ForwardIcon = isAr ? ArrowLeft : ArrowRight;

  const handleOpenStore = (e: FormEvent) => {
    e.preventDefault();
    const cleaned = slug.trim().toLowerCase();
    if (!cleaned || !/^[a-z0-9-]+$/.test(cleaned)) {
      setError(
        isAr
          ? 'أدخل معرف متجر صالحاً بالأحرف الإنجليزية والأرقام والشرطة فقط (مثل: dar-al-hiraf).'
          : 'Enter a valid store slug using lowercase letters, digits, and hyphens.'
      );
      return;
    }
    setError(null);
    onNavigate(`/s/${encodeURIComponent(cleaned)}`);
  };

  return (
    <main className="rf-portal-page px-4 sm:px-6 lg:px-8">
      <div className="mx-auto max-w-5xl space-y-6">
        <header className="rf-admin-hero rf-portal-hero p-6 sm:p-9">
          <div className="space-y-2.5">
            <span className="rf-admin-hero__eyebrow text-[11px] font-semibold tracking-wider uppercase">
              RetailFlow Commerce
            </span>
            <h1 className="text-3xl font-bold tracking-tight text-white sm:text-4xl">
              {isAr ? 'مساحة عمل متجرك تبدأ من هنا' : 'Your commerce workspace starts here'}
            </h1>
            <p className="rf-admin-hero__muted max-w-2xl text-sm sm:text-base">
              {isAr
                ? 'افتح واجهة المتجر للعملاء أو انتقل إلى أدوات إدارة المنصة.'
                : 'Open a store for customers or continue to the platform administration workspace.'}
            </p>
          </div>
        </header>

        <div className="rf-portal-grid grid w-full grid-cols-1 gap-5 md:grid-cols-2">
          <Card className="rf-portal-card">
            <CardHeader className="gap-3">
              <span className="rf-portal-card__icon rf-portal-card__icon--primary" aria-hidden="true">
                <Store className="size-5" />
              </span>
              <div className="space-y-1">
                <CardTitle className="text-lg">{isAr ? 'دخول متجر معين' : 'Open Storefront'}</CardTitle>
                <CardDescription>
                  {isAr
                    ? 'أدخل معرف المتجر (Slug) للانتقال إلى واجهة المتجر أو لوحة التاجر.'
                    : 'Enter a store slug to browse the storefront or open its merchant dashboard.'}
                </CardDescription>
              </div>
            </CardHeader>
            <CardContent className="mt-auto">
              <form onSubmit={handleOpenStore} className="space-y-4">
                <div className="space-y-2">
                  <Label htmlFor="portalStoreSlug">
                    {isAr ? 'معرف المتجر (Store Slug)' : 'Store Slug'}
                  </Label>
                  <Input
                    id="portalStoreSlug"
                    dir="ltr"
                    placeholder="dar-al-hiraf"
                    className="h-11 font-mono"
                    value={slug}
                    aria-invalid={Boolean(error)}
                    onChange={e => setSlug(e.target.value)}
                  />
                  {error && <p className="text-xs font-semibold text-destructive">{error}</p>}
                </div>

                <div className="grid grid-cols-1 gap-2 sm:grid-cols-2">
                  <Button type="submit" className="h-11">
                    {isAr ? 'فتح المتجر' : 'Open Store'}
                    <ForwardIcon aria-hidden="true" />
                  </Button>
                  <Button
                    type="button"
                    variant="outline"
                    className="h-11"
                    onClick={() => {
                      const cleaned = slug.trim().toLowerCase();
                      if (!cleaned) {
                        setError(isAr ? 'أدخل معرف المتجر أولاً.' : 'Enter a store slug first.');
                        return;
                      }
                      onNavigate(`/s/${encodeURIComponent(cleaned)}/merchant`);
                    }}
                  >
                    <LayoutDashboard aria-hidden="true" />
                    {isAr ? 'لوحة التاجر' : 'Merchant Dashboard'}
                  </Button>
                </div>
              </form>
            </CardContent>
          </Card>

          <Card className="rf-portal-card">
            <CardHeader className="gap-3">
              <span className="rf-portal-card__icon rf-portal-card__icon--accent" aria-hidden="true">
                <ShieldCheck className="size-5" />
              </span>
              <div className="space-y-1">
                <CardTitle className="text-lg">{isAr ? 'إدارة المنصة' : 'Platform Administration'}</CardTitle>
                <CardDescription>
                  {isAr
                    ? 'إنشاء المتاجر والموافقة عليها وتعيين ملاك المتاجر.'
                    : 'Provision stores, approve/reject/suspend tenants, and assign merchant owners.'}
                </CardDescription>
              </div>
            </CardHeader>
            <CardContent className="mt-auto space-y-4">
              <div className="flex items-start gap-2.5 rounded-[var(--radius-control)] border border-border bg-well p-3.5 text-xs leading-relaxed text-muted-foreground">
                <LockKeyhole className="mt-0.5 size-4 shrink-0 text-accent" aria-hidden="true" />
                <span>
                  {isAr
                    ? 'تتطلب لوحة المنصة تسجيل دخول مسؤول المنصة والتحقق الثنائي عند التفعيل.'
                    : 'Platform console requires PlatformAdmin authentication.'}
                </span>
              </div>
              <Button variant="outline" className="h-11 w-full" onClick={() => onNavigate('/platform')}>
                {isAr ? 'الانتقال إلى وحدة تحكم المنصة' : 'Open Platform Console'}
                <ForwardIcon aria-hidden="true" />
              </Button>
            </CardContent>
          </Card>
        </div>
      </div>
    </main>
  );
}
