import { useCallback, useEffect, useRef, useState, type FormEvent } from 'react';
import { Bookmark, Copy, Pencil, Plus, Save, Star, Trash2 } from 'lucide-react';
import type { ApiError } from '@/api/client';
import type { MerchantSavedOrderViewDto } from '@/api/contracts';
import { merchantApi } from '@/api/endpoints';
import { ApiErrorBanner } from '@/components/shared/ApiErrorBanner';
import { Button } from '@/components/ui/button';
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
import {
  isAbortError,
  isConcurrencyConflictError,
  toApiError,
} from '../merchant-labels';
import type { MerchantOrdersFilterState } from '../merchant-filters';
import {
  filterStateToSavedDefinition,
  savedDefinitionToFilterPatch,
} from './saved-order-views';

const MAX_VIEW_NAME_LENGTH = 80;

interface MerchantSavedOrderViewsBarProps {
  slug: string;
  isAr: boolean;
  filterState: MerchantOrdersFilterState;
  hasExplicitUrlParams: boolean;
  onApplyDefinition: (patch: Omit<MerchantOrdersFilterState, 'q' | 'page'>) => void;
  onResetToAllOrders: () => void;
  onConflictError: (err: ApiError) => void;
}

export function MerchantSavedOrderViewsBar({
  slug,
  isAr,
  filterState,
  hasExplicitUrlParams,
  onApplyDefinition,
  onResetToAllOrders,
  onConflictError,
}: MerchantSavedOrderViewsBarProps) {
  const [views, setViews] = useState<MerchantSavedOrderViewDto[]>([]);
  const [loading, setLoading] = useState(false);
  const [error, setError] = useState<ApiError | null>(null);
  const [activeViewId, setActiveViewId] = useState<string>('__all__');
  const [busy, setBusy] = useState(false);

  // Dialog states
  const [createOpen, setCreateOpen] = useState(false);
  const [renameOpen, setRenameOpen] = useState(false);
  const [deleteOpen, setDeleteOpen] = useState(false);
  const [draftName, setDraftName] = useState('');
  const [draftDefault, setDraftDefault] = useState(false);
  const [dialogError, setDialogError] = useState<string | null>(null);
  const [dialogApiError, setDialogApiError] = useState<ApiError | null>(null);

  const initialDefaultAppliedRef = useRef(false);

  const loadViews = useCallback(
    async (signal?: AbortSignal) => {
      if (typeof merchantApi.getSavedOrderViews !== 'function') return;
      setLoading(true);
      setError(null);
      try {
        const rows = await merchantApi.getSavedOrderViews(slug, signal);
        if (signal?.aborted) return;
        const list = Array.isArray(rows) ? rows : [];
        setViews(list);

        if (!initialDefaultAppliedRef.current) {
          initialDefaultAppliedRef.current = true;
          if (!hasExplicitUrlParams) {
            const defaultView = list.find(v => v.isDefault);
            if (defaultView) {
              setActiveViewId(defaultView.id);
              onApplyDefinition(savedDefinitionToFilterPatch(defaultView.definition));
            } else {
              setActiveViewId('__all__');
            }
          } else {
            setActiveViewId('__all__');
          }
        }
      } catch (err) {
        if (signal?.aborted || isAbortError(err)) return;
        setError(toApiError(err, 'Failed to load saved order views'));
      } finally {
        if (!signal?.aborted) setLoading(false);
      }
    },
    [slug, hasExplicitUrlParams, onApplyDefinition]
  );

  useEffect(() => {
    initialDefaultAppliedRef.current = false;
    const controller = new AbortController();
    void Promise.resolve().then(() => {
      if (!controller.signal.aborted) {
        return loadViews(controller.signal);
      }
      return undefined;
    });
    return () => controller.abort();
  }, [slug, loadViews]);

  const activeView = views.find(v => v.id === activeViewId) ?? null;

  const handleSelectView = (viewId: string) => {
    setActiveViewId(viewId);
    if (viewId === '__all__') {
      onResetToAllOrders();
      return;
    }
    const found = views.find(v => v.id === viewId);
    if (found) {
      onApplyDefinition(savedDefinitionToFilterPatch(found.definition));
    }
  };

  const handleCreateSubmit = async (e: FormEvent) => {
    e.preventDefault();
    const trimmed = draftName.trim();
    if (!trimmed || trimmed.length > MAX_VIEW_NAME_LENGTH) {
      setDialogError(
        isAr
          ? `اسم العرض يجب أن يكون بين 1 و ${MAX_VIEW_NAME_LENGTH} حرفاً.`
          : `View name must be between 1 and ${MAX_VIEW_NAME_LENGTH} characters.`
      );
      return;
    }

    setBusy(true);
    setDialogError(null);
    setDialogApiError(null);
    try {
      const created = await merchantApi.createSavedOrderView(slug, {
        name: trimmed,
        definition: filterStateToSavedDefinition(filterState),
        isDefault: draftDefault,
      });
      setViews(prev => {
        const next = draftDefault ? prev.map(v => ({ ...v, isDefault: false })) : prev;
        return [...next, created];
      });
      setActiveViewId(created.id);
      setCreateOpen(false);
    } catch (err) {
      setDialogApiError(toApiError(err, 'Failed to create saved view'));
    } finally {
      setBusy(false);
    }
  };

  const handleRenameSubmit = async (e: FormEvent) => {
    e.preventDefault();
    if (!activeView) return;
    const trimmed = draftName.trim();
    if (!trimmed || trimmed.length > MAX_VIEW_NAME_LENGTH) {
      setDialogError(
        isAr
          ? `اسم العرض يجب أن يكون بين 1 و ${MAX_VIEW_NAME_LENGTH} حرفاً.`
          : `View name must be between 1 and ${MAX_VIEW_NAME_LENGTH} characters.`
      );
      return;
    }

    setBusy(true);
    setDialogError(null);
    setDialogApiError(null);
    try {
      const updated = await merchantApi.updateSavedOrderView(
        slug,
        activeView.id,
        { name: trimmed },
        activeView.version
      );
      setViews(prev => prev.map(v => (v.id === updated.id ? updated : v)));
      setRenameOpen(false);
    } catch (err) {
      const apiErr = toApiError(err, 'Failed to rename saved view');
      if (isConcurrencyConflictError(apiErr)) {
        setRenameOpen(false);
        onConflictError(apiErr);
        void loadViews();
      } else {
        setDialogApiError(apiErr);
      }
    } finally {
      setBusy(false);
    }
  };

  const handleUpdateFilters = async () => {
    if (!activeView || busy) return;
    setBusy(true);
    setError(null);
    try {
      const updated = await merchantApi.updateSavedOrderView(
        slug,
        activeView.id,
        { definition: filterStateToSavedDefinition(filterState) },
        activeView.version
      );
      setViews(prev => prev.map(v => (v.id === updated.id ? updated : v)));
    } catch (err) {
      const apiErr = toApiError(err, 'Failed to update saved view');
      if (isConcurrencyConflictError(apiErr)) {
        onConflictError(apiErr);
        void loadViews();
      } else {
        setError(apiErr);
      }
    } finally {
      setBusy(false);
    }
  };

  const handleDuplicate = async () => {
    if (!activeView || busy) return;
    setBusy(true);
    setError(null);
    try {
      const copy = await merchantApi.duplicateSavedOrderView(slug, activeView.id);
      setViews(prev => [...prev, copy]);
      setActiveViewId(copy.id);
      onApplyDefinition(savedDefinitionToFilterPatch(copy.definition));
    } catch (err) {
      setError(toApiError(err, 'Failed to duplicate saved view'));
    } finally {
      setBusy(false);
    }
  };

  const handleToggleDefault = async () => {
    if (!activeView || busy) return;
    setBusy(true);
    setError(null);
    try {
      const nextDefault = !activeView.isDefault;
      const updated = await merchantApi.setSavedOrderViewDefault(
        slug,
        activeView.id,
        nextDefault,
        activeView.version
      );
      setViews(prev =>
        prev.map(v =>
          v.id === updated.id ? updated : nextDefault ? { ...v, isDefault: false } : v
        )
      );
    } catch (err) {
      const apiErr = toApiError(err, 'Failed to update default saved view');
      if (isConcurrencyConflictError(apiErr)) {
        onConflictError(apiErr);
        void loadViews();
      } else {
        setError(apiErr);
      }
    } finally {
      setBusy(false);
    }
  };

  const handleDeleteConfirm = async () => {
    if (!activeView || busy) return;
    setBusy(true);
    setDialogApiError(null);
    try {
      await merchantApi.deleteSavedOrderView(slug, activeView.id, activeView.version);
      setViews(prev => prev.filter(v => v.id !== activeView.id));
      setActiveViewId('__all__');
      setDeleteOpen(false);
      onResetToAllOrders();
    } catch (err) {
      const apiErr = toApiError(err, 'Failed to delete saved view');
      if (isConcurrencyConflictError(apiErr)) {
        setDeleteOpen(false);
        onConflictError(apiErr);
        void loadViews();
      } else {
        setDialogApiError(apiErr);
      }
    } finally {
      setBusy(false);
    }
  };

  return (
    <div
      role="region"
      aria-label={isAr ? 'العروض المحفوظة للطلبات' : 'Saved order views'}
      className="space-y-2 rounded-[var(--radius-control)] border border-border bg-well/40 px-3 py-2.5"
    >
      <div className="flex min-w-0 flex-wrap items-center justify-between gap-2">
        <div className="flex min-w-0 flex-wrap items-center gap-2">
          <Bookmark className="size-4 shrink-0 text-primary" aria-hidden="true" />
          <select
            aria-label={isAr ? 'اختيار عرض محفوظ' : 'Select saved order view'}
            value={activeViewId}
            disabled={loading || busy}
            onChange={e => handleSelectView(e.target.value)}
            className="h-8 min-w-0 max-w-full rounded-[var(--radius-control)] border border-input bg-card px-2.5 text-xs"
          >
            <option value="__all__">
              {isAr ? 'العرض الافتراضي: جميع الطلبات' : 'Built-in: All Orders'}
            </option>
            {views.map(v => (
              <option key={v.id} value={v.id}>
                {v.isDefault ? `★ ${v.name}` : v.name}
              </option>
            ))}
          </select>

          {!loading && views.length === 0 && (
            <span className="text-xs text-muted-foreground">
              {isAr ? 'لا توجد عروض محفوظة بعد.' : 'No saved views yet.'}
            </span>
          )}
        </div>

        <div className="flex flex-wrap items-center gap-1.5">
          <Button
            type="button"
            size="sm"
            variant="outline"
            disabled={busy}
            onClick={() => {
              setDraftName('');
              setDraftDefault(false);
              setDialogError(null);
              setDialogApiError(null);
              setCreateOpen(true);
            }}
          >
            <Plus className="size-3.5" aria-hidden="true" />
            <span>{isAr ? 'حفظ كعرض جديد' : 'Save View'}</span>
          </Button>

          {activeView && (
            <>
              <Button
                type="button"
                size="sm"
                variant="outline"
                disabled={busy}
                onClick={handleUpdateFilters}
              >
                <Save className="size-3.5" aria-hidden="true" />
                <span>{isAr ? 'تحديث الفلاتر' : 'Update View'}</span>
              </Button>
              <Button
                type="button"
                size="sm"
                variant="outline"
                disabled={busy}
                onClick={() => {
                  setDraftName(activeView.name);
                  setDialogError(null);
                  setDialogApiError(null);
                  setRenameOpen(true);
                }}
              >
                <Pencil className="size-3.5" aria-hidden="true" />
                <span>{isAr ? 'إعادة تسمية' : 'Rename'}</span>
              </Button>
              <Button
                type="button"
                size="sm"
                variant="outline"
                disabled={busy}
                onClick={handleDuplicate}
              >
                <Copy className="size-3.5" aria-hidden="true" />
                <span>{isAr ? 'تكرار' : 'Duplicate'}</span>
              </Button>
              <Button
                type="button"
                size="sm"
                variant={activeView.isDefault ? 'secondary' : 'outline'}
                disabled={busy}
                onClick={handleToggleDefault}
              >
                <Star className="size-3.5" aria-hidden="true" />
                <span>
                  {activeView.isDefault
                    ? isAr
                      ? 'إلغاء الافتراضي'
                      : 'Clear Default'
                    : isAr
                      ? 'تعيين كافتراضي'
                      : 'Set Default'}
                </span>
              </Button>
              <Button
                type="button"
                size="sm"
                variant="ghost"
                className="text-destructive"
                disabled={busy}
                onClick={() => {
                  setDialogApiError(null);
                  setDeleteOpen(true);
                }}
              >
                <Trash2 className="size-3.5" aria-hidden="true" />
                <span>{isAr ? 'حذف' : 'Delete'}</span>
              </Button>
            </>
          )}
        </div>
      </div>

      {error && (
        <div className="flex flex-wrap items-center justify-between gap-2">
          <ApiErrorBanner error={error} />
          <Button type="button" size="sm" variant="outline" onClick={() => void loadViews()}>
            {isAr ? 'إعادة المحاولة' : 'Retry'}
          </Button>
        </div>
      )}

      {/* Create Saved View Dialog */}
      <Dialog open={createOpen} onOpenChange={open => !busy && setCreateOpen(open)}>
        <DialogContent className="rf-merchant-portal">
          <DialogHeader>
            <DialogTitle>{isAr ? 'حفظ عرض طلبات جديد' : 'Save Order View'}</DialogTitle>
            <DialogDescription>
              {isAr
                ? 'يحفظ الفلاتر والترتيب الحاليين لملفك الشخصي فقط (بدون حفظ نص البحث).'
                : 'Saves current filters and sorting privately for your account (search query is excluded).'}
            </DialogDescription>
          </DialogHeader>
          <form onSubmit={handleCreateSubmit} className="space-y-4" noValidate>
            {dialogApiError && <ApiErrorBanner error={dialogApiError} />}
            <div className="space-y-1.5">
              <Label htmlFor="savedViewCreateName">{isAr ? 'اسم العرض' : 'View Name'}</Label>
              <Input
                id="savedViewCreateName"
                value={draftName}
                onChange={e => setDraftName(e.target.value)}
                maxLength={MAX_VIEW_NAME_LENGTH}
                disabled={busy}
              />
              {dialogError && (
                <p role="alert" className="text-xs text-destructive">
                  {dialogError}
                </p>
              )}
            </div>
            <label className="flex items-center gap-2 text-xs text-foreground">
              <input
                type="checkbox"
                checked={draftDefault}
                onChange={e => setDraftDefault(e.target.checked)}
                disabled={busy}
                className="size-4 accent-primary"
              />
              <span>{isAr ? 'تعيين كعرض افتراضي عند فتح الطلبات' : 'Set as my default view'}</span>
            </label>
            <DialogFooter>
              <Button type="button" variant="outline" disabled={busy} onClick={() => setCreateOpen(false)}>
                {isAr ? 'إلغاء' : 'Cancel'}
              </Button>
              <Button type="submit" disabled={busy}>
                {isAr ? 'حفظ العرض' : 'Save View'}
              </Button>
            </DialogFooter>
          </form>
        </DialogContent>
      </Dialog>

      {/* Rename Saved View Dialog */}
      <Dialog open={renameOpen} onOpenChange={open => !busy && setRenameOpen(open)}>
        <DialogContent className="rf-merchant-portal">
          <DialogHeader>
            <DialogTitle>{isAr ? 'إعادة تسمية العرض المحفوظ' : 'Rename Saved View'}</DialogTitle>
          </DialogHeader>
          <form onSubmit={handleRenameSubmit} className="space-y-4" noValidate>
            {dialogApiError && <ApiErrorBanner error={dialogApiError} />}
            <div className="space-y-1.5">
              <Label htmlFor="savedViewRenameName">{isAr ? 'الاسم الجديد' : 'New Name'}</Label>
              <Input
                id="savedViewRenameName"
                value={draftName}
                onChange={e => setDraftName(e.target.value)}
                maxLength={MAX_VIEW_NAME_LENGTH}
                disabled={busy}
              />
              {dialogError && (
                <p role="alert" className="text-xs text-destructive">
                  {dialogError}
                </p>
              )}
            </div>
            <DialogFooter>
              <Button type="button" variant="outline" disabled={busy} onClick={() => setRenameOpen(false)}>
                {isAr ? 'إلغاء' : 'Cancel'}
              </Button>
              <Button type="submit" disabled={busy}>
                {isAr ? 'حفظ الاسم' : 'Save Name'}
              </Button>
            </DialogFooter>
          </form>
        </DialogContent>
      </Dialog>

      {/* Delete Confirmation Dialog */}
      <Dialog open={deleteOpen} onOpenChange={open => !busy && setDeleteOpen(open)}>
        <DialogContent className="rf-merchant-portal">
          <DialogHeader>
            <DialogTitle>{isAr ? 'حذف العرض المحفوظ' : 'Delete Saved View'}</DialogTitle>
            <DialogDescription>
              {isAr
                ? `هل أنت متأكد من حذف العرض "${activeView?.name ?? ''}"؟`
                : `Are you sure you want to delete "${activeView?.name ?? ''}"?`}
            </DialogDescription>
          </DialogHeader>
          {dialogApiError && <ApiErrorBanner error={dialogApiError} />}
          <DialogFooter>
            <Button type="button" variant="outline" disabled={busy} onClick={() => setDeleteOpen(false)}>
              {isAr ? 'إلغاء' : 'Cancel'}
            </Button>
            <Button type="button" variant="destructive" disabled={busy} onClick={handleDeleteConfirm}>
              {isAr ? 'تأكيد الحذف' : 'Delete View'}
            </Button>
          </DialogFooter>
        </DialogContent>
      </Dialog>
    </div>
  );
}
