import type { FormEvent } from 'react';
import type { ApiError } from '@/api/client';
import type {
  MerchantBrandDto,
  MerchantCategoryDto,
  MerchantProductDto,
} from '@/api/contracts';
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
import { getProductStatusPresentation } from '../../view-models/merchant-status.view-model';

interface MerchantProductFormDialogProps {
  isAr: boolean;
  activeCurrencyCode?: string | null;
  productModalMode: 'create' | 'edit' | null;
  editingProduct: MerchantProductDto | null;
  categories: MerchantCategoryDto[];
  brands: MerchantBrandDto[];
  formCategoryId: string;
  formName: string;
  formDescription: string;
  formSku: string;
  formPrice: string;
  formBrandId: string;
  formCompareAtPrice: string;
  formWarranty: string;
  formIsFeatured: boolean;
  formSpecifications: string;
  formInitialStock: string;
  formSubmitting: boolean;
  formApiError: ApiError | null;
  formValidationError: string | null;
  brandCreateOpen: boolean;
  brandDraftName: string;
  brandDraftSlug: string;
  brandCreating: boolean;
  brandCreateError: ApiError | null;
  onCloseProductModal: () => void;
  onSubmitProductForm: (e: FormEvent) => void;
  onFormCategoryIdChange: (value: string) => void;
  onFormNameChange: (value: string) => void;
  onFormDescriptionChange: (value: string) => void;
  onFormSkuChange: (value: string) => void;
  onFormPriceChange: (value: string) => void;
  onFormBrandIdChange: (value: string) => void;
  onFormCompareAtPriceChange: (value: string) => void;
  onFormWarrantyChange: (value: string) => void;
  onFormIsFeaturedChange: (checked: boolean) => void;
  onFormSpecificationsChange: (value: string) => void;
  onFormInitialStockChange: (value: string) => void;
  onOpenBrandCreate: () => void;
  onBrandCreateOpenChange: (open: boolean) => void;
  onBrandDraftNameChange: (value: string) => void;
  onBrandDraftSlugChange: (value: string) => void;
  onSubmitCreateBrand: (e: FormEvent) => void;
}

export function MerchantProductFormDialog({
  isAr,
  activeCurrencyCode,
  productModalMode,
  editingProduct,
  categories,
  brands,
  formCategoryId,
  formName,
  formDescription,
  formSku,
  formPrice,
  formBrandId,
  formCompareAtPrice,
  formWarranty,
  formIsFeatured,
  formSpecifications,
  formInitialStock,
  formSubmitting,
  formApiError,
  formValidationError,
  brandCreateOpen,
  brandDraftName,
  brandDraftSlug,
  brandCreating,
  brandCreateError,
  onCloseProductModal,
  onSubmitProductForm,
  onFormCategoryIdChange,
  onFormNameChange,
  onFormDescriptionChange,
  onFormSkuChange,
  onFormPriceChange,
  onFormBrandIdChange,
  onFormCompareAtPriceChange,
  onFormWarrantyChange,
  onFormIsFeaturedChange,
  onFormSpecificationsChange,
  onFormInitialStockChange,
  onOpenBrandCreate,
  onBrandCreateOpenChange,
  onBrandDraftNameChange,
  onBrandDraftSlugChange,
  onSubmitCreateBrand,
}: MerchantProductFormDialogProps) {
  return (
    <>
      <Dialog
        open={Boolean(productModalMode)}
        onOpenChange={open => {
          if (!open) onCloseProductModal();
        }}
      >
        <DialogContent>
          <DialogHeader>
            <DialogTitle>
              {productModalMode === 'edit'
                ? isAr
                  ? 'تعديل بيانات المنتج'
                  : 'Edit Product'
                : isAr
                  ? 'إنشاء منتج جديد'
                  : 'Create Product'}
            </DialogTitle>
            <DialogDescription>
              {productModalMode === 'edit' && editingProduct ? (
                <>
                  {isAr
                    ? 'يتم حفظ تفاصيل المنتج مع الإبقاء على حالة النشر الحالية ('
                    : 'Updates product details while preserving current publication status ('}
                  {getProductStatusPresentation(editingProduct.status, isAr).label}
                  ).
                </>
              ) : isAr ? (
                'يُنشأ المنتج الجديد كمسودة ويمكنك نشره فور المراجعة.'
              ) : (
                'New products start as Draft and can be published immediately when ready.'
              )}
            </DialogDescription>
          </DialogHeader>

          <form onSubmit={onSubmitProductForm} className="space-y-3.5" noValidate>
            {formApiError && <ApiErrorBanner error={formApiError} />}

            <div className="space-y-1.5">
              <Label htmlFor="mProdCategory">{isAr ? 'التصنيف' : 'Category'}</Label>
              <Select
                dir={isAr ? 'rtl' : 'ltr'}
                value={formCategoryId}
                onValueChange={onFormCategoryIdChange}
                disabled={formSubmitting}
              >
                <SelectTrigger id="mProdCategory" className="w-full">
                  <SelectValue
                    placeholder={isAr ? 'اختر التصنيف' : 'Select category'}
                  />
                </SelectTrigger>
                <SelectContent>
                  {categories.map(c => (
                    <SelectItem key={c.id} value={c.id}>
                      {c.name}
                    </SelectItem>
                  ))}
                </SelectContent>
              </Select>
            </div>

            <div className="space-y-1.5">
              <Label htmlFor="mProdName">
                {isAr ? 'اسم المنتج' : 'Product Name'}
              </Label>
              <Input
                id="mProdName"
                value={formName}
                onChange={e => onFormNameChange(e.target.value)}
                maxLength={200}
                disabled={formSubmitting}
                required
              />
            </div>

            <div className="space-y-1.5">
              <Label htmlFor="mProdDesc">
                {isAr ? 'الوصف (اختياري)' : 'Description (Optional)'}
              </Label>
              <Textarea
                id="mProdDesc"
                value={formDescription}
                onChange={e => onFormDescriptionChange(e.target.value)}
                maxLength={2000}
                disabled={formSubmitting}
              />
            </div>

            <div className="grid grid-cols-1 gap-3 sm:grid-cols-2">
              <div className="space-y-1.5">
                <Label htmlFor="mProdSku">
                  {isAr ? 'رمز SKU (اختياري)' : 'SKU (Optional)'}
                </Label>
                <Input
                  id="mProdSku"
                  dir="ltr"
                  value={formSku}
                  onChange={e => onFormSkuChange(e.target.value)}
                  maxLength={64}
                  disabled={formSubmitting}
                  placeholder="SKU-001"
                />
              </div>

              <div className="space-y-1.5">
                <Label htmlFor="mProdPrice">
                  {isAr ? 'السعر' : 'Price'}
                  {activeCurrencyCode ? ` (${activeCurrencyCode})` : ''}
                </Label>
                <NumericInput
                  id="mProdPrice"
                  value={formPrice}
                  onValueChange={onFormPriceChange}
                  disabled={formSubmitting}
                  placeholder="0.00"
                />
              </div>
            </div>

            <div className="grid grid-cols-1 gap-3 sm:grid-cols-2">
              <div className="space-y-1.5">
                <Label htmlFor="mProdBrand">{isAr ? 'العلامة التجارية' : 'Brand'}</Label>
                <Select
                  dir={isAr ? 'rtl' : 'ltr'}
                  value={formBrandId || 'none'}
                  onValueChange={value => onFormBrandIdChange(value === 'none' ? '' : value)}
                  disabled={formSubmitting}
                >
                  <SelectTrigger id="mProdBrand" className="w-full">
                    <SelectValue placeholder={isAr ? 'اختر العلامة' : 'Select brand'} />
                  </SelectTrigger>
                  <SelectContent>
                    <SelectItem value="none">{isAr ? 'بدون علامة' : 'No brand'}</SelectItem>
                    {brands
                      .filter(brand => brand.isActive || brand.id === formBrandId)
                      .map(brand => (
                        <SelectItem key={brand.id} value={brand.id} disabled={!brand.isActive}>
                          {brand.name}
                          {!brand.isActive
                            ? isAr
                              ? ' (معطّلة — مرتبطة حاليًا)'
                              : ' (inactive — currently assigned)'
                            : ''}
                        </SelectItem>
                      ))}
                  </SelectContent>
                </Select>
                <button
                  type="button"
                  className="text-xs font-semibold text-primary hover:underline"
                  onClick={onOpenBrandCreate}
                  disabled={formSubmitting}
                >
                  {isAr ? '+ إضافة علامة تجارية' : '+ Add a brand'}
                </button>
              </div>
              <div className="space-y-1.5">
                <Label htmlFor="mProdCompareAt">
                  {isAr ? 'السعر قبل الخصم' : 'Regular / Compare-at Price'}
                </Label>
                <NumericInput
                  id="mProdCompareAt"
                  value={formCompareAtPrice}
                  onValueChange={onFormCompareAtPriceChange}
                  disabled={formSubmitting}
                  placeholder="0.00"
                />
              </div>
            </div>

            <div className="space-y-1.5">
              <Label htmlFor="mProdWarranty">{isAr ? 'الضمان' : 'Warranty'}</Label>
              <Input
                id="mProdWarranty"
                value={formWarranty}
                onChange={event => onFormWarrantyChange(event.target.value)}
                maxLength={200}
                disabled={formSubmitting}
                placeholder={isAr ? 'مثال: ضمان سنة' : 'e.g. 1 year warranty'}
              />
            </div>

            <label className="flex items-center gap-2 text-sm font-medium">
              <input
                type="checkbox"
                checked={formIsFeatured}
                onChange={event => onFormIsFeaturedChange(event.target.checked)}
                disabled={formSubmitting}
                className="size-4 accent-primary"
              />
              {isAr ? 'منتج مميز للصفحة الرئيسية' : 'Feature this product on the storefront'}
            </label>

            <div className="space-y-1.5">
              <Label htmlFor="mProdSpecs">
                {isAr
                  ? 'المواصفات (كل سطر: المجموعة | الخاصية | القيمة)'
                  : 'Specifications (one per line: Group | Name | Value)'}
              </Label>
              <Textarea
                id="mProdSpecs"
                value={formSpecifications}
                onChange={event => onFormSpecificationsChange(event.target.value)}
                disabled={formSubmitting}
                rows={5}
                placeholder={'Processor | Model | Intel Core i7\nMemory | Capacity | 32 GB\nGraphics | Model | RTX 4070'}
              />
              <p className="text-xs text-muted-foreground">
                {isAr ? 'مثال: Processor | Model | Intel Core i7' : 'Example: Processor | Model | Intel Core i7'}
              </p>
            </div>

            {productModalMode === 'create' && (
              <div className="space-y-1.5">
                <Label htmlFor="mProdInitialStock">
                  {isAr ? 'الكمية الابتدائية في المخزون' : 'Initial On-Hand Quantity'}
                </Label>
                <NumericInput
                  id="mProdInitialStock"
                  allowDecimal={false}
                  value={formInitialStock}
                  onValueChange={onFormInitialStockChange}
                  disabled={formSubmitting}
                />
              </div>
            )}

            {formValidationError && (
              <p role="alert" className="text-xs font-medium text-destructive">
                {formValidationError}
              </p>
            )}

            <DialogFooter>
              <Button
                type="button"
                variant="outline"
                disabled={formSubmitting}
                onClick={onCloseProductModal}
              >
                {isAr ? 'إلغاء' : 'Cancel'}
              </Button>
              <Button type="submit" disabled={formSubmitting}>
                {formSubmitting
                  ? isAr
                    ? 'جارٍ الحفظ...'
                    : 'Saving...'
                  : productModalMode === 'edit'
                    ? isAr
                      ? 'حفظ التعديلات'
                      : 'Save Changes'
                    : isAr
                      ? 'إنشاء المنتج'
                      : 'Create Product'}
              </Button>
            </DialogFooter>
          </form>
        </DialogContent>
      </Dialog>

      <Dialog
        open={brandCreateOpen}
        onOpenChange={open => {
          if (!brandCreating) onBrandCreateOpenChange(open);
        }}
      >
        <DialogContent>
          <DialogHeader>
            <DialogTitle>{isAr ? 'إضافة علامة تجارية' : 'Add brand'}</DialogTitle>
            <DialogDescription>
              {isAr
                ? 'سيتم إنشاء العلامة ضمن المتجر الحالي فقط.'
                : 'The brand is created within the current store only.'}
            </DialogDescription>
          </DialogHeader>
          <form onSubmit={onSubmitCreateBrand} className="space-y-3.5">
            {brandCreateError && <ApiErrorBanner error={brandCreateError} />}
            <div className="space-y-1.5">
              <Label htmlFor="mBrandName">{isAr ? 'اسم العلامة' : 'Brand name'}</Label>
              <Input
                id="mBrandName"
                value={brandDraftName}
                onChange={event => onBrandDraftNameChange(event.target.value)}
                maxLength={120}
                required
                disabled={brandCreating}
              />
            </div>
            <div className="space-y-1.5">
              <Label htmlFor="mBrandSlug">Slug</Label>
              <Input
                id="mBrandSlug"
                dir="ltr"
                value={brandDraftSlug}
                onChange={event => onBrandDraftSlugChange(event.target.value)}
                maxLength={120}
                required
                disabled={brandCreating}
              />
            </div>
            <DialogFooter>
              <Button
                type="button"
                variant="outline"
                disabled={brandCreating}
                onClick={() => onBrandCreateOpenChange(false)}
              >
                {isAr ? 'إلغاء' : 'Cancel'}
              </Button>
              <Button type="submit" disabled={brandCreating}>
                {brandCreating
                  ? isAr
                    ? 'جارٍ الإنشاء...'
                    : 'Creating...'
                  : isAr
                    ? 'إنشاء العلامة'
                    : 'Create brand'}
              </Button>
            </DialogFooter>
          </form>
        </DialogContent>
      </Dialog>
    </>
  );
}
