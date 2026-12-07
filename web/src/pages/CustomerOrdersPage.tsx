import { useEffect, useState } from 'react';
import { CheckCircle2, RotateCcw } from 'lucide-react';
import type { ApiError } from '@/api/client';
import { OrderStatus, type AuthenticatedUserDto, type OrderDto, type PagedOrdersResponse } from '@/api/contracts';
import { customerApi } from '@/api/endpoints';
import { ApiErrorBanner } from '@/components/shared/ApiErrorBanner';
import { Badge } from '@/components/ui/badge';
import { Button } from '@/components/ui/button';
import { Card, CardContent, CardHeader, CardTitle } from '@/components/ui/card';
import {
  Dialog,
  DialogContent,
  DialogDescription,
  DialogFooter,
  DialogHeader,
  DialogTitle,
} from '@/components/ui/dialog';
import {
  Table,
  TableBody,
  TableCell,
  TableHead,
  TableHeader,
  TableRow,
} from '@/components/ui/table';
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

export function CustomerOrdersPage({
  slug,
  user,
  onNavigate,
}: {
  slug: string;
  user: AuthenticatedUserDto | null;
  onNavigate: (to: string) => void;
}) {
  const { isAr, locale } = useAppPreferences();
  const [ordersPage, setOrdersPage] = useState<PagedOrdersResponse | null>(null);
  const [page, setPage] = useState(1);
  const [settledKey, setSettledKey] = useState('');
  const [error, setError] = useState<ApiError | null>(null);
  const [feedback, setFeedback] = useState<string | null>(null);
  const [cancelTarget, setCancelTarget] = useState<OrderDto | null>(null);
  const [cancelling, setCancelling] = useState(false);
  const [reloadTick, setReloadTick] = useState(0);
  const queryKey = `${slug}|${user?.userId ?? ''}|${page}|${reloadTick}`;
  const loading = Boolean(user) && settledKey !== queryKey;

  useEffect(() => {
    if (!user) return;
    const controller = new AbortController();
    customerApi
      .getOrders(slug, page, 20, controller.signal)
      .then(res => {
        if (!controller.signal.aborted) {
          setOrdersPage(res);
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
  }, [slug, user, page, queryKey]);

  if (!user) {
    return (
      <main className="mx-auto max-w-2xl p-6">
        <Card>
          <CardHeader>
            <CardTitle>{isAr ? 'طلباتي' : 'My Orders'}</CardTitle>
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

  const items = ordersPage?.items ?? [];

  return (
    <main className="mx-auto max-w-5xl space-y-5 p-4 sm:p-6">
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
      <Card>
        <CardHeader className="flex-row items-center justify-between">
          <CardTitle>{isAr ? 'سجل الطلبات' : 'Order History'}</CardTitle>
          {ordersPage && (
            <span className="text-xs text-muted-foreground">
              {formatNumber(ordersPage.totalCount, locale)} {isAr ? 'طلب' : 'orders'}
            </span>
          )}
        </CardHeader>
        <CardContent className="space-y-4">
          {loading ? (
            <p className="text-sm text-muted-foreground">{isAr ? 'جارٍ التحميل...' : 'Loading...'}</p>
          ) : items.length === 0 ? (
            <p className="py-6 text-center text-sm text-muted-foreground">
              {isAr ? 'لا توجد طلبات حتى الآن.' : 'No orders yet.'}
            </p>
          ) : (
            <>
              <Table>
                <TableHeader>
                  <TableRow>
                    <TableHead>{isAr ? 'رقم الطلب' : 'Order #'}</TableHead>
                    <TableHead>{isAr ? 'التاريخ' : 'Date'}</TableHead>
                    <TableHead>{isAr ? 'طريقة الاستلام' : 'Fulfillment Mode'}</TableHead>
                    <TableHead>{isAr ? 'حالة الطلب' : 'Order'}</TableHead>
                    <TableHead>{isAr ? 'التنفيذ' : 'Fulfillment'}</TableHead>
                    <TableHead>{isAr ? 'الدفع' : 'Payment'}</TableHead>
                    <TableHead>{isAr ? 'الإجمالي' : 'Total'}</TableHead>
                    <TableHead />
                  </TableRow>
                </TableHeader>
                <TableBody>
                  {items.map(o => (
                    <TableRow key={o.id}>
                      <TableCell className="font-mono font-semibold">
                        <bdi dir="ltr">{o.orderNumber}</bdi>
                      </TableCell>
                      <TableCell>{formatDateTime(new Date(o.createdAtUtc), locale)}</TableCell>
                      <TableCell>{getFulfillmentModeLabel(o.fulfillmentMode, isAr)}</TableCell>
                      <TableCell>
                        <Badge variant={getOrderStatusVariant(o.orderStatus)}>
                          {getOrderStatusLabel(o.orderStatus, isAr)}
                        </Badge>
                      </TableCell>
                      <TableCell>
                        <Badge variant={getFulfillmentStatusVariant(o.fulfillmentStatus)}>
                          {getFulfillmentStatusLabel(o.fulfillmentStatus, isAr)}
                        </Badge>
                      </TableCell>
                      <TableCell>
                        <Badge variant={getPaymentStatusVariant(o.paymentStatus)}>
                          {getPaymentStatusLabel(o.paymentStatus, isAr)}
                        </Badge>
                      </TableCell>
                      <TableCell>
                        {formatNumber(o.total, locale)} <bdi dir="ltr">{o.currencyCode}</bdi>
                      </TableCell>
                      <TableCell>
                        <div className="flex flex-wrap gap-2">
                          <Button
                            size="sm"
                            variant="outline"
                            onClick={() =>
                              onNavigate(`/s/${encodeURIComponent(slug)}/orders/${encodeURIComponent(o.id)}`)
                            }
                          >
                            {isAr ? 'التفاصيل' : 'Details'}
                          </Button>
                          {o.orderStatus === OrderStatus.Pending && (
                            <Button
                              size="sm"
                              variant="destructive"
                              disabled={cancelling}
                              onClick={() => setCancelTarget(o)}
                            >
                              {isAr ? 'إلغاء' : 'Cancel'}
                            </Button>
                          )}
                        </div>
                      </TableCell>
                    </TableRow>
                  ))}
                </TableBody>
              </Table>

              {ordersPage && ordersPage.totalPages > 1 && (
                <div className="flex items-center justify-center gap-3">
                  <Button
                    size="sm"
                    variant="outline"
                    disabled={page <= 1}
                    onClick={() => setPage(p => Math.max(1, p - 1))}
                  >
                    {isAr ? 'السابق' : 'Previous'}
                  </Button>
                  <span className="text-sm font-medium">
                    {formatNumber(ordersPage.page, locale)} / {formatNumber(ordersPage.totalPages, locale)}
                  </span>
                  <Button
                    size="sm"
                    variant="outline"
                    disabled={page >= ordersPage.totalPages}
                    onClick={() => setPage(p => p + 1)}
                  >
                    {isAr ? 'التالي' : 'Next'}
                  </Button>
                </div>
              )}
            </>
          )}
        </CardContent>
      </Card>

      <Dialog open={Boolean(cancelTarget)} onOpenChange={open => !open && !cancelling && setCancelTarget(null)}>
        <DialogContent>
          <DialogHeader>
            <DialogTitle>{isAr ? 'تأكيد إلغاء الطلب' : 'Confirm Order Cancellation'}</DialogTitle>
            <DialogDescription>
              {cancelTarget
                ? isAr
                  ? `هل تريد إلغاء الطلب ${cancelTarget.orderNumber}؟`
                  : `Cancel order ${cancelTarget.orderNumber}?`
                : ''}
            </DialogDescription>
          </DialogHeader>
          <DialogFooter>
            <Button variant="outline" disabled={cancelling} onClick={() => setCancelTarget(null)}>
              {isAr ? 'تراجع' : 'Keep Order'}
            </Button>
            <Button
              variant="destructive"
              disabled={cancelling}
              onClick={async () => {
                if (!cancelTarget) return;
                setCancelling(true);
                setError(null);
                setFeedback(null);
                try {
                  await customerApi.cancelOrder(slug, cancelTarget.id, undefined, cancelTarget.version);
                  setCancelTarget(null);
                  setFeedback(isAr ? 'تم إلغاء الطلب بنجاح.' : 'Order cancelled successfully.');
                  setReloadTick(t => t + 1);
                } catch (err) {
                  setCancelTarget(null);
                  setError(err as ApiError);
                  setReloadTick(t => t + 1);
                } finally {
                  setCancelling(false);
                }
              }}
            >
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
