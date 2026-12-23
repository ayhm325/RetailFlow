import { useMemo, useState, type FormEvent } from 'react';
import { Layers, Plus, Sparkles, Trash2 } from 'lucide-react';
import type { ApiError } from '@/api/client';
import type { MerchantProductDto } from '@/api/contracts';
import { merchantApi } from '@/api/endpoints';
import { ApiErrorBanner } from '@/components/shared/ApiErrorBanner';
import { Badge } from '@/components/ui/badge';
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
import { formatMoneyAmount, formatNumber } from '@/lib/format';
import { isConcurrencyConflictError, toApiError } from '../merchant-labels';

const MAX_VARIANTS = 100;

interface OptionDraft {
  name: string;
  valuesText: string;
}

interface VariantRowDraft {
  key: string;
  id?: string | null;
  version?: string | null;
  sku: string;
  priceInput: string;
  onHandInput: string;
  reserved: number;
  isActive: boolean;
  optionValues: Array<{ optionName: string; value: string }>;
}

function buildComboKey(values: Array<{ optionName: string; value: string }>): string {
  return [...values]
    .sort((a, b) => a.optionName.trim().toUpperCase().localeCompare(b.optionName.trim().toUpperCase()))
    .map(v => `${v.optionName.trim().toUpperCase()}=${v.value.trim().toUpperCase()}`)
    .join('|');
}

function createInitialState(product: MerchantProductDto | null) {
  if (!product) {
    return {
      hasVariants: false,
      options: [{ name: 'Color', valuesText: '' }] as OptionDraft[],
      variants: [] as VariantRowDraft[],
    };
  }

  const hasVariants = Boolean(product.hasVariants);
  const existingOptions = product.options ?? [];
  const existingVariants = product.variants ?? [];

  const options: OptionDraft[] =
    existingOptions.length > 0
      ? existingOptions.map(opt => {
          const distinctValues = Array.from(
            new Set(
              existingVariants
                .flatMap(v => v.optionValues.filter(ov => ov.optionId === opt.id).map(ov => ov.value))
            )
          );
          return { name: opt.name, valuesText: distinctValues.join(', ') };
        })
      : [{ name: 'Color', valuesText: '' }];

  const variants: VariantRowDraft[] = existingVariants.map((v, idx) => ({
    key: v.id || `existing-${idx}`,
    id: v.id,
    version: v.version,
    sku: v.sku ?? '',
    priceInput: v.price !== null && v.price !== undefined ? String(v.price) : '',
    onHandInput: String(v.onHand),
    reserved: v.reserved,
    isActive: v.isActive,
    optionValues: v.optionValues.map(ov => ({ optionName: ov.optionName, value: ov.value })),
  }));

  return { hasVariants, options, variants };
}

interface MerchantProductVariantsDialogProps {
  slug: string;
  product: MerchantProductDto | null;
  isAr: boolean;
  locale: string;
  onClose: () => void;
  onSaved: (updated: MerchantProductDto) => void;
  onConcurrencyConflict: (error: ApiError) => void;
}

export function MerchantProductVariantsDialog({
  slug,
  product,
  isAr,
  locale,
  onClose,
  onSaved,
  onConcurrencyConflict,
}: MerchantProductVariantsDialogProps) {
  const initial = useMemo(() => createInitialState(product), [product]);
  const [hasVariants, setHasVariants] = useState(initial.hasVariants);
  const [options, setOptions] = useState<OptionDraft[]>(initial.options);
  const [variants, setVariants] = useState<VariantRowDraft[]>(initial.variants);
  const [validationError, setValidationError] = useState<string | null>(null);
  const [apiError, setApiError] = useState<ApiError | null>(null);
  const [submitting, setSubmitting] = useState(false);

  const parsedOptionValues = useMemo(() => {
    return options
      .map(opt => ({
        name: opt.name.trim(),
        values: Array.from(
          new Set(
            opt.valuesText
              .split(',')
              .map(v => v.trim())
              .filter(Boolean)
          )
        ),
      }))
      .filter(opt => opt.name.length > 0);
  }, [options]);

  const estimatedCombinationCount = useMemo(() => {
    if (parsedOptionValues.length === 0 || parsedOptionValues.some(o => o.values.length === 0)) {
      return 0;
    }
    return parsedOptionValues.reduce((acc, o) => acc * o.values.length, 1);
  }, [parsedOptionValues]);

  const handleGenerateCombinations = () => {
    setValidationError(null);
    if (parsedOptionValues.length === 0 || parsedOptionValues.some(o => o.values.length === 0)) {
      setValidationError(
        isAr
          ? 'أدخل اسم كل خيار وقيمة واحدة على الأقل مفصولة بفاصلة.'
          : 'Enter each option name and at least one comma-separated value.'
      );
      return;
    }
    if (estimatedCombinationCount > MAX_VARIANTS) {
      setValidationError(
        isAr
          ? `عدد التركيبات المتوقع (${estimatedCombinationCount}) يتجاوز الحد الأقصى (${MAX_VARIANTS}).`
          : `Estimated combination count (${estimatedCombinationCount}) exceeds the maximum of ${MAX_VARIANTS}.`
      );
      return;
    }

    let combos: Array<Array<{ optionName: string; value: string }>> = [[]];
    for (const opt of parsedOptionValues) {
      combos = combos.flatMap(prefix =>
        opt.values.map(val => [...prefix, { optionName: opt.name, value: val }])
      );
    }

    const existingByKey = new Map(variants.map(v => [buildComboKey(v.optionValues), v]));
    const nextVariants: VariantRowDraft[] = combos.map((ov, idx) => {
      const key = buildComboKey(ov);
      const existing = existingByKey.get(key);
      if (existing) {
        return { ...existing, optionValues: ov };
      }
      return {
        key: `gen-${idx}-${key}`,
        sku: '',
        priceInput: '',
        onHandInput: '0',
        reserved: 0,
        isActive: true,
        optionValues: ov,
      };
    });
    setVariants(nextVariants);
  };

  const handleSubmit = async (e: FormEvent) => {
    e.preventDefault();
    if (!product || submitting) return;
    setValidationError(null);
    setApiError(null);

    if (hasVariants) {
      if (parsedOptionValues.length === 0) {
        setValidationError(isAr ? 'أضف خيارًا واحدًا على الأقل.' : 'Define at least one product option.');
        return;
      }
      if (variants.length === 0 || variants.length > MAX_VARIANTS) {
        setValidationError(
          isAr
            ? `أضف بين 1 و ${MAX_VARIANTS} متغير قبل الحفظ.`
            : `Add between 1 and ${MAX_VARIANTS} variants before saving.`
        );
        return;
      }

      const seenCombos = new Set<string>();
      const seenSkus = new Set<string>();
      for (const v of variants) {
        const comboKey = buildComboKey(v.optionValues);
        if (seenCombos.has(comboKey)) {
          setValidationError(isAr ? 'يوجد متغيران بنفس التركيبة.' : 'Duplicate variant combination detected.');
          return;
        }
        seenCombos.add(comboKey);

        const trimmedSku = v.sku.trim();
        if (trimmedSku) {
          const skuUpper = trimmedSku.toUpperCase();
          if (seenSkus.has(skuUpper)) {
            setValidationError(
              isAr ? `رمز SKU مكرر: ${trimmedSku}` : `Duplicate variant SKU: ${trimmedSku}`
            );
            return;
          }
          seenSkus.add(skuUpper);
        }

        if (v.priceInput.trim()) {
          const p = Number(v.priceInput);
          if (!Number.isFinite(p) || p < 0) {
            setValidationError(isAr ? 'سعر المتغير غير صالح.' : 'Variant price must be non-negative.');
            return;
          }
        }

        const onHand = Number(v.onHandInput);
        if (!Number.isSafeInteger(onHand) || onHand < v.reserved) {
          setValidationError(
            isAr
              ? 'الكمية المتوفرة يجب أن تكون عددًا صحيحًا لا يقل عن المحجوز.'
              : 'On-hand stock must be a whole number >= reserved.'
          );
          return;
        }
      }
    }

    setSubmitting(true);
    try {
      const updated = await merchantApi.saveProductVariants(
        slug,
        product.id,
        {
          hasVariants,
          options: hasVariants
            ? parsedOptionValues.map((o, idx) => ({ name: o.name, sortOrder: idx }))
            : [],
          variants: hasVariants
            ? variants.map((v, idx) => ({
                id: v.id ?? null,
                sku: v.sku.trim() || null,
                price: v.priceInput.trim() ? Number(v.priceInput) : null,
                isActive: v.isActive,
                sortOrder: idx,
                onHand: Number(v.onHandInput),
                optionValues: v.optionValues,
                version: v.version ?? null,
              }))
            : [],
        },
        product.productVersion
      );
      onSaved(updated);
      onClose();
    } catch (err) {
      const apiErr = toApiError(err, 'Failed to save product variants');
      if (isConcurrencyConflictError(apiErr) && apiErr.status === 412) {
        onConcurrencyConflict(apiErr);
        onClose();
      } else {
        setApiError(apiErr);
      }
    } finally {
      setSubmitting(false);
    }
  };

  return (
    <Dialog open={Boolean(product)} onOpenChange={open => !open && !submitting && onClose()}>
      <DialogContent className="rf-merchant-portal flex max-h-[90vh] flex-col gap-0 overflow-hidden p-0 sm:max-w-4xl">
        <DialogHeader className="shrink-0 px-6 pt-6 pb-4">
          <DialogTitle className="flex items-center gap-2">
            <Layers className="size-4 text-[var(--accent-ink)]" aria-hidden="true" />
            <span>
              {isAr ? 'إدارة متغيرات المنتج' : 'Product Variants'} — {product?.name}
            </span>
          </DialogTitle>
          <DialogDescription>
            {isAr
              ? 'حدّد خيارات المنتج وأنشئ تركيبات SKU بأسعار ومخزون مستقل لكل متغير.'
              : 'Configure product options and manage individual SKU combinations, price overrides, and stock.'}
          </DialogDescription>
        </DialogHeader>

        {product && (
          <form onSubmit={handleSubmit} className="flex min-h-0 flex-1 flex-col">
            <div className="flex flex-1 flex-col gap-5 overflow-y-auto px-4 py-4 text-sm sm:px-6">
              <ApiErrorBanner error={apiError} />
              {validationError && (
                <p role="alert" className="rounded-[var(--radius-control)] border border-destructive/40 bg-destructive/10 p-3 text-xs font-medium text-destructive">
                  {validationError}
                </p>
              )}

              <div className="flex flex-wrap items-center justify-between gap-3 rounded-[var(--radius-control)] border border-border p-3">
                <div>
                  <div className="font-semibold text-foreground">
                    {isAr ? 'نوع المنتج' : 'Catalog Mode'}
                  </div>
                  <div className="text-xs text-muted-foreground">
                    {hasVariants
                      ? isAr
                        ? 'منتج بمتغيرات: يتم تتبع السعر والمخزون لكل متغير (SKU) بشكل مستقل.'
                        : 'Variant-enabled: stock and optional price overrides are tracked per variant SKU.'
                      : isAr
                        ? 'منتج بسيط: مخزون وسعر واحد على مستوى المنتج.'
                        : 'Simple product: single product-level SKU, price, and inventory.'}
                  </div>
                </div>
                <div className="flex items-center gap-2">
                  <Button
                    type="button"
                    size="sm"
                    variant={!hasVariants ? 'default' : 'outline'}
                    disabled={submitting}
                    onClick={() => setHasVariants(false)}
                  >
                    {isAr ? 'منتج بسيط' : 'Simple'}
                  </Button>
                  <Button
                    type="button"
                    size="sm"
                    variant={hasVariants ? 'default' : 'outline'}
                    disabled={submitting}
                    onClick={() => setHasVariants(true)}
                  >
                    {isAr ? 'بمتغيرات' : 'With Variants'}
                  </Button>
                </div>
              </div>

              {hasVariants && (
                <>
                  {/* Option Dimensions */}
                  <div className="space-y-3 rounded-[var(--radius-control)] border border-border p-4">
                    <div className="flex flex-wrap items-center justify-between gap-2">
                      <h3 className="font-semibold text-foreground">
                        {isAr ? 'أبعاد الخيارات (مثل اللون، المقاس)' : 'Option Dimensions'}
                      </h3>
                      <Button
                        type="button"
                        size="sm"
                        variant="outline"
                        disabled={submitting || options.length >= 10}
                        onClick={() => setOptions(prev => [...prev, { name: '', valuesText: '' }])}
                      >
                        <Plus className="size-3.5" aria-hidden="true" />
                        <span>{isAr ? 'إضافة خيار' : 'Add Option'}</span>
                      </Button>
                    </div>

                    <div className="space-y-2.5">
                      {options.map((opt, idx) => (
                        <div key={idx} className="grid gap-2 sm:grid-cols-12 sm:items-end">
                          <div className="sm:col-span-4 space-y-1">
                            <Label htmlFor={`opt-name-${idx}`}>
                              {isAr ? `اسم الخيار ${idx + 1}` : `Option ${idx + 1} Name`}
                            </Label>
                            <Input
                              id={`opt-name-${idx}`}
                              value={opt.name}
                              maxLength={80}
                              disabled={submitting}
                              placeholder={idx === 0 ? 'Color' : 'Size'}
                              onChange={e =>
                                setOptions(prev =>
                                  prev.map((item, i) => (i === idx ? { ...item, name: e.target.value } : item))
                                )
                              }
                            />
                          </div>
                          <div className="sm:col-span-7 space-y-1">
                            <Label htmlFor={`opt-vals-${idx}`}>
                              {isAr ? 'القيم (مفصولة بفاصلة)' : 'Values (comma-separated)'}
                            </Label>
                            <Input
                              id={`opt-vals-${idx}`}
                              value={opt.valuesText}
                              disabled={submitting}
                              placeholder={idx === 0 ? 'Black, White' : 'S, M, L'}
                              onChange={e =>
                                setOptions(prev =>
                                  prev.map((item, i) => (i === idx ? { ...item, valuesText: e.target.value } : item))
                                )
                              }
                            />
                          </div>
                          <div className="sm:col-span-1">
                            <Button
                              type="button"
                              size="icon"
                              variant="outline"
                              disabled={submitting || options.length <= 1}
                              aria-label={isAr ? 'حذف الخيار' : 'Remove option'}
                              onClick={() => setOptions(prev => prev.filter((_, i) => i !== idx))}
                            >
                              <Trash2 className="size-3.5 text-destructive" aria-hidden="true" />
                            </Button>
                          </div>
                        </div>
                      ))}
                    </div>

                    <div className="flex flex-wrap items-center justify-between gap-2 pt-2 border-t border-border">
                      <span className="text-xs text-muted-foreground">
                        {isAr
                          ? `التركيبات المتوقعة: ${formatNumber(estimatedCombinationCount, locale)} (الحد الأقصى ${MAX_VARIANTS})`
                          : `Estimated combinations: ${formatNumber(estimatedCombinationCount, locale)} (max ${MAX_VARIANTS})`}
                      </span>
                      <Button
                        type="button"
                        size="sm"
                        variant="secondary"
                        disabled={submitting || estimatedCombinationCount === 0}
                        onClick={handleGenerateCombinations}
                      >
                        <Sparkles className="size-3.5" aria-hidden="true" />
                        <span>{isAr ? 'توليد ومعاينة التركيبات' : 'Generate & Preview Combinations'}</span>
                      </Button>
                    </div>
                  </div>

                  {/* Variant Matrix */}
                  <div className="flex flex-col gap-3">
                    <div className="flex flex-wrap items-center justify-between gap-2">
                      <h3 className="font-semibold text-foreground tabular-nums">
                        {isAr ? 'مصفوفة المتغيرات' : 'Variant Matrix'} ({formatNumber(variants.length, locale)})
                      </h3>
                      <span className="text-xs text-muted-foreground tabular-nums">
                        {isAr ? 'السعر الأساسي للمنتج:' : 'Base product price:'}{' '}
                        {formatMoneyAmount(product.price, locale, product.currencyCode)}{' '}
                        <bdi dir="ltr">{product.currencyCode}</bdi>
                      </span>
                    </div>

                    {variants.length === 0 ? (
                      <p className="rounded-[var(--radius-control)] border border-border p-4 text-xs text-muted-foreground">
                        {isAr
                          ? 'اضغط «توليد ومعاينة التركيبات» لإنشاء المتغيرات.'
                          : 'Click "Generate & Preview Combinations" above to build your variant matrix.'}
                      </p>
                    ) : (
                      <div className="flex flex-col gap-2">
                        {variants.map((v, idx) => {
                          const onHandNum = Number(v.onHandInput);
                          const available = Number.isFinite(onHandNum) ? Math.max(0, onHandNum - v.reserved) : 0;
                          return (
                            <div
                              key={v.key}
                              className="grid gap-2 rounded-[var(--radius-control)] border border-border p-3 sm:grid-cols-12 sm:items-end"
                            >
                              <div className="flex flex-col gap-1 sm:col-span-3">
                                <div className="text-xs font-semibold text-foreground">
                                  {v.optionValues.map(ov => `${ov.optionName}: ${ov.value}`).join(' / ')}
                                </div>
                                <div className="flex flex-wrap items-center gap-1.5 text-[11px] text-muted-foreground tabular-nums">
                                  <Badge variant={v.isActive ? 'success' : 'neutral'}>
                                    {v.isActive ? (isAr ? 'نشط' : 'Active') : isAr ? 'معطل' : 'Inactive'}
                                  </Badge>
                                  <span>
                                    {isAr ? 'محجوز:' : 'Res:'} {formatNumber(v.reserved, locale)} ·{' '}
                                    {isAr ? 'متاح:' : 'Avail:'} {formatNumber(available, locale)}
                                  </span>
                                </div>
                              </div>

                              <div className="flex flex-col gap-1 sm:col-span-3">
                                <Label htmlFor={`var-sku-${idx}`} className="text-xs">SKU</Label>
                                <Input
                                  id={`var-sku-${idx}`}
                                  value={v.sku}
                                  maxLength={64}
                                  disabled={submitting}
                                  placeholder="SKU-..."
                                  dir="ltr"
                                  onChange={e =>
                                    setVariants(prev =>
                                      prev.map((item, i) => (i === idx ? { ...item, sku: e.target.value } : item))
                                    )
                                  }
                                />
                              </div>

                              <div className="sm:col-span-2 space-y-1">
                                <Label htmlFor={`var-price-${idx}`} className="text-xs">
                                  {isAr ? 'السعر (اختياري)' : 'Price Override'}
                                </Label>
                                <NumericInput
                                  id={`var-price-${idx}`}
                                  value={v.priceInput}
                                  disabled={submitting}
                                  placeholder={String(product.price)}
                                  onValueChange={val =>
                                    setVariants(prev =>
                                      prev.map((item, i) => (i === idx ? { ...item, priceInput: val } : item))
                                    )
                                  }
                                />
                              </div>

                              <div className="sm:col-span-2 space-y-1">
                                <Label htmlFor={`var-stock-${idx}`} className="text-xs">
                                  {isAr ? 'المخزون' : 'On Hand'}
                                </Label>
                                <NumericInput
                                  id={`var-stock-${idx}`}
                                  value={v.onHandInput}
                                  disabled={submitting}
                                  onValueChange={val =>
                                    setVariants(prev =>
                                      prev.map((item, i) => (i === idx ? { ...item, onHandInput: val } : item))
                                    )
                                  }
                                />
                              </div>

                              <div className="sm:col-span-2 flex items-center justify-end gap-1.5">
                                <Button
                                  type="button"
                                  size="sm"
                                  variant="outline"
                                  disabled={submitting}
                                  onClick={() =>
                                    setVariants(prev =>
                                      prev.map((item, i) =>
                                        i === idx ? { ...item, isActive: !item.isActive } : item
                                      )
                                    )
                                  }
                                >
                                  {v.isActive ? (isAr ? 'تعطيل' : 'Disable') : isAr ? 'تفعيل' : 'Enable'}
                                </Button>
                                <Button
                                  type="button"
                                  size="icon"
                                  variant="outline"
                                  disabled={submitting || v.reserved > 0}
                                  aria-label={isAr ? 'إزالة المتغير' : 'Remove variant'}
                                  onClick={() => setVariants(prev => prev.filter((_, i) => i !== idx))}
                                >
                                  <Trash2 className="size-3.5 text-destructive" aria-hidden="true" />
                                </Button>
                              </div>
                            </div>
                          );
                        })}
                      </div>
                    )}
                  </div>
                </>
              )}
            </div>

            <DialogFooter className="shrink-0 border-t border-border px-4 py-3.5 sm:px-6 sm:py-4">
              <Button type="button" variant="outline" disabled={submitting} onClick={onClose}>
                {isAr ? 'إلغاء' : 'Cancel'}
              </Button>
              <Button type="submit" disabled={submitting}>
                {submitting ? (isAr ? 'جارٍ الحفظ...' : 'Saving...') : isAr ? 'حفظ المتغيرات' : 'Save Variants'}
              </Button>
            </DialogFooter>
          </form>
        )}
      </DialogContent>
    </Dialog>
  );
}
