import { useEffect, useState } from 'react';
import type { ApiError } from '@/api/client';
import { OrderStatus, type AuthenticatedUserDto, type PagedOrdersResponse } from '@/api/contracts';
import { customerApi } from '@/api/endpoints';
import { ApiErrorBanner } from '@/components/shared/ApiErrorBanner';
import { Badge } from '@/components/ui/badge';
import { Button } from '@/components/ui/button';
import { Card, CardContent, CardHeader, CardTitle } from '@/components/ui/card';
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
                    <TableHead>{isAr ? 'الحالة' : 'Status'}</TableHead>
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
                      <TableCell>
                        <Badge variant={o.orderStatus === OrderStatus.Completed ? 'success' : 'outline'}>
                          {o.orderStatus}
                        </Badge>
                      </TableCell>
                      <TableCell>
                        {formatNumber(o.total, locale)} <bdi dir="ltr">{o.currencyCode}</bdi>
                      </TableCell>
                      <TableCell>
                        {o.orderStatus === OrderStatus.Pending && (
                          <Button
                            size="sm"
                            variant="destructive"
                            onClick={async () => {
                              await customerApi.cancelOrder(slug, o.id, undefined, o.version);
                              setReloadTick(t => t + 1);
                            }}
                          >
                            {isAr ? 'إلغاء' : 'Cancel'}
                          </Button>
                        )}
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
    </main>
  );
}
