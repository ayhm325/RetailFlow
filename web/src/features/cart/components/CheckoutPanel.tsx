import type { FormEvent } from 'react';
import { Banknote, Loader2, MapPin, Store, Truck } from 'lucide-react';
import {
  FulfillmentMode,
  type CartDto,
  type PublicDeliveryZoneDto,
  type PublicStoreIdentityDto,
} from '@/api/contracts';
import { Alert, AlertDescription } from '@/components/ui/alert';
import { Badge } from '@/components/ui/badge';
import { Button } from '@/components/ui/button';
import { Card, CardContent, CardHeader, CardTitle } from '@/components/ui/card';
import { FormField } from '@/components/ui/form-field';
import { Label } from '@/components/ui/label';
import {
  Select,
  SelectContent,
  SelectItem,
  SelectTrigger,
  SelectValue,
} from '@/components/ui/select';
import { Separator } from '@/components/ui/separator';
import { Textarea } from '@/components/ui/textarea';
import { Input } from '@/components/ui/input';
import { formatMoneyAmount, formatNumber } from '@/lib/format';
import { cn } from 'cn';

interface CheckoutPanelProps {
  cart: CartDto | null;
  store?: PublicStoreIdentityDto | null;
  zones: PublicDeliveryZoneDto[];
  fulfillmentMode: FulfillmentMode;
  onFulfillmentModeChange: (mode: FulfillmentMode) => void;
  zoneId: string;
  onZoneIdChange: (id: string) => void;
  address: string;
  onAddressChange: (value: string) => void;
  addressError: string | null;
  customerPhone: string;
  onCustomerPhoneChange: (value: string) => void;
  phoneError: string | null;
  submitting: boolean;
  locked?: boolean;
  submitDisabled?: boolean;
  hasUnavailableItems: boolean;
  isAr: boolean;
  locale: string;
  onSubmit: (e: FormEvent) => void;
}

export function CheckoutPanel({
  cart,
  store,
  zones,
  fulfillmentMode,
  onFulfillmentModeChange,
  zoneId,
  onZoneIdChange,
  address,
  onAddressChange,
  addressError,
  customerPhone,
  onCustomerPhoneChange,
  phoneError,
  submitting,
  locked = false,
  submitDisabled = false,
  hasUnavailableItems,
  isAr,
  locale,
  onSubmit,
}: CheckoutPanelProps) {
  const deliveryAvailable = (store?.deliveryEnabled ?? true) && zones.length > 0;
  const pickupAvailable = store?.pickupEnabled ?? true;
  const selectedZone = zones.find(z => z.id === zoneId) ?? null;
  const estimatedDeliveryFee =
    fulfillmentMode === FulfillmentMode.Delivery ? (selectedZone?.flatFee ?? 0) : 0;
  const estimatedTotal = cart ? cart.subtotal + estimatedDeliveryFee : 0;
  const totalItemUnits = cart ? cart.items.reduce((acc, i) => acc + i.quantity, 0) : 0;

  return (
    <Card id="checkout-section" className="border-border bg-card">
      <CardHeader className="border-b border-border/70 pb-4">
        <CardTitle asChild className="text-lg font-bold text-foreground">
          <h2>{isAr ? 'إتمام الطلب' : 'Checkout'}</h2>
        </CardTitle>
      </CardHeader>

      <CardContent className="pt-5">
        <form onSubmit={onSubmit} noValidate className="space-y-6">
          {/* Customer contact is stored with the order and used for public order tracking. */}
          <div className="space-y-2.5 border-b border-border/60 pb-5">
            <p className="text-xs font-semibold tracking-wider text-primary uppercase">
              {isAr ? 'بيانات التواصل' : 'Customer Contact'}
            </p>
            <FormField
              id="checkoutCustomerPhone"
              label={isAr ? 'رقم هاتف التواصل' : 'Contact Phone Number'}
              error={phoneError}
              hint={
                isAr
                  ? 'سنستخدم هذا الرقم للتواصل معك بخصوص الطلب والتحقق عند تتبعه.'
                  : 'Used for order updates and verification when you track your order.'
              }
              required
            >
              <Input
                type="tel"
                inputMode="tel"
                autoComplete="tel"
                dir="ltr"
                value={customerPhone}
                disabled={locked || submitting}
                onChange={event => onCustomerPhoneChange(event.target.value)}
                placeholder="+962 7X XXX XXXX"
                required
              />
            </FormField>
          </div>

          {/* 1. Fulfillment Method */}
          <div className="space-y-2.5">
            <p className="text-xs font-semibold tracking-wider text-primary uppercase">
              {isAr ? '١. طريقة الاستلام' : '1. Fulfillment Method'}
            </p>

            <div
              role="radiogroup"
              aria-label={isAr ? 'طريقة الاستلام' : 'Fulfillment Mode'}
              className="grid grid-cols-2 gap-2.5"
            >
              <button
                type="button"
                role="radio"
                aria-checked={fulfillmentMode === FulfillmentMode.Delivery}
                disabled={locked || submitting || !deliveryAvailable}
                onClick={() => onFulfillmentModeChange(FulfillmentMode.Delivery)}
                className={cn(
                  'flex cursor-pointer flex-col items-start gap-1.5 rounded-[var(--radius-control)] border p-3 text-start transition-colors outline-none focus-visible:ring-[3px] focus-visible:ring-ring/50',
                  fulfillmentMode === FulfillmentMode.Delivery
                    ? 'border-primary bg-primary/5 ring-1 ring-primary'
                    : 'border-border bg-well/40 hover:bg-well',
                  !deliveryAvailable && 'cursor-not-allowed opacity-50'
                )}
              >
                <Truck
                  className={cn(
                    'size-4',
                    fulfillmentMode === FulfillmentMode.Delivery ? 'text-primary' : 'text-muted-foreground'
                  )}
                  aria-hidden="true"
                />
                <span className="text-sm font-semibold text-foreground">
                  {isAr ? 'توصيل للعنوان' : 'Delivery'}
                </span>
              </button>

              <button
                type="button"
                role="radio"
                aria-checked={fulfillmentMode === FulfillmentMode.Pickup}
                disabled={locked || submitting || !pickupAvailable}
                onClick={() => onFulfillmentModeChange(FulfillmentMode.Pickup)}
                className={cn(
                  'flex cursor-pointer flex-col items-start gap-1.5 rounded-[var(--radius-control)] border p-3 text-start transition-colors outline-none focus-visible:ring-[3px] focus-visible:ring-ring/50',
                  fulfillmentMode === FulfillmentMode.Pickup
                    ? 'border-primary bg-primary/5 ring-1 ring-primary'
                    : 'border-border bg-well/40 hover:bg-well',
                  !pickupAvailable && 'cursor-not-allowed opacity-50'
                )}
              >
                <Store
                  className={cn(
                    'size-4',
                    fulfillmentMode === FulfillmentMode.Pickup ? 'text-primary' : 'text-muted-foreground'
                  )}
                  aria-hidden="true"
                />
                <span className="text-sm font-semibold text-foreground">
                  {isAr ? 'استلام من المتجر' : 'Store Pickup'}
                </span>
              </button>
            </div>

            {fulfillmentMode === FulfillmentMode.Delivery && !deliveryAvailable && (
              <Alert variant="warning" role="status" className="py-2.5 text-xs">
                <AlertDescription className="text-xs text-warn-ink">
                  {isAr
                    ? 'التوصيل غير متاح حالياً لعدم توفر مناطق توصيل مفعّلة في هذا المتجر.'
                    : 'Delivery is currently unavailable because no active delivery zones are configured for this store.'}
                </AlertDescription>
              </Alert>
            )}
          </div>

          {/* 2. Delivery or Pickup Information */}
          <div className="space-y-3 border-t border-border/60 pt-5">
            <p className="text-xs font-semibold tracking-wider text-primary uppercase">
              {fulfillmentMode === FulfillmentMode.Delivery
                ? isAr
                  ? '٢. بيانات التوصيل'
                  : '2. Delivery Details'
                : isAr
                  ? '٢. بيانات الاستلام'
                  : '2. Pickup Details'}
            </p>

            {fulfillmentMode === FulfillmentMode.Delivery && deliveryAvailable && (
              <div className="space-y-3.5">
                <div className="space-y-1.5">
                  <Label htmlFor="checkoutZone">{isAr ? 'منطقة التوصيل' : 'Delivery Zone'}</Label>
                  <Select value={zoneId} onValueChange={onZoneIdChange} disabled={locked || submitting}>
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
                          {z.name} ({formatMoneyAmount(z.flatFee, locale, cart?.currencyCode ?? store?.currencyCode)})
                        </SelectItem>
                      ))}
                    </SelectContent>
                  </Select>
                </div>

                <FormField
                  id="checkoutAddress"
                  label={isAr ? 'عنوان التوصيل' : 'Delivery Address'}
                  error={addressError}
                  required
                >
                  <Textarea
                    value={address}
                    disabled={locked || submitting}
                    onChange={e => onAddressChange(e.target.value)}
                    placeholder={
                      isAr
                        ? 'المدينة، الحي، اسم الشارع ورقم البناية...'
                        : 'City, neighborhood, street name and building...'
                    }
                    required
                  />
                </FormField>
              </div>
            )}

            {fulfillmentMode === FulfillmentMode.Pickup && (
              <div className="rounded-[var(--radius-control)] border border-border bg-well/55 p-3.5 text-xs text-muted-foreground">
                <p className="flex items-center gap-1.5 font-semibold text-foreground">
                  <MapPin className="size-3.5 text-accent" aria-hidden="true" />
                  <span>{isAr ? 'الاستلام من فرع المتجر' : 'Store Pickup Instructions'}</span>
                </p>
                <p className="mt-1.5 leading-relaxed">
                  {store?.publicAddress
                    ? `${isAr ? 'العنوان:' : 'Address:'} ${store.publicAddress}`
                    : isAr
                      ? 'سيتم إشعارك عندما يصبح الطلب جاهزاً للاستلام من المتجر.'
                      : 'Collect your order from the store once ready.'}
                </p>
              </div>
            )}
          </div>

          {/* 3. Payment Method */}
          <div className="space-y-2.5 border-t border-border/60 pt-5">
            <p className="text-xs font-semibold tracking-wider text-primary uppercase">
              {isAr ? '٣. طريقة الدفع' : '3. Payment Method'}
            </p>
            <div className="flex items-start gap-3 rounded-[var(--radius-control)] border border-border bg-well/45 p-3">
              <Banknote className="mt-0.5 size-4 shrink-0 text-primary" aria-hidden="true" />
              <div className="space-y-0.5 text-xs">
                <p className="font-semibold text-foreground">
                  {isAr ? 'الدفع عند الاستلام (COD)' : 'Cash on Delivery (COD)'}
                </p>
                <p className="text-muted-foreground">
                  {isAr
                    ? 'يتم الدفع نقداً عند استلام الطلب.'
                    : 'Payment is collected in cash upon delivery or store pickup.'}
                </p>
              </div>
            </div>
          </div>

          {/* 4. Order Summary */}
          {cart && (
            <div className="space-y-2.5 border-t border-border/60 pt-5">
              <p className="text-xs font-semibold tracking-wider text-primary uppercase">
                {isAr ? '٤. ملخص الطلب' : '4. Order Summary'}
              </p>

              <div className="space-y-2 rounded-[var(--radius-control)] border border-border bg-well/40 p-3.5 text-sm">
                <div className="flex items-center justify-between">
                  <span className="text-muted-foreground">{isAr ? 'عدد القطع' : 'Items'}</span>
                  <span className="font-medium tabular-nums">
                    {formatNumber(totalItemUnits, locale)}
                  </span>
                </div>

                <div className="flex items-center justify-between">
                  <span className="text-muted-foreground">{isAr ? 'الاستلام' : 'Fulfillment'}</span>
                  <span className="font-medium">
                    {fulfillmentMode === FulfillmentMode.Delivery
                      ? isAr
                        ? 'توصيل'
                        : 'Delivery'
                      : isAr
                        ? 'استلام من المتجر'
                        : 'Store Pickup'}
                  </span>
                </div>

                <div className="flex items-center justify-between">
                  <span className="text-muted-foreground">{isAr ? 'المجموع الفرعي' : 'Subtotal'}</span>
                  <span className="font-medium tabular-nums">
                    {formatMoneyAmount(cart.subtotal, locale, cart.currencyCode)}{' '}
                    <bdi dir="ltr">{cart.currencyCode}</bdi>
                  </span>
                </div>

                {fulfillmentMode === FulfillmentMode.Delivery && (
                  <div className="flex items-center justify-between">
                    <span className="text-muted-foreground">
                      {isAr ? 'رسوم التوصيل (تقدير)' : 'Delivery Fee (estimate)'}
                    </span>
                    <span className="font-medium tabular-nums">
                      {formatMoneyAmount(estimatedDeliveryFee, locale, cart.currencyCode)}{' '}
                      <bdi dir="ltr">{cart.currencyCode}</bdi>
                    </span>
                  </div>
                )}

                <Separator />

                <div className="flex items-center justify-between pt-0.5 text-base font-bold text-primary">
                  <span>{isAr ? 'الإجمالي التقديري' : 'Estimated Total'}</span>
                  <span className="tabular-nums">
                    {formatMoneyAmount(estimatedTotal, locale, cart.currencyCode)}{' '}
                    <bdi dir="ltr">{cart.currencyCode}</bdi>
                  </span>
                </div>

                <div className="pt-1">
                  <Badge
                    variant="outline"
                    className="h-auto max-w-full whitespace-normal bg-card py-1.5 text-start text-[11px] leading-relaxed font-normal text-muted-foreground"
                  >
                    {isAr
                      ? 'الدفع عند الاستلام — الإجمالي النهائي يحدده الخادم عند إنشاء الطلب'
                      : 'COD — Final total is authoritative from server on order creation'}
                  </Badge>
                </div>
              </div>
            </div>
          )}

          {/* 5. Final Place Order Action */}
          <Button
            type="submit"
            size="lg"
            className="h-11 w-full"
            aria-busy={submitting || undefined}
            disabled={
              submitting ||
              submitDisabled ||
              (!locked && (
                !cart ||
                cart.items.length === 0 ||
                hasUnavailableItems ||
                (fulfillmentMode === FulfillmentMode.Delivery && !deliveryAvailable)
              ))
            }
          >
            {submitting && <Loader2 className="size-4 animate-spin" aria-hidden="true" />}
            <span>
              {submitting
                ? isAr
                  ? 'جارٍ تأكيد الطلب...'
                  : 'Placing Order...'
                : isAr
                  ? 'تأكيد الطلب (COD)'
                  : 'Place Order (COD)'}
            </span>
          </Button>
        </form>
      </CardContent>
    </Card>
  );
}
