import { useEffect, useState, type FormEvent } from 'react';
import { Trash2 } from 'lucide-react';
import type { ApiError } from '@/api/client';
import {
  FulfillmentMode,
  type AuthenticatedUserDto,
  type CartDto,
  type PublicDeliveryZoneDto,
} from '@/api/contracts';
import { customerApi, storePublicApi } from '@/api/endpoints';
import { ApiErrorBanner } from '@/components/shared/ApiErrorBanner';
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
  user: AuthenticatedUserDto | null;
  onNavigate: (to: string) => void;
}

export function CartCheckoutPage({ slug, user, onNavigate }: CartCheckoutPageProps) {
  const { isAr, locale } = useAppPreferences();
  const [cart, setCart] = useState<CartDto | null>(null);
  const [zones, setZones] = useState<PublicDeliveryZoneDto[]>([]);
  const [fulfillmentMode, setFulfillmentMode] = useState<FulfillmentMode>(FulfillmentMode.Delivery);
  const [zoneId, setZoneId] = useState<string>('');
  const [address, setAddress] = useState('');
  const [loading, setLoading] = useState(Boolean(user));
  const [submitting, setSubmitting] = useState(false);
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
      })
      .catch(err => {
        if (!controller.signal.aborted) setError(err as ApiError);
      })
      .finally(() => {
        if (!controller.signal.aborted) setLoading(false);
      });
    return () => controller.abort();
  }, [slug, user, reloadTick]);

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

  const handleCheckout = async (e: FormEvent) => {
    e.preventDefault();
    if (!cart || cart.items.length === 0) return;
    if (fulfillmentMode === FulfillmentMode.Delivery && (!zoneId || !address.trim())) {
      setError(
        isAr
          ? 'اختر منطقة التوصيل وأدخل العنوان الكامل.'
          : 'Select a delivery zone and enter a delivery address.'
      );
      return;
    }
    setSubmitting(true);
    setError(null);
    try {
      const idempotencyKey = crypto.randomUUID();
      await customerApi.checkout(
        slug,
        {
          fulfillmentMode,
          deliveryZoneId: fulfillmentMode === FulfillmentMode.Delivery ? zoneId : null,
          deliveryAddress: fulfillmentMode === FulfillmentMode.Delivery ? address.trim() : null,
        },
        idempotencyKey
      );
      onNavigate(`/s/${encodeURIComponent(slug)}/orders`);
    } catch (err) {
      setError(err as ApiError);
    } finally {
      setSubmitting(false);
    }
  };

  return (
    <main className="mx-auto max-w-5xl space-y-6 p-4 sm:p-6">
      <ApiErrorBanner error={error} />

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
                onClick={async () => {
                  await customerApi.clearCart(slug);
                  setReloadTick(t => t + 1);
                }}
              >
                {isAr ? 'إفراغ السلة' : 'Clear Cart'}
              </Button>
            )}
          </CardHeader>
          <CardContent>
            {loading ? (
              <p className="text-sm text-muted-foreground">{isAr ? 'جارٍ التحميل...' : 'Loading...'}</p>
            ) : !cart || cart.items.length === 0 ? (
              <p className="py-6 text-center text-sm text-muted-foreground">
                {isAr ? 'السلة فارغة حالياً.' : 'Your cart is currently empty.'}
              </p>
            ) : (
              <Table>
                <TableHeader>
                  <TableRow>
                    <TableHead>{isAr ? 'المنتج' : 'Product'}</TableHead>
                    <TableHead>{isAr ? 'الكمية' : 'Qty'}</TableHead>
                    <TableHead>{isAr ? 'المجموع' : 'Total'}</TableHead>
                    <TableHead />
                  </TableRow>
                </TableHeader>
                <TableBody>
                  {cart.items.map(item => (
                    <TableRow key={item.productId}>
                      <TableCell className="font-medium">{item.productName}</TableCell>
                      <TableCell className="w-28">
                        <NumericInput
                          allowDecimal={false}
                          value={String(item.quantity)}
                          aria-label={item.productName}
                          onValueChange={async val => {
                            const qty = Number.parseInt(val || '1', 10);
                            if (qty > 0) {
                              const updated = await customerApi.upsertCartItem(
                                slug,
                                { productId: item.productId, quantity: qty },
                                cart.version
                              );
                              setCart(updated);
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
                          aria-label={isAr ? 'حذف' : 'Remove'}
                          onClick={async () => {
                            const updated = await customerApi.removeCartItem(slug, item.productId);
                            setCart(updated);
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
                <Label>{isAr ? 'طريقة الاستلام' : 'Fulfillment Mode'}</Label>
                <Select
                  value={String(fulfillmentMode)}
                  onValueChange={v => setFulfillmentMode(Number(v) as FulfillmentMode)}
                >
                  <SelectTrigger>
                    <SelectValue />
                  </SelectTrigger>
                  <SelectContent>
                    <SelectItem value={String(FulfillmentMode.Delivery)}>
                      {isAr ? 'توصيل للعنوان' : 'Delivery'}
                    </SelectItem>
                    <SelectItem value={String(FulfillmentMode.Pickup)}>
                      {isAr ? 'استلام من المتجر' : 'Store Pickup'}
                    </SelectItem>
                  </SelectContent>
                </Select>
              </div>

              {fulfillmentMode === FulfillmentMode.Delivery && (
                <>
                  <div className="space-y-1.5">
                    <Label>{isAr ? 'منطقة التوصيل' : 'Delivery Zone'}</Label>
                    <Select value={zoneId} onValueChange={setZoneId}>
                      <SelectTrigger>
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

              {cart && (
                <p className="text-sm font-semibold">
                  {isAr ? 'المجموع الفرعي:' : 'Subtotal:'}{' '}
                  {formatNumber(cart.subtotal, locale)} <bdi dir="ltr">{cart.currencyCode}</bdi>
                </p>
              )}

              <Button
                type="submit"
                effect="specular"
                className="w-full"
                disabled={submitting || !cart || cart.items.length === 0}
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
