import { useEffect, useState } from 'react';
import { ArrowLeft, Banknote, CheckCircle2, MapPin, Package, Truck, XCircle } from 'lucide-react';
import type { ApiError } from '@/api/client';
import {
  FulfillmentMode,
  OrderStatus,
  type AuthenticatedUserDto,
  type OrderDto,
} from '@/api/contracts';
import { customerApi } from '@/api/endpoints';
import { ApiErrorBanner } from '@/components/shared/ApiErrorBanner';
import { Badge } from '@/components/ui/badge';
import { Button } from '@/components/ui/button';
import { Card, CardContent, CardDescription, CardHeader, CardTitle } from '@/components/ui/card';
import {
  Dialog,
  DialogContent,
  DialogDescription,
  DialogFooter,
  DialogHeader,
  DialogTitle,
} from '@/components/ui/dialog';
import { Label } from '@/components/ui/label';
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
import { formatDateTime, formatNumber } from '@/lib/format';
import {
  getFulfillmentModeLabel,
  getFulfillmentStatusLabel,
  getFulfillmentStatusVariant,
  getOrderStatusLabel,
  getOrderStatusVariant,
  getPaymentStatusLabel,
  getPaymentStatusVariant,
} from '@/lib/order-labels';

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
      <main className="mx-auto max-w-2xl p-6">
        <Card>
          <CardHeader>
            <CardTitle>{isAr ? 'تفاصيل الطلب' : 'Order Details'}</CardTitle>
            <CardDescription>
              {isAr ? 'سجّل الدخول لعرض تفاصيل هذا الطلب.' : 'Sign in to view this order.'}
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

  const handleCancelOrder = async () => {
    if (!order) return;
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
    <main className="mx-auto max-w-5xl space-y-5 p-4 sm:p-6">
      <div className="flex flex-wrap items-center justify-between gap-2">
        <Button
          size="sm"
          variant="outline"
          onClick={() => onNavigate(`/s/${encodeURIComponent(slug)}/orders`)}
        >
          <ArrowLeft className="me-1.5 size-4 rtl:rotate-180" aria-hidden="true" />
          {isAr ? 'العودة إلى الطلبات' : 'Back to Orders'}
        </Button>
      </div>

      <ApiErrorBanner error={error} />
      {isConfirmedLanding && order && (
        <div
          role="status"
          className="flex flex-wrap items-center justify-between gap-3 rounded-[var(--radius-control)] border border-ok-ink/25 bg-ok-bg px-4 py-3 text-sm text-ok-ink"
        >
          <div className="flex items-center gap-2 font-semibold">
            <CheckCircle2 className="size-5 shrink-0" aria-hidden="true" />
            <span>
              {isAr
                ? `تم إنشاء طلبك (${order.orderNumber}) بنجاح. الدفع عند الاستلام (COD).`
                : `Order ${order.orderNumber} placed successfully. Payment method: Cash on Delivery (COD).`}
            </span>
          </div>
          <Button
            size="sm"
            variant="outline"
            onClick={() => onNavigate(`/s/${encodeURIComponent(slug)}`)}
          >
            {isAr ? 'متابعة التسوق' : 'Continue Shopping'}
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
        <Card>
          <CardContent className="py-8 text-center text-sm text-muted-foreground">
            {isAr ? 'جارٍ تحميل تفاصيل الطلب...' : 'Loading order details...'}
          </CardContent>
        </Card>
      ) : !order ? (
        <Card>
          <CardContent className="py-8 text-center text-sm text-muted-foreground">
            {isAr ? 'تعذر العثور على الطلب.' : 'Order not found.'}
          </CardContent>
        </Card>
      ) : (
        <>
          <Card>
            <CardHeader>
              <div className="flex flex-wrap items-start justify-between gap-3">
                <div>
                  <CardTitle className="flex items-center gap-2 text-xl">
                    <span>{isAr ? 'طلب' : 'Order'}</span>
                    <bdi dir="ltr" className="font-mono">
                      {order.orderNumber}
                    </bdi>
                  </CardTitle>
                  <CardDescription className="mt-1">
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
            <CardContent className="space-y-4">
              <div className="grid grid-cols-1 gap-3 sm:grid-cols-3">
                <div className="rounded-[var(--radius-control)] border border-border/70 p-3">
                  <p className="text-xs text-muted-foreground">{isAr ? 'حالة الطلب' : 'Order State'}</p>
                  <div className="mt-1.5">
                    <Badge variant={getOrderStatusVariant(order.orderStatus)}>
                      {getOrderStatusLabel(order.orderStatus, isAr)}
                    </Badge>
                  </div>
                </div>
                <div className="rounded-[var(--radius-control)] border border-border/70 p-3">
                  <p className="text-xs text-muted-foreground">{isAr ? 'حالة التنفيذ' : 'Fulfillment State'}</p>
                  <div className="mt-1.5">
                    <Badge variant={getFulfillmentStatusVariant(order.fulfillmentStatus)}>
                      {getFulfillmentStatusLabel(order.fulfillmentStatus, isAr)}
                    </Badge>
                  </div>
                </div>
                <div className="rounded-[var(--radius-control)] border border-border/70 p-3">
                  <p className="text-xs text-muted-foreground">{isAr ? 'حالة الدفع' : 'Payment State'}</p>
                  <div className="mt-1.5">
                    <Badge variant={getPaymentStatusVariant(order.paymentStatus)} className="gap-1">
                      <Banknote className="size-3" aria-hidden="true" />
                      {getPaymentStatusLabel(order.paymentStatus, isAr)}
                    </Badge>
                  </div>
                </div>
              </div>

              <div className="grid grid-cols-1 gap-4 md:grid-cols-2">
                <div className="space-y-1 rounded-[var(--radius-control)] border border-border/70 p-3 text-sm">
                  <p className="flex items-center gap-1.5 font-semibold">
                    {order.fulfillmentMode === FulfillmentMode.Delivery ? (
                      <Truck className="size-4 text-primary" aria-hidden="true" />
                    ) : (
                      <MapPin className="size-4 text-primary" aria-hidden="true" />
                    )}
                    <span>{getFulfillmentModeLabel(order.fulfillmentMode, isAr)}</span>
                  </p>
                  {order.deliveryZoneName && (
                    <p className="text-muted-foreground">
                      {isAr ? 'المنطقة:' : 'Zone:'} {order.deliveryZoneName}
                    </p>
                  )}
                  {order.deliveryAddress && (
                    <p className="text-muted-foreground">
                      {isAr ? 'العنوان:' : 'Address:'} {order.deliveryAddress}
                    </p>
                  )}
                  {order.cancellationReason && (
                    <p className="text-destructive">
                      {isAr ? 'سبب الإلغاء:' : 'Cancellation reason:'} {order.cancellationReason}
                    </p>
                  )}
                </div>

                <div className="space-y-1.5 rounded-[var(--radius-control)] border border-border/70 p-3 text-sm">
                  <div className="flex justify-between">
                    <span className="text-muted-foreground">{isAr ? 'المجموع الفرعي' : 'Subtotal'}</span>
                    <span>
                      {formatNumber(order.subtotal, locale)} <bdi dir="ltr">{order.currencyCode}</bdi>
                    </span>
                  </div>
                  <div className="flex justify-between">
                    <span className="text-muted-foreground">{isAr ? 'رسوم التوصيل' : 'Delivery Fee'}</span>
                    <span>
                      {formatNumber(order.deliveryFee, locale)} <bdi dir="ltr">{order.currencyCode}</bdi>
                    </span>
                  </div>
                  <div className="flex justify-between border-t border-border/60 pt-1.5 font-bold text-primary">
                    <span>{isAr ? 'الإجمالي النهائي' : 'Order Total'}</span>
                    <span>
                      {formatNumber(order.total, locale)} <bdi dir="ltr">{order.currencyCode}</bdi>
                    </span>
                  </div>
                </div>
              </div>
            </CardContent>
          </Card>

          <Card>
            <CardHeader>
              <CardTitle className="flex items-center gap-2 text-base">
                <Package className="size-4" aria-hidden="true" />
                <span>{isAr ? 'عناصر الطلب' : 'Order Items'}</span>
              </CardTitle>
            </CardHeader>
            <CardContent>
              <Table>
                <TableHeader>
                  <TableRow>
                    <TableHead>{isAr ? 'المنتج' : 'Product'}</TableHead>
                    <TableHead>{isAr ? 'SKU' : 'SKU'}</TableHead>
                    <TableHead>{isAr ? 'سعر الوحدة' : 'Unit Price'}</TableHead>
                    <TableHead>{isAr ? 'الكمية' : 'Qty'}</TableHead>
                    <TableHead>{isAr ? 'المجموع' : 'Line Total'}</TableHead>
                  </TableRow>
                </TableHeader>
                <TableBody>
                  {order.items.map(item => (
                    <TableRow key={item.orderItemId}>
                      <TableCell className="font-medium">{item.productName}</TableCell>
                      <TableCell className="text-muted-foreground">
                        {item.sku ? <bdi dir="ltr">{item.sku}</bdi> : '—'}
                      </TableCell>
                      <TableCell>
                        {formatNumber(item.unitPrice, locale)} <bdi dir="ltr">{order.currencyCode}</bdi>
                      </TableCell>
                      <TableCell>{formatNumber(item.quantity, locale)}</TableCell>
                      <TableCell className="font-semibold">
                        {formatNumber(item.lineTotal, locale)} <bdi dir="ltr">{order.currencyCode}</bdi>
                      </TableCell>
                    </TableRow>
                  ))}
                </TableBody>
              </Table>
            </CardContent>
          </Card>
        </>
      )}

      <Dialog open={cancelOpen} onOpenChange={setCancelOpen}>
        <DialogContent>
          <DialogHeader>
            <DialogTitle>{isAr ? 'تأكيد إلغاء الطلب' : 'Confirm Order Cancellation'}</DialogTitle>
            <DialogDescription>
              {isAr
                ? 'يمكن إلغاء الطلب ما دام في حالة قيد الانتظار. سيتم تحرير المخزون المحجوز.'
                : 'Pending orders can be cancelled. Reserved inventory will be released.'}
            </DialogDescription>
          </DialogHeader>
          <div className="space-y-2">
            <Label htmlFor="customerCancelReason">
              {isAr ? 'سبب الإلغاء (اختياري)' : 'Cancellation reason (optional)'}
            </Label>
            <Textarea
              id="customerCancelReason"
              value={cancelReason}
              onChange={e => setCancelReason(e.target.value)}
            />
          </div>
          <DialogFooter>
            <Button variant="outline" onClick={() => setCancelOpen(false)} disabled={cancelling}>
              {isAr ? 'تراجع' : 'Keep Order'}
            </Button>
            <Button variant="destructive" onClick={handleCancelOrder} disabled={cancelling}>
              {cancelling
                ? isAr
                  ? 'جارٍ الإلغاء...'
                  : 'Cancelling...'
                : isAr
                  ? 'تأكيد الإلغاء'
                  : 'Confirm Cancellation'}
            </Button>
          </DialogFooter>
        </DialogContent>
      </Dialog>
    </main>
  );
}
