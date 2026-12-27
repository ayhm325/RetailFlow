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
import { Alert, AlertDescription } from '@/components/ui/alert';
import { Button } from '@/components/ui/button';
import { Card, CardContent, CardDescription, CardHeader, CardTitle } from '@/components/ui/card';
import { Separator } from '@/components/ui/separator';
import { Skeleton } from '@/components/ui/skeleton';
import { useAppPreferences } from '@/lib/app-preferences';
import { formatMoneyAmount, formatNumber } from '@/lib/format';
import { readProductImageCache } from '@/features/catalog';
import { notifyCartUpdated } from '@/state/store-events';
import {
  completeCheckoutOperation,
  isPendingCheckoutExpired,
  loadPendingCheckoutOperation,
  persistOrReusePendingCheckoutOperation,
  releaseRejectedCheckoutOperation,
  type PendingCheckoutLoadResult,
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
  const [pendingStateByScope, setPendingStateByScope] = useState<{
    scopeKey: string | null;
    result: PendingCheckoutLoadResult;
  }>(() => ({
    scopeKey: checkoutScopeKey,
    result: checkoutScopeKey ? loadPendingCheckoutOperation(checkoutScopeKey) : { status: 'none' },
  }));

  const currentPendingState: PendingCheckoutLoadResult =
    pendingStateByScope.scopeKey === checkoutScopeKey
      ? pendingStateByScope.result
      : checkoutScopeKey
        ? loadPendingCheckoutOperation(checkoutScopeKey)
        : { status: 'none' };

  const pendingOperation =
    currentPendingState.status === 'pending' ? currentPendingState.operation : null;
  const pendingOperationExpired = pendingOperation ? isPendingCheckoutExpired(pendingOperation) : false;
  const hasCorruptedPending = currentPendingState.status === 'corrupted';
  const hasStorageUnavailable = currentPendingState.status === 'storage_unavailable';
  const [cleanupFailurePending, setCleanupFailurePending] = useState(false);
  const [safeToRetryKey, setSafeToRetryKey] = useState<string | null>(null);
  const hasUnresolvedCheckout =
    Boolean(pendingOperation) || hasCorruptedPending || hasStorageUnavailable || cleanupFailurePending;
  const isSafeToRetryExpired =
    Boolean(pendingOperation && pendingOperationExpired && safeToRetryKey === pendingOperation.idempotencyKey);

  const setPendingState = (result: PendingCheckoutLoadResult) => {
    setPendingStateByScope({ scopeKey: checkoutScopeKey, result });
  };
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
    if (!cart || hasUnresolvedCheckout || nextQuantity < 1 || !Number.isInteger(nextQuantity)) return;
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
    if (hasUnresolvedCheckout) return;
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
    if (hasUnresolvedCheckout) return;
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

  const resolveExpiredOperationOnServer = async (operation: PendingCheckoutOperation) => {
    if (!checkoutScopeKey || submittingRef.current) return;
    submittingRef.current = true;
    setSubmitting(true);
    setError(null);
    setFeedback(null);
    try {
      const resolved = await customerApi.resolveCheckout(slug, operation.idempotencyKey);
      if (resolved.status === 1 && resolved.order) {
        const cleaned = completeCheckoutOperation(checkoutScopeKey);
        if (cleaned) {
          setPendingState({ status: 'none' });
          setCleanupFailurePending(false);
          setSafeToRetryKey(null);
        } else {
          setCleanupFailurePending(true);
        }
        notifyCartUpdated(slug);
        onNavigate(`/s/${encodeURIComponent(slug)}/orders/${encodeURIComponent(resolved.order.id)}?confirmed=1`);
        return;
      }
      if (resolved.status === 3) {
        const cleaned = completeCheckoutOperation(checkoutScopeKey);
        if (cleaned) {
          setPendingState({ status: 'none' });
          setCleanupFailurePending(false);
          setSafeToRetryKey(null);
          setFeedback(
            isAr
              ? 'تأكد عدم تسجيل الطلب السابق؛ يمكنك الآن تعديل السلة وإجراء طلب جديد بأمان.'
              : 'Confirmed that the previous checkout did not commit. You may safely place a new order.'
          );
          setReloadTick(t => t + 1);
        } else {
          setCleanupFailurePending(true);
          setError(
            isAr
              ? 'تأكد عدم تسجيل الطلب السابق، لكن تعذّر مسح سجل الجلسة محلياً. أعد محاولة المسح قبل بدء طلب جديد.'
              : 'The previous attempt did not commit, but clearing local session storage failed. Retry cleanup before starting a new order.'
          );
        }
        return;
      }
      if (resolved.status === 5) {
        setSafeToRetryKey(operation.idempotencyKey);
        setFeedback(
          isAr
            ? 'انتهت مهلة المعالجة السابقة دون تسجيل طلب. يمكنك إعادة إرسال نفس العملية المحفوظة بأمان دون إنشاء طلب مكرر.'
            : 'The previous attempt lease expired without committing an order. It is safe to retry the exact same saved operation.'
        );
        return;
      }
      if (resolved.status === 2) {
        setError(
          isAr
            ? 'لا تزال عملية إتمام الطلب السابقة قيد المعالجة لدى الخادم. يرجى الانتظار والمحاولة مجدداً دون بدء طلب جديد.'
            : 'The previous checkout operation is still in progress on the server. Please wait and check again without starting a new order.'
        );
        return;
      }
      setError(
        isAr
          ? 'لم يتمكّن الخادم من إثبات مصير هذه العملية التاريخية بشكل قاطع. يرجى مراجعة صفحة طلباتي أو التواصل مع الدعم دون إنشاء طلب مكرر.'
          : 'The server could not definitively prove the outcome of this historical operation. Please check My Orders or contact support before placing another order.'
      );
    } catch (err) {
      setError(err as ApiError);
    } finally {
      submittingRef.current = false;
      setSubmitting(false);
    }
  };

  const handleRetryCleanup = () => {
    if (!checkoutScopeKey) return;
    const cleaned = completeCheckoutOperation(checkoutScopeKey);
    if (cleaned) {
      setPendingState({ status: 'none' });
      setCleanupFailurePending(false);
      setSafeToRetryKey(null);
      setError(null);
      setFeedback(
        isAr
          ? 'تم مسح سجل الاستعادة المحلي بنجاح.'
          : 'Local recovery record cleared successfully.'
      );
      setReloadTick(t => t + 1);
    } else {
      setCleanupFailurePending(true);
    }
  };

  const executeCheckoutOperation = async (operation: PendingCheckoutOperation, bypassExpiryCheck = false) => {
    if (!checkoutScopeKey || submittingRef.current) return;
    if (isPendingCheckoutExpired(operation) && !bypassExpiryCheck) {
      await resolveExpiredOperationOnServer(operation);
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
      const cleaned = completeCheckoutOperation(checkoutScopeKey);
      if (cleaned) {
        setPendingState({ status: 'none' });
        setCleanupFailurePending(false);
        setSafeToRetryKey(null);
      } else {
        setCleanupFailurePending(true);
      }
      notifyCartUpdated(slug);
      onNavigate(`/s/${encodeURIComponent(slug)}/orders/${encodeURIComponent(created.id)}?confirmed=1`);
    } catch (err) {
      setError(err as ApiError);
      const released = releaseRejectedCheckoutOperation(checkoutScopeKey, err);
      if (released) {
        setPendingState({ status: 'none' });
        setCleanupFailurePending(false);
        setSafeToRetryKey(null);
        setReloadTick(t => t + 1);
      } else if (
        !(err instanceof Error && err.name === 'ApiError' && (err as ApiError).status >= 500) &&
        err instanceof Error &&
        err.name === 'ApiError' &&
        (err as ApiError).status !== 0 &&
        (err as ApiError).status !== 401 &&
        (err as ApiError).status !== 403 &&
        (err as ApiError).status !== 408 &&
        (err as ApiError).status !== 429 &&
        (err as ApiError).code !== 'checkout_concurrent_in_flight'
      ) {
        setCleanupFailurePending(true);
      }
    } finally {
      submittingRef.current = false;
      setSubmitting(false);
    }
  };

  const handleCheckout = async (e: FormEvent) => {
    e.preventDefault();
    if (submittingRef.current || submitting || !checkoutScopeKey) return;

    const latestState = loadPendingCheckoutOperation(checkoutScopeKey);
    if (latestState.status === 'pending') {
      setPendingState(latestState);
      await executeCheckoutOperation(
        latestState.operation,
        safeToRetryKey === latestState.operation.idempotencyKey
      );
      return;
    }
    if (latestState.status === 'corrupted') {
      setPendingState(latestState);
      setError(
        isAr
          ? 'تم اكتشاف بيانات غير صالحة لمحاولة إتمام طلب سابقة. تم إيقاف إنشاء طلب جديد لمنع التكرار؛ يرجى مراجعة صفحة طلباتي أولاً.'
          : 'Corrupted recovery data was detected for a previous checkout attempt. New checkouts are blocked to prevent duplicates; please check My Orders first.'
      );
      return;
    }
    if (latestState.status === 'storage_unavailable') {
      setPendingState(latestState);
      setError(
        isAr
          ? 'تعذّر حفظ بيانات استعادة الطلب في هذا المتصفح، لذلك لم يتم إرسال الطلب حفاظاً على سلامتك من التكرار. فعّل تخزين الجلسة وأعد المحاولة.'
          : 'Could not durably save checkout recovery state in this browser, so your order was not sent to prevent duplicates. Enable session storage and try again.'
      );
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

    const persisted = persistOrReusePendingCheckoutOperation(checkoutScopeKey, {
      fulfillmentMode,
      deliveryZoneId: fulfillmentMode === FulfillmentMode.Delivery ? zoneId : null,
      deliveryAddress: fulfillmentMode === FulfillmentMode.Delivery ? address.trim() : null,
      customerPhone: customerPhone.trim(),
    });
    if (!persisted.ok) {
      setPendingState(
        persisted.reason === 'corrupted'
          ? { status: 'corrupted' }
          : { status: 'storage_unavailable' }
      );
      setError(
        isAr
          ? 'تعذّر حفظ بيانات استعادة الطلب في هذا المتصفح، لذلك لم يتم إرسال الطلب حفاظاً على سلامتك من التكرار.'
          : 'Could not durably save checkout recovery state in this browser, so your order was not sent to prevent duplicates.'
      );
      return;
    }
    setPendingState({ status: 'pending', operation: persisted.operation });
    await executeCheckoutOperation(persisted.operation);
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
        <Alert variant="success" role="status">
          <CheckCircle2 className="size-4 shrink-0" aria-hidden="true" />
          <AlertDescription className="font-semibold text-ok-ink">{feedback}</AlertDescription>
        </Alert>
      )}

      {loading ? (
        <div className="grid grid-cols-1 gap-6 lg:grid-cols-12 lg:items-start">
          <Card className="border-border bg-card lg:col-span-7">
            <CardHeader className="border-b border-border/70 pb-4">
              <Skeleton className="h-5 w-36" />
              <Skeleton className="h-4 w-20" />
            </CardHeader>
            <CardContent className="space-y-4 pt-4">
              <div className="flex items-center gap-4">
                <Skeleton className="size-20 shrink-0 rounded-[var(--radius-control)]" />
                <div className="flex-1 space-y-2">
                  <Skeleton className="h-4 w-3/4" />
                  <Skeleton className="h-3.5 w-1/3" />
                </div>
                <Skeleton className="h-9 w-24 shrink-0" />
              </div>
              <Separator />
              <div className="flex items-center gap-4">
                <Skeleton className="size-20 shrink-0 rounded-[var(--radius-control)]" />
                <div className="flex-1 space-y-2">
                  <Skeleton className="h-4 w-2/3" />
                  <Skeleton className="h-3.5 w-1/4" />
                </div>
                <Skeleton className="h-9 w-24 shrink-0" />
              </div>
            </CardContent>
          </Card>
          <Card className="border-border bg-card lg:col-span-5">
            <CardHeader className="border-b border-border/70 pb-4">
              <Skeleton className="h-5 w-32" />
            </CardHeader>
            <CardContent className="space-y-4 pt-4">
              <div className="flex justify-between">
                <Skeleton className="h-4 w-24" />
                <Skeleton className="h-4 w-20" />
              </div>
              <div className="flex justify-between">
                <Skeleton className="h-4 w-20" />
                <Skeleton className="h-4 w-28" />
              </div>
              <Separator />
              <div className="flex justify-between">
                <Skeleton className="h-5 w-28" />
                <Skeleton className="h-5 w-24" />
              </div>
              <Skeleton className="h-11 w-full" />
            </CardContent>
          </Card>
        </div>
      ) : isEmpty && hasCorruptedPending ? (
        <Card className="border-destructive/30 bg-card" role="alert">
          <CardHeader>
            <div className="flex items-center gap-2 text-destructive">
              <AlertTriangle className="size-5 shrink-0" aria-hidden="true" />
              <CardTitle>
                {isAr
                  ? 'تعذّر التحقق من محاولة إتمام الطلب السابقة'
                  : 'Previous Checkout Recovery Blocked'}
              </CardTitle>
            </div>
            <CardDescription>
              {isAr
                ? 'تم العثور على سجل استعادة غير صالح في تخزين الجلسة. تم إيقاف بدء طلب جديد تلقائياً لمنع التكرار؛ يرجى مراجعة صفحة طلباتي أولاً.'
                : 'A corrupted recovery record was found in session storage. Starting a new checkout is blocked to prevent duplicate orders; please check My Orders first.'}
            </CardDescription>
          </CardHeader>
          <CardContent className="flex flex-wrap gap-3">
            <Button
              type="button"
              variant="outline"
              onClick={() => onNavigate(`/s/${encodeURIComponent(slug)}/orders`)}
            >
              {isAr ? 'عرض طلباتي' : 'View My Orders'}
            </Button>
          </CardContent>
        </Card>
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
            {!pendingOperationExpired || isSafeToRetryExpired ? (
              <Button
                type="button"
                disabled={submitting || cleanupFailurePending}
                onClick={() => void executeCheckoutOperation(pendingOperation, isSafeToRetryExpired)}
              >
                {submitting
                  ? (isAr ? 'جارٍ التحقق...' : 'Checking Order...')
                  : (isAr ? 'إعادة المحاولة واستعادة الطلب' : 'Retry / Recover Order Status')}
              </Button>
            ) : (
              <Button
                type="button"
                variant="outline"
                disabled={submitting || cleanupFailurePending}
                onClick={() => void resolveExpiredOperationOnServer(pendingOperation)}
              >
                {submitting
                  ? (isAr ? 'جارٍ التحقق...' : 'Checking Server...')
                  : (isAr ? 'التحقق من حالة الطلب لدى الخادم' : 'Check Order Status on Server')}
              </Button>
            )}
            {cleanupFailurePending && (
              <Button type="button" size="sm" variant="outline" onClick={handleRetryCleanup}>
                {isAr ? 'إعادة محاولة المسح' : 'Retry Cleanup'}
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
              <Alert variant="warning">
                <AlertTriangle className="size-4 shrink-0" aria-hidden="true" />
                <AlertDescription className="text-warn-ink">
                  {isAr
                    ? 'تحتوي سلتك على منتجات غير متوفرة حالياً. يرجى حذفها قبل إتمام الطلب.'
                    : 'Your cart contains unavailable items. Please remove them before placing your order.'}
                </AlertDescription>
              </Alert>
            )}

            <Card className="border-border bg-card">
              <CardHeader className="flex-row items-center justify-between border-b border-border/70 pb-4">
                <div>
                  <CardTitle asChild className="text-lg font-bold text-foreground">
                    <h2>{isAr ? 'محتويات السلة' : 'Cart Contents'}</h2>
                  </CardTitle>
                  <CardDescription className="tabular-nums">{cart ? `${formatNumber(cart.items.length, locale)} ${isAr ? 'عناصر' : 'items'}` : ''}</CardDescription>
                </div>
                {cart && cart.items.length > 0 && (
                  <Button type="button" size="sm" variant="ghost" disabled={clearing || busyItemId !== null || hasUnresolvedCheckout} onClick={handleClearCart} className="text-foreground hover:text-destructive">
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
                      disabled={clearing || submitting || step === 'checkout' || hasUnresolvedCheckout}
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

          <section aria-label={step === 'cart' ? (isAr ? 'ملخص السلة' : 'Cart summary') : (isAr ? 'نموذج إتمام الطلب' : 'Checkout form')} className="rf-checkout-panel-shell min-w-0 lg:sticky lg:top-24 lg:col-span-5">
            {(hasCorruptedPending || hasStorageUnavailable || cleanupFailurePending) && !pendingOperation && (
              <div role="alert" className="mb-3 flex flex-wrap items-start justify-between gap-2.5 rounded-[var(--radius-control)] border border-destructive/30 bg-destructive/5 px-4 py-3 text-sm text-destructive">
                <div className="flex items-start gap-2.5">
                  <AlertTriangle className="mt-0.5 size-4 shrink-0" aria-hidden="true" />
                  <span>
                    {hasCorruptedPending
                      ? (isAr
                          ? 'بيانات استعادة الطلب السابق غير صالحة. تم قفل السلة وإيقاف إتمام طلب جديد لمنع التكرار؛ يرجى مراجعة صفحة طلباتي.'
                          : 'Recovery data for a previous checkout is corrupted. Cart edits and new checkouts are blocked to prevent duplicates; please check My Orders.')
                      : cleanupFailurePending
                        ? (isAr
                            ? 'تعذّر مسح سجل العملية المحلية بعد حسم نتيجتها. أعد المحاولة قبل بدء طلب جديد.'
                            : 'Failed to clear local recovery storage after resolving the previous attempt. Retry cleanup before placing a new order.')
                        : (isAr
                            ? 'تخزين الجلسة غير متاح في المتصفح؛ تم قفل السلة وإيقاف إتمام الطلب حتى يتوفر تخزين آمن لاستعادة العملية.'
                            : 'Browser session storage is unavailable; cart edits and checkout are locked until durable recovery storage is available.')}
                  </span>
                </div>
                {cleanupFailurePending && (
                  <Button type="button" size="sm" variant="outline" onClick={handleRetryCleanup}>
                    {isAr ? 'إعادة محاولة المسح' : 'Retry Cleanup'}
                  </Button>
                )}
                {hasStorageUnavailable && checkoutScopeKey && (
                  <Button
                    type="button"
                    size="sm"
                    variant="outline"
                    onClick={() => {
                      const next = loadPendingCheckoutOperation(checkoutScopeKey);
                      setPendingState(next);
                      if (next.status === 'none') {
                        setError(null);
                      }
                    }}
                  >
                    {isAr ? 'إعادة فحص التخزين' : 'Re-check Storage'}
                  </Button>
                )}
              </div>
            )}
            {pendingOperation && (
              <div role="status" aria-live="polite" className="mb-3 flex flex-wrap items-start justify-between gap-2.5 rounded-[var(--radius-control)] border border-warn-ink/30 bg-warn-bg px-4 py-3 text-sm text-warn-ink">
                <div className="flex items-start gap-2.5">
                  <AlertTriangle className="mt-0.5 size-4 shrink-0" aria-hidden="true" />
                  <span>
                    {pendingOperationExpired
                      ? (isAr
                          ? 'انتهت نافذة الاستعادة المحلية الآمنة للمحاولة السابقة. تحقّق من حالتها لدى الخادم قبل بدء أي طلب جديد.'
                          : 'The conservative local retry window has elapsed. Check order status on the server before starting any new order.')
                      : (isAr
                          ? 'نتيجة المحاولة السابقة غير مؤكدة. تم قفل السلة وبيانات الطلب، وسيتم إعادة إرسال نفس التفاصيل المحفوظة لمنع تكرار الطلب.'
                          : 'The outcome of your previous checkout attempt is unconfirmed. Cart and form edits are locked, and retrying will replay the exact saved request to prevent duplicate orders.')}
                  </span>
                </div>
                {cleanupFailurePending && (
                  <Button type="button" size="sm" variant="outline" onClick={handleRetryCleanup}>
                    {isAr ? 'إعادة محاولة المسح' : 'Retry Cleanup'}
                  </Button>
                )}
                {pendingOperationExpired && !isSafeToRetryExpired && (
                  <Button
                    type="button"
                    size="sm"
                    variant="outline"
                    disabled={submitting}
                    onClick={() => void resolveExpiredOperationOnServer(pendingOperation)}
                  >
                    {submitting
                      ? (isAr ? 'جارٍ التحقق...' : 'Checking Server...')
                      : (isAr ? 'التحقق من حالة الطلب لدى الخادم' : 'Check Order Status on Server')}
                  </Button>
                )}
                {isSafeToRetryExpired && (
                  <Button
                    type="button"
                    size="sm"
                    variant="outline"
                    disabled={submitting}
                    onClick={() => void executeCheckoutOperation(pendingOperation, true)}
                  >
                    {submitting
                      ? (isAr ? 'جارٍ الإرسال...' : 'Retrying...')
                      : (isAr ? 'إعادة إرسال العملية المحفوظة' : 'Retry Saved Operation')}
                  </Button>
                )}
              </div>
            )}
            {step === 'checkout' ? (
              <CheckoutPanel
                cart={cart}
                store={store}
                zones={zones}
                fulfillmentMode={pendingOperation ? pendingOperation.payload.fulfillmentMode : fulfillmentMode}
                onFulfillmentModeChange={mode => { hasSelectedModeRef.current = true; setFulfillmentMode(mode); setAddressError(null); }}
                zoneId={pendingOperation ? (pendingOperation.payload.deliveryZoneId ?? '') : zoneId}
                onZoneIdChange={setZoneId}
                address={pendingOperation ? (pendingOperation.payload.deliveryAddress ?? '') : address}
                onAddressChange={val => { setAddress(val); if (addressError && val.trim()) setAddressError(null); }}
                addressError={addressError}
                customerPhone={pendingOperation ? (pendingOperation.payload.customerPhone ?? '') : customerPhone}
                onCustomerPhoneChange={val => { setCustomerPhone(val); if (phoneError && val.replace(/[^\p{Decimal_Number}]/gu, '').length >= 7) setPhoneError(null); }}
                phoneError={phoneError}
                submitting={submitting}
                locked={hasUnresolvedCheckout}
                submitDisabled={
                  hasCorruptedPending ||
                  hasStorageUnavailable ||
                  cleanupFailurePending ||
                  (pendingOperationExpired && !isSafeToRetryExpired)
                }
                hasUnavailableItems={hasUnavailableItems}
                isAr={isAr}
                locale={locale}
                onSubmit={handleCheckout}
              />
            ) : (
              <Card className="rf-cart-summary border-border bg-card">
                <CardHeader className="border-b border-border/70 pb-4">
                  <CardTitle asChild>
                    <h2>{isAr ? 'ملخص الطلب' : 'Order summary'}</h2>
                  </CardTitle>
                </CardHeader>
                <CardContent className="space-y-4 pt-4">
                  <div className="flex justify-between gap-4 text-sm"><span className="text-muted-foreground">{isAr ? 'المجموع الفرعي' : 'Subtotal'}</span><strong className="tabular-nums">{cart ? formatMoneyAmount(cart.subtotal, locale, cart.currencyCode) : '—'}</strong></div>
                  <div className="flex justify-between gap-4 text-sm"><span className="text-muted-foreground">{isAr ? 'التوصيل' : 'Shipping'}</span><span className="text-muted-foreground">{isAr ? 'يُحسب عند إتمام الطلب' : 'Calculated at checkout'}</span></div>
                  <Separator />
                  <div className="rf-cart-summary__total flex justify-between gap-4"><span>{isAr ? 'الإجمالي التقديري' : 'Estimated Total'}</span><strong className="tabular-nums">{cart ? formatMoneyAmount(cart.subtotal, locale, cart.currencyCode) : '—'}</strong></div>
                  <Button type="button" size="lg" className="h-11 w-full gap-2" disabled={!cart || cart.items.length === 0 || hasUnavailableItems} onClick={() => onNavigate(`/s/${encodeURIComponent(slug)}/checkout`)}>{isAr ? 'الانتقال لإتمام الطلب' : 'Proceed to checkout'}<ArrowLeft className="size-4 rtl:rotate-180" /></Button>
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
