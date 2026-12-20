import { useEffect, useMemo, useRef, useState, type FormEvent } from 'react';
import { AlertTriangle, ArrowLeft, CheckCircle2, RotateCcw } from 'lucide-react';
import type { ApiError } from '@/api/client';
import {
  FulfillmentMode,
  type AuthenticatedUserDto,
  type CartDto,
  type PublicDeliveryZoneDto,
  type PublicStoreIdentityDto,
} from '@/api/contracts';
import { customerApi, storePublicApi } from '@/api/endpoints';
import { CartEmptyState } from '@/features/cart/components/CartEmptyState';
import { CartItemRow } from '@/features/cart/components/CartItemRow';
import { CheckoutPanel } from '@/features/cart/components/CheckoutPanel';
import { ApiErrorBanner } from '@/components/shared/ApiErrorBanner';
import { StoreBreadcrumbs } from '@/components/shared/StoreBreadcrumbs';
import { Button } from '@/components/ui/button';
import { Card, CardContent, CardDescription, CardHeader, CardTitle } from '@/components/ui/card';
import { Skeleton } from '@/components/ui/skeleton';
import { useAppPreferences } from '@/lib/app-preferences';
import { formatMoneyAmount, formatNumber } from '@/lib/format';
import { readProductImageCache } from '@/features/catalog';
import { notifyCartUpdated } from '@/state/store-events';
import {
  completeCheckoutOperation,
  getOrCreatePendingCheckoutOperation,
  getPendingCheckoutOperation,
  isPendingCheckoutExpired,
  releaseRejectedCheckoutOperation,
  type PendingCheckoutOperation,
} from '../state/checkout-operation';
import { clearGuestCart, ensureGuestCartMergeOperationIds, readGuestCart, useGuestCart } from '../state/guest-cart';
import { GuestCartCheckoutPage } from '@/features/cart/pages/GuestCartCheckoutPage';

interface CartCheckoutPageProps {
  slug: string;
  store?: PublicStoreIdentityDto | null;
  user: AuthenticatedUserDto | null;
  onNavigate: (to: string) => void;
}

export function CartCheckoutPage({ slug, store, user, onNavigate, step = 'cart' }: CartCheckoutPageProps & { step?: 'cart' | 'checkout' }) {
  const { isAr, locale } = useAppPreferences();
  const productImages = useMemo(() => readProductImageCache(slug), [slug]);
  const guestCartState = useGuestCart(slug, store?.currencyCode ?? 'JOD');
  const [cart, setCart] = useState<CartDto | null>(null);
  const [zones, setZones] = useState<PublicDeliveryZoneDto[]>([]);
  const [fulfillmentMode, setFulfillmentMode] = useState<FulfillmentMode>(FulfillmentMode.Delivery);
  const [zoneId, setZoneId] = useState<string>('');
  const [address, setAddress] = useState('');
  const [addressError, setAddressError] = useState<string | null>(null);
  const [customerPhone, setCustomerPhone] = useState('');
  const [phoneError, setPhoneError] = useState<string | null>(null);
  const [loading, setLoading] = useState(Boolean(user));
  const [submitting, setSubmitting] = useState(false);
  const submittingRef = useRef(false);
  const hasSelectedModeRef = useRef(false);
  const checkoutScopeKey = user ? `${slug.trim().toLowerCase()}:${user.userId}` : null;
  const [, setPendingOperationRevision] = useState(0);
  const pendingOperation = checkoutScopeKey ? getPendingCheckoutOperation(checkoutScopeKey) : null;
  const pendingOperationExpired = pendingOperation ? isPendingCheckoutExpired(pendingOperation) : false;
  const [busyItemId, setBusyItemId] = useState<string | null>(null);
  const [clearing, setClearing] = useState(false);
  const [error, setError] = useState<ApiError | string | null>(null);
  const [feedback, setFeedback] = useState<string | null>(null);
  const [reloadTick, setReloadTick] = useState(0);

  useEffect(() => {
    if (!user) return;
    const controller = new AbortController();
    Promise.all([
      customerApi.getCart(slug, controller.signal),
      storePublicApi.getDeliveryZones(slug, controller.signal),
    ])
      .then(async ([initialCart, z]) => {
        if (controller.signal.aborted) return;
        let mergedCart = initialCart;
        const guestCart = ensureGuestCartMergeOperationIds(slug, readGuestCart(slug, initialCart.currencyCode));
        try {
          for (const guestItem of guestCart.items) {
            mergedCart = await customerApi.addCartItem(
              slug,
              { productId: guestItem.productId, quantity: guestItem.quantity, variantId: guestItem.variantId ?? null },
              guestItem.mergeOperationId!,
            );
          }
          if (guestCart.items.length > 0) clearGuestCart(slug);
        } catch (mergeError) {
          if (controller.signal.aborted) return;
          setError(mergeError as ApiError);
        }
        if (controller.signal.aborted) return;
        setCart(mergedCart);
        setZones(z.zones);
        setZoneId(prev => prev || z.zones[0]?.id || '');
        if (!hasSelectedModeRef.current && (!(store?.deliveryEnabled ?? true) || z.zones.length === 0) && store?.pickupEnabled) {
          setFulfillmentMode(FulfillmentMode.Pickup);
        }
        notifyCartUpdated(slug);
      })
      .catch(err => {
        if (!controller.signal.aborted) setError(err as ApiError);
      })
      .finally(() => {
        if (!controller.signal.aborted) setLoading(false);
      });
    return () => controller.abort();
  }, [slug, user, reloadTick, store?.deliveryEnabled, store?.pickupEnabled]);

  if (!user) {
    return (
      <GuestCartCheckoutPage
        slug={slug}
        cart={guestCartState.cart}
        step={step}
        onNavigate={onNavigate}
        onUpdateQuantity={(productId, quantity, variantId) => guestCartState.update(productId, quantity, variantId)}
        onRemoveItem={(productId, variantId) => guestCartState.remove(productId, variantId)}
        onClearCart={guestCartState.clear}
        productImages={productImages}
      />
    );
  }

  const hasUnavailableItems = Boolean(cart?.items.some(i => !i.isAvailable));
  const deliveryAvailable = (store?.deliveryEnabled ?? true) && zones.length > 0;

  const handleUpdateQuantity = async (productId: string, nextQuantity: number, variantId?: string | null) => {
    if (!cart || nextQuantity < 1 || !Number.isInteger(nextQuantity)) return;
    const itemKey = `${productId}:${variantId ?? 'simple'}`;
    setBusyItemId(itemKey);
    setError(null);
    setFeedback(null);
    try {
      const updated = await customerApi.upsertCartItem(
        slug,
        { productId, quantity: nextQuantity, variantId: variantId ?? null },
        cart.version
      );
      setCart(updated);
      notifyCartUpdated(slug);
      setFeedback(isAr ? 'تم تحديث الكمية.' : 'Quantity updated.');
    } catch (err) {
      setError(err as ApiError);
      setReloadTick(t => t + 1);
    } finally {
      setBusyItemId(null);
    }
  };

  const handleRemoveItem = async (productId: string, variantId?: string | null) => {
    const itemKey = `${productId}:${variantId ?? 'simple'}`;
    setBusyItemId(itemKey);
    setError(null);
    setFeedback(null);
    try {
      const updated = await customerApi.removeCartItem(slug, productId, variantId ?? null);
      setCart(updated);
      notifyCartUpdated(slug);
      setFeedback(isAr ? 'تم حذف المنتج من السلة.' : 'Item removed from cart.');
    } catch (err) {
      setError(err as ApiError);
    } finally {
      setBusyItemId(null);
    }
  };

  const handleClearCart = async () => {
    setClearing(true);
    setError(null);
    setFeedback(null);
    try {
      await customerApi.clearCart(slug);
      notifyCartUpdated(slug);
      setReloadTick(t => t + 1);
      setFeedback(isAr ? 'تم إفراغ السلة.' : 'Cart cleared.');
    } catch (err) {
      setError(err as ApiError);
    } finally {
      setClearing(false);
    }
  };

  const executeCheckoutOperation = async (operation: PendingCheckoutOperation) => {
    if (!checkoutScopeKey || submittingRef.current) return;
    if (isPendingCheckoutExpired(operation)) {
      setError(
        isAr
          ? 'انتهت نافذة استعادة محاولة إتمام الطلب السابقة. يرجى التحقق من صفحة طلباتي قبل بدء طلب جديد لتجنب التكرار.'
          : 'The recovery window for your previous checkout attempt has expired. Please check My Orders before starting a new checkout to avoid duplicate orders.'
      );
      return;
    }

    submittingRef.current = true;
    setSubmitting(true);
    setError(null);
    setFeedback(null);
    try {
      const created = await customerApi.checkout(
        slug,
        operation.payload,
        operation.idempotencyKey
      );
      completeCheckoutOperation(checkoutScopeKey);
      setPendingOperationRevision(r => r + 1);
      notifyCartUpdated(slug);
      onNavigate(`/s/${encodeURIComponent(slug)}/orders/${encodeURIComponent(created.id)}?confirmed=1`);
    } catch (err) {
      setError(err as ApiError);
      const released = releaseRejectedCheckoutOperation(checkoutScopeKey, err);
      if (released) {
        setPendingOperationRevision(r => r + 1);
        setReloadTick(t => t + 1);
      }
    } finally {
      submittingRef.current = false;
      setSubmitting(false);
    }
  };

  const handleCheckout = async (e: FormEvent) => {
    e.preventDefault();
    if (submittingRef.current || submitting || !checkoutScopeKey) return;

    const existingPending = pendingOperation ?? getPendingCheckoutOperation(checkoutScopeKey);
    if (existingPending) {
      setPendingOperationRevision(r => r + 1);
      await executeCheckoutOperation(existingPending);
      return;
    }

    if (!cart || cart.items.length === 0 || hasUnavailableItems) return;

    const phoneDigits = customerPhone.replace(/[^\p{Decimal_Number}]/gu, '');
    if (phoneDigits.length < 7 || phoneDigits.length > 15) {
      setPhoneError(isAr ? 'أدخل رقم هاتف صحيحاً لاستخدامه في التواصل وتتبع الطلب.' : 'Enter a valid phone number for order contact and tracking.');
      return;
    }
    setPhoneError(null);
    if (fulfillmentMode === FulfillmentMode.Delivery && (!deliveryAvailable || !zoneId || !address.trim())) {
      const msg = isAr
        ? 'اختر منطقة توصيل صالحة وأدخل العنوان الكامل.'
        : 'Select an active delivery zone and enter a delivery address.';
      setAddressError(msg);
      return;
    }
    setAddressError(null);

    const operation = getOrCreatePendingCheckoutOperation(checkoutScopeKey, {
      fulfillmentMode,
      deliveryZoneId: fulfillmentMode === FulfillmentMode.Delivery ? zoneId : null,
      deliveryAddress: fulfillmentMode === FulfillmentMode.Delivery ? address.trim() : null,
      customerPhone: customerPhone.trim(),
    });
    setPendingOperationRevision(r => r + 1);
    await executeCheckoutOperation(operation);
  };

  const totalUnits = cart ? cart.items.reduce((acc, i) => acc + i.quantity, 0) : 0;
  const isEmpty = !loading && (!cart || cart.items.length === 0);

  return (
    <main className="rf-checkout-page mx-auto space-y-6">
      <StoreBreadcrumbs slug={slug} current={step === 'cart' ? (isAr ? 'سلة التسوق' : 'Shopping Cart') : (isAr ? 'إتمام الطلب' : 'Checkout')} onNavigate={onNavigate} />
      <div className="flex flex-wrap items-center justify-between gap-3 border-b border-border/80 pb-4">
        <div className="space-y-1">
          <h1 className="text-2xl font-bold tracking-tight text-foreground sm:text-3xl">
            {step === 'cart' ? (isAr ? 'سلة التسوق' : 'Shopping Cart') : (isAr ? 'إتمام الطلب' : 'Checkout')}
          </h1>
          {cart && cart.items.length > 0 && (
            <p className="text-sm text-muted-foreground tabular-nums">
              {isAr
                ? `${formatNumber(cart.items.length, locale)} منتجات (${formatNumber(totalUnits, locale)} قطعة)`
                : `${formatNumber(cart.items.length, locale)} products (${formatNumber(totalUnits, locale)} items)`}
            </p>
          )}
        </div>

        <Button
          type="button"
          variant="outline"
          size="sm"
          onClick={() => onNavigate(`/s/${encodeURIComponent(slug)}`)}
          className="gap-1.5 bg-card"
        >
          <ArrowLeft className="size-4 rtl:rotate-180" aria-hidden="true" />
          <span>{isAr ? 'مواصلة التسوق' : 'Continue Shopping'}</span>
        </Button>
      </div>

      <ApiErrorBanner error={error} />
      {error && !(isEmpty && pendingOperation) && (
        <div>
          <Button
            size="sm"
            variant="outline"
            onClick={() => {
              setError(null);
              setAddressError(null);
              setReloadTick(t => t + 1);
            }}
          >
            <RotateCcw className="me-1.5 size-3.5" aria-hidden="true" />
            {isAr ? 'تحديث السلة' : 'Refresh Cart'}
          </Button>
        </div>
      )}

      {feedback && (
        <div
          role="status"
          className="flex items-center gap-2 rounded-[var(--radius-control)] border border-ok-ink/25 bg-ok-bg px-4 py-2.5 text-sm font-semibold text-ok-ink"
        >
          <CheckCircle2 className="size-4 shrink-0" aria-hidden="true" />
          <span>{feedback}</span>
        </div>
      )}

      {loading ? (
        <div className="grid grid-cols-1 gap-6 lg:grid-cols-12">
          <div className="space-y-4 lg:col-span-7">
            <Skeleton className="h-32 w-full rounded-[var(--radius-card)]" />
            <Skeleton className="h-32 w-full rounded-[var(--radius-card)]" />
          </div>
          <div className="lg:col-span-5">
            <Skeleton className="h-96 w-full rounded-[var(--radius-card)]" />
          </div>
        </div>
      ) : isEmpty && pendingOperation ? (
        <Card className="border-warn-ink/30 bg-card" role="status" aria-live="polite">
          <CardHeader>
            <div className="flex items-center gap-2 text-warn-ink">
              <AlertTriangle className="size-5 shrink-0" aria-hidden="true" />
              <CardTitle>
                {pendingOperationExpired
                  ? (isAr ? 'انتهت صلاحية محاولة الاستعادة السابقة' : 'Previous Recovery Window Expired')
                  : (isAr ? 'محاولة إتمام طلب قيد الاستعادة' : 'Previous Checkout Attempt Needs Verification')}
              </CardTitle>
            </div>
            <CardDescription>
              {pendingOperationExpired
                ? (isAr
                    ? 'انتهت نافذة الاستعادة الآمنة لمحاولة إتمام الطلب السابقة. يرجى التحقق من صفحة طلباتي أولاً قبل تجاهل المحاولة أو بدء طلب جديد.'
                    : 'The safe recovery window for your previous checkout attempt has expired. Please check My Orders before dismissing this attempt or starting a new order.')
                : (isAr
                    ? 'لم نستلم تأكيداً من الخادم لمحاولة إتمام الطلب السابقة، وتبدو سلتك فارغة الآن لأن الطلب قد يكون قد تم تسجيله بالفعل. أعد المحاولة بنفس العملية المحفوظة للتحقق واستعادة الطلب دون إنشاء طلب مكرر.'
                    : 'Confirmation for your previous checkout attempt was not received, and your cart appears empty because the order may already have been placed. Retry the saved operation to safely recover your order without creating a duplicate.')}
            </CardDescription>
          </CardHeader>
          <CardContent className="flex flex-wrap gap-3">
            {!pendingOperationExpired ? (
              <Button
                type="button"
                disabled={submitting}
                onClick={() => void executeCheckoutOperation(pendingOperation)}
              >
                {submitting
                  ? (isAr ? 'جارٍ التحقق...' : 'Checking Order...')
                  : (isAr ? 'إعادة المحاولة واستعادة الطلب' : 'Retry / Recover Order Status')}
              </Button>
            ) : (
              <Button
                type="button"
                variant="outline"
                disabled={submitting}
                onClick={() => {
                  if (!checkoutScopeKey) return;
                  completeCheckoutOperation(checkoutScopeKey);
                  setPendingOperationRevision(r => r + 1);
                  setError(null);
                }}
              >
                {isAr ? 'تجاهل المحاولة المنتهية' : 'Dismiss Expired Attempt'}
              </Button>
            )}
            <Button
              type="button"
              variant="outline"
              disabled={submitting}
              onClick={() => {
                setError(null);
                setReloadTick(t => t + 1);
              }}
            >
              <RotateCcw className="me-1.5 size-3.5" aria-hidden="true" />
              {isAr ? 'تحديث السلة' : 'Refresh Cart'}
            </Button>
            <Button
              type="button"
              variant="ghost"
              disabled={submitting}
              onClick={() => onNavigate(`/s/${encodeURIComponent(slug)}/orders`)}
            >
              {isAr ? 'عرض طلباتي' : 'View My Orders'}
            </Button>
          </CardContent>
        </Card>
      ) : isEmpty ? (
        <CartEmptyState
          isAr={isAr}
          onBackToStorefront={() => onNavigate(`/s/${encodeURIComponent(slug)}`)}
        />
      ) : (
        <>
        <div className="rf-checkout-steps" aria-label={isAr ? 'خطوات الشراء' : 'Checkout steps'}>
          <span className={step === 'cart' ? 'is-active' : 'is-complete'}><b>01</b>{isAr ? 'السلة' : 'Cart'}</span>
          <i aria-hidden="true" />
          <span className={step === 'checkout' ? 'is-active' : ''}><b>02</b>{isAr ? 'التوصيل والدفع' : 'Delivery & checkout'}</span>
          <i aria-hidden="true" />
          <span><b>03</b>{isAr ? 'تأكيد الطلب' : 'Confirmation'}</span>
        </div>
        <div className="grid grid-cols-1 gap-6 lg:grid-cols-12 lg:items-start">
          <section
            aria-label={isAr ? 'عناصر السلة' : 'Cart items'}
            className="space-y-4 lg:col-span-7"
          >
            {hasUnavailableItems && (
              <div role="alert" className="flex items-start gap-2.5 rounded-[var(--radius-control)] border border-warn-ink/30 bg-warn-bg px-4 py-3 text-sm text-warn-ink">
                <AlertTriangle className="mt-0.5 size-4 shrink-0" aria-hidden="true" />
                <span>{isAr ? 'تحتوي سلتك على منتجات غير متوفرة حالياً. يرجى حذفها قبل إتمام الطلب.' : 'Your cart contains unavailable items. Please remove them before placing your order.'}</span>
              </div>
            )}

            <Card className="border-border bg-card">
              <CardHeader className="flex-row items-center justify-between border-b border-border/70 pb-4">
                <div>
                  <CardTitle className="text-lg font-bold text-foreground">{isAr ? 'محتويات السلة' : 'Cart Contents'}</CardTitle>
                  <CardDescription className="tabular-nums">{cart ? `${formatNumber(cart.items.length, locale)} ${isAr ? 'عناصر' : 'items'}` : ''}</CardDescription>
                </div>
                {cart && cart.items.length > 0 && (
                  <Button type="button" size="sm" variant="ghost" disabled={clearing || busyItemId !== null} onClick={handleClearCart} className="text-foreground hover:text-destructive">
                    {clearing ? (isAr ? 'جارٍ الإفراغ...' : 'Clearing...') : (isAr ? 'إفراغ السلة' : 'Clear Cart')}
                  </Button>
                )}
              </CardHeader>
              <CardContent className="divide-y divide-border/70 pt-4">
                {cart?.items.map(item => {
                  const itemKey = `${item.productId}:${item.variantId ?? 'simple'}`;
                  return (
                    <CartItemRow
                      key={itemKey}
                      item={item}
                      currencyCode={cart.currencyCode}
                      imageUrl={productImages[item.productId]}
                      isAr={isAr}
                      locale={locale}
                      isBusy={busyItemId === itemKey}
                      disabled={clearing || submitting || step === 'checkout'}
                      onUpdateQuantity={(pid, qty) => void handleUpdateQuantity(pid, qty, item.variantId)}
                      onRemove={pid => void handleRemoveItem(pid, item.variantId)}
                    />
                  );
                })}
              </CardContent>
            </Card>
            {step === 'checkout' && (
              <Button variant="outline" type="button" onClick={() => onNavigate(`/s/${encodeURIComponent(slug)}/cart`)} className="gap-2">
                <ArrowLeft className="size-4 rtl:rotate-180" />{isAr ? 'العودة إلى السلة وتعديل المنتجات' : 'Back to cart and edit items'}
              </Button>
            )}
          </section>

          <section aria-label={step === 'cart' ? (isAr ? 'ملخص السلة' : 'Cart summary') : (isAr ? 'نموذج إتمام الطلب' : 'Checkout form')} className="rf-checkout-panel-shell lg:col-span-5">
            {pendingOperation && (
              <div role="status" aria-live="polite" className="mb-3 flex flex-wrap items-start justify-between gap-2.5 rounded-[var(--radius-control)] border border-warn-ink/30 bg-warn-bg px-4 py-3 text-sm text-warn-ink">
                <div className="flex items-start gap-2.5">
                  <AlertTriangle className="mt-0.5 size-4 shrink-0" aria-hidden="true" />
                  <span>
                    {pendingOperationExpired
                      ? (isAr
                          ? 'انتهت نافذة الاستعادة الآمنة للمحاولة السابقة. يرجى مراجعة صفحة طلباتي قبل تجاهل المحاولة أو بدء طلب جديد.'
                          : 'The safe recovery window for the previous attempt has expired. Please check My Orders before dismissing it or starting a new order.')
                      : (isAr
                          ? 'نتيجة المحاولة السابقة غير مؤكدة. سيتم إعادة إرسال نفس تفاصيل الطلب المحفوظة عند الضغط على زر التأكيد لمنع تكرار الطلب.'
                          : 'The outcome of your previous checkout attempt is unconfirmed. Submitting again will replay the exact saved request to prevent duplicate orders.')}
                  </span>
                </div>
                {pendingOperationExpired && (
                  <Button
                    type="button"
                    size="sm"
                    variant="outline"
                    onClick={() => {
                      if (!checkoutScopeKey) return;
                      completeCheckoutOperation(checkoutScopeKey);
                      setPendingOperationRevision(r => r + 1);
                      setError(null);
                    }}
                  >
                    {isAr ? 'تجاهل المحاولة المنتهية' : 'Dismiss Expired Attempt'}
                  </Button>
                )}
              </div>
            )}
            {step === 'checkout' ? (
              <CheckoutPanel cart={cart} store={store} zones={zones} fulfillmentMode={fulfillmentMode} onFulfillmentModeChange={mode => { hasSelectedModeRef.current = true; setFulfillmentMode(mode); setAddressError(null); }} zoneId={zoneId} onZoneIdChange={setZoneId} address={address} onAddressChange={val => { setAddress(val); if (addressError && val.trim()) setAddressError(null); }} addressError={addressError} customerPhone={customerPhone} onCustomerPhoneChange={val => { setCustomerPhone(val); if (phoneError && val.replace(/[^\p{Decimal_Number}]/gu, '').length >= 7) setPhoneError(null); }} phoneError={phoneError} submitting={submitting} hasUnavailableItems={hasUnavailableItems} isAr={isAr} locale={locale} onSubmit={handleCheckout} />
            ) : (
              <Card className="rf-cart-summary border-border bg-card">
                <CardHeader className="border-b border-border/70"><CardTitle>{isAr ? 'ملخص الطلب' : 'Order summary'}</CardTitle></CardHeader>
                <CardContent className="space-y-4 pt-4">
                  <div className="flex justify-between gap-4 text-sm"><span className="text-muted-foreground">{isAr ? 'المجموع الفرعي' : 'Subtotal'}</span><strong className="tabular-nums">{cart ? formatMoneyAmount(cart.subtotal, locale, cart.currencyCode) : '—'}</strong></div>
                  <div className="flex justify-between gap-4 text-sm"><span className="text-muted-foreground">{isAr ? 'التوصيل' : 'Shipping'}</span><span className="text-muted-foreground">{isAr ? 'يُحسب عند إتمام الطلب' : 'Calculated at checkout'}</span></div>
                  <div className="rf-cart-summary__total flex justify-between gap-4 border-t border-border pt-4"><span>{isAr ? 'الإجمالي التقديري' : 'Estimated Total'}</span><strong className="tabular-nums">{cart ? formatMoneyAmount(cart.subtotal, locale, cart.currencyCode) : '—'}</strong></div>
                  <Button type="button" className="h-12 w-full gap-2" disabled={!cart || cart.items.length === 0 || hasUnavailableItems} onClick={() => onNavigate(`/s/${encodeURIComponent(slug)}/checkout`)}>{isAr ? 'الانتقال لإتمام الطلب' : 'Proceed to checkout'}<ArrowLeft className="size-4 rtl:rotate-180" /></Button>
                  <p className="text-xs leading-6 text-muted-foreground">{isAr ? 'الدفع عند الاستلام (COD). يحدد الخادم الإجمالي النهائي بعد إدخال تفاصيل التوصيل أو الاستلام.' : 'Cash on Delivery (COD). The server determines the final total after delivery or pickup details are provided.'}</p>
                </CardContent>
              </Card>
            )}
          </section>
        </div>
        </>
      )}
    </main>
  );
}
