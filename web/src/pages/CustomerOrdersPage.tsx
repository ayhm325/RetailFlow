import { useEffect, useState } from 'react';
import type { ApiError } from '@/api/client';
import { OrderStatus, type AuthenticatedUserDto, type OrderDto } from '@/api/contracts';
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
  const [orders, setOrders] = useState<OrderDto[]>([]);
  const [loading, setLoading] = useState(Boolean(user));
  const [error, setError] = useState<ApiError | null>(null);
  const [reloadTick, setReloadTick] = useState(0);

  useEffect(() => {
    if (!user) return;
    const controller = new AbortController();
    customerApi
      .getOrders(slug, controller.signal)
      .then(res => {
        if (!controller.signal.aborted) setOrders(res);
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

  return (
    <main className="mx-auto max-w-5xl space-y-5 p-4 sm:p-6">
      <ApiErrorBanner error={error} />
      <Card>
        <CardHeader>
          <CardTitle>{isAr ? 'سجل الطلبات' : 'Order History'}</CardTitle>
        </CardHeader>
        <CardContent>
          {loading ? (
            <p className="text-sm text-muted-foreground">{isAr ? 'جارٍ التحميل...' : 'Loading...'}</p>
          ) : orders.length === 0 ? (
            <p className="py-6 text-center text-sm text-muted-foreground">
              {isAr ? 'لا توجد طلبات حتى الآن.' : 'No orders yet.'}
            </p>
          ) : (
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
                {orders.map(o => (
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
          )}
        </CardContent>
      </Card>
    </main>
  );
}
