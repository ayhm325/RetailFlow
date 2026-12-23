import { Store as StoreIcon } from 'lucide-react';
import {
  StoreType,
  type PagedPlatformStoresDto,
  type PlatformStoreListQuery,
} from '@/api/contracts';
import { Badge } from '@/components/ui/badge';
import { Button } from '@/components/ui/button';
import { Card, CardContent, CardDescription, CardHeader, CardTitle } from '@/components/ui/card';
import { Input } from '@/components/ui/input';
import { Label } from '@/components/ui/label';
import {
  Select,
  SelectContent,
  SelectItem,
  SelectTrigger,
  SelectValue,
} from '@/components/ui/select';
import { Skeleton } from '@/components/ui/skeleton';
import { formatDateTime, formatNumber } from '@/lib/format';
import { getPlatformStoreStatusLabel } from '../view-models/platform-admin.view-model';

interface PlatformAdminStoreDirectoryCardProps {
  isAr: boolean;
  locale: string;
  searchTerm: string;
  statusFilter: string;
  typeFilter: string;
  sortBy: NonNullable<PlatformStoreListQuery['sort']>;
  page: number;
  totalPages: number;
  storesPage: PagedPlatformStoresDto | null;
  storesLoading: boolean;
  selectedStoreId: string | null;
  onSearchTermChange: (value: string) => void;
  onStatusFilterChange: (value: string) => void;
  onTypeFilterChange: (value: string) => void;
  onSortByChange: (value: NonNullable<PlatformStoreListQuery['sort']>) => void;
  onPageChange: (nextPage: number) => void;
  onSelectStore: (storeId: string) => void;
}

export function PlatformAdminStoreDirectoryCard({
  isAr,
  locale,
  searchTerm,
  statusFilter,
  typeFilter,
  sortBy,
  page,
  totalPages,
  storesPage,
  storesLoading,
  selectedStoreId,
  onSearchTermChange,
  onStatusFilterChange,
  onTypeFilterChange,
  onSortByChange,
  onPageChange,
  onSelectStore,
}: PlatformAdminStoreDirectoryCardProps) {
  return (
    <Card>
      <CardHeader>
        <CardTitle className="flex items-center gap-2 text-base">
          <StoreIcon className="size-4 text-primary" aria-hidden="true" />
          <span>{isAr ? 'دليل المتاجر' : 'Store Management Directory'}</span>
        </CardTitle>
        <CardDescription>
          {isAr
            ? 'ابحث وصفّ المتاجر واختر متجراً لإدارة حالته وملاك المتجر المرتبطين به.'
            : 'Search, filter, and select any store to manage lifecycle and merchant invitations.'}
        </CardDescription>
      </CardHeader>
      <CardContent className="space-y-4">
        <div className="grid grid-cols-1 gap-3 sm:grid-cols-2 lg:grid-cols-4">
          <div className="space-y-1">
            <Label htmlFor="storeSearch">{isAr ? 'بحث' : 'Search'}</Label>
            <Input
              id="storeSearch"
              value={searchTerm}
              onChange={e => onSearchTermChange(e.target.value)}
              placeholder={isAr ? 'الاسم، الرابط، البريد، أو المعرف' : 'Name, slug, email, or ID'}
            />
          </div>
          <div className="space-y-1">
            <Label htmlFor="storeStatusFilter">{isAr ? 'الحالة' : 'Status'}</Label>
            <Select value={statusFilter} onValueChange={onStatusFilterChange}>
              <SelectTrigger id="storeStatusFilter" className="w-full" aria-label={isAr ? 'تصفية الحالة' : 'Filter by status'}>
                <SelectValue />
              </SelectTrigger>
              <SelectContent>
                <SelectItem value="all">{isAr ? 'الكل' : 'All Statuses'}</SelectItem>
                <SelectItem value="1">{isAr ? 'بانتظار الاعتماد' : 'Pending Approval'}</SelectItem>
                <SelectItem value="2">{isAr ? 'نشط' : 'Active'}</SelectItem>
                <SelectItem value="3">{isAr ? 'معلّق' : 'Suspended'}</SelectItem>
                <SelectItem value="4">{isAr ? 'مرفوض' : 'Rejected'}</SelectItem>
              </SelectContent>
            </Select>
          </div>
          <div className="space-y-1">
            <Label htmlFor="storeTypeFilter">{isAr ? 'النوع' : 'Type'}</Label>
            <Select value={typeFilter} onValueChange={onTypeFilterChange}>
              <SelectTrigger id="storeTypeFilter" className="w-full" aria-label={isAr ? 'تصفية النوع' : 'Filter by type'}>
                <SelectValue />
              </SelectTrigger>
              <SelectContent>
                <SelectItem value="all">{isAr ? 'الكل' : 'All Types'}</SelectItem>
                <SelectItem value={String(StoreType.Physical)}>{isAr ? 'متجر فعلي' : 'Physical'}</SelectItem>
                <SelectItem value={String(StoreType.OnlineOnly)}>{isAr ? 'إلكتروني فقط' : 'OnlineOnly'}</SelectItem>
              </SelectContent>
            </Select>
          </div>
          <div className="space-y-1">
            <Label htmlFor="storeSort">{isAr ? 'الترتيب' : 'Sort'}</Label>
            <Select
              value={sortBy}
              onValueChange={v => onSortByChange(v as NonNullable<PlatformStoreListQuery['sort']>)}
            >
              <SelectTrigger id="storeSort" className="w-full" aria-label={isAr ? 'ترتيب المتاجر' : 'Sort stores'}>
                <SelectValue />
              </SelectTrigger>
              <SelectContent>
                <SelectItem value="created_desc">{isAr ? 'الأحدث أولاً' : 'Newest First'}</SelectItem>
                <SelectItem value="created_asc">{isAr ? 'الأقدم أولاً' : 'Oldest First'}</SelectItem>
                <SelectItem value="name_asc">{isAr ? 'الاسم (أ-ي)' : 'Name (A-Z)'}</SelectItem>
                <SelectItem value="name_desc">{isAr ? 'الاسم (ي-أ)' : 'Name (Z-A)'}</SelectItem>
                <SelectItem value="status_asc">{isAr ? 'حسب الحالة' : 'By Status'}</SelectItem>
              </SelectContent>
            </Select>
          </div>
        </div>

        {storesLoading && !storesPage ? (
          <Skeleton className="h-36 w-full" />
        ) : !storesPage || storesPage.items.length === 0 ? (
          <div className="rounded-[var(--radius-control)] border border-dashed border-border p-6 text-center text-sm">
            <p className="font-medium text-foreground">
              {isAr ? 'لا توجد متاجر مطابقة' : 'No matching stores'}
            </p>
            <p className="mt-1 text-xs text-muted-foreground">
              {isAr
                ? 'جرّب تغيير معايير البحث أو أنشئ متجراً جديداً أدناه.'
                : 'Adjust search filters or create a new store below.'}
            </p>
          </div>
        ) : (
          <>
            <div className="hidden overflow-x-auto md:block">
              <table className="w-full border-collapse text-start text-sm">
                <thead>
                  <tr className="border-b border-border text-xs text-muted-foreground">
                    <th className="py-2 pe-3 text-start font-medium">#</th>
                    <th className="py-2 pe-3 text-start font-medium">{isAr ? 'المتجر' : 'Store'}</th>
                    <th className="py-2 pe-3 text-start font-medium">{isAr ? 'الرابط' : 'Slug'}</th>
                    <th className="py-2 pe-3 text-start font-medium">{isAr ? 'النوع' : 'Type'}</th>
                    <th className="py-2 pe-3 text-start font-medium">{isAr ? 'العملة' : 'Currency'}</th>
                    <th className="py-2 pe-3 text-start font-medium">{isAr ? 'الحالة' : 'Status'}</th>
                    <th className="py-2 pe-3 text-start font-medium">{isAr ? 'التاجر' : 'Merchant Owner'}</th>
                    <th className="py-2 pe-3 text-start font-medium">{isAr ? 'التصنيفات' : 'Categories'}</th>
                    <th className="py-2 pe-3 text-start font-medium">{isAr ? 'المنتجات' : 'Products'}</th>
                    <th className="py-2 pe-3 text-start font-medium">{isAr ? 'تاريخ الإنشاء' : 'Created'}</th>
                    <th className="py-2 text-end font-medium">{isAr ? 'إجراء' : 'Action'}</th>
                  </tr>
                </thead>
                <tbody>
                  {storesPage.items.map((s, index) => {
                    const rowNumber = (storesPage.page - 1) * storesPage.pageSize + index + 1;
                    return (
                    <tr
                      key={s.id}
                      className={`border-b border-border/60 ${
                        selectedStoreId === s.id ? 'bg-primary/5' : ''
                      }`}
                    >
                      <td className="py-2.5 pe-3 text-xs font-medium text-muted-foreground tabular-nums">
                        {formatNumber(rowNumber, locale)}
                      </td>
                      <td className="py-2.5 pe-3 font-medium">{s.name}</td>
                      <td className="py-2.5 pe-3 text-xs">
                        <bdi dir="ltr">{s.slug}</bdi>
                      </td>
                      <td className="py-2.5 pe-3 text-xs">
                        {s.storeType === StoreType.OnlineOnly
                          ? isAr
                            ? 'إلكتروني'
                            : 'OnlineOnly'
                          : isAr
                            ? 'فعلي'
                            : 'Physical'}
                      </td>
                      <td className="py-2.5 pe-3 text-xs">
                        <bdi dir="ltr">{s.currencyCode}</bdi>
                      </td>
                      <td className="py-2.5 pe-3">
                        <Badge variant={s.status === 2 ? 'success' : s.status === 4 ? 'destructive' : 'warning'}>
                          {getPlatformStoreStatusLabel(s.status, isAr)}
                        </Badge>
                      </td>
                      <td className="py-2.5 pe-3 text-xs">
                        <div className="flex flex-col gap-1">
                          {s.primaryMerchantEmail ? (
                            <bdi dir="ltr">{s.primaryMerchantEmail}</bdi>
                          ) : (
                            <span className="text-muted-foreground">
                              {isAr ? 'غير معيّن' : 'Unassigned'}
                            </span>
                          )}
                          <div className="flex flex-wrap items-center gap-1">
                            <span className="text-[11px] text-muted-foreground tabular-nums">
                              {isAr
                                ? `تجار نشطون: ${formatNumber(s.activeMerchantCount, locale)}`
                                : `Active: ${formatNumber(s.activeMerchantCount, locale)}`}
                            </span>
                            {s.activeMerchantCount === 0 && (
                              <Badge variant="warning" className="text-[10px]">
                                {isAr ? 'بلا مالك' : 'No Owner'}
                              </Badge>
                            )}
                            {s.pendingInvitationCount > 0 && (
                              <Badge variant="secondary" className="text-[10px] tabular-nums">
                                {isAr
                                  ? `دعوة معلّقة (${formatNumber(s.pendingInvitationCount, locale)})`
                                  : `Invite Pending (${formatNumber(s.pendingInvitationCount, locale)})`}
                              </Badge>
                            )}
                          </div>
                        </div>
                      </td>
                      <td className="py-2.5 pe-3 tabular-nums">
                        {formatNumber(s.categoryCount, locale)}
                      </td>
                      <td className="py-2.5 pe-3 tabular-nums">
                        {formatNumber(s.productCount, locale)}
                      </td>
                      <td className="py-2.5 pe-3 text-xs tabular-nums">
                        {formatDateTime(new Date(s.createdAtUtc), locale)}
                      </td>
                      <td className="py-2.5 text-end">
                        <Button
                          type="button"
                          size="sm"
                          variant={selectedStoreId === s.id ? 'default' : 'outline'}
                          onClick={() => onSelectStore(s.id)}
                        >
                          {isAr ? 'إدارة' : 'Manage'}
                        </Button>
                      </td>
                    </tr>
                    );
                  })}
                </tbody>
              </table>
            </div>

            <div className="space-y-3 md:hidden">
              {storesPage.items.map((s, index) => {
                const rowNumber = (storesPage.page - 1) * storesPage.pageSize + index + 1;
                return (
                <div
                  key={s.id}
                  className="space-y-2 rounded-[var(--radius-control)] border border-border p-3 text-sm"
                >
                  <div className="flex items-center justify-between gap-2">
                    <span className="font-semibold">
                      <span className="me-1.5 text-xs font-medium text-muted-foreground tabular-nums">
                        #{formatNumber(rowNumber, locale)}
                      </span>
                      {s.name}
                    </span>
                    <Badge variant={s.status === 2 ? 'success' : s.status === 4 ? 'destructive' : 'warning'}>
                      {getPlatformStoreStatusLabel(s.status, isAr)}
                    </Badge>
                  </div>
                  <p className="text-xs text-muted-foreground">
                    <bdi dir="ltr">{s.slug}</bdi> · <bdi dir="ltr">{s.currencyCode}</bdi> ·{' '}
                    <span className="tabular-nums">{formatNumber(s.categoryCount, locale)}</span>{' '}
                    {isAr ? 'تصنيف' : 'categories'} ·{' '}
                    <span className="tabular-nums">{formatNumber(s.productCount, locale)}</span>{' '}
                    {isAr ? 'منتج' : 'products'}
                  </p>
                  <div className="flex flex-wrap items-center gap-1.5 text-[11px]">
                    <span className="text-muted-foreground tabular-nums">
                      {isAr
                        ? `تجار نشطون: ${formatNumber(s.activeMerchantCount, locale)}`
                        : `Active owners: ${formatNumber(s.activeMerchantCount, locale)}`}
                    </span>
                    {s.activeMerchantCount === 0 && (
                      <Badge variant="warning" className="text-[10px]">
                        {isAr ? 'بلا مالك' : 'No Owner'}
                      </Badge>
                    )}
                    {s.pendingInvitationCount > 0 && (
                      <Badge variant="secondary" className="text-[10px] tabular-nums">
                        {isAr
                          ? `دعوة معلّقة (${formatNumber(s.pendingInvitationCount, locale)})`
                          : `Invite Pending (${formatNumber(s.pendingInvitationCount, locale)})`}
                      </Badge>
                    )}
                  </div>
                  <Button
                    type="button"
                    size="sm"
                    variant={selectedStoreId === s.id ? 'default' : 'outline'}
                    className="w-full"
                    onClick={() => onSelectStore(s.id)}
                  >
                    {isAr ? 'إدارة المتجر' : 'Manage Store'}
                  </Button>
                </div>
                );
              })}
            </div>

            <div className="flex items-center justify-between gap-2 pt-2 text-xs text-muted-foreground">
              <span>
                {isAr
                  ? `صفحة ${formatNumber(page, locale)} من ${formatNumber(totalPages, locale)} (الإجمالي ${formatNumber(storesPage.totalCount, locale)})`
                  : `Page ${formatNumber(page, locale)} of ${formatNumber(totalPages, locale)} (Total ${formatNumber(storesPage.totalCount, locale)})`}
              </span>
              <div className="flex gap-2">
                <Button
                  type="button"
                  size="sm"
                  variant="outline"
                  disabled={page <= 1 || storesLoading}
                  onClick={() => onPageChange(Math.max(1, page - 1))}
                >
                  {isAr ? 'السابق' : 'Previous'}
                </Button>
                <Button
                  type="button"
                  size="sm"
                  variant="outline"
                  disabled={page >= totalPages || storesLoading}
                  onClick={() => onPageChange(page + 1)}
                >
                  {isAr ? 'التالي' : 'Next'}
                </Button>
              </div>
            </div>
          </>
        )}
      </CardContent>
    </Card>
  );
}
