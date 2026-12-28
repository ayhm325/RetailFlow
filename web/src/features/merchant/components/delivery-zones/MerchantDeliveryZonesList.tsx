import { Edit3, Search, SearchX, Trash2, X } from 'lucide-react';
import type { MerchantDeliveryZoneDto } from '@/api/contracts';
import { Badge } from '@/components/ui/badge';
import { Button } from '@/components/ui/button';
import { Input } from '@/components/ui/input';
import {
  Select,
  SelectContent,
  SelectItem,
  SelectTrigger,
  SelectValue,
} from '@/components/ui/select';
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
import { MerchantActiveFilterChips, type ActiveFilterChip } from '../shared/MerchantActiveFilterChips';
import { MerchantDataTable } from '../shared/MerchantDataTable';
import { MerchantEmptyState } from '../shared/MerchantEmptyState';
import { MerchantPagination } from '../shared/MerchantPagination';

interface MerchantDeliveryZonesListProps {
  isAr: boolean;
  locale: string;
  currencyCode: string | null;
  isCompactViewport: boolean;
  totalZonesCount: number;
  filteredZonesCount: number;
  pagedZones: MerchantDeliveryZoneDto[];
  searchQuery: string;
  statusFilter: 'all' | 'enabled' | 'disabled';
  safePage: number;
  totalPages: number;
  busyZoneIds: Record<string, boolean>;
  onSearchChange: (value: string) => void;
  onStatusFilterChange: (value: 'all' | 'enabled' | 'disabled') => void;
  onClearSearchOnly: () => void;
  onClearStatusOnly: () => void;
  onClearAllFilters: () => void;
  onPageChange: (page: number) => void;
  onEdit: (zone: MerchantDeliveryZoneDto) => void;
  onToggleEnabled: (zone: MerchantDeliveryZoneDto) => void;
  onDelete: (zone: MerchantDeliveryZoneDto) => void;
}

export function MerchantDeliveryZonesList({
  isAr,
  locale,
  currencyCode,
  isCompactViewport,
  totalZonesCount,
  filteredZonesCount,
  pagedZones,
  searchQuery,
  statusFilter,
  safePage,
  totalPages,
  busyZoneIds,
  onSearchChange,
  onStatusFilterChange,
  onClearSearchOnly,
  onClearStatusOnly,
  onClearAllFilters,
  onPageChange,
  onEdit,
  onToggleEnabled,
  onDelete,
}: MerchantDeliveryZonesListProps) {
  const renderZoneActions = (zone: MerchantDeliveryZoneDto) => {
    const isBusy = Boolean(busyZoneIds[zone.id]);

    return (
      <div className="flex flex-wrap items-center gap-1">
        <Button
          size="sm"
          variant="outline"
          className="min-h-11 px-3 text-xs sm:min-h-8 sm:px-2.5"
          specularProps={{ webgl: false }}
          disabled={isBusy}
          onClick={() => onEdit(zone)}
        >
          <Edit3 className="size-3.5" aria-hidden="true" />
          <span>{isAr ? 'تعديل' : 'Edit'}</span>
        </Button>
        <Button
          size="sm"
          variant={zone.isEnabled ? 'secondary' : 'default'}
          className="min-h-11 px-3 text-xs sm:min-h-8 sm:px-2.5"
          specularProps={{ webgl: false }}
          disabled={isBusy}
          onClick={() => onToggleEnabled(zone)}
        >
          {zone.isEnabled
            ? isAr
              ? 'تعطيل'
              : 'Disable'
            : isAr
              ? 'تفعيل'
              : 'Enable'}
        </Button>
        <Button
          size="sm"
          variant="outline"
          className="min-h-11 min-w-11 px-2 text-xs sm:min-h-8 sm:min-w-8"
          specularProps={{ webgl: false }}
          disabled={isBusy}
          aria-label={isAr ? `حذف ${zone.name}` : `Delete ${zone.name}`}
          onClick={() => onDelete(zone)}
        >
          <Trash2 className="size-3.5 text-destructive" aria-hidden="true" />
        </Button>
      </div>
    );
  };

  return (
    <>
      <div className="space-y-2.5 px-4 sm:px-6">
        <div className="flex flex-wrap items-center justify-between gap-3">
          <div className="flex flex-wrap items-center gap-2 flex-1">
            <div className="relative min-w-[200px] flex-1 sm:max-w-xs">
              <Search
                className="pointer-events-none absolute top-1/2 size-4 -translate-y-1/2 text-muted-foreground start-3"
                aria-hidden="true"
              />
              <Input
                type="search"
                value={searchQuery}
                onChange={e => onSearchChange(e.target.value)}
                placeholder={isAr ? 'ابحث باسم المنطقة...' : 'Search by zone name...'}
                aria-label={isAr ? 'بحث في مناطق التوصيل' : 'Search delivery zones'}
                className="ps-9"
              />
            </div>
            <Select
              dir={isAr ? 'rtl' : 'ltr'}
              value={statusFilter}
              onValueChange={val => onStatusFilterChange(val as 'all' | 'enabled' | 'disabled')}
            >
              <SelectTrigger
                aria-label={isAr ? 'تصفية حسب الحالة' : 'Filter by status'}
                className="w-[140px]"
              >
                <SelectValue />
              </SelectTrigger>
              <SelectContent>
                <SelectItem value="all">{isAr ? 'كل الحالات' : 'All statuses'}</SelectItem>
                <SelectItem value="enabled">{isAr ? 'مفعّلة' : 'Enabled'}</SelectItem>
                <SelectItem value="disabled">{isAr ? 'معطّلة' : 'Disabled'}</SelectItem>
              </SelectContent>
            </Select>
          </div>
          <div className="flex items-center gap-2 text-xs text-muted-foreground">
            <span>
              {isAr
                ? `${formatNumber(filteredZonesCount, locale)} من ${formatNumber(totalZonesCount, locale)} منطقة`
                : `${formatNumber(filteredZonesCount, locale)} of ${formatNumber(totalZonesCount, locale)} zones`}
            </span>
            {(searchQuery.trim() || statusFilter !== 'all') && (
              <Button
                type="button"
                size="icon"
                variant="outline"
                aria-label={isAr ? 'مسح البحث' : 'Clear search'}
                onClick={onClearAllFilters}
              >
                <X className="size-4" aria-hidden="true" />
              </Button>
            )}
          </div>
        </div>

        <MerchantActiveFilterChips
          chips={[
            ...(searchQuery.trim()
              ? [
                  {
                    key: 'q',
                    label: isAr ? 'بحث' : 'Search',
                    value: searchQuery.trim(),
                    onRemove: onClearSearchOnly,
                  } satisfies ActiveFilterChip,
                ]
              : []),
            ...(statusFilter !== 'all'
              ? [
                  {
                    key: 'status',
                    label: isAr ? 'الحالة' : 'Status',
                    value:
                      statusFilter === 'enabled'
                        ? isAr
                          ? 'مفعّلة'
                          : 'Enabled'
                        : isAr
                          ? 'معطّلة'
                          : 'Disabled',
                    onRemove: onClearStatusOnly,
                  } satisfies ActiveFilterChip,
                ]
              : []),
          ]}
          onClearAll={onClearAllFilters}
        />
      </div>

      {filteredZonesCount === 0 ? (
        <MerchantEmptyState
          variant="no-results"
          headingLevel="h2"
          icon={SearchX}
          title={isAr ? 'لا توجد مناطق توصيل مطابقة.' : 'No delivery zones match your filters.'}
          description={isAr ? 'جرّب اسمًا آخر أو امسح عوامل التصفية.' : 'Try another name or clear the active filters.'}
          primaryAction={{
            label: isAr ? 'مسح الفلاتر' : 'Clear filters',
            onClick: onClearAllFilters,
          }}
        />
      ) : (
        <MerchantDataTable
          isCompactViewport={isCompactViewport}
          desktopTable={
            <Table>
              <TableCaption className="sr-only">
                {isAr ? 'جدول مناطق التوصيل' : 'Delivery zones table'}
              </TableCaption>
              <TableHeader>
                <TableRow>
                  <TableHead>{isAr ? 'المنطقة' : 'Zone'}</TableHead>
                  <TableHead className="text-end">{isAr ? 'الرسوم الثابتة' : 'Flat Fee'}</TableHead>
                  <TableHead className="text-end">{isAr ? 'الطلبات' : 'Orders'}</TableHead>
                  <TableHead>{isAr ? 'الحالة' : 'Status'}</TableHead>
                  <TableHead>{isAr ? 'تاريخ الإنشاء' : 'Created'}</TableHead>
                  <TableHead>{isAr ? 'الإجراءات' : 'Actions'}</TableHead>
                </TableRow>
              </TableHeader>
              <TableBody>
                {pagedZones.map(zone => (
                  <TableRow key={zone.id}>
                    <TableCell className="font-semibold text-foreground">
                      {zone.name}
                    </TableCell>
                    <TableCell className="whitespace-nowrap text-end font-medium tabular-nums">
                      <bdi dir="ltr">{formatMoneyAmount(zone.flatFee, locale, currencyCode)}</bdi>
                      {currencyCode ? (
                        <>
                          {' '}
                          <bdi dir="ltr" className="text-[11px] text-[var(--merchant-text-muted)]">
                            {currencyCode}
                          </bdi>
                        </>
                      ) : null}
                    </TableCell>
                    <TableCell className="text-end text-xs text-[var(--merchant-text-muted)] tabular-nums">
                      {formatNumber(zone.orderCount ?? 0, locale)}
                    </TableCell>
                    <TableCell>
                      <Badge variant={zone.isEnabled ? 'success' : 'neutral'}>
                        {zone.isEnabled
                          ? isAr
                            ? 'مفعّلة'
                            : 'Enabled'
                          : isAr
                            ? 'معطّلة'
                            : 'Disabled'}
                      </Badge>
                    </TableCell>
                    <TableCell className="whitespace-nowrap text-xs text-[var(--merchant-text-muted)] tabular-nums">
                      {zone.createdAtUtc
                        ? formatDateTime(new Date(zone.createdAtUtc), locale, {
                            dateStyle: 'medium',
                          })
                        : '—'}
                    </TableCell>
                    <TableCell>{renderZoneActions(zone)}</TableCell>
                  </TableRow>
                ))}
              </TableBody>
            </Table>
          }
          mobileCards={
            <div className="space-y-2.5 px-4 sm:px-6">
              {pagedZones.map(zone => (
                <div
                  key={zone.id}
                  className="space-y-3 rounded-[var(--radius-control)] border border-border bg-[var(--merchant-card-default)] p-3.5"
                >
                  <div className="flex items-start justify-between gap-2">
                    <div className="min-w-0">
                      <div className="font-semibold text-foreground">{zone.name}</div>
                      <div className="text-xs text-[var(--merchant-text-muted)] tabular-nums">
                        {zone.createdAtUtc
                          ? formatDateTime(new Date(zone.createdAtUtc), locale, {
                              dateStyle: 'medium',
                            })
                          : null}
                        {' · '}
                        {isAr
                          ? `${formatNumber(zone.orderCount ?? 0, locale)} طلب`
                          : `${formatNumber(zone.orderCount ?? 0, locale)} orders`}
                      </div>
                    </div>
                    <Badge variant={zone.isEnabled ? 'success' : 'neutral'}>
                      {zone.isEnabled
                        ? isAr
                          ? 'مفعّلة'
                          : 'Enabled'
                        : isAr
                          ? 'معطّلة'
                          : 'Disabled'}
                    </Badge>
                  </div>

                  <div className="flex flex-wrap items-center justify-between gap-2 border-t border-border/60 pt-2.5">
                    <div className="text-sm font-semibold text-foreground tabular-nums">
                      <bdi dir="ltr">{formatMoneyAmount(zone.flatFee, locale, currencyCode)}</bdi>
                      {currencyCode ? (
                        <>
                          {' '}
                          <bdi dir="ltr" className="text-[11px] font-medium text-[var(--merchant-text-muted)]">
                            {currencyCode}
                          </bdi>
                        </>
                      ) : null}
                    </div>
                    {renderZoneActions(zone)}
                  </div>
                </div>
              ))}
            </div>
          }
        />
      )}

      <div className="px-4 sm:px-6">
        <MerchantPagination
          page={safePage}
          totalPages={totalPages}
          totalCount={filteredZonesCount}
          onPageChange={nextPage => onPageChange(Math.min(totalPages, Math.max(1, nextPage)))}
        />
      </div>
    </>
  );
}
