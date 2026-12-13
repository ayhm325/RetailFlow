import { useEffect, useState } from 'react';
import { ArrowLeft, CheckCircle2, ChevronLeft, ChevronRight, RotateCcw } from 'lucide-react';
import type { ApiError } from '@/api/client';
import type { AuthenticatedUserDto, OrderDto, PagedOrdersResponse } from '@/api/contracts';
import { customerApi } from '@/api/endpoints';
import { CancelOrderDialog } from '@/features/customer-orders/components/CancelOrderDialog';
import { CustomerOrderCard } from '@/features/customer-orders/components/CustomerOrderCard';
import { CustomerOrdersEmptyState } from '@/features/customer-orders/components/CustomerOrdersEmptyState';
import { ApiErrorBanner } from '@/components/shared/ApiErrorBanner';
import { StoreBreadcrumbs } from '@/components/shared/StoreBreadcrumbs';
import { Badge } from '@/components/ui/badge';
import { Button } from '@/components/ui/button';
import { Card, CardContent, CardDescription, CardHeader, CardTitle } from '@/components/ui/card';
import { Skeleton } from '@/components/ui/skeleton';
import { useAppPreferences } from '@/lib/app-preferences';
import { formatNumber } from '@/lib/format';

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
      <main className="mx-auto max-w-2xl px-4 py-8 sm:px-6">
        <Card className="border-border bg-card">
          <CardHeader>
            <CardTitle>{isAr ? 'طلباتي' : 'My Orders'}</CardTitle>
            <CardDescription>
              {isAr ? 'سجّل الدخول لعرض سجل طلباتك.' : 'Sign in to view your order history.'}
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

  const items = ordersPage?.items ?? [];

  const handleConfirmCancel = async () => {
    if (!cancelTarget || cancelling) return;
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
  };

  return (
    <main className="rf-customer-page mx-auto space-y-6">
      <StoreBreadcrumbs slug={slug} current={isAr ? 'طلباتي' : 'My Orders'} onNavigate={onNavigate} />
      <div className="flex flex-wrap items-center justify-between gap-3 border-b border-border/80 pb-4">
        <div className="space-y-1">
          <div className="flex flex-wrap items-center gap-2.5">
            <h1 className="text-2xl font-bold tracking-tight text-foreground sm:text-3xl">
              {isAr ? 'طلباتي' : 'My Orders'}
            </h1>
            {!loading && !error && ordersPage && (
              <Badge variant="secondary" className="border border-border tabular-nums">
                {formatNumber(ordersPage.totalCount, locale)} {isAr ? 'طلب' : 'orders'}
              </Badge>
            )}
          </div>
          <p className="text-sm text-muted-foreground">
            {isAr
              ? 'تابع حالة طلباتك وتفاصيل التوصيل والدفع.'
              : 'Review your placed orders, fulfillment progress, and payment status.'}
          </p>
        </div>

        <Button
          type="button"
          variant="outline"
          size="sm"
          onClick={() => onNavigate(`/s/${encodeURIComponent(slug)}`)}
          className="gap-1.5 bg-card"
        >
          <ArrowLeft className="size-4 rtl:rotate-180" aria-hidden="true" />
          <span>{isAr ? 'العودة إلى المتجر' : 'Continue Shopping'}</span>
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
        <div className="space-y-4" role="status" aria-label={isAr ? 'جارٍ تحميل الطلبات' : 'Loading orders'}>
          {[1, 2, 3].map(n => (
            <Skeleton key={n} className="h-36 w-full rounded-[var(--radius-card)]" />
          ))}
        </div>
      ) : error ? null : items.length === 0 ? (
        <CustomerOrdersEmptyState
          isAr={isAr}
          onBackToStorefront={() => onNavigate(`/s/${encodeURIComponent(slug)}`)}
        />
      ) : (
        <div className="space-y-4">
          {items.map(order => (
            <CustomerOrderCard
              key={order.id}
              order={order}
              isAr={isAr}
              locale={locale}
              cancelling={cancelling}
              onViewDetails={id =>
                onNavigate(`/s/${encodeURIComponent(slug)}/orders/${encodeURIComponent(id)}`)
              }
              onRequestCancel={setCancelTarget}
            />
          ))}

          {ordersPage && ordersPage.totalPages > 1 && (
            <nav
              aria-label={isAr ? 'ترقيم صفحات الطلبات' : 'Orders pagination'}
              className="flex items-center justify-center gap-3 pt-2"
            >
              <Button
                size="sm"
                variant="outline"
                disabled={page <= 1}
                onClick={() => setPage(p => Math.max(1, p - 1))}
                className="gap-1 bg-card"
              >
                <ChevronLeft className="size-4 rtl:rotate-180" aria-hidden="true" />
                <span>{isAr ? 'السابق' : 'Previous'}</span>
              </Button>
              <span className="text-sm font-medium text-muted-foreground tabular-nums">
                <bdi dir="ltr">
                  {formatNumber(ordersPage.page, locale)} / {formatNumber(ordersPage.totalPages, locale)}
                </bdi>
              </span>
              <Button
                size="sm"
                variant="outline"
                disabled={page >= ordersPage.totalPages}
                onClick={() => setPage(p => p + 1)}
                className="gap-1 bg-card"
              >
                <span>{isAr ? 'التالي' : 'Next'}</span>
                <ChevronRight className="size-4 rtl:rotate-180" aria-hidden="true" />
              </Button>
            </nav>
          )}
        </div>
      )}

      <CancelOrderDialog
        order={cancelTarget}
        open={Boolean(cancelTarget)}
        onOpenChange={open => !open && setCancelTarget(null)}
        cancelling={cancelling}
        isAr={isAr}
        onConfirm={handleConfirmCancel}
      />
    </main>
  );
}
