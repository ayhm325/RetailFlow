import { useEffect, useMemo, useState } from 'react';
import { ArrowLeft, Banknote, CheckCircle2, MapPin, Package, RotateCcw, Truck, XCircle } from 'lucide-react';
import type { ApiError } from '@/api/client';
import {
  FulfillmentMode,
  OrderStatus,
  PaymentStatus,
  type AuthenticatedUserDto,
  type OrderDto,
} from '@/api/contracts';
import { customerApi } from '@/api/endpoints';
import { CancelOrderDialog } from '@/features/customer-orders/components/CancelOrderDialog';
import { OrderConfirmationHeader } from '@/features/customer-orders/components/OrderConfirmationHeader';
import { OrderStatusGrid } from '@/features/customer-orders/components/OrderStatusGrid';
import { ApiErrorBanner } from '@/components/shared/ApiErrorBanner';
import { StoreBreadcrumbs } from '@/components/shared/StoreBreadcrumbs';
import { ProductImage } from '@/components/shared/ProductImage';
import { Button } from '@/components/ui/button';
import { Card, CardContent, CardDescription, CardHeader, CardTitle } from '@/components/ui/card';
import { Skeleton } from '@/components/ui/skeleton';
import { useAppPreferences } from '@/lib/app-preferences';
import { formatDateTime, formatMoneyAmount, formatNumber } from '@/lib/format';
import { getFulfillmentModeLabel, getPaymentStatusLabel } from '@/lib/order-labels';
import { readProductImageCache } from '@/features/catalog';

interface CustomerOrderDetailPageProps {
  slug: string;
  orderId: string;
  user: AuthenticatedUserDto | null;
  onNavigate: (to: string) => void;
}

export function CustomerOrderDetailPage({
  slug,
  orderId,
  user,
  onNavigate,
}: CustomerOrderDetailPageProps) {
  const { isAr, locale } = useAppPreferences();
  const productImages = useMemo(() => readProductImageCache(slug), [slug]);
  const [order, setOrder] = useState<OrderDto | null>(null);
  const [settledKey, setSettledKey] = useState('');
  const [error, setError] = useState<ApiError | null>(null);
  const [feedback, setFeedback] = useState<string | null>(null);
  const [cancelOpen, setCancelOpen] = useState(false);
  const [cancelReason, setCancelReason] = useState('');
  const [cancelling, setCancelling] = useState(false);
  const [reloadTick, setReloadTick] = useState(0);

  const queryKey = `${slug}|${user?.userId ?? ''}|${orderId}|${reloadTick}`;
  const loading = Boolean(user) && settledKey !== queryKey;
  const isConfirmedLanding =
    typeof window !== 'undefined' &&
    new URLSearchParams(window.location.search).get('confirmed') === '1';

  useEffect(() => {
    if (!user) return;
    const controller = new AbortController();
    customerApi
      .getOrder(slug, orderId, controller.signal)
      .then(res => {
        if (!controller.signal.aborted) {
          setOrder(res);
          setError(null);
        }
      })
      .catch(err => {
        if (!controller.signal.aborted) setError(err as ApiError);
      })
      .finally(() => {
        if (!controller.signal.aborted) setSettledKey(queryKey);
      });
    return () => controller.abort();
  }, [slug, user, orderId, queryKey]);

  if (!user) {
    return (
      <main className="rf-customer-page mx-auto max-w-2xl">
        <Card className="border-border bg-card">
          <CardHeader>
            <CardTitle>{isAr ? 'تفاصيل الطلب' : 'Order Details'}</CardTitle>
            <CardDescription>
              {isAr ? 'سجّل الدخول لعرض تفاصيل هذا الطلب.' : 'Sign in to view this order.'}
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

  const handleCancelOrder = async () => {
    if (!order || cancelling) return;
    setCancelling(true);
    setError(null);
    setFeedback(null);
    try {
      const updated = await customerApi.cancelOrder(
        slug,
        order.id,
        cancelReason.trim() || undefined,
        order.version
      );
      setOrder(updated);
      setCancelOpen(false);
      setCancelReason('');
      setFeedback(isAr ? 'تم إلغاء الطلب بنجاح.' : 'Order cancelled successfully.');
    } catch (err) {
      setError(err as ApiError);
      setCancelOpen(false);
      setReloadTick(t => t + 1);
    } finally {
      setCancelling(false);
    }
  };

  return (
    <main className="rf-customer-page mx-auto max-w-6xl space-y-6">
      <StoreBreadcrumbs slug={slug} current={isAr ? 'تفاصيل الطلب' : 'Order details'} parent={{ label: isAr ? 'طلباتي' : 'My Orders', href: `/s/${encodeURIComponent(slug)}/orders` }} onNavigate={onNavigate} />
      <div className="flex flex-wrap items-center justify-between gap-2">
        <Button
          size="sm"
          variant="outline"
          className="bg-card"
          onClick={() => onNavigate(`/s/${encodeURIComponent(slug)}/orders`)}
        >
          <ArrowLeft className="me-1.5 size-4 rtl:rotate-180" aria-hidden="true" />
          {isAr ? 'العودة إلى الطلبات' : 'Back to Orders'}
        </Button>

        <Button
          size="sm"
          variant="ghost"
          onClick={() => onNavigate(`/s/${encodeURIComponent(slug)}`)}
        >
          {isAr ? 'متابعة التسوق' : 'Continue Shopping'}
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
              setReloadTick(t => t + 1);
            }}
          >
            <RotateCcw className="me-1.5 size-3.5" aria-hidden="true" />
            {isAr ? 'إعادة المحاولة' : 'Retry'}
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
        <div className="space-y-4">
          <Skeleton className="h-36 w-full rounded-[var(--radius-card)]" />
          <div className="grid grid-cols-1 gap-6 lg:grid-cols-12">
            <Skeleton className="h-64 rounded-[var(--radius-card)] lg:col-span-7" />
            <Skeleton className="h-64 rounded-[var(--radius-card)] lg:col-span-5" />
          </div>
        </div>
      ) : !order ? (
        <Card className="border-border bg-card">
          <CardContent className="flex flex-col items-center gap-3 py-12 text-center text-muted-foreground">
            <Package className="size-8 opacity-75" aria-hidden="true" />
            <p className="text-base font-medium text-foreground">
              {isAr ? 'تعذر العثور على الطلب.' : 'Order not found.'}
            </p>
            <Button
              size="sm"
              variant="outline"
              onClick={() => onNavigate(`/s/${encodeURIComponent(slug)}/orders`)}
            >
              {isAr ? 'العودة إلى الطلبات' : 'Back to Orders'}
            </Button>
          </CardContent>
        </Card>
      ) : (
        <>
          {isConfirmedLanding && (
            <OrderConfirmationHeader
              order={order}
              isAr={isAr}
              locale={locale}
              onViewOrders={() => onNavigate(`/s/${encodeURIComponent(slug)}/orders`)}
              onContinueShopping={() => onNavigate(`/s/${encodeURIComponent(slug)}`)}
            />
          )}

          <Card className="border-border bg-card">
            <CardHeader className="border-b border-border/70 pb-4">
              <div className="flex flex-wrap items-start justify-between gap-3">
                <div className="space-y-1">
                  {isConfirmedLanding ? (
                    <h2 className="flex items-center gap-2 text-lg font-bold text-foreground sm:text-xl">
                      <span>{isAr ? 'ملخص الطلب' : 'Order'}</span>
                      <bdi dir="ltr" className="font-mono">
                        {order.orderNumber}
                      </bdi>
                    </h2>
                  ) : (
                    <h1 className="flex items-center gap-2 text-2xl font-bold tracking-tight text-foreground sm:text-3xl">
                      <span>{isAr ? 'طلب' : 'Order'}</span>
                      <bdi dir="ltr" className="font-mono">
                        {order.orderNumber}
                      </bdi>
                    </h1>
                  )}
                  <CardDescription>
                    {formatDateTime(new Date(order.createdAtUtc), locale)}
                  </CardDescription>
                </div>

                {order.orderStatus === OrderStatus.Pending && (
                  <Button
                    size="sm"
                    variant="destructive"
                    onClick={() => setCancelOpen(true)}
                  >
                    <XCircle className="me-1.5 size-4" aria-hidden="true" />
                    {isAr ? 'إلغاء الطلب' : 'Cancel Order'}
                  </Button>
                )}
              </div>
            </CardHeader>

            <CardContent className="pt-5">
              <OrderStatusGrid order={order} isAr={isAr} />
            </CardContent>
          </Card>

          <div className="grid grid-cols-1 gap-6 lg:grid-cols-12 lg:items-start">
            <Card className="border-border bg-card lg:col-span-7">
              <CardHeader className="border-b border-border/70 pb-4">
                <CardTitle className="flex items-center gap-2 text-lg font-bold text-foreground">
                  <Package className="size-4 text-accent" aria-hidden="true" />
                  <span>{isAr ? 'عناصر الطلب' : 'Order Items'}</span>
                </CardTitle>
              </CardHeader>
              <CardContent className="divide-y divide-border/70 pt-4">
                {order.items.length === 0 ? (
                  <p className="py-4 text-sm text-muted-foreground">
                    {isAr ? 'لا توجد عناصر مسجلة في هذا الطلب.' : 'No line items recorded for this order.'}
                  </p>
                ) : (
                  order.items.map(item => (
                    <div
                      key={item.orderItemId}
                      className="flex items-center justify-between gap-4 py-3.5 first:pt-0 last:pb-0"
                    >
                      <div className="flex min-w-0 flex-1 items-center gap-3.5">
                        <ProductImage
                          src={productImages[item.productId]}
                          alt={item.productName}
                          emptyLabel={isAr ? 'صورة' : 'Item'}
                          unavailableLabel={isAr ? 'غير متوفرة' : 'Unavailable'}
                          aspectClassName="aspect-square"
                          className="size-16 shrink-0 rounded-[var(--radius-control)] p-1.5"
                        />
                        <div className="min-w-0 space-y-1">
                          <p className="font-semibold text-foreground">{item.productName}</p>
                          {item.variantSummary && (
                            <p className="text-xs font-medium text-muted-foreground">{item.variantSummary}</p>
                          )}
                          <div className="flex flex-wrap items-center gap-x-3 gap-y-0.5 text-xs text-muted-foreground">
                            <span className="tabular-nums">
                              {formatNumber(item.quantity, locale)} ×{' '}
                              {formatMoneyAmount(item.unitPrice, locale, order.currencyCode)}{' '}
                              <bdi dir="ltr">{order.currencyCode}</bdi>
                            </span>
                            {item.sku && (
                              <span>
                                SKU: <bdi dir="ltr" className="font-mono">{item.sku}</bdi>
                              </span>
                            )}
                          </div>
                        </div>
                      </div>

                      <p className="shrink-0 text-sm font-bold text-primary tabular-nums sm:text-base">
                        {formatMoneyAmount(item.lineTotal, locale, order.currencyCode)}{' '}
                        <bdi dir="ltr" className="text-[11px] font-semibold text-muted-foreground">
                          {order.currencyCode}
                        </bdi>
                      </p>
                    </div>
                  ))
                )}
              </CardContent>
            </Card>

            <div className="space-y-6 lg:col-span-5">
              <Card className="border-border bg-card">
                <CardHeader className="border-b border-border/70 pb-3.5">
                  <CardTitle className="flex items-center gap-2 text-base font-bold text-foreground">
                    {order.fulfillmentMode === FulfillmentMode.Delivery ? (
                      <Truck className="size-4 text-accent" aria-hidden="true" />
                    ) : (
                      <MapPin className="size-4 text-accent" aria-hidden="true" />
                    )}
                    <span>{getFulfillmentModeLabel(order.fulfillmentMode, isAr)}</span>
                  </CardTitle>
                </CardHeader>
                <CardContent className="space-y-2 pt-4 text-sm">
                  {order.customerPhone && (
                    <p className="text-muted-foreground">
                      <span className="font-medium text-foreground">
                        {isAr ? 'هاتف التواصل:' : 'Contact phone:'}
                      </span>{' '}
                      <a href={`tel:${order.customerPhone}`} dir="ltr" className="text-primary underline-offset-2 hover:underline">{order.customerPhone}</a>
                    </p>
                  )}
                  {order.deliveryZoneName && (
                    <p className="text-muted-foreground">
                      <span className="font-medium text-foreground">
                        {isAr ? 'المنطقة:' : 'Zone:'}
                      </span>{' '}
                      {order.deliveryZoneName}
                    </p>
                  )}
                  {order.deliveryAddress && (
                    <p className="text-muted-foreground">
                      <span className="font-medium text-foreground">
                        {isAr ? 'العنوان:' : 'Address:'}
                      </span>{' '}
                      {order.deliveryAddress}
                    </p>
                  )}
                  {order.fulfillmentMode === FulfillmentMode.Pickup && !order.deliveryAddress && (
                    <p className="text-muted-foreground">
                      {isAr
                        ? 'استلام شخصي من فرع المتجر عند الجاهزية.'
                        : 'Customer pickup from the store once ready.'}
                    </p>
                  )}
                  {order.cancellationReason && (
                    <div className="rounded-[var(--radius-control)] border border-destructive/25 bg-destructive/5 p-3 text-xs text-destructive">
                      <span className="font-semibold">
                        {isAr ? 'سبب الإلغاء:' : 'Cancellation reason:'}
                      </span>{' '}
                      {order.cancellationReason}
                    </div>
                  )}
                </CardContent>
              </Card>

              <Card className="border-border bg-card">
                <CardHeader className="border-b border-border/70 pb-3.5">
                  <CardTitle className="flex items-center gap-2 text-base font-bold text-foreground">
                    <Banknote className="size-4 text-accent" aria-hidden="true" />
                    <span>{isAr ? 'الملخص المالي' : 'Financial Summary'}</span>
                  </CardTitle>
                </CardHeader>
                <CardContent className="space-y-2.5 pt-4 text-sm">
                  <div className="flex justify-between">
                    <span className="text-muted-foreground">{isAr ? 'المجموع الفرعي' : 'Subtotal'}</span>
                    <span className="font-medium tabular-nums">
                      {formatMoneyAmount(order.subtotal, locale, order.currencyCode)}{' '}
                      <bdi dir="ltr">{order.currencyCode}</bdi>
                    </span>
                  </div>
                  <div className="flex justify-between">
                    <span className="text-muted-foreground">{isAr ? 'رسوم التوصيل' : 'Delivery Fee'}</span>
                    <span className="font-medium tabular-nums">
                      {formatMoneyAmount(order.deliveryFee, locale, order.currencyCode)}{' '}
                      <bdi dir="ltr">{order.currencyCode}</bdi>
                    </span>
                  </div>
                  <div className="flex justify-between border-t border-border pt-2.5 text-base font-bold text-primary">
                    <span>{isAr ? 'الإجمالي النهائي' : 'Order Total'}</span>
                    <span className="tabular-nums">
                      {formatMoneyAmount(order.total, locale, order.currencyCode)}{' '}
                      <bdi dir="ltr">{order.currencyCode}</bdi>
                    </span>
                  </div>
                  <p className="pt-1 text-xs text-muted-foreground">
                    {order.paymentStatus === PaymentStatus.Pending
                      ? isAr
                        ? 'الدفع عند الاستلام (COD) — يُحصّل المبلغ عند التسليم.'
                        : 'Cash on Delivery (COD) — collected upon fulfillment.'
                      : getPaymentStatusLabel(order.paymentStatus, isAr)}
                  </p>
                </CardContent>
              </Card>
            </div>
          </div>
        </>
      )}

      <CancelOrderDialog
        order={order}
        open={cancelOpen}
        onOpenChange={setCancelOpen}
        reason={cancelReason}
        onReasonChange={setCancelReason}
        showReasonField
        cancelling={cancelling}
        isAr={isAr}
        onConfirm={handleCancelOrder}
      />
    </main>
  );
}
