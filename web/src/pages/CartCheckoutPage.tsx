import { useEffect, useState, type FormEvent } from 'react';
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
import { CartEmptyState } from '@/components/cart/CartEmptyState';
import { CartItemRow } from '@/components/cart/CartItemRow';
import { CheckoutPanel } from '@/components/cart/CheckoutPanel';
import { ApiErrorBanner } from '@/components/shared/ApiErrorBanner';
import { Button } from '@/components/ui/button';
import { Card, CardContent, CardDescription, CardHeader, CardTitle } from '@/components/ui/card';
import { Skeleton } from '@/components/ui/skeleton';
import { useAppPreferences } from '@/lib/app-preferences';
import { formatNumber } from '@/lib/format';

interface CartCheckoutPageProps {
  slug: string;
  store?: PublicStoreIdentityDto | null;
  user: AuthenticatedUserDto | null;
  onNavigate: (to: string) => void;
}

export function CartCheckoutPage({ slug, store, user, onNavigate }: CartCheckoutPageProps) {
  const { isAr, locale } = useAppPreferences();
  const [cart, setCart] = useState<CartDto | null>(null);
  const [zones, setZones] = useState<PublicDeliveryZoneDto[]>([]);
  const [fulfillmentMode, setFulfillmentMode] = useState<FulfillmentMode>(FulfillmentMode.Delivery);
  const [zoneId, setZoneId] = useState<string>('');
  const [address, setAddress] = useState('');
  const [addressError, setAddressError] = useState<string | null>(null);
  const [loading, setLoading] = useState(Boolean(user));
  const [submitting, setSubmitting] = useState(false);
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
      .then(([c, z]) => {
        if (controller.signal.aborted) return;
        setCart(c);
        setZones(z.zones);
        setZoneId(prev => prev || z.zones[0]?.id || '');
        if (z.zones.length === 0 && store?.pickupEnabled) {
          setFulfillmentMode(FulfillmentMode.Pickup);
        }
      })
      .catch(err => {
        if (!controller.signal.aborted) setError(err as ApiError);
      })
      .finally(() => {
        if (!controller.signal.aborted) setLoading(false);
      });
    return () => controller.abort();
  }, [slug, user, reloadTick, store?.pickupEnabled]);

  if (!user) {
    return (
      <main className="mx-auto max-w-2xl px-4 py-8 sm:px-6">
        <Card className="border-border bg-card">
          <CardHeader>
            <CardTitle>{isAr ? 'سلة التسوق' : 'Shopping Cart'}</CardTitle>
            <CardDescription>
              {isAr ? 'سجّل الدخول لعرض سلتك وإتمام الطلب.' : 'Sign in to view your cart and checkout.'}
            </CardDescription>
          </CardHeader>
          <CardContent className="flex flex-wrap gap-3">
            <Button onClick={() => onNavigate(`/s/${encodeURIComponent(slug)}/auth`)}>
              {isAr ? 'تسجيل الدخول' : 'Sign In'}
            </Button>
            <Button variant="outline" onClick={() => onNavigate(`/s/${encodeURIComponent(slug)}`)}>
              {isAr ? 'العودة إلى المتجر' : 'Back to Storefront'}
            </Button>
          </CardContent>
        </Card>
      </main>
    );
  }

  const hasUnavailableItems = Boolean(cart?.items.some(i => !i.isAvailable));
  const deliveryAvailable = (store?.deliveryEnabled ?? true) && zones.length > 0;

  const handleUpdateQuantity = async (productId: string, nextQuantity: number) => {
    if (!cart || nextQuantity < 1 || !Number.isInteger(nextQuantity)) return;
    setBusyItemId(productId);
    setError(null);
    setFeedback(null);
    try {
      const updated = await customerApi.upsertCartItem(
        slug,
        { productId, quantity: nextQuantity },
        cart.version
      );
      setCart(updated);
      setFeedback(isAr ? 'تم تحديث الكمية.' : 'Quantity updated.');
    } catch (err) {
      setError(err as ApiError);
      setReloadTick(t => t + 1);
    } finally {
      setBusyItemId(null);
    }
  };

  const handleRemoveItem = async (productId: string) => {
    setBusyItemId(productId);
    setError(null);
    setFeedback(null);
    try {
      const updated = await customerApi.removeCartItem(slug, productId);
      setCart(updated);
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
      setReloadTick(t => t + 1);
      setFeedback(isAr ? 'تم إفراغ السلة.' : 'Cart cleared.');
    } catch (err) {
      setError(err as ApiError);
    } finally {
      setClearing(false);
    }
  };

  const handleCheckout = async (e: FormEvent) => {
    e.preventDefault();
    if (submitting || !cart || cart.items.length === 0 || hasUnavailableItems) return;
    if (fulfillmentMode === FulfillmentMode.Delivery && (!deliveryAvailable || !zoneId || !address.trim())) {
      const msg = isAr
        ? 'اختر منطقة توصيل صالحة وأدخل العنوان الكامل.'
        : 'Select an active delivery zone and enter a delivery address.';
      setAddressError(msg);
      return;
    }
    setAddressError(null);
    setSubmitting(true);
    setError(null);
    setFeedback(null);
    try {
      const idempotencyKey = crypto.randomUUID();
      const created = await customerApi.checkout(
        slug,
        {
          fulfillmentMode,
          deliveryZoneId: fulfillmentMode === FulfillmentMode.Delivery ? zoneId : null,
          deliveryAddress: fulfillmentMode === FulfillmentMode.Delivery ? address.trim() : null,
        },
        idempotencyKey
      );
      onNavigate(`/s/${encodeURIComponent(slug)}/orders/${encodeURIComponent(created.id)}?confirmed=1`);
    } catch (err) {
      setError(err as ApiError);
      setReloadTick(t => t + 1);
    } finally {
      setSubmitting(false);
    }
  };

  const totalUnits = cart ? cart.items.reduce((acc, i) => acc + i.quantity, 0) : 0;
  const isEmpty = !loading && (!cart || cart.items.length === 0);

  return (
    <main className="mx-auto max-w-7xl space-y-6 px-4 py-6 sm:px-6 sm:py-8">
      <div className="flex flex-wrap items-center justify-between gap-3 border-b border-border/80 pb-4">
        <div className="space-y-1">
          <h1 className="text-2xl font-bold tracking-tight text-foreground sm:text-3xl">
            {isAr ? 'سلة التسوق وإتمام الطلب' : 'Shopping Cart & Checkout'}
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
      {error && (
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
      ) : isEmpty ? (
        <CartEmptyState
          isAr={isAr}
          onBackToStorefront={() => onNavigate(`/s/${encodeURIComponent(slug)}`)}
        />
      ) : (
        <div className="grid grid-cols-1 gap-6 lg:grid-cols-12 lg:items-start">
          <section
            aria-label={isAr ? 'عناصر السلة' : 'Cart items'}
            className="space-y-4 lg:col-span-7"
          >
            {hasUnavailableItems && (
              <div
                role="alert"
                className="flex items-start gap-2.5 rounded-[var(--radius-control)] border border-warn-ink/30 bg-warn-bg px-4 py-3 text-sm text-warn-ink"
              >
                <AlertTriangle className="mt-0.5 size-4 shrink-0" aria-hidden="true" />
                <span>
                  {isAr
                    ? 'تحتوي سلتك على منتجات غير متوفرة حالياً. يرجى حذفها قبل إتمام الطلب.'
                    : 'Your cart contains unavailable items. Please remove them before placing your order.'}
                </span>
              </div>
            )}

            <Card className="border-border bg-card">
              <CardHeader className="flex-row items-center justify-between border-b border-border/70 pb-4">
                <div>
                  <CardTitle className="text-lg font-bold text-foreground">
                    {isAr ? 'محتويات السلة' : 'Cart Contents'}
                  </CardTitle>
                  <CardDescription className="tabular-nums">
                    {cart
                      ? `${formatNumber(cart.items.length, locale)} ${isAr ? 'عناصر' : 'items'}`
                      : ''}
                  </CardDescription>
                </div>

                {cart && cart.items.length > 0 && (
                  <Button
                    type="button"
                    size="sm"
                    variant="ghost"
                    disabled={clearing || busyItemId !== null}
                    onClick={handleClearCart}
                    className="text-muted-foreground hover:text-destructive"
                  >
                    {clearing
                      ? isAr
                        ? 'جارٍ الإفراغ...'
                        : 'Clearing...'
                      : isAr
                        ? 'إفراغ السلة'
                        : 'Clear Cart'}
                  </Button>
                )}
              </CardHeader>

              <CardContent className="divide-y divide-border/70 pt-4">
                {cart?.items.map(item => (
                  <CartItemRow
                    key={item.productId}
                    item={item}
                    currencyCode={cart.currencyCode}
                    isAr={isAr}
                    locale={locale}
                    isBusy={busyItemId === item.productId}
                    disabled={clearing || submitting}
                    onUpdateQuantity={handleUpdateQuantity}
                    onRemove={handleRemoveItem}
                  />
                ))}
              </CardContent>
            </Card>
          </section>

          <section
            aria-label={isAr ? 'نموذج إتمام الطلب' : 'Checkout form'}
            className="lg:col-span-5"
          >
            <CheckoutPanel
              cart={cart}
              store={store}
              zones={zones}
              fulfillmentMode={fulfillmentMode}
              onFulfillmentModeChange={mode => {
                setFulfillmentMode(mode);
                setAddressError(null);
              }}
              zoneId={zoneId}
              onZoneIdChange={setZoneId}
              address={address}
              onAddressChange={val => {
                setAddress(val);
                if (addressError && val.trim()) {
                  setAddressError(null);
                }
              }}
              addressError={addressError}
              submitting={submitting}
              hasUnavailableItems={hasUnavailableItems}
              isAr={isAr}
              locale={locale}
              onSubmit={handleCheckout}
            />
          </section>
        </div>
      )}
    </main>
  );
}
