import { useState, type FormEvent } from 'react';
import { ShieldCheck, Store } from 'lucide-react';
import { Button } from '@/components/ui/button';
import { Card, CardContent, CardDescription, CardHeader, CardTitle } from '@/components/ui/card';
import { Input } from '@/components/ui/input';
import { Label } from '@/components/ui/label';
import { useAppPreferences } from '@/lib/app-preferences';

export function PortalPage({ onNavigate }: { onNavigate: (to: string) => void }) {
  const { isAr } = useAppPreferences();
  const [slug, setSlug] = useState('');
  const [error, setError] = useState<string | null>(null);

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
    <main className="rf-portal-page px-4 sm:px-6">
      <div className="mx-auto max-w-5xl">
        <div className="rf-portal-intro">
          <span className="rf-portal-intro__eyebrow">RetailFlow Commerce</span>
          <h1>{isAr ? 'مساحة عمل متجرك تبدأ من هنا' : 'Your commerce workspace starts here'}</h1>
          <p>
            {isAr
              ? 'افتح واجهة المتجر للعملاء أو انتقل إلى أدوات إدارة المنصة.'
              : 'Open a store for customers or continue to the platform administration workspace.'}
          </p>
        </div>

        <div className="rf-portal-grid grid w-full grid-cols-1 gap-5 md:grid-cols-2">
          <Card interactive>
            <CardHeader>
              <div className="flex items-center gap-2 text-primary">
                <Store className="size-5" aria-hidden="true" />
                <CardTitle>{isAr ? 'دخول متجر معين' : 'Open Storefront'}</CardTitle>
              </div>
              <CardDescription>
                {isAr
                  ? 'أدخل معرف المتجر (Slug) للانتقال إلى واجهة المتجر أو لوحة التاجر.'
                  : 'Enter a store slug to browse the storefront or open its merchant dashboard.'}
              </CardDescription>
            </CardHeader>
            <CardContent>
              <form onSubmit={handleOpenStore} className="space-y-4">
                <div className="space-y-2">
                  <Label htmlFor="portalStoreSlug">
                    {isAr ? 'معرف المتجر (Store Slug)' : 'Store Slug'}
                  </Label>
                  <Input
                    id="portalStoreSlug"
                    dir="ltr"
                    placeholder="dar-al-hiraf"
                    value={slug}
                    aria-invalid={Boolean(error)}
                    onChange={e => setSlug(e.target.value)}
                  />
                  {error && <p className="text-xs font-semibold text-destructive">{error}</p>}
                </div>

                <div className="flex flex-wrap gap-2">
                  <Button type="submit" effect="specular">
                    {isAr ? 'فتح المتجر' : 'Open Store'}
                  </Button>
                  <Button
                    type="button"
                    variant="outline"
                    onClick={() => {
                      const cleaned = slug.trim().toLowerCase();
                      if (!cleaned) {
                        setError(isAr ? 'أدخل معرف المتجر أولاً.' : 'Enter a store slug first.');
                        return;
                      }
                      onNavigate(`/s/${encodeURIComponent(cleaned)}/merchant`);
                    }}
                  >
                    {isAr ? 'لوحة التاجر' : 'Merchant Dashboard'}
                  </Button>
                </div>
              </form>
            </CardContent>
          </Card>

          <Card interactive>
            <CardHeader>
              <div className="flex items-center gap-2 text-secondary">
                <ShieldCheck className="size-5" aria-hidden="true" />
                <CardTitle>{isAr ? 'إدارة المنصة' : 'Platform Administration'}</CardTitle>
              </div>
              <CardDescription>
                {isAr
                  ? 'إنشاء المتاجر والموافقة عليها وتعيين ملاك المتاجر.'
                  : 'Provision stores, approve/reject/suspend tenants, and assign merchant owners.'}
              </CardDescription>
            </CardHeader>
            <CardContent className="space-y-4">
              <p className="text-sm text-muted-foreground">
                {isAr
                  ? 'تتطلب لوحة المنصة تسجيل دخول مسؤول المنصة والتحقق الثنائي عند التفعيل.'
                  : 'Platform console requires PlatformAdmin authentication.'}
              </p>
              <Button variant="secondary" effect="subtle" onClick={() => onNavigate('/platform')}>
                {isAr ? 'الانتقال إلى وحدة تحكم المنصة' : 'Open Platform Console'}
              </Button>
            </CardContent>
          </Card>
        </div>
      </div>
    </main>
  );
}
