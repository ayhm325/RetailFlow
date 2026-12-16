import { useCallback, useEffect, useState } from 'react';
import { BarChart3, Boxes, PackageCheck, TrendingUp } from 'lucide-react';
import type { ApiError } from '@/api/client';
import type {
  MerchantInventoryReportDto,
  MerchantOrdersBreakdownReportDto,
  MerchantReportQueryParams,
  MerchantSalesReportDto,
} from '@/api/contracts';
import { merchantApi } from '@/api/endpoints';
import { ApiErrorBanner } from '@/components/shared/ApiErrorBanner';
import { Badge } from '@/components/ui/badge';
import { Button } from '@/components/ui/button';
import { Card, CardContent, CardDescription, CardHeader, CardTitle } from '@/components/ui/card';
import { Input } from '@/components/ui/input';
import { useAppPreferences } from '@/lib/app-preferences';
import { formatMoneyAmount } from '@/lib/format';
import {
  getFulfillmentModeLabel,
  getFulfillmentStatusLabel,
  getOrderStatusLabel,
  getPaymentStatusLabel,
} from '@/lib/order-labels';
import { InventoryAdjustmentOperationType } from '@/api/contracts';
import { isAbortError, toApiError } from './merchant-labels';
import { MerchantEmptyState } from './shared/MerchantEmptyState';

function getInventoryOperationLabel(op: InventoryAdjustmentOperationType, isAr: boolean): string {
  switch (op) {
    case InventoryAdjustmentOperationType.InitialStock:
      return isAr ? 'رصيد ابتدائي' : 'Initial Stock';
    case InventoryAdjustmentOperationType.ManualIncrease:
      return isAr ? 'زيادة يدوية' : 'Manual Increase';
    case InventoryAdjustmentOperationType.ManualDecrease:
      return isAr ? 'نقص يدوي' : 'Manual Decrease';
    case InventoryAdjustmentOperationType.OrderCommitted:
      return isAr ? 'تخصيص لطلب' : 'Order Committed';
    case InventoryAdjustmentOperationType.WriteOffDamaged:
      return isAr ? 'إتلاف بضاعة' : 'Write-Off Damaged';
    case InventoryAdjustmentOperationType.WriteOffLost:
      return isAr ? 'بضاعة مفقودة' : 'Write-Off Lost';
    default:
      return isAr ? 'حركة مخزون' : 'Inventory Adjustment';
  }
}

type ReportTab = 'sales' | 'orders' | 'inventory';

interface MerchantReportsSectionProps {
  slug: string;
  onNavigate: (to: string) => void;
}

export function MerchantReportsSection({ slug, onNavigate }: MerchantReportsSectionProps) {
  const { isAr } = useAppPreferences();
  const [tab, setTab] = useState<ReportTab>('sales');
  const [preset, setPreset] = useState<'last7' | 'last30' | 'last90' | 'custom'>('last30');
  const [fromDate, setFromDate] = useState('');
  const [toDate, setToDate] = useState('');
  const [compare, setCompare] = useState<'previous' | 'none'>('previous');

  const [salesReport, setSalesReport] = useState<MerchantSalesReportDto | null>(null);
  const [ordersReport, setOrdersReport] = useState<MerchantOrdersBreakdownReportDto | null>(null);
  const [inventoryReport, setInventoryReport] = useState<MerchantInventoryReportDto | null>(null);
  const [loading, setLoading] = useState(true);
  const [error, setError] = useState<ApiError | null>(null);
  const [validationNote, setValidationNote] = useState<string | null>(null);

  const loadActiveReport = useCallback(
    async (signal?: AbortSignal) => {
      if (preset === 'custom' && (!fromDate || !toDate)) {
        setValidationNote(
          isAr ? 'اختر تاريخ البداية والنهاية للنطاق المخصص.' : 'Select both start and end dates for a custom range.'
        );
        return;
      }

      setValidationNote(null);
      setLoading(true);
      setError(null);

      const query: MerchantReportQueryParams =
        preset === 'custom' ? { preset, fromDate, toDate, compare } : { preset, compare };

      try {
        if (tab === 'sales') {
          const data = await merchantApi.getSalesReport(slug, query, signal);
          if (!signal?.aborted) setSalesReport(data);
        } else if (tab === 'orders') {
          const data = await merchantApi.getOrdersReport(slug, query, signal);
          if (!signal?.aborted) setOrdersReport(data);
        } else {
          const data = await merchantApi.getInventoryReport(slug, query, signal);
          if (!signal?.aborted) setInventoryReport(data);
        }
      } catch (err) {
        if (signal?.aborted || isAbortError(err)) return;
        setError(toApiError(err, 'Failed to load report'));
      } finally {
        if (!signal?.aborted) setLoading(false);
      }
    },
    [slug, tab, preset, fromDate, toDate, compare, isAr]
  );

  useEffect(() => {
    const controller = new AbortController();
    void Promise.resolve().then(() => {
      if (!controller.signal.aborted) {
        return loadActiveReport(controller.signal);
      }
      return undefined;
    });
    return () => controller.abort();
  }, [loadActiveReport]);

  const maxDailySales = salesReport
    ? Math.max(1, ...salesReport.dailySeries.map(d => d.salesAmount))
    : 1;

  return (
    <div className="space-y-4">
      <Card>
        <CardHeader className="flex flex-col gap-3 sm:flex-row sm:items-center sm:justify-between">
          <div>
            <CardTitle className="flex items-center gap-2 text-lg">
              <BarChart3 className="size-5 text-primary" aria-hidden="true" />
              <span>{isAr ? 'مركز التقارير التشغيلية' : 'Operational Reports Center'}</span>
            </CardTitle>
            <CardDescription>
              {isAr
                ? 'تقارير المبيعات المؤكدة وحالات الطلبات والمخزون حسب توقيت المتجر.'
                : 'Confirmed product sales, order pipeline states, and inventory movement reports in store timezone.'}
            </CardDescription>
          </div>

          <div className="flex flex-wrap items-center gap-2">
            {(
              [
                ['sales', isAr ? 'المبيعات' : 'Sales', TrendingUp],
                ['orders', isAr ? 'الطلبات' : 'Orders', PackageCheck],
                ['inventory', isAr ? 'المخزون' : 'Inventory', Boxes],
              ] as const
            ).map(([key, label, Icon]) => (
              <Button
                key={key}
                type="button"
                size="sm"
                variant={tab === key ? 'default' : 'outline'}
                onClick={() => setTab(key)}
              >
                <Icon className="size-4" aria-hidden="true" />
                <span>{label}</span>
              </Button>
            ))}
          </div>
        </CardHeader>

        <CardContent className="space-y-3 border-t border-border pt-4">
          <div className="flex flex-wrap items-end gap-2">
            <div className="space-y-1">
              <label htmlFor="report-preset" className="block text-xs font-medium text-muted-foreground">
                {isAr ? 'الفترة الزمنية' : 'Date range'}
              </label>
              <select
                id="report-preset"
                aria-label={isAr ? 'الفترة الزمنية' : 'Date range'}
                value={preset}
                onChange={e => setPreset(e.target.value as typeof preset)}
                className="h-9 rounded-[var(--radius-control)] border border-input bg-card px-2.5 text-xs"
              >
                <option value="last7">{isAr ? 'آخر 7 أيام' : 'Last 7 days'}</option>
                <option value="last30">{isAr ? 'آخر 30 يوماً' : 'Last 30 days'}</option>
                <option value="last90">{isAr ? 'آخر 90 يوماً' : 'Last 90 days'}</option>
                <option value="custom">{isAr ? 'نطاق مخصص' : 'Custom range'}</option>
              </select>
            </div>

            {preset === 'custom' && (
              <>
                <div className="space-y-1">
                  <label htmlFor="report-from" className="block text-xs font-medium text-muted-foreground">
                    {isAr ? 'من تاريخ' : 'From'}
                  </label>
                  <Input
                    id="report-from"
                    type="date"
                    value={fromDate}
                    onChange={e => setFromDate(e.target.value)}
                    className="h-9 w-36 text-xs"
                  />
                </div>
                <div className="space-y-1">
                  <label htmlFor="report-to" className="block text-xs font-medium text-muted-foreground">
                    {isAr ? 'إلى تاريخ' : 'To'}
                  </label>
                  <Input
                    id="report-to"
                    type="date"
                    value={toDate}
                    onChange={e => setToDate(e.target.value)}
                    className="h-9 w-36 text-xs"
                  />
                </div>
              </>
            )}

            {tab === 'sales' && (
              <div className="space-y-1">
                <label htmlFor="report-compare" className="block text-xs font-medium text-muted-foreground">
                  {isAr ? 'المقارنة' : 'Comparison'}
                </label>
                <select
                  id="report-compare"
                  aria-label={isAr ? 'المقارنة' : 'Comparison'}
                  value={compare}
                  onChange={e => setCompare(e.target.value as 'previous' | 'none')}
                  className="h-9 rounded-[var(--radius-control)] border border-input bg-card px-2.5 text-xs"
                >
                  <option value="previous">{isAr ? 'مقارنة بالفترة السابقة' : 'Previous period'}</option>
                  <option value="none">{isAr ? 'بدون مقارنة' : 'No comparison'}</option>
                </select>
              </div>
            )}

            <Button type="button" size="sm" variant="outline" onClick={() => void loadActiveReport()}>
              {isAr ? 'تحديث' : 'Refresh'}
            </Button>
          </div>

          {validationNote && <p className="text-xs text-destructive">{validationNote}</p>}
        </CardContent>
      </Card>

      {error && (
        <div className="space-y-2">
          <ApiErrorBanner error={error} />
          <Button type="button" size="sm" variant="outline" onClick={() => void loadActiveReport()}>
            {isAr ? 'إعادة المحاولة' : 'Retry'}
          </Button>
        </div>
      )}

      {loading ? (
        <Card>
          <CardContent className="py-10 text-center text-sm text-muted-foreground" role="status">
            {isAr ? 'جاري تحميل التقرير...' : 'Loading report...'}
          </CardContent>
        </Card>
      ) : tab === 'sales' && salesReport ? (
        <div className="space-y-4">
          <div className="grid grid-cols-1 gap-3 sm:grid-cols-2 lg:grid-cols-4">
            <Card>
              <CardHeader className="pb-1">
                <CardDescription>{isAr ? 'مبيعات المنتجات المؤكدة' : 'Confirmed Product Sales'}</CardDescription>
                <CardTitle className="text-xl">
                  {formatMoneyAmount(salesReport.confirmedProductSales, isAr ? 'ar-JO' : 'en-US', salesReport.currencyCode)}
                </CardTitle>
              </CardHeader>
              {salesReport.previousConfirmedProductSales !== null && (
                <CardContent className="text-xs text-muted-foreground">
                  {isAr ? 'الفترة السابقة: ' : 'Previous: '}
                  {formatMoneyAmount(salesReport.previousConfirmedProductSales, isAr ? 'ar-JO' : 'en-US', salesReport.currencyCode)}
                </CardContent>
              )}
            </Card>

            <Card>
              <CardHeader className="pb-1">
                <CardDescription>{isAr ? 'الطلبات المؤكدة' : 'Confirmed Orders'}</CardDescription>
                <CardTitle className="text-xl">{salesReport.confirmedOrders}</CardTitle>
              </CardHeader>
              {salesReport.previousConfirmedOrders !== null && (
                <CardContent className="text-xs text-muted-foreground">
                  {isAr ? 'الفترة السابقة: ' : 'Previous: '}
                  {salesReport.previousConfirmedOrders}
                </CardContent>
              )}
            </Card>

            <Card>
              <CardHeader className="pb-1">
                <CardDescription>{isAr ? 'الوحدات المباعة' : 'Units Sold'}</CardDescription>
                <CardTitle className="text-xl">{salesReport.unitsSold}</CardTitle>
              </CardHeader>
              {salesReport.previousUnitsSold !== null && (
                <CardContent className="text-xs text-muted-foreground">
                  {isAr ? 'الفترة السابقة: ' : 'Previous: '}
                  {salesReport.previousUnitsSold}
                </CardContent>
              )}
            </Card>

            <Card>
              <CardHeader className="pb-1">
                <CardDescription>{isAr ? 'متوسط قيمة الطلب' : 'Average Order Value'}</CardDescription>
                <CardTitle className="text-xl">
                  {formatMoneyAmount(salesReport.averageOrderValue, isAr ? 'ar-JO' : 'en-US', salesReport.currencyCode)}
                </CardTitle>
              </CardHeader>
              {salesReport.previousAverageOrderValue !== null && (
                <CardContent className="text-xs text-muted-foreground">
                  {isAr ? 'الفترة السابقة: ' : 'Previous: '}
                  {formatMoneyAmount(salesReport.previousAverageOrderValue, isAr ? 'ar-JO' : 'en-US', salesReport.currencyCode)}
                </CardContent>
              )}
            </Card>
          </div>

          <Card>
            <CardHeader>
              <CardTitle className="text-sm">
                {isAr ? 'السلسلة اليومية لمبيعات المنتجات المؤكدة' : 'Daily Confirmed Product Sales'}
              </CardTitle>
              <CardDescription>
                {salesReport.fromDate} → {salesReport.toDate} ({salesReport.timeZoneId})
              </CardDescription>
            </CardHeader>
            <CardContent>
              {salesReport.dailySeries.length === 0 ? (
                <MerchantEmptyState
                  icon={TrendingUp}
                  title={isAr ? 'لا توجد بيانات' : 'No data in period'}
                  description={isAr ? 'لم تسجل طلبات مؤكدة خلال هذه الفترة.' : 'No confirmed orders in this date range.'}
                />
              ) : (
                <div className="flex h-36 items-end gap-1 overflow-x-auto pb-1">
                  {salesReport.dailySeries.map(pt => {
                    const pct = Math.max(4, Math.round((pt.salesAmount / maxDailySales) * 100));
                    return (
                      <div
                        key={pt.date}
                        title={`${pt.date}: ${pt.salesAmount} (${pt.ordersCount})`}
                        className="flex min-w-3 flex-1 flex-col items-center justify-end"
                      >
                        <div
                          className="w-full rounded-t bg-primary/80 transition-all hover:bg-primary"
                          style={{ height: `${pt.salesAmount > 0 ? pct : 4}%` }}
                        />
                      </div>
                    );
                  })}
                </div>
              )}
            </CardContent>
          </Card>

          <div className="grid grid-cols-1 gap-4 lg:grid-cols-2">
            <Card>
              <CardHeader>
                <CardTitle className="text-sm">{isAr ? 'المبيعات حسب التصنيف' : 'Sales by Category'}</CardTitle>
              </CardHeader>
              <CardContent>
                {salesReport.byCategory.length === 0 ? (
                  <p className="text-xs text-muted-foreground">{isAr ? 'لا توجد مبيعات مصنفة.' : 'No category sales in range.'}</p>
                ) : (
                  <div className="overflow-x-auto">
                    <table className="w-full text-start text-xs">
                      <thead>
                        <tr className="border-b border-border text-muted-foreground">
                          <th className="py-2 text-start">{isAr ? 'التصنيف' : 'Category'}</th>
                          <th className="py-2 text-end">{isAr ? 'الوحدات' : 'Units'}</th>
                          <th className="py-2 text-end">{isAr ? 'المبيعات' : 'Sales'}</th>
                        </tr>
                      </thead>
                      <tbody>
                        {salesReport.byCategory.map(row => (
                          <tr key={row.categoryId} className="border-b border-border/50">
                            <td className="py-2 font-medium">{row.categoryName}</td>
                            <td className="py-2 text-end">{row.unitsSold}</td>
                            <td className="py-2 text-end">
                              {formatMoneyAmount(row.confirmedProductSales, isAr ? 'ar-JO' : 'en-US', salesReport.currencyCode)}
                            </td>
                          </tr>
                        ))}
                      </tbody>
                    </table>
                  </div>
                )}
              </CardContent>
            </Card>

            <Card>
              <CardHeader>
                <CardTitle className="text-sm">{isAr ? 'أعلى المنتجات مبيعاً' : 'Top Products'}</CardTitle>
              </CardHeader>
              <CardContent>
                {salesReport.topProducts.length === 0 ? (
                  <p className="text-xs text-muted-foreground">{isAr ? 'لا توجد مبيعات منتجات.' : 'No product sales in range.'}</p>
                ) : (
                  <div className="overflow-x-auto">
                    <table className="w-full text-start text-xs">
                      <thead>
                        <tr className="border-b border-border text-muted-foreground">
                          <th className="py-2 text-start">{isAr ? 'المنتج' : 'Product'}</th>
                          <th className="py-2 text-end">{isAr ? 'الوحدات' : 'Units'}</th>
                          <th className="py-2 text-end">{isAr ? 'المبيعات' : 'Sales'}</th>
                        </tr>
                      </thead>
                      <tbody>
                        {salesReport.topProducts.map(row => (
                          <tr key={row.productId} className="border-b border-border/50">
                            <td className="py-2 font-medium">{row.productName}</td>
                            <td className="py-2 text-end">{row.unitsSold}</td>
                            <td className="py-2 text-end">
                              {formatMoneyAmount(row.confirmedProductSales, isAr ? 'ar-JO' : 'en-US', salesReport.currencyCode)}
                            </td>
                          </tr>
                        ))}
                      </tbody>
                    </table>
                  </div>
                )}
              </CardContent>
            </Card>
          </div>
        </div>
      ) : tab === 'orders' && ordersReport ? (
        <div className="space-y-4">
          <div className="grid grid-cols-1 gap-3 sm:grid-cols-2 lg:grid-cols-4">
            <Card>
              <CardHeader className="pb-1">
                <CardDescription>{isAr ? 'إجمالي الطلبات' : 'Total Orders'}</CardDescription>
                <CardTitle className="text-xl">{ordersReport.totalOrders}</CardTitle>
              </CardHeader>
            </Card>
            <Card>
              <CardHeader className="pb-1">
                <CardDescription>{isAr ? 'المحصّل عند الاستلام (COD)' : 'COD Collected'}</CardDescription>
                <CardTitle className="text-xl">
                  {formatMoneyAmount(ordersReport.codCollectedAmount, isAr ? 'ar-JO' : 'en-US', ordersReport.currencyCode)}
                </CardTitle>
              </CardHeader>
            </Card>
            <Card>
              <CardHeader className="pb-1">
                <CardDescription>{isAr ? 'ذمم COD مؤكدة غير محصّلة' : 'Confirmed Unpaid COD Exposure'}</CardDescription>
                <CardTitle className="text-xl">
                  {formatMoneyAmount(ordersReport.confirmedUnpaidCodExposure, isAr ? 'ar-JO' : 'en-US', ordersReport.currencyCode)}
                </CardTitle>
              </CardHeader>
            </Card>
            <Card>
              <CardHeader className="pb-1">
                <CardDescription>{isAr ? 'طلبات قيد الانتظار' : 'Pending Awaiting COD'}</CardDescription>
                <CardTitle className="text-xl">
                  {formatMoneyAmount(ordersReport.pendingAwaitingCodAmount, isAr ? 'ar-JO' : 'en-US', ordersReport.currencyCode)}
                </CardTitle>
              </CardHeader>
            </Card>
          </div>

          <div className="grid grid-cols-1 gap-4 lg:grid-cols-2">
            <Card>
              <CardHeader>
                <CardTitle className="text-sm">{isAr ? 'توزيع الحالات التجارية' : 'By Order Status'}</CardTitle>
              </CardHeader>
              <CardContent className="space-y-2 text-xs">
                {ordersReport.byOrderStatus.map(r => (
                  <div key={r.orderStatus} className="flex items-center justify-between border-b border-border/40 py-1.5">
                    <span>{getOrderStatusLabel(r.orderStatus, isAr)}</span>
                    <div className="flex items-center gap-3">
                      <Badge variant="outline">{r.count}</Badge>
                      <span>{formatMoneyAmount(r.orderTotalSum, isAr ? 'ar-JO' : 'en-US', ordersReport.currencyCode)}</span>
                    </div>
                  </div>
                ))}
              </CardContent>
            </Card>

            <Card>
              <CardHeader>
                <CardTitle className="text-sm">{isAr ? 'توزيع التنفيذ والتحصيل' : 'By Fulfillment & Payment'}</CardTitle>
              </CardHeader>
              <CardContent className="space-y-2 text-xs">
                {ordersReport.byFulfillmentStatus.map(r => (
                  <div key={r.fulfillmentStatus} className="flex items-center justify-between border-b border-border/40 py-1.5">
                    <span>{getFulfillmentStatusLabel(r.fulfillmentStatus, isAr)}</span>
                    <Badge variant="outline">{r.count}</Badge>
                  </div>
                ))}
                {ordersReport.byPaymentStatus.map(r => (
                  <div key={`pay-${r.paymentStatus}`} className="flex items-center justify-between border-b border-border/40 py-1.5">
                    <span>{getPaymentStatusLabel(r.paymentStatus, isAr)}</span>
                    <Badge variant="secondary">{r.count}</Badge>
                  </div>
                ))}
                {ordersReport.byFulfillmentMode.map(r => (
                  <div key={`mode-${r.fulfillmentMode}`} className="flex items-center justify-between py-1.5">
                    <span>{getFulfillmentModeLabel(r.fulfillmentMode, isAr)}</span>
                    <Badge variant="outline">{r.count}</Badge>
                  </div>
                ))}
              </CardContent>
            </Card>
          </div>
        </div>
      ) : tab === 'inventory' && inventoryReport ? (
        <div className="space-y-4">
          <div className="grid grid-cols-1 gap-3 sm:grid-cols-2 lg:grid-cols-4">
            <Card>
              <CardHeader className="pb-1">
                <CardDescription>{isAr ? 'المتاح للبيع' : 'Total Available Units'}</CardDescription>
                <CardTitle className="text-xl">{inventoryReport.snapshot.totalAvailableUnits}</CardTitle>
              </CardHeader>
            </Card>
            <Card>
              <CardHeader className="pb-1">
                <CardDescription>{isAr ? 'الوحدات المحجوزة' : 'Reserved Units'}</CardDescription>
                <CardTitle className="text-xl">{inventoryReport.snapshot.totalReservedUnits}</CardTitle>
              </CardHeader>
            </Card>
            <Card>
              <CardHeader className="pb-1">
                <CardDescription>{isAr ? 'مخزون منخفض' : 'Low Stock Products'}</CardDescription>
                <CardTitle className="text-xl">{inventoryReport.snapshot.lowStockCount}</CardTitle>
              </CardHeader>
            </Card>
            <Card>
              <CardHeader className="pb-1">
                <CardDescription>{isAr ? 'نفاد المخزون' : 'Out of Stock Products'}</CardDescription>
                <CardTitle className="text-xl">{inventoryReport.snapshot.outOfStockCount}</CardTitle>
              </CardHeader>
            </Card>
          </div>

          <div className="grid grid-cols-1 gap-4 lg:grid-cols-2">
            <Card>
              <CardHeader>
                <CardTitle className="text-sm">{isAr ? 'ملخص حركات المخزون' : 'Inventory Movements Summary'}</CardTitle>
              </CardHeader>
              <CardContent>
                {inventoryReport.movementSummary.length === 0 ? (
                  <p className="text-xs text-muted-foreground">{isAr ? 'لا توجد حركات خلال الفترة.' : 'No movements in range.'}</p>
                ) : (
                  <div className="space-y-2 text-xs">
                    {inventoryReport.movementSummary.map(m => (
                      <div key={m.operationType} className="flex items-center justify-between border-b border-border/40 py-1.5">
                        <span>{getInventoryOperationLabel(m.operationType, isAr)}</span>
                        <div className="flex items-center gap-3">
                          <Badge variant="outline">{m.eventCount}</Badge>
                          <span dir="ltr">{m.netQuantityDelta >= 0 ? `+${m.netQuantityDelta}` : m.netQuantityDelta}</span>
                        </div>
                      </div>
                    ))}
                  </div>
                )}
              </CardContent>
            </Card>

            <Card>
              <CardHeader className="flex flex-row items-center justify-between">
                <CardTitle className="text-sm">{isAr ? 'منتجات تحتاج متابعة المخزون' : 'Low / Out-of-Stock Published Products'}</CardTitle>
                <Button
                  type="button"
                  size="sm"
                  variant="ghost"
                  className="h-7 text-xs"
                  onClick={() => onNavigate(`/s/${encodeURIComponent(slug)}/merchant/products`)}
                >
                  {isAr ? 'إدارة المنتجات' : 'Manage Products'}
                </Button>
              </CardHeader>
              <CardContent>
                {inventoryReport.attentionProducts.length === 0 ? (
                  <p className="text-xs text-muted-foreground">{isAr ? 'جميع المنتجات المنشورة بمخزون سليم.' : 'All published products are stocked.'}</p>
                ) : (
                  <div className="space-y-2 text-xs">
                    {inventoryReport.attentionProducts.map(p => (
                      <div key={p.productId} className="flex items-center justify-between border-b border-border/40 py-1.5">
                        <span className="font-medium">{p.name}</span>
                        <Badge variant={p.available <= 0 ? 'destructive' : 'secondary'}>
                          {isAr ? `متاح: ${p.available}` : `Avail: ${p.available}`}
                        </Badge>
                      </div>
                    ))}
                  </div>
                )}
              </CardContent>
            </Card>
          </div>
        </div>
      ) : null}
    </div>
  );
}
