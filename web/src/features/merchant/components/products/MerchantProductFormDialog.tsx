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
        <DialogContent className="rf-merchant-portal flex max-h-[88vh] flex-col gap-0 overflow-hidden p-0 sm:max-w-3xl">
          <DialogHeader className="shrink-0 px-6 pt-6 pb-4">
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

          <form onSubmit={onSubmitProductForm} className="flex min-h-0 flex-1 flex-col" noValidate>
            <div className="flex flex-1 flex-col gap-5 overflow-y-auto px-4 py-4 sm:px-6">
              {formApiError && <ApiErrorBanner error={formApiError} />}

              {/* Section 1: Basic Info */}
              <div className="space-y-3 rounded-[var(--radius-control)] border border-border bg-background p-4">
                <p className="text-xs font-bold uppercase tracking-wider text-muted-foreground">
                  {isAr ? 'البيانات الأساسية' : 'Basic Information'}
                </p>

                <div className="grid grid-cols-1 gap-3 sm:grid-cols-2">
                  <div className="space-y-1.5 sm:col-span-2">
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
                    <div className="flex items-center justify-between gap-2">
                      <Label htmlFor="mProdBrand">{isAr ? 'العلامة التجارية' : 'Brand'}</Label>
                      <button
                        type="button"
                        className="text-xs font-semibold text-primary hover:underline"
                        onClick={onOpenBrandCreate}
                        disabled={formSubmitting}
                      >
                        {isAr ? '+ إضافة علامة' : '+ Add brand'}
                      </button>
                    </div>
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
                  </div>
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
                    rows={2}
                    disabled={formSubmitting}
                  />
                </div>
              </div>

              {/* Section 2: Pricing & Inventory */}
              <div className="space-y-3 rounded-[var(--radius-control)] border border-border bg-background p-4">
                <p className="text-xs font-bold uppercase tracking-wider text-muted-foreground">
                  {isAr ? 'التسعير والمخزون' : 'Pricing & Inventory'}
                </p>

                <div className="grid grid-cols-1 gap-3 sm:grid-cols-2 lg:grid-cols-4">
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

                  <div className="space-y-1.5">
                    <Label htmlFor="mProdCompareAt">
                      {isAr ? 'السعر قبل الخصم' : 'Compare-at Price'}
                    </Label>
                    <NumericInput
                      id="mProdCompareAt"
                      value={formCompareAtPrice}
                      onValueChange={onFormCompareAtPriceChange}
                      disabled={formSubmitting}
                      placeholder="0.00"
                    />
                  </div>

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

                  {productModalMode === 'create' && (
                    <div className="space-y-1.5">
                      <Label htmlFor="mProdInitialStock">
                        {isAr ? 'المخزون الابتدائي' : 'Initial Stock'}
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
                </div>
              </div>

              {/* Section 3: Specifications & Merchandising */}
              <div className="space-y-3 rounded-[var(--radius-control)] border border-border bg-background p-4">
                <p className="text-xs font-bold uppercase tracking-wider text-muted-foreground">
                  {isAr ? 'المواصفات والضمان' : 'Specifications & Merchandising'}
                </p>

                <div className="grid grid-cols-1 gap-3 sm:grid-cols-2 sm:items-end">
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

                  <label className="flex h-10 cursor-pointer items-center gap-2.5 rounded-[var(--radius-control)] border border-border bg-card px-3 text-sm font-medium text-foreground">
                    <input
                      type="checkbox"
                      checked={formIsFeatured}
                      onChange={event => onFormIsFeaturedChange(event.target.checked)}
                      disabled={formSubmitting}
                      className="size-4 accent-primary"
                    />
                    <span>
                      {isAr ? 'منتج مميز للصفحة الرئيسية' : 'Feature on storefront'}
                    </span>
                  </label>
                </div>

                <div className="space-y-1.5">
                  <Label htmlFor="mProdSpecs">
                    {isAr
                      ? 'المواصفات (كل سطر: المجموعة | الخاصية | القيمة)'
                      : 'Specifications (one per line: Group | Name | Value)'}
                  </Label>
                  <Textarea
                    id="mProdSpecs"
                    dir="ltr"
                    value={formSpecifications}
                    onChange={event => onFormSpecificationsChange(event.target.value)}
                    disabled={formSubmitting}
                    rows={3}
                    className="font-mono text-xs"
                    placeholder={'Processor | Model | Intel Core i7\nMemory | Capacity | 32 GB'}
                  />
                </div>
              </div>

              {formValidationError && (
                <p id="mProdFormError" role="alert" className="text-xs font-medium text-destructive">
                  {formValidationError}
                </p>
              )}
            </div>

            <DialogFooter className="shrink-0 border-t border-border bg-card px-4 py-3.5 sm:px-6 sm:py-4">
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
        <DialogContent className="rf-merchant-portal">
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
