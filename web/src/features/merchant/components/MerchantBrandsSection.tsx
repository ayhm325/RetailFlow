import { useCallback, useEffect, useState, type FormEvent } from 'react';
import { BadgeCheck, Edit3, Plus, RefreshCw } from 'lucide-react';
import { ApiError } from '@/api/client';
import type { MerchantBrandDto } from '@/api/contracts';
import { merchantApi } from '@/api/endpoints';
import { ApiErrorBanner } from '@/components/shared/ApiErrorBanner';
import { Badge } from '@/components/ui/badge';
import { Button } from '@/components/ui/button';
import { Card, CardContent, CardDescription, CardHeader, CardTitle } from '@/components/ui/card';
import { Dialog, DialogContent, DialogDescription, DialogFooter, DialogHeader, DialogTitle } from '@/components/ui/dialog';
import { Input } from '@/components/ui/input';
import { Label } from '@/components/ui/label';
import { Textarea } from '@/components/ui/textarea';
import { useAppPreferences } from '@/lib/app-preferences';
import { formatNumber } from '@/lib/format';
import { isAbortError, isConcurrencyConflictError, toApiError } from './merchant-labels';
import { ConcurrencyConflictBanner, OperationNoticeBanner } from './MerchantFeedbackBanners';

const SLUG_PATTERN = /^[a-z0-9]+(?:-[a-z0-9]+)*$/;

function makeSlug(value: string) {
  return value.normalize('NFKD').toLowerCase().replace(/[^a-z0-9]+/g, '-').replace(/^-+|-+$/g, '').slice(0, 120);
}

export function MerchantBrandsSection({ slug }: { slug: string }) {
  const { isAr, locale } = useAppPreferences();
  const [brands, setBrands] = useState<MerchantBrandDto[]>([]);
  const [loadError, setLoadError] = useState<ApiError | null>(null);
  const [saveError, setSaveError] = useState<ApiError | null>(null);
  const [conflictError, setConflictError] = useState<ApiError | null>(null);
  const [notice, setNotice] = useState<string | null>(null);
  const [reloadTick, setReloadTick] = useState(0);
  const [completedLoadKey, setCompletedLoadKey] = useState<string | null>(null);
  const loadKey = `${slug}:${reloadTick}`;
  const loading = completedLoadKey !== loadKey;
  const [open, setOpen] = useState(false);
  const [editing, setEditing] = useState<MerchantBrandDto | null>(null);
  const [name, setName] = useState('');
  const [brandSlug, setBrandSlug] = useState('');
  const [slugTouched, setSlugTouched] = useState(false);
  const [logoUrl, setLogoUrl] = useState('');
  const [description, setDescription] = useState('');
  const [sortOrder, setSortOrder] = useState('0');
  const [isActive, setIsActive] = useState(true);
  const [submitting, setSubmitting] = useState(false);

  const reload = useCallback(() => setReloadTick(value => value + 1), []);

  useEffect(() => {
    const controller = new AbortController();
    merchantApi.getBrands(slug, controller.signal)
      .then(result => {
        if (controller.signal.aborted) return;
        setBrands(result);
        setLoadError(null);
      })
      .catch(error => {
        if (!controller.signal.aborted && !isAbortError(error)) setLoadError(toApiError(error, 'Failed to load brands'));
      })
      .finally(() => { if (!controller.signal.aborted) setCompletedLoadKey(loadKey); });
    return () => controller.abort();
  }, [slug, reloadTick, loadKey]);

  const beginCreate = () => {
    setEditing(null); setName(''); setBrandSlug(''); setSlugTouched(false);
    setLogoUrl(''); setDescription(''); setSortOrder(String(brands.length)); setIsActive(true);
    setSaveError(null); setConflictError(null); setOpen(true);
  };

  const beginEdit = (brand: MerchantBrandDto) => {
    setEditing(brand); setName(brand.name); setBrandSlug(brand.slug); setSlugTouched(true);
    setLogoUrl(brand.logoUrl ?? ''); setDescription(brand.description ?? '');
    setSortOrder(String(brand.sortOrder)); setIsActive(brand.isActive);
    setSaveError(null); setConflictError(null); setOpen(true);
  };

  const handleSubmit = async (event: FormEvent) => {
    event.preventDefault();
    if (submitting) return;
    const trimmedName = name.trim();
    const normalizedSlug = brandSlug.trim().toLowerCase();
    const parsedSortOrder = Number(sortOrder);
    if (!trimmedName || trimmedName.length > 120 || !SLUG_PATTERN.test(normalizedSlug) || normalizedSlug.length > 120 ||
      !Number.isSafeInteger(parsedSortOrder) || parsedSortOrder < 0 || description.trim().length > 500) {
      setSaveError(new ApiError(400, { title: isAr ? 'تحقق من الاسم والمعرّف والترتيب والوصف.' : 'Check the brand name, URL slug, sort order, and description.' }));
      return;
    }
    const normalizedLogo = logoUrl.trim();
    if (normalizedLogo) {
      try {
        const parsed = new URL(normalizedLogo);
        if (!['http:', 'https:'].includes(parsed.protocol)) throw new Error('Invalid scheme');
      } catch {
        setSaveError(new ApiError(400, { title: isAr ? 'رابط الشعار يجب أن يكون HTTP أو HTTPS صالحًا.' : 'Logo URL must be a valid HTTP or HTTPS URL.' }));
        return;
      }
    }
    setSubmitting(true); setSaveError(null); setConflictError(null); setNotice(null);
    try {
      const payload = { name: trimmedName, slug: normalizedSlug, logoUrl: normalizedLogo || null,
        description: description.trim() || null, isActive, sortOrder: parsedSortOrder };
      const saved = editing
        ? await merchantApi.updateBrand(slug, editing.id, payload, editing.version)
        : await merchantApi.createBrand(slug, payload);
      setBrands(current => {
        const next = editing ? current.map(item => item.id === saved.id ? saved : item) : [...current, saved];
        return next.sort((a, b) => a.sortOrder - b.sortOrder || a.name.localeCompare(b.name));
      });
      setNotice(isAr ? `تم حفظ العلامة التجارية ${saved.name}.` : `Saved brand ${saved.name}.`);
      setOpen(false);
    } catch (error) {
      const apiError = toApiError(error, 'Failed to save brand');
      if (isConcurrencyConflictError(apiError)) setConflictError(apiError);
      else setSaveError(apiError);
    } finally { setSubmitting(false); }
  };

  return (
    <section className="space-y-5">
      <header className="flex flex-wrap items-start justify-between gap-3">
        <div><p className="text-xs font-bold uppercase tracking-[.16em] text-muted-foreground">CATALOG MANAGEMENT</p>
          <h1 className="mt-1 text-2xl font-extrabold">{isAr ? 'العلامات التجارية' : 'Brands'}</h1>
          <p className="mt-1 text-sm text-muted-foreground">{isAr ? 'إدارة أسماء العلامات وشعاراتها وربطها بالمنتجات.' : 'Manage brand names, logos, descriptions, and product associations.'}</p>
        </div>
        <div className="flex gap-2"><Button variant="outline" onClick={reload}><RefreshCw className="me-2 size-4" />{isAr ? 'تحديث' : 'Refresh'}</Button>
          <Button onClick={beginCreate}><Plus className="me-2 size-4" />{isAr ? 'إضافة علامة' : 'Add brand'}</Button></div>
      </header>
      {notice && <OperationNoticeBanner message={notice} onDismiss={() => setNotice(null)} />}
      {conflictError && <ConcurrencyConflictBanner error={conflictError} onDismiss={() => setConflictError(null)} onRetryRefresh={reload} />}
      <ApiErrorBanner error={loadError ?? saveError} />
      <Card><CardHeader><CardTitle>{isAr ? 'دليل العلامات التجارية' : 'Brand directory'}</CardTitle>
        <CardDescription>{isAr ? `${formatNumber(brands.length, locale)} علامة مسجلة لهذا المتجر.` : `${formatNumber(brands.length, locale)} brands registered for this store.`}</CardDescription></CardHeader>
        <CardContent>
          {loading ? <div className="py-10 text-center text-sm text-muted-foreground">{isAr ? 'جارٍ تحميل العلامات…' : 'Loading brands…'}</div>
            : brands.length === 0 ? <div className="py-10 text-center text-sm text-muted-foreground">{isAr ? 'لم تتم إضافة علامات تجارية بعد.' : 'No brands have been added yet.'}</div>
              : <div className="grid gap-3 sm:grid-cols-2 xl:grid-cols-3">{brands.map(brand => <article key={brand.id} className="flex min-w-0 items-center gap-3 rounded-xl border bg-card p-4">
                <div className="grid size-14 shrink-0 place-items-center overflow-hidden rounded-lg bg-muted">{brand.logoUrl ? <img src={brand.logoUrl} alt="" className="size-full object-contain p-2" /> : <BadgeCheck className="size-6 text-muted-foreground" />}</div>
                <div className="min-w-0 flex-1"><div className="flex flex-wrap items-center gap-2"><strong className="truncate text-sm">{brand.name}</strong><Badge variant={brand.isActive ? 'success' : 'outline'}>{brand.isActive ? (isAr ? 'نشطة' : 'Active') : (isAr ? 'معطلة' : 'Inactive')}</Badge></div>
                  <p className="truncate text-xs text-muted-foreground">/{brand.slug}</p><p className="text-xs text-muted-foreground">{formatNumber(brand.sortOrder, locale)} · {brand.description || (isAr ? 'لا يوجد وصف' : 'No description')}</p></div>
                <Button variant="ghost" size="icon" aria-label={isAr ? `تعديل ${brand.name}` : `Edit ${brand.name}`} onClick={() => beginEdit(brand)}><Edit3 className="size-4" /></Button>
              </article>)}</div>}
        </CardContent></Card>
      <Dialog open={open} onOpenChange={next => { if (!submitting) setOpen(next); }}>
        <DialogContent className="max-h-[90vh] overflow-y-auto sm:max-w-xl">
          <DialogHeader><DialogTitle>{editing ? (isAr ? 'تعديل العلامة التجارية' : 'Edit brand') : (isAr ? 'إضافة علامة تجارية' : 'Add brand')}</DialogTitle>
            <DialogDescription>{isAr ? 'استخدم الاسم الرسمي للعلامة واربط شعارًا تملك حق استخدامه.' : 'Use the brand’s official name and a logo you are authorized to use.'}</DialogDescription></DialogHeader>
          <form className="space-y-4" onSubmit={handleSubmit}>
            <div className="space-y-2"><Label htmlFor="merchant-brand-name">{isAr ? 'اسم العلامة' : 'Brand name'}</Label><Input id="merchant-brand-name" value={name} maxLength={120} onChange={event => { setName(event.target.value); if (!slugTouched) setBrandSlug(makeSlug(event.target.value)); }} required /></div>
            <div className="space-y-2"><Label htmlFor="merchant-brand-slug">Slug</Label><Input id="merchant-brand-slug" value={brandSlug} maxLength={120} onChange={event => { setBrandSlug(event.target.value); setSlugTouched(true); }} required /></div>
            <div className="space-y-2"><Label htmlFor="merchant-brand-logo">{isAr ? 'رابط الشعار' : 'Logo URL'}</Label><Input id="merchant-brand-logo" type="url" inputMode="url" value={logoUrl} onChange={event => setLogoUrl(event.target.value)} placeholder="https://" /></div>
            <div className="space-y-2"><Label htmlFor="merchant-brand-description">{isAr ? 'الوصف' : 'Description'}</Label><Textarea id="merchant-brand-description" value={description} maxLength={500} onChange={event => setDescription(event.target.value)} rows={3} /></div>
            <div className="grid gap-3 sm:grid-cols-2"><div className="space-y-2"><Label htmlFor="merchant-brand-sort">{isAr ? 'ترتيب العرض' : 'Sort order'}</Label><Input id="merchant-brand-sort" type="number" min="0" step="1" value={sortOrder} onChange={event => setSortOrder(event.target.value)} /></div>
              <label className="flex items-center gap-2 self-end rounded-lg border p-3 text-sm"><input type="checkbox" checked={isActive} onChange={event => setIsActive(event.target.checked)} />{isAr ? 'علامة نشطة' : 'Active brand'}</label></div>
            <ApiErrorBanner error={saveError} />
            <DialogFooter><Button type="button" variant="outline" disabled={submitting} onClick={() => setOpen(false)}>{isAr ? 'إلغاء' : 'Cancel'}</Button><Button type="submit" disabled={submitting}>{submitting ? (isAr ? 'جارٍ الحفظ…' : 'Saving…') : (isAr ? 'حفظ' : 'Save brand')}</Button></DialogFooter>
          </form>
        </DialogContent>
      </Dialog>
    </section>
  );
}
