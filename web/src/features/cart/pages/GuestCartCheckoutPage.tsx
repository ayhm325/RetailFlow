import { AlertTriangle, ArrowLeft, LockKeyhole, ShoppingBag, Trash2 } from 'lucide-react';
import type { CartDto } from '@/api/contracts';
import { CartEmptyState } from '@/features/cart/components/CartEmptyState';
import { CartItemRow } from '@/features/cart/components/CartItemRow';
import { Alert, AlertDescription } from '@/components/ui/alert';
import { Button } from '@/components/ui/button';
import { Card, CardContent, CardDescription, CardHeader, CardTitle } from '@/components/ui/card';
import { Separator } from '@/components/ui/separator';
import { StoreBreadcrumbs } from '@/components/shared/StoreBreadcrumbs';
import { formatMoneyAmount, formatNumber } from '@/lib/format';
import { useAppPreferences } from '@/lib/app-preferences';

interface GuestCartCheckoutPageProps {
  slug: string;
  cart: CartDto;
  step: 'cart' | 'checkout';
  onNavigate: (to: string) => void;
  onUpdateQuantity: (productId: string, quantity: number, variantId?: string | null) => void;
  onRemoveItem: (productId: string, variantId?: string | null) => void;
  onClearCart: () => void;
  productImages: Record<string, string>;
}

export function GuestCartCheckoutPage({
  slug,
  cart,
  step,
  onNavigate,
  onUpdateQuantity,
  onRemoveItem,
  onClearCart,
  productImages,
}: GuestCartCheckoutPageProps) {
  const { isAr, locale } = useAppPreferences();
  const basePath = `/s/${encodeURIComponent(slug)}`;
  const pageTitle = step === 'cart'
    ? (isAr ? 'سلة التسوق' : 'Shopping Cart')
    : (isAr ? 'إتمام الطلب' : 'Checkout');
  const totalUnits = cart.items.reduce((total, item) => total + item.quantity, 0);
  const unavailable = cart.items.some(item => !item.isAvailable);

  return (
    <main className="rf-checkout-page mx-auto space-y-6">
      <StoreBreadcrumbs slug={slug} current={pageTitle} onNavigate={onNavigate} />
      <div className="flex flex-wrap items-center justify-between gap-3 border-b border-border/80 pb-4">
        <div className="space-y-1">
          <h1 className="text-2xl font-bold tracking-tight text-foreground sm:text-3xl">{pageTitle}</h1>
          <p className="text-sm text-muted-foreground">
            {isAr
              ? `${formatNumber(cart.items.length, locale)} منتجات (${formatNumber(totalUnits, locale)} قطعة)`
              : `${formatNumber(cart.items.length, locale)} products (${formatNumber(totalUnits, locale)} items)`}
          </p>
        </div>
        <Button type="button" variant="outline" size="sm" onClick={() => onNavigate(basePath)} className="gap-1.5 bg-card">
          <ArrowLeft className="size-4 rtl:rotate-180" aria-hidden="true" />
          {isAr ? 'مواصلة التسوق' : 'Continue Shopping'}
        </Button>
      </div>

      <div className="rf-checkout-steps" aria-label={isAr ? 'خطوات الشراء' : 'Checkout steps'}>
        <span className={step === 'cart' ? 'is-active' : 'is-complete'}><b>01</b>{isAr ? 'السلة' : 'Cart'}</span>
        <i aria-hidden="true" />
        <span className={step === 'checkout' ? 'is-active' : ''}><b>02</b>{isAr ? 'التوصيل والدفع' : 'Delivery & checkout'}</span>
        <i aria-hidden="true" />
        <span><b>03</b>{isAr ? 'تأكيد الطلب' : 'Confirmation'}</span>
      </div>

      {cart.items.length === 0 ? (
        <CartEmptyState isAr={isAr} onBackToStorefront={() => onNavigate(basePath)} />
      ) : (
        <div className="grid grid-cols-1 gap-6 lg:grid-cols-12 lg:items-start">
          <section className="space-y-4 lg:col-span-7" aria-label={isAr ? 'عناصر السلة' : 'Cart items'}>
            <Card className="border-border bg-card">
              <CardHeader className="flex-row items-center justify-between border-b border-border/70 pb-4">
                <div>
                  <CardTitle asChild className="text-lg font-bold text-foreground">
                    <h2>{isAr ? 'محتويات السلة' : 'Cart Contents'}</h2>
                  </CardTitle>
                  <CardDescription>{isAr ? 'سلتك محفوظة على هذا الجهاز' : 'Your cart is saved on this device'}</CardDescription>
                </div>
                <Button type="button" size="sm" variant="ghost" onClick={onClearCart} className="text-foreground hover:text-destructive">
                  <Trash2 className="me-1.5 size-3.5" aria-hidden="true" />
                  {isAr ? 'إفراغ السلة' : 'Clear Cart'}
                </Button>
              </CardHeader>
              <CardContent className="divide-y divide-border/70 pt-4">
                {cart.items.map(item => (
                  <CartItemRow
                    key={`${item.productId}:${item.variantId ?? 'simple'}`}
                    item={item}
                    currencyCode={cart.currencyCode}
                    imageUrl={productImages[item.productId]}
                    isAr={isAr}
                    locale={locale}
                    isBusy={false}
                    disabled={false}
                    onUpdateQuantity={onUpdateQuantity}
                    onRemove={onRemoveItem}
                  />
                ))}
              </CardContent>
            </Card>
            {step === 'checkout' && (
              <Card className="border-border bg-card">
                <CardHeader>
                  <div className="flex size-11 items-center justify-center rounded-full bg-primary/10 text-primary"><LockKeyhole className="size-5" /></div>
                  <CardTitle>{isAr ? 'سجّل الدخول لمتابعة الشراء' : 'Sign in to continue checkout'}</CardTitle>
                  <CardDescription>
                    {isAr
                      ? 'احتفظنا بمنتجاتك في هذه السلة. سجّل الدخول أو أنشئ حسابًا للانتقال إلى اختيار التوصيل والدفع.'
                      : 'Your items are saved in this cart. Sign in or create an account to continue to delivery and payment.'}
                  </CardDescription>
                </CardHeader>
                <CardContent className="flex flex-wrap gap-3">
                  <Button onClick={() => onNavigate(`${basePath}/auth`)} className="gap-2">
                    <LockKeyhole className="size-4" />{isAr ? 'تسجيل الدخول أو إنشاء حساب' : 'Sign in or create an account'}
                  </Button>
                  <Button variant="outline" onClick={() => onNavigate(`${basePath}/cart`)}>
                    {isAr ? 'العودة إلى السلة' : 'Back to cart'}
                  </Button>
                </CardContent>
              </Card>
            )}
          </section>

          <aside className="rf-checkout-panel-shell min-w-0 lg:sticky lg:top-24 lg:col-span-5" aria-label={isAr ? 'ملخص الطلب' : 'Order summary'}>
            <Card className="rf-cart-summary border-border bg-card">
              <CardHeader className="border-b border-border/70 pb-4">
                <CardTitle asChild>
                  <h2>{isAr ? 'ملخص الطلب' : 'Order summary'}</h2>
                </CardTitle>
              </CardHeader>
              <CardContent className="space-y-4 pt-4">
                <div className="flex justify-between gap-4 text-sm">
                  <span className="text-muted-foreground">{isAr ? 'المجموع الفرعي' : 'Subtotal'}</span>
                  <strong className="tabular-nums">{formatMoneyAmount(cart.subtotal, locale, cart.currencyCode)}</strong>
                </div>
                <div className="flex justify-between gap-4 text-sm">
                  <span className="text-muted-foreground">{isAr ? 'التوصيل' : 'Shipping'}</span>
                  <span className="text-muted-foreground">{isAr ? 'يُحسب عند إتمام الطلب' : 'Calculated at checkout'}</span>
                </div>
                <Separator />
                <div className="rf-cart-summary__total flex justify-between gap-4">
                  <span>{isAr ? 'الإجمالي التقديري' : 'Estimated total'}</span>
                  <strong className="tabular-nums">{formatMoneyAmount(cart.subtotal, locale, cart.currencyCode)}</strong>
                </div>
                {unavailable && (
                  <Alert variant="warning">
                    <AlertTriangle className="size-4 shrink-0" aria-hidden="true" />
                    <AlertDescription className="text-warn-ink">
                      {isAr
                        ? 'تحتوي السلة على منتج غير متوفر؛ قد لا يمكن إتمام الطلب.'
                        : 'Your cart contains an unavailable item; checkout may not be possible.'}
                    </AlertDescription>
                  </Alert>
                )}
                {step === 'cart' ? (
                  <Button type="button" size="lg" className="h-11 w-full gap-2" disabled={unavailable} onClick={() => onNavigate(`${basePath}/checkout`)}>
                    {isAr ? 'الانتقال لإتمام الطلب' : 'Proceed to checkout'}<ArrowLeft className="size-4 rtl:rotate-180" />
                  </Button>
                ) : (
                  <div className="rounded-[var(--radius-control)] border border-border bg-well/50 p-3 text-sm text-muted-foreground">
                    <div className="mb-1 flex items-center gap-2 font-semibold text-foreground"><ShoppingBag className="size-4" />{isAr ? 'سلتك لن تضيع' : 'Your cart will be kept'}</div>
                    {isAr ? 'بعد تسجيل الدخول ستتم مزامنة هذه المنتجات مع سلة حسابك.' : 'After signing in, these items will be merged into your account cart.'}
                  </div>
                )}
                <p className="text-xs leading-6 text-muted-foreground">
                  {isAr ? 'التكلفة النهائية ورسوم التوصيل تُعرض بعد تسجيل الدخول واختيار طريقة الاستلام.' : 'Final totals and delivery fees are shown after sign-in and fulfillment selection.'}
                </p>
              </CardContent>
            </Card>
          </aside>
        </div>
      )}
    </main>
  );
}
