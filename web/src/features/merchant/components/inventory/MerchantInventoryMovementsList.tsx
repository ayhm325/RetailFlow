import { Eye, History, SearchX } from 'lucide-react';
import type { ApiError } from '@/api/client';
import type {
  MerchantInventoryMovementDto,
  MerchantPagedInventoryMovementsDto,
} from '@/api/contracts';
import { ApiErrorBanner } from '@/components/shared/ApiErrorBanner';
import { Badge } from '@/components/ui/badge';
import { Button } from '@/components/ui/button';
import {
  Table,
  TableBody,
  TableCaption,
  TableCell,
  TableHead,
  TableHeader,
  TableRow,
} from '@/components/ui/table';
import { formatDateTime } from '@/lib/format';
import {
  formatSignedDelta,
  getOperationPresentation,
} from '../../hooks/useMerchantInventoryMovementsData';
import { MerchantEmptyState } from '../shared/MerchantEmptyState';
import { MerchantDataTable } from '../shared/MerchantDataTable';
import { MerchantPagination } from '../shared/MerchantPagination';

interface MerchantInventoryMovementsListProps {
  isAr: boolean;
  locale: string;
  isCompactViewport: boolean;
  movementsPage: MerchantPagedInventoryMovementsDto;
  activeLoadError: ApiError | null;
  hasActiveFilters: boolean;
  loading: boolean;
  detailsOrderLoading: boolean;
  totalCount: number;
  totalPages: number;
  onResetAllFilters: () => void;
  onOpenRelatedOrder: (orderId: string) => void;
  onSelectMovement: (movement: MerchantInventoryMovementDto) => void;
  onPageChange: (page: number) => void;
}

export function MerchantInventoryMovementsList({
  isAr,
  locale,
  isCompactViewport,
  movementsPage,
  activeLoadError,
  hasActiveFilters,
  loading,
  detailsOrderLoading,
  totalCount,
  totalPages,
  onResetAllFilters,
  onOpenRelatedOrder,
  onSelectMovement,
  onPageChange,
}: MerchantInventoryMovementsListProps) {
  if (movementsPage.items.length === 0) {
    return hasActiveFilters ? (
      <MerchantEmptyState
        variant="no-results"
        headingLevel="h2"
        icon={SearchX}
        title={isAr ? 'لا توجد حركات تطابق التصفية المحددة.' : 'No movements match your filters.'}
        description={
          isAr
            ? 'جرّب تعديل النطاق الزمني أو نوع العملية أو مسح الفلاتر.'
            : 'Try adjusting the date range, operation type, or clearing active filters.'
        }
        primaryAction={{
          label: isAr ? 'مسح التصفية' : 'Clear filters',
          onClick: onResetAllFilters,
        }}
      />
    ) : (
      <MerchantEmptyState
        variant="no-data"
        headingLevel="h2"
        icon={History}
        title={isAr ? 'لا توجد حركات مخزون مسجلة بعد.' : 'No inventory movements recorded yet.'}
        description={
          isAr
            ? 'ستظهر هنا حركات المخزون التأسيسية واليدوية وخصومات الطلبات والشطب عند حدوثها.'
            : 'Initial stock, manual adjustments, COD commitments, and write-offs will appear here as they occur.'
        }
      />
    );
  }

  return (
    <>
      {activeLoadError && <ApiErrorBanner error={activeLoadError} />}

      <MerchantDataTable
        isCompactViewport={isCompactViewport}
        desktopTable={
          <div className="px-4 sm:px-6">
            <Table>
            <TableCaption className="sr-only">
              {isAr ? 'سجل حركات المخزون الفعلي' : 'Physical inventory movement history'}
            </TableCaption>
            <TableHeader>
              <TableRow>
                <TableHead>{isAr ? 'التاريخ والوقت' : 'Date & Time'}</TableHead>
                <TableHead>{isAr ? 'المنتج' : 'Product'}</TableHead>
                <TableHead>{isAr ? 'العملية' : 'Operation'}</TableHead>
                <TableHead>{isAr ? 'تغير المخزون' : 'On-Hand Delta'}</TableHead>
                <TableHead>{isAr ? 'الطلب المرتبط' : 'Related Order'}</TableHead>
                <TableHead>{isAr ? 'المسؤول' : 'Actor'}</TableHead>
                <TableHead className="text-end">{isAr ? 'التفاصيل' : 'Details'}</TableHead>
              </TableRow>
            </TableHeader>
            <TableBody>
              {movementsPage.items.map(m => {
                const op = getOperationPresentation(m.operationType, isAr);
                return (
                  <TableRow key={m.id}>
                    <TableCell className="whitespace-nowrap text-xs text-muted-foreground">
                      {formatDateTime(new Date(m.occurredAtUtc), locale, {
                        dateStyle: 'short',
                        timeStyle: 'short',
                      })}
                    </TableCell>
                    <TableCell>
                      <div className="font-medium text-foreground">{m.productName}</div>
                      {m.variantSummary && (
                        <div className="text-xs text-muted-foreground">{m.variantSummary}</div>
                      )}
                      <div className="flex flex-wrap items-center gap-1.5 text-xs text-muted-foreground">
                        {(m.variantSku ?? m.sku) && <bdi dir="ltr">{m.variantSku ?? m.sku}</bdi>}
                        {m.productArchived && (
                          <Badge variant="neutral">
                            {isAr ? 'مؤرشف' : 'Archived'}
                          </Badge>
                        )}
                      </div>
                    </TableCell>
                    <TableCell>
                      <Badge variant={op.variant}>{op.label}</Badge>
                    </TableCell>
                    <TableCell>
                      <span
                        className={`text-xs font-bold tabular-nums ${
                          m.onHandDelta > 0
                            ? 'text-[var(--merchant-success)]'
                            : m.onHandDelta < 0
                              ? 'text-[var(--merchant-danger)]'
                              : 'text-muted-foreground'
                        }`}
                      >
                        <bdi dir="ltr">{formatSignedDelta(m.onHandDelta, locale)}</bdi>
                      </span>
                      {m.reservedDelta !== 0 && (
                        <div className="text-[11px] text-muted-foreground tabular-nums">
                          {isAr ? 'المحجوز:' : 'Reserved:'}{' '}
                          <bdi dir="ltr">{formatSignedDelta(m.reservedDelta, locale)}</bdi>
                        </div>
                      )}
                    </TableCell>
                    <TableCell>
                      {m.orderId && m.orderNumber ? (
                        <Button
                          type="button"
                          size="sm"
                          variant="link"
                          className="h-auto p-0 text-xs"
                          disabled={detailsOrderLoading}
                          onClick={() => onOpenRelatedOrder(m.orderId!)}
                        >
                          <bdi dir="ltr">{m.orderNumber}</bdi>
                        </Button>
                      ) : (
                        <span className="text-xs text-muted-foreground">—</span>
                      )}
                    </TableCell>
                    <TableCell className="text-xs text-muted-foreground">
                      {m.actorDisplayName ?? (isAr ? 'النظام / غير محدد' : 'System / Unspecified')}
                    </TableCell>
                    <TableCell className="text-end">
                      <Button
                        type="button"
                        size="sm"
                        variant="ghost"
                        onClick={() => onSelectMovement(m)}
                      >
                        <Eye className="size-3.5" aria-hidden="true" />
                        <span>{isAr ? 'عرض' : 'View'}</span>
                      </Button>
                    </TableCell>
                  </TableRow>
                );
              })}
            </TableBody>
          </Table>
          </div>
        }
        mobileCards={
          <div className="space-y-2.5 px-4">
            {movementsPage.items.map(m => {
              const op = getOperationPresentation(m.operationType, isAr);
              return (
                <div
                  key={m.id}
                  className="space-y-2 rounded-[var(--radius-card)] border border-border bg-[var(--merchant-card-default)] p-3.5 text-xs"
                >
                  <div className="flex flex-wrap items-start justify-between gap-2">
                    <div>
                      <div className="font-semibold text-foreground">{m.productName}</div>
                      {m.variantSummary && (
                        <div className="text-xs text-muted-foreground">{m.variantSummary}</div>
                      )}
                      <div className="text-muted-foreground tabular-nums">
                        {formatDateTime(new Date(m.occurredAtUtc), locale, {
                          dateStyle: 'short',
                          timeStyle: 'short',
                        })}
                      </div>
                    </div>
                    <span
                      className={`text-sm font-bold tabular-nums ${
                        m.onHandDelta > 0
                          ? 'text-[var(--merchant-success)]'
                          : m.onHandDelta < 0
                            ? 'text-[var(--merchant-danger)]'
                            : 'text-muted-foreground'
                      }`}
                    >
                      <bdi dir="ltr">{formatSignedDelta(m.onHandDelta, locale)}</bdi>
                    </span>
                  </div>
                  <div className="flex flex-wrap items-center gap-2">
                    <Badge variant={op.variant}>{op.label}</Badge>
                    {m.orderId && m.orderNumber && (
                      <Button
                        type="button"
                        size="sm"
                        variant="link"
                        className="h-auto p-0 text-xs"
                        onClick={() => onOpenRelatedOrder(m.orderId!)}
                      >
                        <bdi dir="ltr">{m.orderNumber}</bdi>
                      </Button>
                    )}
                  </div>
                  <div className="flex justify-end">
                    <Button
                      type="button"
                      size="sm"
                      variant="outline"
                      className="min-h-11 sm:min-h-8"
                      onClick={() => onSelectMovement(m)}
                    >
                      <Eye className="size-3.5" aria-hidden="true" />
                      <span>{isAr ? 'التفاصيل' : 'Details'}</span>
                    </Button>
                  </div>
                </div>
              );
            })}
          </div>
        }
      />

      <div className="px-4 sm:px-6">
        <MerchantPagination
          page={movementsPage.page}
          totalPages={totalPages}
          totalCount={totalCount}
          loading={loading}
          compactBreakpoint="lg"
          onPageChange={onPageChange}
        />
      </div>
    </>
  );
}
