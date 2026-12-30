import { useEffect, useState } from 'react';
import { Building2, Search, Store as StoreIcon } from 'lucide-react';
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
import {
  Table,
  TableBody,
  TableCaption,
  TableCell,
  TableHead,
  TableHeader,
  TableRow,
} from '@/components/ui/table';
import { formatDateTime, formatNumber } from '@/lib/format';
import { useCompactViewport } from '@/lib/use-compact-viewport';
import { TableScrollContainer } from '@/components/shared/TableScrollContainer';
import {
  platformCompaniesApi,
  type PlatformMerchantAccountDetailDto,
  type PlatformMerchantAccountSummaryDto,
} from '../api/platform-companies.api';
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
  const isCompactViewport = useCompactViewport();
  const [companies, setCompanies] = useState<PlatformMerchantAccountSummaryDto[]>([]);
  const [companyFilter, setCompanyFilter] = useState<string>('all');
  const [companyDetail, setCompanyDetail] = useState<PlatformMerchantAccountDetailDto | null>(null);
  const [companyLoading, setCompanyLoading] = useState(false);

  useEffect(() => {
    let active = true;
    platformCompaniesApi
      .list()
      .then(items => {
        if (active && Array.isArray(items)) setCompanies(items);
      })
      .catch(() => {
        // Keep directory usable if companies endpoint is unavailable in isolated mocks.
      });
    return () => {
      active = false;
    };
  }, []);

  useEffect(() => {
    if (companyFilter === 'all') {
      return;
    }
    let active = true;
    platformCompaniesApi
      .getById(companyFilter)
      .then(data => {
        if (active) setCompanyDetail(data);
      })
      .catch(() => {
        if (active) setCompanyDetail(null);
      })
      .finally(() => {
        if (active) setCompanyLoading(false);
      });
    return () => {
      active = false;
    };
  }, [companyFilter]);

  const filteredCompanyStores = companyDetail
    ? companyDetail.stores.filter(s => {
        const statusNum = typeof s.status === 'number' ? s.status : s.status === 'PendingApproval' ? 1 : s.status === 'Active' ? 2 : s.status === 'Suspended' ? 3 : 4;
        const typeNum = typeof s.storeType === 'number' ? s.storeType : s.storeType === 'OnlineOnly' ? StoreType.OnlineOnly : StoreType.Physical;
        if (statusFilter !== 'all' && String(statusNum) !== statusFilter) return false;
        if (typeFilter !== 'all' && String(typeNum) !== typeFilter) return false;
        const q = searchTerm.trim().toLowerCase();
        if (q && !s.name.toLowerCase().includes(q) && !s.slug.toLowerCase().includes(q) && !s.id.toLowerCase().includes(q)) return false;
        return true;
      })
    : [];

  return (
    <Card>
      <CardHeader>
        <CardTitle className="flex items-center gap-2 text-base">
          <span className="rf-admin-card-icon" aria-hidden="true">
            <StoreIcon />
          </span>
          <span>{isAr ? 'دليل المتاجر' : 'Store Management Directory'}</span>
          {storesPage && (
            <span className="rf-admin-count-chip">
              {formatNumber(storesPage.totalCount, locale)} {isAr ? 'متجر' : 'stores'}
            </span>
          )}
        </CardTitle>
        <CardDescription>
          {isAr
            ? 'ابحث وصفّ المتاجر واختر متجراً لإدارة حالته وملاك المتجر المرتبطين به.'
            : 'Search, filter, and select any store to manage lifecycle and merchant invitations.'}
        </CardDescription>
      </CardHeader>
      <CardContent className="space-y-4">
        <div className="rf-admin-filter-bar grid grid-cols-1 gap-3 sm:grid-cols-2 lg:grid-cols-5">
          <div className="space-y-1">
            <Label htmlFor="storeSearch">{isAr ? 'بحث' : 'Search'}</Label>
            <div className="rf-admin-search">
            <Search aria-hidden="true" />
            <Input
              id="storeSearch"
              value={searchTerm}
              onChange={e => onSearchTermChange(e.target.value)}
              placeholder={isAr ? 'الاسم، الرابط، البريد، أو المعرف' : 'Name, slug, email, or ID'}
              className="border-input bg-card shadow-xs"
            />
            </div>
          </div>
          <div className="space-y-1">
            <Label htmlFor="storeCompanyFilter" className="inline-flex items-center gap-1">
              <Building2 className="size-3.5 text-primary" aria-hidden="true" />
              {isAr ? 'الشركة' : 'Company'}
            </Label>
            <Select
              value={companyFilter}
              onValueChange={next => {
                setCompanyFilter(next);
                if (next === 'all') {
                  setCompanyDetail(null);
                  setCompanyLoading(false);
                } else {
                  setCompanyLoading(true);
                }
              }}
            >
              <SelectTrigger id="storeCompanyFilter" className="w-full" aria-label={isAr ? 'تصفية حسب الشركة' : 'Filter by company'}>
                <SelectValue />
              </SelectTrigger>
              <SelectContent>
                <SelectItem value="all">{isAr ? 'كل الشركات' : 'All Companies'}</SelectItem>
                {companies.map(c => (
                  <SelectItem key={c.id} value={c.id}>
                    {c.name} ({formatNumber(c.storeCount, locale)})
                  </SelectItem>
                ))}
              </SelectContent>
            </Select>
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

        {companyFilter !== 'all' ? (
          companyLoading ? (
            <Skeleton className="h-36 w-full" />
          ) : !companyDetail || filteredCompanyStores.length === 0 ? (
            <div className="rf-admin-empty text-sm">
              <span className="rf-admin-empty__icon" aria-hidden="true">
                <StoreIcon />
              </span>
              <p className="font-semibold text-foreground">
                {isAr ? 'لا توجد متاجر لهذه الشركة' : 'No stores found for this company'}
              </p>
              <p className="mt-1 text-xs text-muted-foreground">
                {isAr
                  ? 'اختر شركة أخرى أو امسح فلتر الحالة والبحث.'
                  : 'Select another company or clear status/search filters.'}
              </p>
            </div>
          ) : (
            <TableScrollContainer>
              <Table>
                <TableCaption className="sr-only">
                  {isAr ? `متاجر شركة ${companyDetail.name}` : `Stores in ${companyDetail.name}`}
                </TableCaption>
                <TableHeader>
                  <TableRow>
                    <TableHead className="py-2 pe-3">#</TableHead>
                    <TableHead className="py-2 pe-3">{isAr ? 'المتجر' : 'Store'}</TableHead>
                    <TableHead className="py-2 pe-3">{isAr ? 'الرابط' : 'Slug'}</TableHead>
                    <TableHead className="py-2 pe-3">{isAr ? 'النوع' : 'Type'}</TableHead>
                    <TableHead className="py-2 pe-3">{isAr ? 'الحالة' : 'Status'}</TableHead>
                    <TableHead className="py-2 pe-3">{isAr ? 'تاريخ الإنشاء' : 'Created'}</TableHead>
                    <TableHead className="py-2 text-end">{isAr ? 'إجراء' : 'Action'}</TableHead>
                  </TableRow>
                </TableHeader>
                <TableBody>
                  {filteredCompanyStores.map((s, index) => {
                    const statusNum = typeof s.status === 'number' ? s.status : s.status === 'PendingApproval' ? 1 : s.status === 'Active' ? 2 : s.status === 'Suspended' ? 3 : 4;
                    const typeNum = typeof s.storeType === 'number' ? s.storeType : s.storeType === 'OnlineOnly' ? StoreType.OnlineOnly : StoreType.Physical;
                    return (
                      <TableRow
                        key={s.id}
                        data-state={selectedStoreId === s.id ? 'selected' : undefined}
                        className={selectedStoreId === s.id ? 'bg-primary/5' : undefined}
                      >
                        <TableCell className="py-2.5 pe-3 text-xs font-medium text-muted-foreground tabular-nums">
                          {formatNumber(index + 1, locale)}
                        </TableCell>
                        <TableCell className="py-2.5 pe-3 font-medium">{s.name}</TableCell>
                        <TableCell className="py-2.5 pe-3 text-xs">
                          <bdi dir="ltr">{s.slug}</bdi>
                        </TableCell>
                        <TableCell className="py-2.5 pe-3 text-xs">
                          {typeNum === StoreType.OnlineOnly
                            ? isAr ? 'إلكتروني' : 'OnlineOnly'
                            : isAr ? 'فعلي' : 'Physical'}
                        </TableCell>
                        <TableCell className="py-2.5 pe-3">
                          <Badge variant={statusNum === 2 ? 'success' : statusNum === 4 ? 'destructive' : 'warning'}>
                            {getPlatformStoreStatusLabel(statusNum, isAr)}
                          </Badge>
                        </TableCell>
                        <TableCell className="py-2.5 pe-3 text-xs tabular-nums">
                          {formatDateTime(new Date(s.createdAtUtc), locale)}
                        </TableCell>
                        <TableCell className="py-2.5 text-end">
                          <Button
                            type="button"
                            size="sm"
                            variant={selectedStoreId === s.id ? 'default' : 'outline'}
                            onClick={() => onSelectStore(s.id)}
                          >
                            {isAr ? 'إدارة' : 'Manage'}
                          </Button>
                        </TableCell>
                      </TableRow>
                    );
                  })}
                </TableBody>
              </Table>
            </TableScrollContainer>
          )
        ) : storesLoading && !storesPage ? (
          <Skeleton className="h-36 w-full" />
        ) : !storesPage || storesPage.items.length === 0 ? (
          <div className="rf-admin-empty text-sm">
            <span className="rf-admin-empty__icon" aria-hidden="true">
              <StoreIcon />
            </span>
            <p className="font-semibold text-foreground">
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
            {!isCompactViewport ? (
            <TableScrollContainer>
              <Table>
                <TableCaption className="sr-only">
                  {isAr ? 'دليل المتاجر' : 'Store management directory'}
                </TableCaption>
                <TableHeader>
                  <TableRow>
                    <TableHead className="py-2 pe-3">#</TableHead>
                    <TableHead className="py-2 pe-3">{isAr ? 'المتجر' : 'Store'}</TableHead>
                    <TableHead className="py-2 pe-3">{isAr ? 'الرابط' : 'Slug'}</TableHead>
                    <TableHead className="py-2 pe-3">{isAr ? 'النوع' : 'Type'}</TableHead>
                    <TableHead className="py-2 pe-3">{isAr ? 'العملة' : 'Currency'}</TableHead>
                    <TableHead className="py-2 pe-3">{isAr ? 'الحالة' : 'Status'}</TableHead>
                    <TableHead className="py-2 pe-3">{isAr ? 'التاجر' : 'Merchant Owner'}</TableHead>
                    <TableHead className="py-2 pe-3">{isAr ? 'التصنيفات' : 'Categories'}</TableHead>
                    <TableHead className="py-2 pe-3">{isAr ? 'المنتجات' : 'Products'}</TableHead>
                    <TableHead className="py-2 pe-3">{isAr ? 'تاريخ الإنشاء' : 'Created'}</TableHead>
                    <TableHead className="py-2 text-end">{isAr ? 'إجراء' : 'Action'}</TableHead>
                  </TableRow>
                </TableHeader>
                <TableBody>
                  {storesPage.items.map((s, index) => {
                    const rowNumber = (storesPage.page - 1) * storesPage.pageSize + index + 1;
                    return (
                    <TableRow
                      key={s.id}
                      data-state={selectedStoreId === s.id ? 'selected' : undefined}
                      className={selectedStoreId === s.id ? 'bg-primary/5' : undefined}
                    >
                      <TableCell className="py-2.5 pe-3 text-xs font-medium text-muted-foreground tabular-nums">
                        {formatNumber(rowNumber, locale)}
                      </TableCell>
                      <TableCell className="py-2.5 pe-3 font-medium">{s.name}</TableCell>
                      <TableCell className="py-2.5 pe-3 text-xs">
                        <bdi dir="ltr">{s.slug}</bdi>
                      </TableCell>
                      <TableCell className="py-2.5 pe-3 text-xs">
                        {s.storeType === StoreType.OnlineOnly
                          ? isAr
                            ? 'إلكتروني'
                            : 'OnlineOnly'
                          : isAr
                            ? 'فعلي'
                            : 'Physical'}
                      </TableCell>
                      <TableCell className="py-2.5 pe-3 text-xs">
                        <bdi dir="ltr">{s.currencyCode}</bdi>
                      </TableCell>
                      <TableCell className="py-2.5 pe-3">
                        <Badge variant={s.status === 2 ? 'success' : s.status === 4 ? 'destructive' : 'warning'}>
                          {getPlatformStoreStatusLabel(s.status, isAr)}
                        </Badge>
                      </TableCell>
                      <TableCell className="py-2.5 pe-3 text-xs">
                        <div className="flex flex-col items-start gap-1 text-start">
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
                      </TableCell>
                      <TableCell className="py-2.5 pe-3 tabular-nums">
                        {formatNumber(s.categoryCount, locale)}
                      </TableCell>
                      <TableCell className="py-2.5 pe-3 tabular-nums">
                        {formatNumber(s.productCount, locale)}
                      </TableCell>
                      <TableCell className="py-2.5 pe-3 text-xs tabular-nums">
                        {formatDateTime(new Date(s.createdAtUtc), locale)}
                      </TableCell>
                      <TableCell className="py-2.5 text-end">
                        <Button
                          type="button"
                          size="sm"
                          variant={selectedStoreId === s.id ? 'default' : 'outline'}
                          onClick={() => onSelectStore(s.id)}
                        >
                          {isAr ? 'إدارة' : 'Manage'}
                        </Button>
                      </TableCell>
                    </TableRow>
                    );
                  })}
                </TableBody>
              </Table>
            </TableScrollContainer>
            ) : (
            <div className="space-y-3">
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
            )}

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
                  className="min-h-11 min-w-11 sm:min-h-9 sm:min-w-0"
                  disabled={page <= 1 || storesLoading}
                  onClick={() => onPageChange(Math.max(1, page - 1))}
                >
                  {isAr ? 'السابق' : 'Previous'}
                </Button>
                <Button
                  type="button"
                  size="sm"
                  variant="outline"
                  className="min-h-11 min-w-11 sm:min-h-9 sm:min-w-0"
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
