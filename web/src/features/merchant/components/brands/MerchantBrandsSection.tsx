import { useCallback, useEffect, useMemo, useState, type FormEvent } from 'react';
import { motion } from 'motion/react';
import { BadgeCheck, Boxes, CircleSlash, Layers, Plus, RefreshCw, Search, SearchX, X } from 'lucide-react';
import { ApiError } from '@/api/client';
import type { MerchantBrandDto } from '@/api/contracts';
import { merchantApi } from '@/api/endpoints';
import { ApiErrorBanner } from '@/components/shared/ApiErrorBanner';
import { Button } from '@/components/ui/button';
import { Card, CardContent, CardDescription, CardHeader, CardTitle } from '@/components/ui/card';
import { Dialog, DialogContent, DialogDescription, DialogFooter, DialogHeader, DialogTitle } from '@/components/ui/dialog';
import { Input } from '@/components/ui/input';
import { Label } from '@/components/ui/label';
import { Skeleton } from '@/components/ui/skeleton';
import { Textarea } from '@/components/ui/textarea';
import { useAppPreferences } from '@/lib/app-preferences';
import { formatNumber } from '@/lib/format';
import { isAbortError, isConcurrencyConflictError, toApiError } from '../merchant-labels';
import { ConcurrencyConflictBanner, OperationNoticeBanner } from '../MerchantFeedbackBanners';
import { MerchantBrandCard } from './MerchantBrandCard';
import { MerchantEmptyState } from '../shared/MerchantEmptyState';
import { MerchantPageHeader } from '../shared/MerchantPageHeader';

const SLUG_PATTERN = /^[a-z0-9]+(?:-[a-z0-9]+)*$/;
const BRANDS_PAGE_SIZE = 24;

function makeSlug(value: string) {
  return value.normalize('NFKD').toLowerCase().replace(/[^a-z0-9]+/g, '-').replace(/^-+|-+$/g, '').slice(0, 120);
}

export function MerchantBrandsSection({ slug, onNavigate }: { slug: string; onNavigate?: (to: string) => void }) {
  const { isAr, locale } = useAppPreferences();
  const [brands, setBrands] = useState<MerchantBrandDto[]>([]);
  const [searchQuery, setSearchQuery] = useState('');
  const [statusFilter, setStatusFilter] = useState<'all' | 'active' | 'inactive'>('all');
  const [page, setPage] = useState(1);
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
  const [deleteTarget, setDeleteTarget] = useState<MerchantBrandDto | null>(null);
  const [deleting, setDeleting] = useState(false);
  const [deleteError, setDeleteError] = useState<ApiError | null>(null);

  const reload = useCallback(() => setReloadTick(value => value + 1), []);

  const filteredAndSortedBrands = useMemo(() => {
    const q = searchQuery.trim().toLowerCase();
    const filtered = brands.filter(b => {
      if (statusFilter === 'active' && !b.isActive) return false;
      if (statusFilter === 'inactive' && b.isActive) return false;
      if (!q) return true;
      return b.name.toLowerCase().includes(q) || b.slug.toLowerCase().includes(q);
    });
    return [...filtered].sort((a, b) =>
      a.name.localeCompare(b.name, undefined, { sensitivity: 'base' })
    );
  }, [brands, searchQuery, statusFilter]);

  const brandStats = useMemo(() => {
    let active = 0;
    let products = 0;
    let maxProducts = 0;
    for (const brand of brands) {
      const count = brand.productCount ?? 0;
      if (brand.isActive) active += 1;
      products += count;
      maxProducts = Math.max(maxProducts, count);
    }
    return { total: brands.length, active, inactive: brands.length - active, products, maxProducts };
  }, [brands]);

  const totalPages = Math.max(1, Math.ceil(filteredAndSortedBrands.length / BRANDS_PAGE_SIZE));
  const safePage = Math.min(page, totalPages);
  const pagedBrands = useMemo(() => {
    const start = (safePage - 1) * BRANDS_PAGE_SIZE;
    return filteredAndSortedBrands.slice(start, start + BRANDS_PAGE_SIZE);
  }, [filteredAndSortedBrands, safePage]);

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
      if (isConcurrencyConflictError(apiError)) {
        setConflictError(apiError);
        setOpen(false);
      } else {
        setSaveError(apiError);
      }
    } finally { setSubmitting(false); }
  };

  return (
    <section className="flex flex-col gap-5">
      <MerchantPageHeader
        eyebrow={isAr ? 'إدارة الكتالوج' : 'Catalog Management'}
        title={isAr ? 'العلامات التجارية' : 'Brands'}
        description={isAr ? 'إدارة أسماء العلامات وشعاراتها وربطها بالمنتجات.' : 'Manage brand names, logos, descriptions, and product associations.'}
        actions={
          <>
            <Button size="sm" variant="outline" onClick={reload} disabled={loading}>
              <RefreshCw className="size-3.5" aria-hidden="true" />
              <span>{isAr ? 'تحديث' : 'Refresh'}</span>
            </Button>
            <Button size="sm" onClick={beginCreate}>
              <Plus className="size-3.5" aria-hidden="true" />
              <span>{isAr ? 'إضافة علامة' : 'Add brand'}</span>
            </Button>
          </>
        }
      />
      {notice && <OperationNoticeBanner message={notice} onDismiss={() => setNotice(null)} />}
      {conflictError && <ConcurrencyConflictBanner error={conflictError} onDismiss={() => setConflictError(null)} onRetryRefresh={reload} />}
      <ApiErrorBanner error={loadError ?? saveError} />
      <Card className="rf-brand-directory">
        <CardHeader className="flex flex-col gap-4">
          <div>
            <CardTitle>{isAr ? 'دليل العلامات التجارية' : 'Brand directory'}</CardTitle>
            <CardDescription>
              {isAr
                ? `${formatNumber(brands.length, locale)} علامة مسجلة لهذا المتجر (مرتبة A–Z).`
                : `${formatNumber(brands.length, locale)} brands registered for this store (sorted A–Z).`}
            </CardDescription>
          </div>
          {brands.length > 0 && (
            <dl className="rf-brand-stats">
              {[
                { key: 'total', icon: Layers, label: isAr ? 'إجمالي العلامات' : 'Total brands', value: brandStats.total },
                { key: 'active', icon: BadgeCheck, label: isAr ? 'نشطة' : 'Active', value: brandStats.active },
                { key: 'inactive', icon: CircleSlash, label: isAr ? 'معطلة' : 'Inactive', value: brandStats.inactive },
                { key: 'products', icon: Boxes, label: isAr ? 'منتجات مرتبطة' : 'Linked products', value: brandStats.products },
              ].map(stat => (
                <div key={stat.key} className={`rf-brand-stats__item rf-brand-stats__item--${stat.key}`}>
                  <stat.icon className="rf-brand-stats__icon" aria-hidden="true" />
                  <dt>{stat.label}</dt>
                  <dd>{formatNumber(stat.value, locale)}</dd>
                </div>
              ))}
            </dl>
          )}
          {brands.length > 0 && (
            <div className="flex flex-wrap items-center gap-2">
              <div className="relative min-w-[200px] flex-1 sm:max-w-xs">
                <Search
                  className="pointer-events-none absolute top-1/2 size-4 -translate-y-1/2 text-muted-foreground start-3"
                  aria-hidden="true"
                />
                <Input
                  type="search"
                  value={searchQuery}
                  onChange={e => {
                    setSearchQuery(e.target.value);
                    setPage(1);
                  }}
                  placeholder={isAr ? 'ابحث باسم العلامة...' : 'Search by brand name...'}
                  aria-label={isAr ? 'بحث في العلامات التجارية' : 'Search brands'}
                  className="ps-9"
                />
              </div>
              <div className="rf-brand-filter" role="group" aria-label={isAr ? 'تصفية حسب الحالة' : 'Filter by status'}>
                {([
                  { value: 'all', label: isAr ? 'الكل' : 'All', count: brandStats.total },
                  { value: 'active', label: isAr ? 'نشطة' : 'Active', count: brandStats.active },
                  { value: 'inactive', label: isAr ? 'معطلة' : 'Inactive', count: brandStats.inactive },
                ] as const).map(option => (
                  <button
                    key={option.value}
                    type="button"
                    className={`rf-brand-filter__option${statusFilter === option.value ? ' is-active' : ''}`}
                    aria-pressed={statusFilter === option.value}
                    onClick={() => {
                      setStatusFilter(option.value);
                      setPage(1);
                    }}
                  >
                    {statusFilter === option.value && (
                      <motion.span layoutId="rf-brand-filter-pill" className="rf-brand-filter__pill" transition={{ type: 'spring', stiffness: 420, damping: 34 }} aria-hidden="true" />
                    )}
                    <span className="relative">{option.label}</span>
                    <span className="rf-brand-filter__count" aria-hidden="true">{formatNumber(option.count, locale)}</span>
                  </button>
                ))}
              </div>
              {(searchQuery.trim() || statusFilter !== 'all') && (
                <Button
                  type="button"
                  size="icon"
                  variant="outline"
                  aria-label={isAr ? 'مسح البحث' : 'Clear search'}
                  onClick={() => {
                    setSearchQuery('');
                    setStatusFilter('all');
                    setPage(1);
                  }}
                >
                  <X className="size-4" aria-hidden="true" />
                </Button>
              )}
            </div>
          )}
        </CardHeader>
        <CardContent className="flex flex-col gap-4">
          {loading ? (
            <div aria-busy="true" className="rf-brand-grid">
              <span className="sr-only">{isAr ? 'جارٍ تحميل العلامات…' : 'Loading brands…'}</span>
              {[0, 1, 2, 3].map(item => (
                <Skeleton key={item} className="h-52 w-full rounded-[1.25rem]" aria-hidden="true" />
              ))}
            </div>
          ) : brands.length === 0 ? (
            <MerchantEmptyState
              variant="no-data"
              headingLevel="h2"
              icon={BadgeCheck}
              title={isAr ? 'لم تتم إضافة علامات تجارية بعد.' : 'No brands have been added yet.'}
              description={isAr ? 'أضف العلامات التجارية لربطها بمنتجات متجرك.' : 'Add brands to organize and associate products in your catalog.'}
              primaryAction={{ label: isAr ? 'إضافة علامة' : 'Add brand', icon: Plus, onClick: beginCreate }}
            />
          ) : filteredAndSortedBrands.length === 0 ? (
            <MerchantEmptyState
              variant="no-results"
              headingLevel="h2"
              icon={SearchX}
              title={isAr ? 'لا توجد علامات مطابقة لبحثك.' : 'No brands match your search.'}
              description={isAr ? 'جرّب اسمًا آخر أو امسح حقل البحث.' : 'Try another name or clear the search filter.'}
              primaryAction={{
                label: isAr ? 'مسح البحث' : 'Clear search',
                onClick: () => {
                  setSearchQuery('');
                  setStatusFilter('all');
                  setPage(1);
                },
              }}
            />
          ) : (
            <>
              <div className="rf-brand-grid">
                {pagedBrands.map((brand, index) => (
                  <MerchantBrandCard
                    key={brand.id}
                    brand={brand}
                    index={index}
                    maxProductCount={brandStats.maxProducts}
                    isAr={isAr}
                    locale={locale}
                    onEdit={() => beginEdit(brand)}
                    onDelete={() => {
                      setDeleteError(null);
                      setDeleteTarget(brand);
                    }}
                    onOpenProducts={onNavigate
                      ? () => onNavigate(`/s/${encodeURIComponent(slug)}/merchant/products?brandId=${encodeURIComponent(brand.id)}`)
                      : undefined}
                  />
                ))}
              </div>

              {totalPages > 1 && (
                <div className="flex flex-wrap items-center justify-between gap-3 border-t border-border pt-4 text-xs text-[var(--merchant-text-muted)]">
                  <span className="tabular-nums">
                    {isAr
                      ? `صفحة ${formatNumber(safePage, locale)} من ${formatNumber(totalPages, locale)} (${formatNumber(filteredAndSortedBrands.length, locale)} علامة)`
                      : `Page ${formatNumber(safePage, locale)} of ${formatNumber(totalPages, locale)} (${formatNumber(filteredAndSortedBrands.length, locale)} brands)`}
                  </span>
                  <div className="flex items-center gap-2">
                    <Button
                      type="button"
                      size="sm"
                      variant="outline"
                      disabled={safePage <= 1}
                      onClick={() => setPage(p => Math.max(1, p - 1))}
                    >
                      {isAr ? 'السابق' : 'Previous'}
                    </Button>
                    <Button
                      type="button"
                      size="sm"
                      variant="outline"
                      disabled={safePage >= totalPages}
                      onClick={() => setPage(p => Math.min(totalPages, p + 1))}
                    >
                      {isAr ? 'التالي' : 'Next'}
                    </Button>
                  </div>
                </div>
              )}
            </>
          )}
        </CardContent>
      </Card>
      <Dialog open={open} onOpenChange={next => { if (!submitting) setOpen(next); }}>
        <DialogContent className="rf-merchant-portal max-h-[90vh] overflow-y-auto sm:max-w-xl">
          <DialogHeader><DialogTitle>{editing ? (isAr ? 'تعديل العلامة التجارية' : 'Edit brand') : (isAr ? 'إضافة علامة تجارية' : 'Add brand')}</DialogTitle>
            <DialogDescription>{isAr ? 'استخدم الاسم الرسمي للعلامة واربط شعارًا تملك حق استخدامه.' : 'Use the brand’s official name and a logo you are authorized to use.'}</DialogDescription></DialogHeader>
          <form className="flex flex-col gap-4" onSubmit={handleSubmit}>
            <div className="flex flex-col gap-2"><Label htmlFor="merchant-brand-name">{isAr ? 'اسم العلامة' : 'Brand name'}</Label><Input id="merchant-brand-name" value={name} maxLength={120} onChange={event => { setName(event.target.value); if (!slugTouched) setBrandSlug(makeSlug(event.target.value)); }} required /></div>
            <div className="flex flex-col gap-2"><Label htmlFor="merchant-brand-slug">Slug</Label><Input id="merchant-brand-slug" value={brandSlug} maxLength={120} onChange={event => { setBrandSlug(event.target.value); setSlugTouched(true); }} required /></div>
            <div className="flex flex-col gap-2"><Label htmlFor="merchant-brand-logo">{isAr ? 'رابط الشعار' : 'Logo URL'}</Label><Input id="merchant-brand-logo" type="url" inputMode="url" value={logoUrl} onChange={event => setLogoUrl(event.target.value)} placeholder="https://" /></div>
            <div className="flex flex-col gap-2"><Label htmlFor="merchant-brand-description">{isAr ? 'الوصف' : 'Description'}</Label><Textarea id="merchant-brand-description" value={description} maxLength={500} onChange={event => setDescription(event.target.value)} rows={3} /></div>
            <div className="grid gap-3 sm:grid-cols-2"><div className="flex flex-col gap-2"><Label htmlFor="merchant-brand-sort">{isAr ? 'ترتيب العرض' : 'Sort order'}</Label><Input id="merchant-brand-sort" type="number" min="0" step="1" value={sortOrder} onChange={event => setSortOrder(event.target.value)} /></div>
              <label className="flex items-center gap-2 self-end rounded-lg border p-3 text-sm"><input type="checkbox" checked={isActive} onChange={event => setIsActive(event.target.checked)} />{isAr ? 'علامة نشطة' : 'Active brand'}</label></div>
            <ApiErrorBanner error={saveError} />
            <DialogFooter className="gap-2"><Button type="button" variant="outline" className="min-h-11 sm:min-h-9" disabled={submitting} onClick={() => setOpen(false)}>{isAr ? 'إلغاء' : 'Cancel'}</Button><Button type="submit" className="min-h-11 sm:min-h-9" disabled={submitting}>{submitting ? (isAr ? 'جارٍ الحفظ…' : 'Saving…') : (isAr ? 'حفظ' : 'Save brand')}</Button></DialogFooter>
          </form>
        </DialogContent>
      </Dialog>

      <Dialog
        open={Boolean(deleteTarget)}
        onOpenChange={next => {
          if (!next && !deleting) {
            setDeleteTarget(null);
            setDeleteError(null);
          }
        }}
      >
        <DialogContent className="rf-merchant-portal">
          <DialogHeader>
            <DialogTitle>{isAr ? 'حذف العلامة التجارية' : 'Delete Brand'}</DialogTitle>
            <DialogDescription>
              {deleteTarget && (deleteTarget.productCount ?? 0) > 0
                ? isAr
                  ? `لا يمكن حذف «${deleteTarget.name}» لأنها مرتبطة بمنتجات (${formatNumber(deleteTarget.productCount ?? 0, locale)}). يمكنك تعطيلها بدلاً من ذلك.`
                  : `"${deleteTarget.name}" cannot be deleted because it is assigned to ${formatNumber(deleteTarget.productCount ?? 0, locale)} product(s). Reassign them or deactivate this brand instead.`
                : isAr
                  ? `هل أنت متأكد من حذف العلامة التجارية «${deleteTarget?.name ?? ''}»؟ لا يمكن التراجع عن هذا الإجراء.`
                  : `Are you sure you want to delete "${deleteTarget?.name ?? ''}"? This action cannot be undone.`}
            </DialogDescription>
          </DialogHeader>
          <ApiErrorBanner error={deleteError} />
          <DialogFooter>
            <Button
              type="button"
              variant="outline"
              disabled={deleting}
              onClick={() => {
                setDeleteTarget(null);
                setDeleteError(null);
              }}
            >
              {isAr ? 'إلغاء' : 'Cancel'}
            </Button>
            <Button
              type="button"
              variant="destructive"
              disabled={deleting || !deleteTarget || (deleteTarget.productCount ?? 0) > 0}
              onClick={async () => {
                if (!deleteTarget || deleting) return;
                setDeleting(true);
                setDeleteError(null);
                try {
                  await merchantApi.deleteBrand(slug, deleteTarget.id, deleteTarget.version);
                  setBrands(prev => prev.filter(item => item.id !== deleteTarget.id));
                  setNotice(
                    isAr
                      ? `تم حذف العلامة التجارية ${deleteTarget.name}.`
                      : `Deleted brand ${deleteTarget.name}.`
                  );
                  setDeleteTarget(null);
                } catch (err) {
                  const apiErr = toApiError(err, 'Failed to delete brand');
                  if (isConcurrencyConflictError(apiErr)) {
                    setConflictError(apiErr);
                    setDeleteTarget(null);
                    reload();
                  } else {
                    setDeleteError(apiErr);
                  }
                } finally {
                  setDeleting(false);
                }
              }}
            >
              {deleting ? (isAr ? 'جارٍ الحذف...' : 'Deleting...') : isAr ? 'تأكيد الحذف' : 'Confirm Delete'}
            </Button>
          </DialogFooter>
        </DialogContent>
      </Dialog>
    </section>
  );
}
