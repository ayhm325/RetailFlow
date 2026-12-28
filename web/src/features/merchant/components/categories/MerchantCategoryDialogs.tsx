import type { FormEvent, RefObject } from 'react';
import type { ApiError } from '@/api/client';
import type { MerchantCategoryDto } from '@/api/contracts';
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
import { NumericInput } from '@/components/ui/numeric-input';
import {
  Select,
  SelectContent,
  SelectItem,
  SelectTrigger,
  SelectValue,
} from '@/components/ui/select';
import { Textarea } from '@/components/ui/textarea';
import { suggestAsciiSlug } from '../../hooks/useMerchantCategoriesData';

interface MerchantCategoryDialogsProps {
  isAr: boolean;
  returnFocusRef?: RefObject<HTMLElement | null>;
  categories: MerchantCategoryDto[] | null;
  modalMode: 'create' | 'edit' | null;
  editingCategory: MerchantCategoryDto | null;
  catName: string;
  catNameAr: string;
  catIconKey: string;
  catSlug: string;
  slugTouched: boolean;
  catSortOrder: string;
  catIsActive: 'true' | 'false';
  catParentId: string;
  catDescription: string;
  catImageUrl: string;
  validationError: string | null;
  formApiError: ApiError | null;
  submitting: boolean;
  onCatNameChange: (value: string) => void;
  onCatNameArChange: (value: string) => void;
  onCatIconKeyChange: (value: string) => void;
  onCatSlugChange: (value: string) => void;
  onSlugTouchedChange: (touched: boolean) => void;
  onCatSortOrderChange: (value: string) => void;
  onCatIsActiveChange: (value: 'true' | 'false') => void;
  onCatParentIdChange: (value: string) => void;
  onCatDescriptionChange: (value: string) => void;
  onCatImageUrlChange: (value: string) => void;
  onClearValidationError: () => void;
  onCloseModal: () => void;
  onSubmit: (e: FormEvent) => void;
  deleteTarget: MerchantCategoryDto | null;
  deleting: boolean;
  deleteError: ApiError | null;
  onCloseDelete: () => void;
  onConfirmDelete: () => void;
}

export function MerchantCategoryDialogs({
  isAr,
  returnFocusRef,
  categories,
  modalMode,
  editingCategory,
  catName,
  catNameAr,
  catIconKey,
  catSlug,
  slugTouched,
  catSortOrder,
  catIsActive,
  catParentId,
  catDescription,
  catImageUrl,
  validationError,
  formApiError,
  submitting,
  onCatNameChange,
  onCatNameArChange,
  onCatIconKeyChange,
  onCatSlugChange,
  onSlugTouchedChange,
  onCatSortOrderChange,
  onCatIsActiveChange,
  onCatParentIdChange,
  onCatDescriptionChange,
  onCatImageUrlChange,
  onClearValidationError,
  onCloseModal,
  onSubmit,
  deleteTarget,
  deleting,
  deleteError,
  onCloseDelete,
  onConfirmDelete,
}: MerchantCategoryDialogsProps) {
  return (
    <>
      <Dialog
        open={Boolean(modalMode)}
        onOpenChange={open => {
          if (!open) onCloseModal();
        }}
      >
        <DialogContent
          className="rf-merchant-portal max-h-[90vh] overflow-y-auto"
          onCloseAutoFocus={event => {
            const target = returnFocusRef?.current;
            if (target && target.isConnected) {
              event.preventDefault();
              target.focus();
            }
          }}
        >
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

          <form onSubmit={onSubmit} className="flex flex-col gap-3.5" noValidate>
            {formApiError && <ApiErrorBanner error={formApiError} />}

            <div className="flex flex-col gap-1.5">
              <Label htmlFor="mCatName">{isAr ? 'اسم التصنيف' : 'Category Name'}</Label>
              <Input
                id="mCatName"
                value={catName}
                onChange={e => {
                  const next = e.target.value;
                  onCatNameChange(next);
                  if (modalMode === 'create' && !slugTouched) {
                    const suggested = suggestAsciiSlug(next);
                    if (suggested) onCatSlugChange(suggested);
                  }
                }}
                maxLength={150}
                disabled={submitting}
                required
              />
            </div>

            <div className="flex flex-col gap-1.5">
              <Label htmlFor="mCatNameAr">{isAr ? 'اسم التصنيف بالعربية (اختياري)' : 'Arabic category name (optional)'}</Label>
              <Input id="mCatNameAr" value={catNameAr} onChange={event => onCatNameArChange(event.target.value)} maxLength={150} disabled={submitting} dir="rtl" />
            </div>

            <div className="flex flex-col gap-1.5">
              <Label htmlFor="mCatIconKey">{isAr ? 'مفتاح الأيقونة (اختياري)' : 'Icon key (optional)'}</Label>
              <Input id="mCatIconKey" value={catIconKey} onChange={event => onCatIconKeyChange(event.target.value)} maxLength={80} disabled={submitting} dir="ltr" placeholder="graphics-card" />
            </div>

            <div className="flex flex-col gap-1.5">
              <Label htmlFor="mCatSlug">
                {isAr ? 'المعرف النصي (Slug)' : 'Slug'}
              </Label>
              <Input
                id="mCatSlug"
                dir="ltr"
                value={catSlug}
                onChange={e => {
                  onCatSlugChange(e.target.value);
                  onSlugTouchedChange(true);
                  if (validationError) onClearValidationError();
                }}
                maxLength={100}
                disabled={submitting}
                placeholder="ceramics"
                aria-invalid={Boolean(validationError)}
                required
              />
            </div>

            <div className="flex flex-col gap-1.5">
              <Label htmlFor="mCatParent">{isAr ? 'القسم الأب (اختياري)' : 'Parent category (optional)'}</Label>
              <Select dir={isAr ? 'rtl' : 'ltr'} value={catParentId || 'root'} onValueChange={value => onCatParentIdChange(value === 'root' ? '' : value)} disabled={submitting}>
                <SelectTrigger id="mCatParent" className="w-full"><SelectValue placeholder={isAr ? 'قسم رئيسي' : 'Top-level category'} /></SelectTrigger>
                <SelectContent>
                  <SelectItem value="root">{isAr ? 'قسم رئيسي' : 'Top-level category'}</SelectItem>
                  {(categories ?? []).filter(category => category.parentCategoryId == null && category.id !== editingCategory?.id).map(category => (
                    <SelectItem key={category.id} value={category.id}>{isAr ? category.nameAr || category.name : category.name}</SelectItem>
                  ))}
                </SelectContent>
              </Select>
            </div>

            <div className="flex flex-col gap-1.5">
              <Label htmlFor="mCatDescription">{isAr ? 'الوصف (اختياري)' : 'Description (optional)'}</Label>
              <Textarea id="mCatDescription" value={catDescription} onChange={event => onCatDescriptionChange(event.target.value)} maxLength={500} disabled={submitting} rows={2} />
            </div>

            <div className="flex flex-col gap-1.5">
              <Label htmlFor="mCatImageUrl">{isAr ? 'رابط صورة القسم (اختياري)' : 'Category image URL (optional)'}</Label>
              <Input id="mCatImageUrl" dir="ltr" type="url" value={catImageUrl} onChange={event => onCatImageUrlChange(event.target.value)} maxLength={1000} disabled={submitting} placeholder="https://..." />
            </div>

            <div className="grid grid-cols-1 gap-3 sm:grid-cols-2">
              <div className="flex flex-col gap-1.5">
                <Label htmlFor="mCatSortOrder">
                  {isAr ? 'ترتيب العرض' : 'Sort Order'}
                </Label>
                <NumericInput
                  id="mCatSortOrder"
                  allowDecimal={false}
                  value={catSortOrder}
                  onValueChange={onCatSortOrderChange}
                  disabled={submitting}
                />
              </div>

              <div className="flex flex-col gap-1.5">
                <Label htmlFor="mCatStatus">
                  {isAr ? 'حالة التفعيل' : 'Active Status'}
                </Label>
                <Select
                  dir={isAr ? 'rtl' : 'ltr'}
                  value={catIsActive}
                  onValueChange={val => onCatIsActiveChange(val as 'true' | 'false')}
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
                onClick={onCloseModal}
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

      <Dialog
        open={Boolean(deleteTarget)}
        onOpenChange={open => {
          if (!open && !deleting) {
            onCloseDelete();
          }
        }}
      >
        <DialogContent
          className="rf-merchant-portal max-h-[90vh] overflow-y-auto"
          onCloseAutoFocus={event => {
            const target = returnFocusRef?.current;
            if (target && target.isConnected) {
              event.preventDefault();
              target.focus();
            }
          }}
        >
          <DialogHeader>
            <DialogTitle>{isAr ? 'حذف التصنيف' : 'Delete Category'}</DialogTitle>
            <DialogDescription>
              {deleteTarget && ((deleteTarget.productCount ?? 0) > 0 || (deleteTarget.childCategoryCount ?? 0) > 0)
                ? isAr
                  ? `لا يمكن حذف «${deleteTarget.name}» لأنه مرتبط بمنتجات أو تصنيفات فرعية. يمكنك تعطيله بدلاً من ذلك.`
                  : `"${deleteTarget.name}" cannot be deleted because it has assigned products or child categories. Reassign them or deactivate this category instead.`
                : isAr
                  ? `هل أنت متأكد من حذف التصنيف «${deleteTarget?.name ?? ''}»؟ لا يمكن التراجع عن هذا الإجراء.`
                  : `Are you sure you want to delete "${deleteTarget?.name ?? ''}"? This action cannot be undone.`}
            </DialogDescription>
          </DialogHeader>
          {deleteError && <ApiErrorBanner error={deleteError} />}
          <DialogFooter>
            <Button
              type="button"
              variant="outline"
              disabled={deleting}
              onClick={onCloseDelete}
            >
              {isAr ? 'إلغاء' : 'Cancel'}
            </Button>
            <Button
              type="button"
              variant="destructive"
              disabled={
                deleting ||
                !deleteTarget ||
                (deleteTarget.productCount ?? 0) > 0 ||
                (deleteTarget.childCategoryCount ?? 0) > 0
              }
              onClick={onConfirmDelete}
            >
              {deleting ? (isAr ? 'جارٍ الحذف...' : 'Deleting...') : isAr ? 'تأكيد الحذف' : 'Confirm Delete'}
            </Button>
          </DialogFooter>
        </DialogContent>
      </Dialog>
    </>
  );
}
