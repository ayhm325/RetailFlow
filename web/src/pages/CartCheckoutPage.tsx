import { useEffect, useState, type FormEvent } from 'react';
import { AlertTriangle, MapPin, RotateCcw, ShoppingBag, Trash2 } from 'lucide-react';
import type { ApiError } from '@/api/client';
import {
  FulfillmentMode,
  type AuthenticatedUserDto,
  type CartDto,
  type PublicDeliveryZoneDto,
  type PublicStoreIdentityDto,
} from '@/api/contracts';
import { customerApi, storePublicApi } from '@/api/endpoints';
import { ApiErrorBanner } from '@/components/shared/ApiErrorBanner';
import { Badge } from '@/components/ui/badge';
import { Button } from '@/components/ui/button';
import { Card, CardContent, CardDescription, CardHeader, CardTitle } from '@/components/ui/card';
import { Label } from '@/components/ui/label';
import { NumericInput } from '@/components/ui/numeric-input';
import {
  Select,
  SelectContent,
  SelectItem,
  SelectTrigger,
  SelectValue,
} from '@/components/ui/select';
import {
  Table,
  TableBody,
  TableCell,
  TableHead,
  TableHeader,
  TableRow,
} from '@/components/ui/table';
import { Textarea } from '@/components/ui/textarea';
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
  const [loading, setLoading] = useState(Boolean(user));
  const [submitting, setSubmitting] = useState(false);
  const [busyItemId, setBusyItemId] = useState<string | null>(null);
  const [clearing, setClearing] = useState(false);
  const [error, setError] = useState<ApiError | string | null>(null);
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
      <main className="mx-auto max-w-2xl p-6">
        <Card>
          <CardHeader>
            <CardTitle>{isAr ? 'سلة التسوق' : 'Shopping Cart'}</CardTitle>
            <CardDescription>
              {isAr ? 'سجّل الدخول لعرض سلتك وإتمام الطلب.' : 'Sign in to view your cart and checkout.'}
            </CardDescription>
          </CardHeader>
          <CardContent>
            <Button onClick={() => onNavigate(`/s/${encodeURIComponent(slug)}/auth`)}>
              {isAr ? 'تسجيل الدخول' : 'Sign In'}
            </Button>
          </CardContent>
        </Card>
      </main>
    );
  }

  const hasUnavailableItems = Boolean(cart?.items.some(i => !i.isAvailable));
  const deliveryAvailable = (store?.deliveryEnabled ?? true) && zones.length > 0;
  const pickupAvailable = store?.pickupEnabled ?? true;
  const selectedZone = zones.find(z => z.id === zoneId) ?? null;
  const estimatedDeliveryFee =
    fulfillmentMode === FulfillmentMode.Delivery ? (selectedZone?.flatFee ?? 0) : 0;
  const estimatedTotal = cart ? cart.subtotal + estimatedDeliveryFee : 0;

  const handleCheckout = async (e: FormEvent) => {
    e.preventDefault();
    if (submitting || !cart || cart.items.length === 0 || hasUnavailableItems) return;
    if (fulfillmentMode === FulfillmentMode.Delivery && (!deliveryAvailable || !zoneId || !address.trim())) {
      setError(
        isAr
          ? 'اختر منطقة توصيل صالحة وأدخل العنوان الكامل.'
          : 'Select an active delivery zone and enter a delivery address.'
      );
      return;
    }
    setSubmitting(true);
    setError(null);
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

  return (
    <main className="mx-auto max-w-5xl space-y-6 p-4 sm:p-6">
      <ApiErrorBanner error={error} />
      {error && (
        <div>
          <Button
            size="sm"
            variant="outline"
            onClick={() => {
              setError(null);
              setReloadTick(t => t + 1);
            }}
          >
            <RotateCcw className="me-1.5 size-3.5" aria-hidden="true" />
            {isAr ? 'تحديث السلة' : 'Refresh Cart'}
          </Button>
        </div>
      )}

      <div className="grid grid-cols-1 gap-6 lg:grid-cols-3">
        <Card className="lg:col-span-2">
          <CardHeader className="flex-row items-center justify-between">
            <div>
              <CardTitle>{isAr ? 'سلة التسوق' : 'Shopping Cart'}</CardTitle>
              <CardDescription>
                {cart
                  ? `${formatNumber(cart.items.length, locale)} ${isAr ? 'عناصر' : 'items'}`
                  : ''}
              </CardDescription>
            </div>
            {cart && cart.items.length > 0 && (
              <Button
                size="sm"
                variant="ghost"
                disabled={clearing || busyItemId !== null}
                onClick={async () => {
                  setClearing(true);
                  setError(null);
                  try {
                    await customerApi.clearCart(slug);
                    setReloadTick(t => t + 1);
                  } catch (err) {
                    setError(err as ApiError);
                  } finally {
                    setClearing(false);
                  }
                }}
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
          <CardContent>
            {loading ? (
              <p className="text-sm text-muted-foreground">{isAr ? 'جارٍ التحميل...' : 'Loading...'}</p>
            ) : !cart || cart.items.length === 0 ? (
              <div className="flex flex-col items-center gap-3 py-8 text-center text-sm text-muted-foreground">
                <ShoppingBag className="size-8 opacity-75" aria-hidden="true" />
                <p>{isAr ? 'السلة فارغة حالياً.' : 'Your cart is currently empty.'}</p>
                <Button size="sm" variant="outline" onClick={() => onNavigate(`/s/${encodeURIComponent(slug)}`)}>
                  {isAr ? 'العودة إلى المتجر' : 'Back to Storefront'}
                </Button>
              </div>
            ) : (
              <Table>
                <TableHeader>
                  <TableRow>
                    <TableHead>{isAr ? 'المنتج' : 'Product'}</TableHead>
                    <TableHead>{isAr ? 'السعر' : 'Unit Price'}</TableHead>
                    <TableHead>{isAr ? 'الكمية' : 'Qty'}</TableHead>
                    <TableHead>{isAr ? 'المجموع' : 'Total'}</TableHead>
                    <TableHead />
                  </TableRow>
                </TableHeader>
                <TableBody>
                  {cart.items.map(item => (
                    <TableRow key={item.productId}>
                      <TableCell className="font-medium">
                        <div>{item.productName}</div>
                        {!item.isAvailable && (
                          <Badge variant="warning" className="mt-1 gap-1 text-[11px]">
                            <AlertTriangle className="size-3" aria-hidden="true" />
                            <span>{isAr ? 'غير متوفر حالياً' : 'Unavailable'}</span>
                          </Badge>
                        )}
                      </TableCell>
                      <TableCell>
                        {formatNumber(item.unitPrice, locale)} <bdi dir="ltr">{cart.currencyCode}</bdi>
                      </TableCell>
                      <TableCell className="w-28">
                        <NumericInput
                          allowDecimal={false}
                          disabled={busyItemId === item.productId || clearing}
                          value={String(item.quantity)}
                          aria-label={item.productName}
                          onValueChange={async val => {
                            const qty = Number.parseInt(val || '1', 10);
                            if (qty > 0) {
                              setBusyItemId(item.productId);
                              setError(null);
                              try {
                                const updated = await customerApi.upsertCartItem(
                                  slug,
                                  { productId: item.productId, quantity: qty },
                                  cart.version
                                );
                                setCart(updated);
                              } catch (err) {
                                setError(err as ApiError);
                                setReloadTick(t => t + 1);
                              } finally {
                                setBusyItemId(null);
                              }
                            }
                          }}
                        />
                      </TableCell>
                      <TableCell>
                        {formatNumber(item.lineTotal, locale)} <bdi dir="ltr">{cart.currencyCode}</bdi>
                      </TableCell>
                      <TableCell>
                        <Button
                          size="icon"
                          variant="ghost"
                          disabled={busyItemId === item.productId || clearing}
                          aria-label={isAr ? 'حذف' : 'Remove'}
                          onClick={async () => {
                            setBusyItemId(item.productId);
                            setError(null);
                            try {
                              const updated = await customerApi.removeCartItem(slug, item.productId);
                              setCart(updated);
                            } catch (err) {
                              setError(err as ApiError);
                            } finally {
                              setBusyItemId(null);
                            }
                          }}
                        >
                          <Trash2 className="size-4" aria-hidden="true" />
                        </Button>
                      </TableCell>
                    </TableRow>
                  ))}
                </TableBody>
              </Table>
            )}
          </CardContent>
        </Card>

        <Card interactive>
          <CardHeader>
            <CardTitle>{isAr ? 'إتمام الطلب (الدفع عند الاستلام)' : 'COD Checkout'}</CardTitle>
          </CardHeader>
          <CardContent>
            <form onSubmit={handleCheckout} className="space-y-4">
              <div className="space-y-1.5">
                <Label htmlFor="checkoutFulfillment">{isAr ? 'طريقة الاستلام' : 'Fulfillment Mode'}</Label>
                <Select
                  value={
                    (fulfillmentMode === FulfillmentMode.Delivery && deliveryAvailable) ||
                    (fulfillmentMode === FulfillmentMode.Pickup && pickupAvailable)
                      ? String(fulfillmentMode)
                      : ''
                  }
                  onValueChange={v => setFulfillmentMode(Number(v) as FulfillmentMode)}
                  disabled={!deliveryAvailable && !pickupAvailable}
                >
                  <SelectTrigger
                    id="checkoutFulfillment"
                    aria-label={isAr ? 'طريقة الاستلام' : 'Fulfillment Mode'}
                    className="w-full"
                  >
                    <SelectValue
                      placeholder={
                        !deliveryAvailable && !pickupAvailable
                          ? isAr
                            ? 'لا تتوفر طرق استلام حالياً'
                            : 'No fulfillment modes available'
                          : isAr
                            ? 'اختر طريقة الاستلام'
                            : 'Select fulfillment mode'
                      }
                    />
                  </SelectTrigger>
                  <SelectContent>
                    {deliveryAvailable && (
                      <SelectItem value={String(FulfillmentMode.Delivery)}>
                        {isAr ? 'توصيل للعنوان' : 'Delivery'}
                      </SelectItem>
                    )}
                    {pickupAvailable && (
                      <SelectItem value={String(FulfillmentMode.Pickup)}>
                        {isAr ? 'استلام من المتجر' : 'Store Pickup'}
                      </SelectItem>
                    )}
                  </SelectContent>
                </Select>
              </div>

              {fulfillmentMode === FulfillmentMode.Delivery && !deliveryAvailable && (
                <div
                  role="status"
                  className="rounded-[var(--radius-control)] border border-warn-ink/30 bg-warn-bg px-3 py-2 text-xs text-warn-ink"
                >
                  {isAr
                    ? 'التوصيل غير متاح حالياً لعدم توفر مناطق توصيل مفعّلة في هذا المتجر.'
                    : 'Delivery is currently unavailable because no active delivery zones are configured for this store.'}
                </div>
              )}

              {fulfillmentMode === FulfillmentMode.Delivery && deliveryAvailable && (
                <>
                  <div className="space-y-1.5">
                    <Label htmlFor="checkoutZone">{isAr ? 'منطقة التوصيل' : 'Delivery Zone'}</Label>
                    <Select value={zoneId} onValueChange={setZoneId}>
                      <SelectTrigger
                        id="checkoutZone"
                        aria-label={isAr ? 'منطقة التوصيل' : 'Delivery Zone'}
                        className="w-full"
                      >
                        <SelectValue placeholder={isAr ? 'اختر المنطقة' : 'Select zone'} />
                      </SelectTrigger>
                      <SelectContent>
                        {zones.map(z => (
                          <SelectItem key={z.id} value={z.id}>
                            {z.name} ({formatNumber(z.flatFee, locale)})
                          </SelectItem>
                        ))}
                      </SelectContent>
                    </Select>
                  </div>

                  <div className="space-y-1.5">
                    <Label htmlFor="checkoutAddress">
                      {isAr ? 'عنوان التوصيل' : 'Delivery Address'}
                    </Label>
                    <Textarea
                      id="checkoutAddress"
                      value={address}
                      onChange={e => setAddress(e.target.value)}
                      required
                    />
                  </div>
                </>
              )}

              {fulfillmentMode === FulfillmentMode.Pickup && (
                <div className="rounded-[var(--radius-control)] border border-border/70 bg-muted/30 p-3 text-xs text-muted-foreground">
                  <p className="flex items-center gap-1.5 font-semibold text-foreground">
                    <MapPin className="size-3.5 text-primary" aria-hidden="true" />
                    <span>{isAr ? 'الاستلام من فرع المتجر' : 'Store Pickup Instructions'}</span>
                  </p>
                  <p className="mt-1">
                    {store?.publicAddress
                      ? `${isAr ? 'العنوان:' : 'Address:'} ${store.publicAddress}`
                      : isAr
                        ? 'سيتم إشعارك عندما يصبح الطلب جاهزاً للاستلام من المتجر. الدفع عند الاستلام.'
                        : 'Collect your order from the store once ready. Payment is collected at pickup (COD).'}
                  </p>
                </div>
              )}

              {cart && (
                <div className="space-y-1.5 rounded-[var(--radius-control)] border border-border/70 p-3 text-sm">
                  <div className="flex items-center justify-between">
                    <span className="text-muted-foreground">{isAr ? 'العناصر' : 'Items'}</span>
                    <span>{formatNumber(cart.items.reduce((acc, i) => acc + i.quantity, 0), locale)}</span>
                  </div>
                  <div className="flex items-center justify-between">
                    <span className="text-muted-foreground">{isAr ? 'المجموع الفرعي' : 'Subtotal'}</span>
                    <span>
                      {formatNumber(cart.subtotal, locale)} <bdi dir="ltr">{cart.currencyCode}</bdi>
                    </span>
                  </div>
                  <div className="flex items-center justify-between">
                    <span className="text-muted-foreground">
                      {isAr ? 'رسوم التوصيل (تقدير)' : 'Delivery Fee (estimate)'}
                    </span>
                    <span>
                      {formatNumber(estimatedDeliveryFee, locale)} <bdi dir="ltr">{cart.currencyCode}</bdi>
                    </span>
                  </div>
                  <div className="flex items-center justify-between border-t border-border/60 pt-1.5 font-bold text-primary">
                    <span>{isAr ? 'الإجمالي التقديري' : 'Estimated Total'}</span>
                    <span>
                      {formatNumber(estimatedTotal, locale)} <bdi dir="ltr">{cart.currencyCode}</bdi>
                    </span>
                  </div>
                  <div className="pt-1">
                    <Badge
                      variant="outline"
                      className="h-auto max-w-full whitespace-normal py-1 text-start text-[11px] leading-relaxed"
                    >
                      {isAr
                        ? 'الدفع عند الاستلام — الإجمالي النهائي يحدده الخادم عند إنشاء الطلب'
                        : 'COD — Final total is authoritative from server on order creation'}
                    </Badge>
                  </div>
                </div>
              )}

              <Button
                type="submit"
                effect="specular"
                className="w-full"
                disabled={
                  submitting ||
                  !cart ||
                  cart.items.length === 0 ||
                  hasUnavailableItems ||
                  (fulfillmentMode === FulfillmentMode.Delivery && !deliveryAvailable)
                }
              >
                {submitting
                  ? isAr
                    ? 'جارٍ تأكيد الطلب...'
                    : 'Placing Order...'
                  : isAr
                    ? 'تأكيد الطلب (COD)'
                    : 'Place Order (COD)'}
              </Button>
            </form>
          </CardContent>
        </Card>
      </div>
    </main>
  );
}
