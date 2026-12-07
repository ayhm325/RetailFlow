import { useCallback, useEffect, useState, type FormEvent } from 'react';
import { Edit3, Plus, RefreshCw } from 'lucide-react';
import type { ApiError } from '@/api/client';
import type { MerchantCategoryDto } from '@/api/contracts';
import { merchantApi } from '@/api/endpoints';
import { ApiErrorBanner } from '@/components/shared/ApiErrorBanner';
import { Badge } from '@/components/ui/badge';
import { Button } from '@/components/ui/button';
import {
  Card,
  CardContent,
  CardDescription,
  CardHeader,
} from '@/components/ui/card';
import {
  Dialog,
  DialogContent,
  DialogDescription,
  DialogFooter,
  DialogHeader,
  DialogTitle,
} from '@/components/ui/dialog';
import { Input } from '@/components/ui/input';
import { Label } from '@/components/ui/label';
import { NumericInput } from '@/components/ui/numeric-input';
import {
  Select,
  SelectContent,
  SelectItem,
  SelectTrigger,
  SelectValue,
} from '@/components/ui/select';
import { Skeleton } from '@/components/ui/skeleton';
import {
  Table,
  TableBody,
  TableCaption,
  TableCell,
  TableHead,
  TableHeader,
  TableRow,
} from '@/components/ui/table';
import { useAppPreferences } from '@/lib/app-preferences';
import { formatNumber } from '@/lib/format';
import {
  ConcurrencyConflictBanner,
  OperationNoticeBanner,
  SectionErrorState,
} from './MerchantFeedbackBanners';
import { isAbortError, isConcurrencyConflictError, toApiError } from './merchant-labels';
import { useCompactViewport } from './use-compact-viewport';

const SLUG_REGEX = /^[a-z0-9]+(?:-[a-z0-9]+)*$/;

function suggestAsciiSlug(name: string): string {
  return name
    .trim()
    .toLowerCase()
    .replace(/[^a-z0-9]+/g, '-')
    .replace(/^-+|-+$/g, '')
    .slice(0, 100);
}

export function MerchantCategoriesSection({
  slug,
  onNavigate,
}: {
  slug: string;
  onNavigate: (to: string) => void;
}) {
  const { isAr, locale } = useAppPreferences();
  const isCompactViewport = useCompactViewport();

  const [categories, setCategories] = useState<MerchantCategoryDto[] | null>(null);
  const [settledKey, setSettledKey] = useState('');
  const [loadError, setLoadError] = useState<ApiError | null>(null);
  const [conflictError, setConflictError] = useState<ApiError | null>(null);
  const [notice, setNotice] = useState<string | null>(null);
  const [reloadTick, setReloadTick] = useState(0);

  const queryKey = `${slug}:${reloadTick}`;
  const loading = settledKey !== queryKey;
  const activeLoadError = settledKey === queryKey ? loadError : null;

  const [modalMode, setModalMode] = useState<'create' | 'edit' | null>(null);
  const [editingCategory, setEditingCategory] = useState<MerchantCategoryDto | null>(null);
  const [catName, setCatName] = useState('');
  const [catSlug, setCatSlug] = useState('');
  const [slugTouched, setSlugTouched] = useState(false);
  const [catSortOrder, setCatSortOrder] = useState('0');
  const [catIsActive, setCatIsActive] = useState<'true' | 'false'>('true');
  const [validationError, setValidationError] = useState<string | null>(null);
  const [formApiError, setFormApiError] = useState<ApiError | null>(null);
  const [submitting, setSubmitting] = useState(false);

  const reloadCategories = useCallback(() => {
    setReloadTick(t => t + 1);
  }, []);

  useEffect(() => {
    let ignore = false;
    const controller = new AbortController();

    merchantApi
      .getCategories(slug, controller.signal)
      .then(res => {
        if (ignore || controller.signal.aborted) return;
        setCategories(Array.isArray(res) ? res : []);
        setLoadError(null);
        setSettledKey(queryKey);
      })
      .catch(err => {
        if (ignore || controller.signal.aborted || isAbortError(err)) return;
        setLoadError(toApiError(err, 'Failed to load categories'));
        setSettledKey(queryKey);
      });

    return () => {
      ignore = true;
      controller.abort();
    };
  }, [slug, queryKey]);

  const openCreateModal = () => {
    setModalMode('create');
    setEditingCategory(null);
    setCatName('');
    setCatSlug('');
    setSlugTouched(false);
    setCatSortOrder(String((categories?.length ?? 0) + 1));
    setCatIsActive('true');
    setValidationError(null);
    setFormApiError(null);
  };

  const openEditModal = (category: MerchantCategoryDto) => {
    setModalMode('edit');
    setEditingCategory(category);
    setCatName(category.name);
    setCatSlug(category.slug);
    setSlugTouched(true);
    setCatSortOrder(String(category.sortOrder));
    setCatIsActive(category.isActive ? 'true' : 'false');
    setValidationError(null);
    setFormApiError(null);
  };

  const closeModal = () => {
    if (submitting) return;
    setModalMode(null);
    setEditingCategory(null);
  };

  const handleSubmit = async (e: FormEvent) => {
    e.preventDefault();
    if (submitting || !modalMode) return;

    const trimmedName = catName.trim();
    const normalizedSlug = catSlug.trim().toLowerCase();
    const trimmedSort = catSortOrder.trim() || '0';

    if (!trimmedName || trimmedName.length > 150) {
      setValidationError(
        isAr
          ? `اسم التصنيف مطلوب وبحد أقصى ${formatNumber(150, locale)} حرف.`
          : `Category name is required and must be at most ${formatNumber(150, locale)} characters.`
      );
      return;
    }

    if (!normalizedSlug || normalizedSlug.length > 100 || !SLUG_REGEX.test(normalizedSlug)) {
      setValidationError(
        isAr
          ? 'المعرف النصي (Slug) يجب أن يتكون من أحرف إنجليزية صغيرة وأرقام وشرطات (-) فقط، مثل fine-ceramics.'
          : 'Slug must use lowercase Latin letters, digits, and single hyphens only (e.g. fine-ceramics).'
      );
      return;
    }

    if (!/^\d+$/.test(trimmedSort)) {
      setValidationError(
        isAr
          ? 'ترتيب العرض يجب أن يكون عدداً صحيحاً غير سالب.'
          : 'Sort order must be a non-negative integer.'
      );
      return;
    }

    const parsedSortOrder = Number.parseInt(trimmedSort, 10);
    const isActive = catIsActive === 'true';

    setValidationError(null);
    setFormApiError(null);
    setConflictError(null);
    setSubmitting(true);
    setNotice(null);

    try {
      if (modalMode === 'create') {
        const created = await merchantApi.createCategory(slug, {
          name: trimmedName,
          slug: normalizedSlug,
          sortOrder: parsedSortOrder,
          isActive,
        });
        setNotice(
          isAr
            ? `تم إنشاء التصنيف «${created.name}».`
            : `Category "${created.name}" created.`
        );
        setModalMode(null);
        reloadCategories();
      } else if (editingCategory) {
        const updated = await merchantApi.updateCategory(
          slug,
          editingCategory.id,
          {
            name: trimmedName,
            slug: normalizedSlug,
            sortOrder: parsedSortOrder,
            isActive,
          },
          editingCategory.version
        );
        setCategories(prev =>
          prev
            ? prev
                .map(c => (c.id === updated.id ? updated : c))
                .sort((a, b) => a.sortOrder - b.sortOrder)
            : [updated]
        );
        setNotice(
          isAr
            ? `تم تحديث التصنيف «${updated.name}».`
            : `Updated category "${updated.name}".`
        );
        setModalMode(null);
        setEditingCategory(null);
      }
    } catch (err) {
      const apiErr = toApiError(err, 'Failed to save category');
      if (isConcurrencyConflictError(apiErr)) {
        setConflictError(apiErr);
        setModalMode(null);
        setEditingCategory(null);
        reloadCategories();
      } else {
        setFormApiError(apiErr);
      }
    } finally {
      setSubmitting(false);
    }
  };

  return (
    <div className="space-y-4">
      <ConcurrencyConflictBanner
        error={conflictError}
        onDismiss={() => setConflictError(null)}
        onRetryRefresh={reloadCategories}
      />
      <OperationNoticeBanner message={notice} onDismiss={() => setNotice(null)} />

      <Card>
        <CardHeader className="flex flex-col gap-3 sm:flex-row sm:items-center sm:justify-between">
          <div>
            <h1 className="text-xl font-bold tracking-tight text-foreground">
              {isAr ? 'التصنيفات' : 'Categories'}
            </h1>
            <CardDescription>
              {isAr
                ? 'تنظيم أقسام الكتالوج وترتيب ظهورها وتحديد حالة تفعيلها في المتجر.'
                : 'Organize catalog categories, display sort order, and active visibility.'}
            </CardDescription>
          </div>
          <div className="flex flex-wrap items-center gap-2">
            <Button size="sm" variant="outline" onClick={reloadCategories} disabled={loading}>
              <RefreshCw className="size-3.5" aria-hidden="true" />
              <span>{isAr ? 'تحديث' : 'Refresh'}</span>
            </Button>
            <Button size="sm" effect="specular" onClick={openCreateModal}>
              <Plus className="size-3.5" aria-hidden="true" />
              <span>{isAr ? 'تصنيف جديد' : 'New Category'}</span>
            </Button>
          </div>
        </CardHeader>

        <CardContent className="space-y-4">
          {activeLoadError && !categories ? (
            <SectionErrorState
              error={activeLoadError}
              slug={slug}
              onRetry={reloadCategories}
              onNavigate={onNavigate}
            />
          ) : loading && !categories ? (
            <div role="status" aria-live="polite" className="space-y-3">
              <span className="sr-only">
                {isAr ? 'جارٍ تحميل التصنيفات...' : 'Loading categories...'}
              </span>
              <Skeleton className="h-12 w-full" />
              <Skeleton className="h-12 w-full" />
              <Skeleton className="h-12 w-full" />
            </div>
          ) : !categories || categories.length === 0 ? (
            <div className="space-y-3 rounded-[var(--radius-control)] border border-dashed border-border bg-well/45 px-4 py-10 text-center">
              <p className="text-base font-semibold text-foreground">
                {isAr ? 'لم يتم إضافة أي تصنيفات بعد.' : 'No categories created yet.'}
              </p>
              <p className="text-sm text-muted-foreground">
                {isAr
                  ? 'أنشئ تصنيفاً واحداً على الأقل لتتمكن من إضافة المنتجات إليه.'
                  : 'Create at least one category so products can be assigned to it.'}
              </p>
              <Button size="sm" onClick={openCreateModal}>
                {isAr ? 'إنشاء أول تصنيف' : 'Create First Category'}
              </Button>
            </div>
          ) : (
            <>
              {activeLoadError && <ApiErrorBanner error={activeLoadError} />}

              {!isCompactViewport ? (
                <div>
                  <Table>
                  <TableCaption className="sr-only">
                    {isAr ? 'جدول تصنيفات المتجر' : 'Store categories table'}
                  </TableCaption>
                  <TableHeader>
                    <TableRow>
                      <TableHead>{isAr ? 'الاسم' : 'Name'}</TableHead>
                      <TableHead>{isAr ? 'المعرف النصي (Slug)' : 'Slug'}</TableHead>
                      <TableHead>{isAr ? 'ترتيب العرض' : 'Sort Order'}</TableHead>
                      <TableHead>{isAr ? 'الحالة' : 'Status'}</TableHead>
                      <TableHead>{isAr ? 'الإجراءات' : 'Actions'}</TableHead>
                    </TableRow>
                  </TableHeader>
                  <TableBody>
                    {categories.map(cat => (
                      <TableRow key={cat.id}>
                        <TableCell className="font-semibold text-foreground">
                          {cat.name}
                        </TableCell>
                        <TableCell className="font-mono text-xs">
                          <bdi dir="ltr">{cat.slug}</bdi>
                        </TableCell>
                        <TableCell>{formatNumber(cat.sortOrder, locale)}</TableCell>
                        <TableCell>
                          <Badge variant={cat.isActive ? 'success' : 'outline'}>
                            {cat.isActive
                              ? isAr
                                ? 'نشط'
                                : 'Active'
                              : isAr
                                ? 'غير نشط'
                                : 'Inactive'}
                          </Badge>
                        </TableCell>
                        <TableCell>
                          <Button
                            size="sm"
                            variant="outline"
                            onClick={() => openEditModal(cat)}
                          >
                            <Edit3 className="size-3.5" aria-hidden="true" />
                            <span>{isAr ? 'تعديل' : 'Edit'}</span>
                          </Button>
                        </TableCell>
                      </TableRow>
                    ))}
                  </TableBody>
                </Table>
              </div>
              ) : (
              <div className="space-y-3">
                {categories.map(cat => (
                  <div
                    key={cat.id}
                    className="rounded-[var(--radius-card)] border border-border bg-well/40 p-4 space-y-3"
                  >
                    <div className="flex items-start justify-between gap-2">
                      <div>
                        <div className="font-semibold text-foreground">{cat.name}</div>
                        <div className="font-mono text-xs text-muted-foreground">
                          <bdi dir="ltr">{cat.slug}</bdi>
                        </div>
                      </div>
                      <Badge variant={cat.isActive ? 'success' : 'outline'}>
                        {cat.isActive
                          ? isAr
                            ? 'نشط'
                            : 'Active'
                          : isAr
                            ? 'غير نشط'
                            : 'Inactive'}
                      </Badge>
                    </div>

                    <div className="flex items-center justify-between gap-2 text-xs text-muted-foreground">
                      <span>
                        {isAr ? 'ترتيب العرض:' : 'Sort Order:'}{' '}
                        <strong className="text-foreground">
                          {formatNumber(cat.sortOrder, locale)}
                        </strong>
                      </span>
                      <Button size="sm" variant="outline" onClick={() => openEditModal(cat)}>
                        <Edit3 className="size-3.5" aria-hidden="true" />
                        <span>{isAr ? 'تعديل' : 'Edit'}</span>
                      </Button>
                    </div>
                  </div>
                ))}
              </div>
              )}
            </>
          )}
        </CardContent>
      </Card>

      {/* Create / Edit Category Dialog */}
      <Dialog
        open={Boolean(modalMode)}
        onOpenChange={open => {
          if (!open) closeModal();
        }}
      >
        <DialogContent>
          <DialogHeader>
            <DialogTitle>
              {modalMode === 'edit'
                ? isAr
                  ? 'تعديل التصنيف'
                  : 'Edit Category'
                : isAr
                  ? 'إضافة تصنيف جديد'
                  : 'Create Category'}
            </DialogTitle>
            <DialogDescription>
              {isAr
                ? 'حدد اسم التصنيف، المعرف النصي الفريد في الرابط، وترتيب الظهور وحالة التفعيل.'
                : 'Specify the category name, unique URL slug, sort order, and active state.'}
            </DialogDescription>
          </DialogHeader>

          <form onSubmit={handleSubmit} className="space-y-3.5" noValidate>
            {formApiError && <ApiErrorBanner error={formApiError} />}

            <div className="space-y-1.5">
              <Label htmlFor="mCatName">{isAr ? 'اسم التصنيف' : 'Category Name'}</Label>
              <Input
                id="mCatName"
                value={catName}
                onChange={e => {
                  const next = e.target.value;
                  setCatName(next);
                  if (modalMode === 'create' && !slugTouched) {
                    const suggested = suggestAsciiSlug(next);
                    if (suggested) setCatSlug(suggested);
                  }
                }}
                maxLength={150}
                disabled={submitting}
                required
              />
            </div>

            <div className="space-y-1.5">
              <Label htmlFor="mCatSlug">
                {isAr ? 'المعرف النصي (Slug)' : 'Slug'}
              </Label>
              <Input
                id="mCatSlug"
                dir="ltr"
                value={catSlug}
                onChange={e => {
                  setCatSlug(e.target.value);
                  setSlugTouched(true);
                  if (validationError) setValidationError(null);
                }}
                maxLength={100}
                disabled={submitting}
                placeholder="ceramics"
                aria-invalid={Boolean(validationError)}
                required
              />
            </div>

            <div className="grid grid-cols-1 gap-3 sm:grid-cols-2">
              <div className="space-y-1.5">
                <Label htmlFor="mCatSortOrder">
                  {isAr ? 'ترتيب العرض' : 'Sort Order'}
                </Label>
                <NumericInput
                  id="mCatSortOrder"
                  allowDecimal={false}
                  value={catSortOrder}
                  onValueChange={setCatSortOrder}
                  disabled={submitting}
                />
              </div>

              <div className="space-y-1.5">
                <Label htmlFor="mCatStatus">
                  {isAr ? 'حالة التفعيل' : 'Active Status'}
                </Label>
                <Select
                  dir={isAr ? 'rtl' : 'ltr'}
                  value={catIsActive}
                  onValueChange={val => setCatIsActive(val as 'true' | 'false')}
                  disabled={submitting}
                >
                  <SelectTrigger id="mCatStatus" className="w-full">
                    <SelectValue />
                  </SelectTrigger>
                  <SelectContent>
                    <SelectItem value="true">{isAr ? 'نشط' : 'Active'}</SelectItem>
                    <SelectItem value="false">{isAr ? 'غير نشط' : 'Inactive'}</SelectItem>
                  </SelectContent>
                </Select>
              </div>
            </div>

            {validationError && (
              <p role="alert" className="text-xs font-medium text-destructive">
                {validationError}
              </p>
            )}

            <DialogFooter>
              <Button
                type="button"
                variant="outline"
                disabled={submitting}
                onClick={closeModal}
              >
                {isAr ? 'إلغاء' : 'Cancel'}
              </Button>
              <Button type="submit" disabled={submitting}>
                {submitting
                  ? isAr
                    ? 'جارٍ الحفظ...'
                    : 'Saving...'
                  : modalMode === 'edit'
                    ? isAr
                      ? 'حفظ التعديلات'
                      : 'Save Changes'
                    : isAr
                      ? 'إنشاء التصنيف'
                      : 'Create Category'}
              </Button>
            </DialogFooter>
          </form>
        </DialogContent>
      </Dialog>
    </div>
  );
}
