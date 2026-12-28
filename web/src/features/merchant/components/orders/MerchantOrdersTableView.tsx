import type { ReactNode } from 'react';
import { Printer, Search, ShoppingCart } from 'lucide-react';
import type { ApiError } from '@/api/client';
import type { OrderDto, PagedOrdersResponse } from '@/api/contracts';
import { ApiErrorBanner } from '@/components/shared/ApiErrorBanner';
import { DataTableBulkActions } from '@/components/shared/DataTableBulkActions';
import { Badge } from '@/components/ui/badge';
import { Button } from '@/components/ui/button';
import { Checkbox } from '@/components/ui/checkbox';
import { Skeleton } from '@/components/ui/skeleton';
import {
  Table,
  TableBody,
  TableCaption,
  TableCell,
  TableHead,
  TableHeader,
  TableRow,
} from '@/components/ui/table';
import { formatDateTime, formatMoneyAmount, formatNumber } from '@/lib/format';
import { SectionErrorState } from '../MerchantFeedbackBanners';
import {
  getFulfillmentModeLabel,
  getOrderReservationSummaryPresentation,
} from '../merchant-labels';
import { MerchantDataTable } from '../shared/MerchantDataTable';
import { MerchantEmptyState } from '../shared/MerchantEmptyState';
import { MerchantStatusBadge } from '../shared/MerchantStatusBadge';

export function MerchantOrdersTableView({
  slug,
  isAr,
  locale,
  isCompactViewport,
  ordersPage,
  loading,
  dateRangeInvalid,
  activeLoadError,
  hasActiveFilters,
  selectedOrderMap,
  selectedCount,
  allVisibleSelected,
  someVisibleSelected,
  onToggleOrderSelection,
  onToggleSelectAllVisible,
  onOpenBatchPrint,
  onClearSelection,
  onReloadPage,
  onResetAllFilters,
  onNavigate,
  renderOrderActions,
}: {
  slug: string;
  isAr: boolean;
  locale: string;
  isCompactViewport: boolean;
  ordersPage: PagedOrdersResponse | null;
  loading: boolean;
  dateRangeInvalid: boolean;
  activeLoadError: ApiError | null;
  hasActiveFilters: boolean;
  selectedOrderMap: Record<string, OrderDto>;
  selectedCount: number;
  allVisibleSelected: boolean;
  someVisibleSelected: boolean;
  onToggleOrderSelection: (order: OrderDto) => void;
  onToggleSelectAllVisible: () => void;
  onOpenBatchPrint: () => void;
  onClearSelection: () => void;
  onReloadPage: () => void;
  onResetAllFilters: () => void;
  onNavigate: (to: string) => void;
  renderOrderActions: (order: OrderDto) => ReactNode;
}) {
  return (
    <>
      {selectedCount > 0 && (
        <div className="px-4 sm:px-6">
          <DataTableBulkActions
            selectedCount={selectedCount}
            ariaLabel={isAr ? 'الطلبات المحددة' : 'Selected orders'}
            selectedLabel={
              isAr
                ? `تم تحديد ${formatNumber(selectedCount, locale)} طلب`
                : `${formatNumber(selectedCount, locale)} selected`
            }
            scopeHint={isAr ? 'في هذه الصفحة' : 'on this page'}
            clearLabel={isAr ? 'إلغاء التحديد' : 'Clear selection'}
            onClearSelection={onClearSelection}
          >
            <Button type="button" size="sm" variant="outline" onClick={onOpenBatchPrint}>
              <Printer className="size-3.5" aria-hidden="true" />
              <span>{isAr ? 'طباعة بوالص التجهيز' : 'Print Packing Slips'}</span>
            </Button>
          </DataTableBulkActions>
        </div>
      )}

      {dateRangeInvalid && (
        <p role="alert" className="px-4 text-xs text-destructive sm:px-6">
          {isAr
            ? 'تاريخ البداية يجب أن يكون أقدم من أو مساوياً لتاريخ النهاية.'
            : 'Start date must be on or before end date.'}
        </p>
      )}

      {activeLoadError && !ordersPage ? (
        <SectionErrorState
          error={activeLoadError}
          slug={slug}
          onRetry={onReloadPage}
          onNavigate={onNavigate}
        />
      ) : loading && !ordersPage ? (
        <div role="status" aria-live="polite" className="space-y-3 px-4 sm:px-6">
          <span className="sr-only">{isAr ? 'جارٍ تحميل الطلبات...' : 'Loading orders...'}</span>
          <Skeleton className="h-12 w-full" />
          <Skeleton className="h-14 w-full" />
          <Skeleton className="h-14 w-full" />
          <Skeleton className="h-14 w-full" />
        </div>
      ) : !ordersPage || ordersPage.items.length === 0 ? (
        hasActiveFilters ? (
          <MerchantEmptyState
            variant="no-results"
            headingLevel="h2"
            icon={Search}
            title={
              isAr ? 'لا توجد طلبات تطابق الفلاتر الحالية.' : 'No orders match the current filters.'
            }
            description={
              isAr
                ? 'جرّب تعديل معايير البحث أو مسح الفلاتر لعرض جميع الطلبات.'
                : 'Try adjusting your search or clear active filters to view all orders.'
            }
            primaryAction={{
              label: isAr ? 'مسح الفلاتر' : 'Clear filters',
              onClick: onResetAllFilters,
            }}
          />
        ) : (
          <MerchantEmptyState
            variant="no-data"
            headingLevel="h2"
            icon={ShoppingCart}
            title={isAr ? 'لا توجد طلبات حتى الآن.' : 'No orders yet.'}
            description={
              isAr
                ? 'ستظهر طلبات العملاء هنا فور إتمام الشراء من واجهة المتجر.'
                : 'Customer orders will appear here as soon as checkouts complete on your storefront.'
            }
          />
        )
      ) : (
        <>
          {activeLoadError && <ApiErrorBanner error={activeLoadError} />}

          <MerchantDataTable
            isCompactViewport={isCompactViewport}
            desktopTable={
              <Table>
                <TableCaption className="sr-only">
                  {isAr ? 'جدول طلبات المتجر' : 'Store orders table'}
                </TableCaption>
                <TableHeader>
                  <TableRow>
                    <TableHead className="w-10 px-2.5">
                      <Checkbox
                        aria-label={isAr ? 'تحديد جميع طلبات الصفحة' : 'Select all orders on page'}
                        checked={someVisibleSelected ? 'indeterminate' : allVisibleSelected}
                        onCheckedChange={() => onToggleSelectAllVisible()}
                      />
                    </TableHead>
                    <TableHead className="px-2.5">{isAr ? 'رقم الطلب' : 'Order #'}</TableHead>
                    <TableHead className="px-2.5">{isAr ? 'التاريخ والعميل' : 'Date & Customer'}</TableHead>
                    <TableHead className="px-2.5">{isAr ? 'التسليم' : 'Fulfillment Mode'}</TableHead>
                    <TableHead className="px-2.5">{isAr ? 'حالة الطلب' : 'Order Status'}</TableHead>
                    <TableHead className="px-2.5">{isAr ? 'التنفيذ والدفع' : 'Fulfillment & Payment'}</TableHead>
                    <TableHead className="px-2.5">{isAr ? 'الإجمالي' : 'Total'}</TableHead>
                    <TableHead className="px-2.5">{isAr ? 'الإجراءات' : 'Actions'}</TableHead>
                  </TableRow>
                </TableHeader>
                <TableBody>
                  {ordersPage.items.map(order => {
                    const resSt = getOrderReservationSummaryPresentation(
                      order.reservationSummary,
                      isAr
                    );
                    const shortCustomer = order.customerId.slice(0, 8);

                    return (
                      <TableRow key={order.id}>
                        <TableCell className="w-10 px-2.5">
                          <Checkbox
                            aria-label={
                              isAr
                                ? `تحديد الطلب ${order.orderNumber}`
                                : `Select order ${order.orderNumber}`
                            }
                            checked={Boolean(selectedOrderMap[order.id])}
                            onCheckedChange={() => onToggleOrderSelection(order)}
                          />
                        </TableCell>
                        <TableCell className="px-2.5 text-xs font-semibold">
                          <bdi dir="ltr">{order.orderNumber}</bdi>
                        </TableCell>
                        <TableCell className="px-2.5">
                          <div className="space-y-0.5">
                            <div className="text-xs font-medium text-foreground">
                              {formatDateTime(new Date(order.createdAtUtc), locale, {
                                dateStyle: 'short',
                                timeStyle: 'short',
                              })}
                            </div>
                            <div className="text-xs text-muted-foreground">
                              {isAr ? 'العميل:' : 'Customer:'}{' '}
                              <bdi dir="ltr">
                                {shortCustomer}
                              </bdi>
                            </div>
                          </div>
                        </TableCell>
                        <TableCell className="px-2.5">
                          <div className="space-y-0.5">
                            <div className="text-xs font-medium">
                              {getFulfillmentModeLabel(order.fulfillmentMode, isAr)}
                            </div>
                            {order.deliveryZoneName && (
                              <div className="text-xs text-muted-foreground">
                                {order.deliveryZoneName}
                              </div>
                            )}
                          </div>
                        </TableCell>
                        <TableCell className="px-2.5">
                          <div className="flex flex-col items-start gap-1">
                            <MerchantStatusBadge domain="order" state={order.orderStatus} />
                            <span className="text-[11px] text-muted-foreground">
                              {resSt.label}
                            </span>
                          </div>
                        </TableCell>
                        <TableCell className="px-2.5">
                          <div className="flex flex-col items-start gap-1">
                            <MerchantStatusBadge domain="fulfillment" state={order.fulfillmentStatus} />
                            <MerchantStatusBadge domain="payment" state={order.paymentStatus} />
                          </div>
                        </TableCell>
                        <TableCell className="px-2.5 font-semibold">
                          {formatMoneyAmount(order.total, locale, order.currencyCode)}{' '}
                          <bdi dir="ltr">{order.currencyCode}</bdi>
                        </TableCell>
                        <TableCell className="px-2.5 whitespace-normal">
                          {renderOrderActions(order)}
                        </TableCell>
                      </TableRow>
                    );
                  })}
                </TableBody>
              </Table>
            }
            mobileCards={
              <div className="space-y-2.5 px-4 sm:px-6">
                {ordersPage.items.map(order => (
                  <div
                    key={order.id}
                    className="space-y-2.5 rounded-[var(--radius-card)] border border-border bg-[var(--merchant-card-default)] p-3.5"
                  >
                    <div className="flex flex-wrap items-start justify-between gap-2">
                      <div className="flex items-center gap-2">
                        <Checkbox
                          aria-label={
                            isAr
                              ? `تحديد الطلب ${order.orderNumber}`
                              : `Select order ${order.orderNumber}`
                          }
                          checked={Boolean(selectedOrderMap[order.id])}
                          onCheckedChange={() => onToggleOrderSelection(order)}
                        />
                        <div className="text-sm font-bold text-foreground">
                          <bdi dir="ltr">{order.orderNumber}</bdi>
                        </div>
                        <div className="text-xs text-muted-foreground tabular-nums">
                          {formatDateTime(new Date(order.createdAtUtc), locale, {
                            dateStyle: 'short',
                            timeStyle: 'short',
                          })}
                        </div>
                      </div>
                      <div className="text-end text-sm font-semibold text-foreground tabular-nums">
                        {formatMoneyAmount(order.total, locale, order.currencyCode)}{' '}
                        <bdi dir="ltr">{order.currencyCode}</bdi>
                      </div>
                    </div>

                    <div className="flex flex-wrap gap-1.5">
                      <MerchantStatusBadge domain="order" state={order.orderStatus} />
                      <MerchantStatusBadge domain="fulfillment" state={order.fulfillmentStatus} />
                      <MerchantStatusBadge domain="payment" state={order.paymentStatus} />
                      <Badge variant="outline">
                        {getFulfillmentModeLabel(order.fulfillmentMode, isAr)}
                      </Badge>
                    </div>

                    <div className="text-xs text-muted-foreground">
                      {isAr ? 'مرجع العميل:' : 'Customer Ref:'}{' '}
                      <bdi dir="ltr">
                        {order.customerId.slice(0, 8)}
                      </bdi>
                    </div>

                    {renderOrderActions(order)}
                  </div>
                ))}
              </div>
            }
          />
        </>
      )}
    </>
  );
}
