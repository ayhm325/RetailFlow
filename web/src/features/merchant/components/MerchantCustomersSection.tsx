import { useCallback, useEffect, useState } from 'react';
import { ArrowLeft, Eye, RefreshCw, Search, SearchX, User, Users, X } from 'lucide-react';
import type { ApiError } from '@/api/client';
import type {
  MerchantCustomerDto,
  MerchantPagedCustomersDto,
  OrderDto,
  PagedOrdersResponse,
} from '@/api/contracts';
import { merchantApi } from '@/api/endpoints';
import { ApiErrorBanner } from '@/components/shared/ApiErrorBanner';
import { Badge } from '@/components/ui/badge';
import { Button } from '@/components/ui/button';
import { Card, CardContent, CardDescription, CardHeader, CardTitle } from '@/components/ui/card';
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
import { useAppPreferences } from '@/lib/app-preferences';
import { formatDateTime, formatMoneyAmount, formatNumber } from '@/lib/format';
import { isAbortError, toApiError } from './merchant-labels';
import { SectionErrorState } from './MerchantFeedbackBanners';
import { MerchantOrderDetailDialog } from './orders/MerchantOrderDetailDialog';
import { MerchantActiveFilterChips, type ActiveFilterChip } from './shared/MerchantActiveFilterChips';
import { MerchantDataTable } from './shared/MerchantDataTable';
import { MerchantEmptyState } from './shared/MerchantEmptyState';
import { MerchantFilterToolbar } from './shared/MerchantFilterToolbar';
import { MerchantPageHeader } from './shared/MerchantPageHeader';
import { MerchantPagination } from './shared/MerchantPagination';
import { MerchantStatusBadge } from './shared/MerchantStatusBadge';
import { MobileFilterSheet } from './shared/MobileFilterSheet';
import { useCompactViewport } from './use-compact-viewport';

const CUSTOMERS_PAGE_SIZE = 20;
const CUSTOMER_ORDERS_PAGE_SIZE = 10;

export function MerchantCustomersSection({
  slug,
  onNavigate,
}: {
  slug: string;
  onNavigate: (to: string) => void;
}) {
  const { isAr, locale } = useAppPreferences();
  const isCompactViewport = useCompactViewport();

  const [customersPage, setCustomersPage] = useState<MerchantPagedCustomersDto | null>(null);
  const [page, setPage] = useState(1);
  // Keep PII search terms in transient state only (never serialized into browser URL)
  const [searchInput, setSearchInput] = useState('');
  const [appliedQuery, setAppliedQuery] = useState('');
  const [hasOrdersFilter, setHasOrdersFilter] = useState<'all' | 'true' | 'false'>('all');
  const [isActiveFilter, setIsActiveFilter] = useState<'all' | 'true' | 'false'>('all');
  const appliedMobileKey = `${slug}|${hasOrdersFilter}|${isActiveFilter}`;
  const [mobileSheetState, setMobileSheetState] = useState<{ open: boolean; slug: string }>({
    open: false,
    slug,
  });
  const [mobileDraftState, setMobileDraftState] = useState<{
    baseKey: string;
    values: { hasOrders: 'all' | 'true' | 'false'; isActive: 'all' | 'true' | 'false' };
  } | null>(null);
  const mobileSheetOpen = mobileSheetState.open && mobileSheetState.slug === slug;
  const currentMobileValues = { hasOrders: hasOrdersFilter, isActive: isActiveFilter };
  const mobileDraft =
    mobileDraftState && mobileDraftState.baseKey === appliedMobileKey
      ? mobileDraftState.values
      : currentMobileValues;

  const handleMobileSheetOpenChange = (nextOpen: boolean) => {
    if (nextOpen) {
      setMobileDraftState({ baseKey: appliedMobileKey, values: currentMobileValues });
      setMobileSheetState({ open: true, slug });
      return;
    }
    setMobileDraftState(null);
    setMobileSheetState({ open: false, slug });
  };
  const [reloadTick, setReloadTick] = useState(0);
  const [settledKey, setSettledKey] = useState('');
  const [loadError, setLoadError] = useState<ApiError | null>(null);

  // Selected Customer Profile state
  const [selectedCustomerId, setSelectedCustomerId] = useState<string | null>(null);
  const [profile, setProfile] = useState<MerchantCustomerDto | null>(null);
  const [profileOrders, setProfileOrders] = useState<PagedOrdersResponse | null>(null);
  const [profileOrdersPage, setProfileOrdersPage] = useState(1);
  const [profileReloadTick, setProfileReloadTick] = useState(0);
  const [profileSettledKey, setProfileSettledKey] = useState('');
  const [profileError, setProfileError] = useState<ApiError | null>(null);

  const profileKey = selectedCustomerId ? `${slug}:${selectedCustomerId}:${profileOrdersPage}:${profileReloadTick}` : '';
  const profileLoading = Boolean(selectedCustomerId) && profileSettledKey !== profileKey;
  const activeProfileError = profileSettledKey === profileKey ? profileError : null;

  // Reuse existing MerchantOrderDetailDialog
  const [detailsOrder, setDetailsOrder] = useState<OrderDto | null>(null);
  const [detailsOrderLoading, setDetailsOrderLoading] = useState(false);
  const [orderLookupError, setOrderLookupError] = useState<ApiError | null>(null);

  const hasActiveFilters =
    appliedQuery.trim().length > 0 || hasOrdersFilter !== 'all' || isActiveFilter !== 'all';

  const queryKey = `${slug}:${page}:${appliedQuery}:${hasOrdersFilter}:${isActiveFilter}:${reloadTick}`;
  const loading = settledKey !== queryKey;
  const activeLoadError = settledKey === queryKey ? loadError : null;

  const reloadDirectory = useCallback(() => setReloadTick(t => t + 1), []);

  useEffect(() => {
    let ignore = false;
    const controller = new AbortController();

    const hasOrders = hasOrdersFilter === 'all' ? undefined : hasOrdersFilter === 'true';
    const isActive = isActiveFilter === 'all' ? undefined : isActiveFilter === 'true';
    const q = appliedQuery.trim();

    const request = q
      ? merchantApi.searchCustomers(
          slug,
          { q, hasOrders, isActive, page, pageSize: CUSTOMERS_PAGE_SIZE },
          controller.signal
        )
      : merchantApi.getCustomers(slug, page, CUSTOMERS_PAGE_SIZE, controller.signal, {
          hasOrders,
          isActive,
        });

    request
      .then(res => {
        if (ignore || controller.signal.aborted) return;
        setCustomersPage(res);
        setLoadError(null);
        setSettledKey(queryKey);
      })
      .catch(err => {
        if (ignore || controller.signal.aborted || isAbortError(err)) return;
        setLoadError(toApiError(err, ''));
        setSettledKey(queryKey);
      });

    return () => {
      ignore = true;
      controller.abort();
    };
  }, [slug, page, appliedQuery, hasOrdersFilter, isActiveFilter, queryKey]);

  useEffect(() => {
    if (!selectedCustomerId) return;
    let ignore = false;
    const controller = new AbortController();

    Promise.all([
      merchantApi.getCustomerById(slug, selectedCustomerId, controller.signal),
      merchantApi.getCustomerOrders(
        slug,
        selectedCustomerId,
        profileOrdersPage,
        CUSTOMER_ORDERS_PAGE_SIZE,
        controller.signal
      ),
    ])
      .then(([cust, orders]) => {
        if (ignore || controller.signal.aborted) return;
        setProfile(cust);
        setProfileOrders(orders);
        setProfileError(null);
        setProfileSettledKey(profileKey);
      })
      .catch(err => {
        if (ignore || controller.signal.aborted || isAbortError(err)) return;
        setProfileError(toApiError(err, ''));
        setProfileSettledKey(profileKey);
      });

    return () => {
      ignore = true;
      controller.abort();
    };
  }, [slug, selectedCustomerId, profileOrdersPage, profileKey]);

  const handleOpenOrder = async (orderId: string) => {
    setOrderLookupError(null);
    setDetailsOrderLoading(true);
    try {
      const order = await merchantApi.getOrderById(slug, orderId);
      setDetailsOrder(order);
    } catch (err) {
      setOrderLookupError(
        toApiError(err, isAr ? 'تعذر تحميل تفاصيل الطلب.' : 'Failed to load order details.')
      );
    } finally {
      setDetailsOrderLoading(false);
    }
  };

  if (selectedCustomerId) {
    const profileOrdersTotalPages = profileOrders?.totalPages ?? 0;
    return (
      <section className="flex flex-col gap-4" aria-label={isAr ? 'ملف العميل' : 'Customer Profile'}>
        <MerchantPageHeader
          eyebrow={isAr ? 'إدارة العملاء' : 'Customer Profile'}
          title={profile?.displayName ?? (isAr ? 'ملف العميل' : 'Customer Profile')}
          description={
            isAr
              ? 'ملف العميل المسجل وسجل طلباته في هذا المتجر (للقراءة فقط).'
              : 'Read-only registered customer profile and store-scoped order history.'
          }
          leading={
            <span className="inline-flex size-9 items-center justify-center rounded-[var(--radius-control)] border border-border bg-card text-primary shadow-xs">
              <User className="size-4" aria-hidden="true" />
            </span>
          }
          actions={
            <Button
              size="sm"
              variant="outline"
              onClick={() => {
                setSelectedCustomerId(null);
                setProfile(null);
                setProfileOrders(null);
                setProfileOrdersPage(1);
                setProfileError(null);
              }}
            >
              <ArrowLeft className="size-3.5 rtl:rotate-180" aria-hidden="true" />
              <span>{isAr ? 'العودة إلى العملاء' : 'Back to Customers'}</span>
            </Button>
          }
        />

        {orderLookupError && <ApiErrorBanner error={orderLookupError} />}
        {activeProfileError && (
          <SectionErrorState
            error={activeProfileError}
            slug={slug}
            onRetry={() => setProfileReloadTick(t => t + 1)}
            onNavigate={onNavigate}
          />
        )}

        {profileLoading && !profile ? (
          <div role="status" aria-live="polite" className="flex flex-col gap-3">
            <Skeleton className="h-28 w-full" />
            <Skeleton className="h-40 w-full" />
          </div>
        ) : (
          profile && (
            <>
              <div className="grid gap-4 md:grid-cols-2">
                <Card>
                  <CardHeader>
                    <CardTitle className="text-base">
                      {isAr ? 'بيانات العميل المسجل' : 'Registered Customer Details'}
                    </CardTitle>
                    <CardDescription>
                      {isAr
                        ? 'بيانات الحساب المسجل في هذا المتجر.'
                        : 'Store-scoped registered customer account.'}
                    </CardDescription>
                  </CardHeader>
                  <CardContent className="grid grid-cols-2 gap-3 text-xs">
                    <div>
                      <div className="text-muted-foreground">{isAr ? 'الاسم' : 'Display Name'}</div>
                      <div className="mt-0.5 font-semibold text-foreground">{profile.displayName}</div>
                    </div>
                    <div>
                      <div className="text-muted-foreground">{isAr ? 'الحالة' : 'Status'}</div>
                      <div className="mt-0.5 flex flex-wrap gap-1.5">
                        <Badge variant={profile.isActive ? 'success' : 'neutral'}>
                          {profile.isActive ? (isAr ? 'نشط' : 'Active') : isAr ? 'غير نشط' : 'Inactive'}
                        </Badge>
                        <Badge variant={profile.emailConfirmed ? 'secondary' : 'outline'}>
                          {profile.emailConfirmed
                            ? isAr ? 'بريد مؤكد' : 'Email Verified'
                            : isAr ? 'بريد غير مؤكد' : 'Unverified Email'}
                        </Badge>
                      </div>
                    </div>
                    <div>
                      <div className="text-muted-foreground">{isAr ? 'البريد الإلكتروني' : 'Email'}</div>
                      <div className="mt-0.5 text-foreground" dir="ltr">
                        {profile.email ?? '—'}
                      </div>
                    </div>
                    <div>
                      <div className="text-muted-foreground">{isAr ? 'رقم الهاتف' : 'Phone'}</div>
                      <div className="mt-0.5 text-foreground" dir="ltr">
                        {profile.phoneNumber ?? '—'}
                      </div>
                    </div>
                    <div className="col-span-2">
                      <div className="text-muted-foreground">
                        {isAr ? 'تاريخ التسجيل' : 'Registered At'}
                      </div>
                      <div className="mt-0.5 text-foreground">
                        {formatDateTime(new Date(profile.registeredAtUtc), locale, {
                          dateStyle: 'medium',
                          timeStyle: 'short',
                        })}
                      </div>
                    </div>
                  </CardContent>
                </Card>

                <Card>
                  <CardHeader>
                    <CardTitle className="text-base">
                      {isAr ? 'ملخص النشاط والطلبات' : 'Activity & Order Summary'}
                    </CardTitle>
                    <CardDescription>
                      {isAr
                        ? 'قيمة الطلبات المؤكدة والمكتملة تشمل رسوم التوصيل ولا تعني التحصيل النقدي.'
                        : 'Confirmed & Completed order total includes delivery fees and does not represent cash settled.'}
                    </CardDescription>
                  </CardHeader>
                  <CardContent className="grid grid-cols-2 gap-3 text-xs">
                    <div>
                      <div className="text-muted-foreground">{isAr ? 'إجمالي الطلبات' : 'Total Orders'}</div>
                      <div className="mt-0.5 text-lg font-bold tabular-nums text-foreground">
                        {formatNumber(profile.totalOrders, locale)}
                      </div>
                    </div>
                    <div>
                      <div className="text-muted-foreground">
                        {isAr ? 'الطلبات المؤكدة/المكتملة' : 'Confirmed / Completed'}
                      </div>
                      <div className="mt-0.5 text-lg font-bold tabular-nums text-foreground">
                        {formatNumber(profile.confirmedOrCompletedOrders, locale)}
                      </div>
                    </div>
                    <div>
                      <div className="text-muted-foreground">
                        {isAr ? 'إجمالي قيمة الطلبات المؤكدة' : 'Confirmed Order Total'}
                      </div>
                      <div className="mt-0.5 font-bold tabular-nums text-foreground">
                        {formatMoneyAmount(profile.confirmedOrderTotal, locale, profile.currencyCode)}{' '}
                        <bdi dir="ltr">{profile.currencyCode}</bdi>
                      </div>
                    </div>
                    <div>
                      <div className="text-muted-foreground">{isAr ? 'آخر طلب' : 'Last Order'}</div>
                      <div className="mt-0.5 text-foreground">
                        {profile.lastOrderAtUtc
                          ? formatDateTime(new Date(profile.lastOrderAtUtc), locale, {
                              dateStyle: 'short',
                              timeStyle: 'short',
                            })
                          : '—'}
                      </div>
                    </div>
                  </CardContent>
                </Card>
              </div>

              <Card>
                <CardHeader>
                  <CardTitle className="text-base">{isAr ? 'سجل طلبات العميل' : 'Customer Order History'}</CardTitle>
                </CardHeader>
                <CardContent className="flex flex-col gap-4">
                  {!profileOrders || profileOrders.items.length === 0 ? (
                    <MerchantEmptyState
                      variant="no-data"
                      headingLevel="h3"
                      icon={Users}
                      title={isAr ? 'لا توجد طلبات لهذا العميل بعد.' : 'No orders placed by this customer yet.'}
                      description={
                        isAr
                          ? 'سيظهر سجل الطلبات هنا فور إنشاء أول طلب.'
                          : 'Orders placed by this customer will appear here.'
                      }
                    />
                  ) : (
                    <>
                      <div className="overflow-x-auto">
                        <Table>
                          <TableCaption className="sr-only">
                            {isAr ? 'سجل طلبات العميل' : 'Customer order history'}
                          </TableCaption>
                          <TableHeader>
                            <TableRow>
                              <TableHead>{isAr ? 'رقم الطلب' : 'Order #'}</TableHead>
                              <TableHead>{isAr ? 'التاريخ' : 'Created'}</TableHead>
                              <TableHead>{isAr ? 'الحالة' : 'Status'}</TableHead>
                              <TableHead>{isAr ? 'التنفيذ' : 'Fulfillment'}</TableHead>
                              <TableHead>{isAr ? 'الدفع' : 'Payment'}</TableHead>
                              <TableHead>{isAr ? 'الإجمالي' : 'Total'}</TableHead>
                              <TableHead className="text-end">{isAr ? 'التفاصيل' : 'Details'}</TableHead>
                            </TableRow>
                          </TableHeader>
                          <TableBody>
                            {profileOrders.items.map(order => (
                              <TableRow key={order.id}>
                                <TableCell className="text-xs font-semibold">
                                  <bdi dir="ltr">{order.orderNumber}</bdi>
                                </TableCell>
                                <TableCell className="whitespace-nowrap text-xs text-muted-foreground">
                                  {formatDateTime(new Date(order.createdAtUtc), locale, {
                                    dateStyle: 'short',
                                    timeStyle: 'short',
                                  })}
                                </TableCell>
                                <TableCell>
                                  <MerchantStatusBadge domain="order" state={order.orderStatus} />
                                </TableCell>
                                <TableCell>
                                  <MerchantStatusBadge domain="fulfillment" state={order.fulfillmentStatus} />
                                </TableCell>
                                <TableCell>
                                  <MerchantStatusBadge domain="payment" state={order.paymentStatus} />
                                </TableCell>
                                <TableCell className="font-semibold tabular-nums">
                                  {formatMoneyAmount(order.total, locale, order.currencyCode)}{' '}
                                  <bdi dir="ltr">{order.currencyCode}</bdi>
                                </TableCell>
                                <TableCell className="text-end">
                                  <Button
                                    size="sm"
                                    variant="ghost"
                                    disabled={detailsOrderLoading}
                                    onClick={() => void handleOpenOrder(order.id)}
                                  >
                                    <Eye className="size-3.5" aria-hidden="true" />
                                    <span>{isAr ? 'التفاصيل' : 'Details'}</span>
                                  </Button>
                                </TableCell>
                              </TableRow>
                            ))}
                          </TableBody>
                        </Table>
                      </div>

                      <MerchantPagination
                        page={profileOrders.page}
                        totalPages={profileOrdersTotalPages}
                        totalCount={profileOrders.totalCount}
                        loading={profileLoading}
                        onPageChange={nextPage => setProfileOrdersPage(Math.max(1, nextPage))}
                      />
                    </>
                  )}
                </CardContent>
              </Card>
            </>
          )
        )}

        <MerchantOrderDetailDialog
          slug={slug}
          isAr={isAr}
          locale={locale}
          detailsOrder={detailsOrder}
          detailsLoading={detailsOrderLoading}
          onClose={() => setDetailsOrder(null)}
          onOrderUpdated={updated => {
            setDetailsOrder(updated);
            setProfileReloadTick(t => t + 1);
          }}
          onRefreshOrder={id => void handleOpenOrder(id)}
        />
      </section>
    );
  }

  const totalCount = customersPage?.totalCount ?? 0;
  const totalPages = totalCount === 0 ? 0 : Math.ceil(totalCount / (customersPage?.pageSize ?? CUSTOMERS_PAGE_SIZE));

  return (
    <section className="flex flex-col gap-4" aria-label={isAr ? 'العملاء' : 'Customers'}>
      <MerchantPageHeader
        eyebrow={isAr ? 'إدارة العملاء' : 'Customers'}
        title={isAr ? 'العملاء المسجلون' : 'Registered Customers'}
        description={
          isAr
            ? 'دليل العملاء المسجلين في هذا المتجر مع ملخص طلباتهم والوصول إلى ملف كل عميل.'
            : 'Directory of registered store customers, their order counts, and store-scoped order histories.'
        }
        leading={
          <span className="inline-flex size-9 items-center justify-center rounded-[var(--radius-control)] border border-border bg-card text-primary shadow-xs">
            <Users className="size-4" aria-hidden="true" />
          </span>
        }
        actions={
          <Button size="sm" variant="outline" onClick={reloadDirectory} disabled={loading}>
            <RefreshCw className="size-3.5" aria-hidden="true" />
            <span>{isAr ? 'تحديث' : 'Refresh'}</span>
          </Button>
        }
      />

      <Card>
        <CardContent className="flex flex-col gap-4 pt-6">
          <div className="px-4 sm:px-6">
            <MerchantFilterToolbar
              activeFilterCount={[hasOrdersFilter !== 'all', isActiveFilter !== 'all'].filter(Boolean).length}
              filterLabel={isAr ? 'الفلاتر' : 'Filter Customers'}
              onOpenMobileFilters={() => handleMobileSheetOpenChange(true)}
              search={
                <form
                  onSubmit={e => {
                    e.preventDefault();
                    setPage(1);
                    setAppliedQuery(searchInput);
                  }}
                  className="relative min-w-0 flex-1"
                >
                  <Search
                    className="pointer-events-none absolute top-1/2 size-4 -translate-y-1/2 text-muted-foreground start-3"
                    aria-hidden="true"
                  />
                  <input
                    type="search"
                    data-slot="input"
                    value={searchInput}
                    onChange={e => setSearchInput(e.target.value)}
                    placeholder={
                      isAr
                        ? 'بحث بالاسم أو البريد أو رقم الهاتف...'
                        : 'Search by name, email, or phone...'
                    }
                    aria-label={isAr ? 'بحث في العملاء' : 'Search customers'}
                    className="h-11 w-full rounded-[var(--radius-control)] border border-input bg-well/60 ps-9 pe-3 text-xs text-foreground placeholder:text-muted-foreground md:h-9"
                  />
                </form>
              }
              desktopFilters={
                <>
                  <select
                    aria-label={isAr ? 'تصفية حسب وجود طلبات' : 'Filter by order activity'}
                    value={hasOrdersFilter}
                    onChange={e => {
                      setHasOrdersFilter(e.target.value as 'all' | 'true' | 'false');
                      setPage(1);
                    }}
                    className="h-9 rounded-[var(--radius-control)] border border-input px-2.5 text-xs"
                  >
                    <option value="all">{isAr ? 'كل العملاء' : 'All Customers'}</option>
                    <option value="true">{isAr ? 'لديهم طلبات' : 'With Orders'}</option>
                    <option value="false">{isAr ? 'بدون طلبات' : 'No Orders Yet'}</option>
                  </select>

                  <select
                    aria-label={isAr ? 'تصفية حسب حالة الحساب' : 'Filter by account status'}
                    value={isActiveFilter}
                    onChange={e => {
                      setIsActiveFilter(e.target.value as 'all' | 'true' | 'false');
                      setPage(1);
                    }}
                    className="h-9 rounded-[var(--radius-control)] border border-input px-2.5 text-xs"
                  >
                    <option value="all">{isAr ? 'كل الحالات' : 'All Statuses'}</option>
                    <option value="true">{isAr ? 'نشط' : 'Active'}</option>
                    <option value="false">{isAr ? 'معطل' : 'Inactive'}</option>
                  </select>

                  {hasActiveFilters && (
                    <Button
                      type="button"
                      size="sm"
                      variant="ghost"
                      onClick={() => {
                        setSearchInput('');
                        setAppliedQuery('');
                        setHasOrdersFilter('all');
                        setIsActiveFilter('all');
                        setPage(1);
                      }}
                    >
                      <X className="size-3.5" aria-hidden="true" />
                      <span>{isAr ? 'مسح' : 'Clear'}</span>
                    </Button>
                  )}
                </>
              }
            />
          </div>

          <MobileFilterSheet
            open={mobileSheetOpen}
            onOpenChange={handleMobileSheetOpenChange}
            title={isAr ? 'تصفية العملاء' : 'Filter Customers'}
            description={isAr ? 'اختر نشاط الطلبات وحالة الحساب.' : 'Filter customers by order activity and account status.'}
            applyLabel={isAr ? 'تطبيق' : 'Apply'}
            resetLabel={isAr ? 'إعادة ضبط' : 'Reset'}
            closeOnReset={false}
            onReset={() =>
              setMobileDraftState({
                baseKey: appliedMobileKey,
                values: { hasOrders: 'all', isActive: 'all' },
              })
            }
            onApply={() => {
              const snapshot = mobileDraft;
              setMobileDraftState(null);
              if (
                snapshot.hasOrders !== hasOrdersFilter ||
                snapshot.isActive !== isActiveFilter
              ) {
                setHasOrdersFilter(snapshot.hasOrders);
                setIsActiveFilter(snapshot.isActive);
                setPage(1);
              }
            }}
          >
            <div className="space-y-3">
              <select
                aria-label={isAr ? 'وجود طلبات (موبايل)' : 'Order activity (mobile)'}
                value={mobileDraft.hasOrders}
                onChange={e =>
                  setMobileDraftState(prev => {
                    const base =
                      prev && prev.baseKey === appliedMobileKey
                        ? prev.values
                        : currentMobileValues;
                    return {
                      baseKey: appliedMobileKey,
                      values: {
                        ...base,
                        hasOrders: e.target.value as 'all' | 'true' | 'false',
                      },
                    };
                  })
                }
                className="h-11 w-full rounded-[var(--radius-control)] border border-input bg-background px-3 text-xs"
              >
                <option value="all">{isAr ? 'كل العملاء' : 'All Customers'}</option>
                <option value="true">{isAr ? 'لديهم طلبات' : 'With Orders'}</option>
                <option value="false">{isAr ? 'بدون طلبات' : 'No Orders Yet'}</option>
              </select>

              <select
                aria-label={isAr ? 'حالة الحساب (موبايل)' : 'Account status (mobile)'}
                value={mobileDraft.isActive}
                onChange={e =>
                  setMobileDraftState(prev => {
                    const base =
                      prev && prev.baseKey === appliedMobileKey
                        ? prev.values
                        : currentMobileValues;
                    return {
                      baseKey: appliedMobileKey,
                      values: {
                        ...base,
                        isActive: e.target.value as 'all' | 'true' | 'false',
                      },
                    };
                  })
                }
                className="h-11 w-full rounded-[var(--radius-control)] border border-input bg-background px-3 text-xs"
              >
                <option value="all">{isAr ? 'كل الحالات' : 'All Statuses'}</option>
                <option value="true">{isAr ? 'نشط' : 'Active'}</option>
                <option value="false">{isAr ? 'معطل' : 'Inactive'}</option>
              </select>
            </div>
          </MobileFilterSheet>

          <MerchantActiveFilterChips
            className="px-4 sm:px-6"
            chips={[
              ...(appliedQuery.trim()
                ? [
                    {
                      key: 'q',
                      label: isAr ? 'بحث' : 'Search',
                      value: appliedQuery.trim(),
                      onRemove: () => {
                        setSearchInput('');
                        setAppliedQuery('');
                        setPage(1);
                      },
                    } satisfies ActiveFilterChip,
                  ]
                : []),
              ...(hasOrdersFilter !== 'all'
                ? [
                    {
                      key: 'hasOrders',
                      label: isAr ? 'الطلبات' : 'Orders',
                      value:
                        hasOrdersFilter === 'true'
                          ? isAr
                            ? 'لديه طلبات'
                            : 'Has orders'
                          : isAr
                            ? 'بدون طلبات'
                            : 'No orders',
                      onRemove: () => {
                        setHasOrdersFilter('all');
                        setPage(1);
                      },
                    } satisfies ActiveFilterChip,
                  ]
                : []),
              ...(isActiveFilter !== 'all'
                ? [
                    {
                      key: 'isActive',
                      label: isAr ? 'الحالة' : 'Status',
                      value:
                        isActiveFilter === 'true'
                          ? isAr
                            ? 'نشط'
                            : 'Active'
                          : isAr
                            ? 'معطل'
                            : 'Inactive',
                      onRemove: () => {
                        setIsActiveFilter('all');
                        setPage(1);
                      },
                    } satisfies ActiveFilterChip,
                  ]
                : []),
            ]}
            onClearAll={() => {
              setSearchInput('');
              setAppliedQuery('');
              setHasOrdersFilter('all');
              setIsActiveFilter('all');
              setPage(1);
            }}
          />

          {activeLoadError && !customersPage ? (
            <SectionErrorState
              error={activeLoadError}
              slug={slug}
              onRetry={reloadDirectory}
              onNavigate={onNavigate}
            />
          ) : loading && !customersPage ? (
            <div role="status" aria-live="polite" className="flex flex-col gap-3 px-4 sm:px-6">
              <Skeleton className="h-12 w-full" />
              <Skeleton className="h-12 w-full" />
              <Skeleton className="h-12 w-full" />
            </div>
          ) : !customersPage || customersPage.items.length === 0 ? (
            hasActiveFilters ? (
              <MerchantEmptyState
                variant="no-results"
                headingLevel="h2"
                icon={SearchX}
                title={isAr ? 'لا يوجد عملاء مطابقون للبحث.' : 'No customers match your search.'}
                description={
                  isAr ? 'جرّب عبارة بحث أخرى أو امسح التصفية.' : 'Try another search term or clear filters.'
                }
                primaryAction={{
                  label: isAr ? 'مسح التصفية' : 'Clear filters',
                  onClick: () => {
                    setSearchInput('');
                    setAppliedQuery('');
                    setHasOrdersFilter('all');
                    setIsActiveFilter('all');
                    setPage(1);
                  },
                }}
              />
            ) : (
              <MerchantEmptyState
                variant="no-data"
                headingLevel="h2"
                icon={Users}
                title={isAr ? 'لا يوجد عملاء مسجلون بعد.' : 'No registered customers yet.'}
                description={
                  isAr
                    ? 'سيظهر العملاء المسجلون في متجرك هنا فور تسجيلهم.'
                    : 'Customers who register on your storefront will appear here.'
                }
              />
            )
          ) : (
            <>
              {activeLoadError && <ApiErrorBanner error={activeLoadError} />}

              <MerchantDataTable
                isCompactViewport={isCompactViewport}
                desktopTable={
                  <div className="px-4 sm:px-6">
                    <Table>
                    <TableCaption className="sr-only">
                      {isAr ? 'قائمة العملاء المسجلين' : 'Registered customers directory'}
                    </TableCaption>
                    <TableHeader>
                      <TableRow>
                        <TableHead>{isAr ? 'العميل' : 'Customer'}</TableHead>
                        <TableHead>{isAr ? 'التواصل' : 'Contact'}</TableHead>
                        <TableHead>{isAr ? 'تاريخ التسجيل' : 'Registered'}</TableHead>
                        <TableHead>{isAr ? 'الطلبات' : 'Orders'}</TableHead>
                        <TableHead>{isAr ? 'إجمالي المؤكد' : 'Confirmed Total'}</TableHead>
                        <TableHead>{isAr ? 'الحالة' : 'Status'}</TableHead>
                        <TableHead className="text-end">{isAr ? 'الملف' : 'Profile'}</TableHead>
                      </TableRow>
                    </TableHeader>
                    <TableBody>
                      {customersPage.items.map(cust => (
                        <TableRow key={cust.id}>
                          <TableCell className="font-semibold text-foreground">
                            {cust.displayName}
                          </TableCell>
                          <TableCell className="text-xs text-muted-foreground">
                            <div dir="ltr">
                              {cust.email ?? '—'}
                            </div>
                            {cust.phoneNumber && (
                              <div dir="ltr">
                                {cust.phoneNumber}
                              </div>
                            )}
                          </TableCell>
                          <TableCell className="whitespace-nowrap text-xs text-muted-foreground">
                            {formatDateTime(new Date(cust.registeredAtUtc), locale, {
                              dateStyle: 'short',
                            })}
                          </TableCell>
                          <TableCell className="tabular-nums text-xs">
                            {formatNumber(cust.totalOrders, locale)}
                          </TableCell>
                          <TableCell className="tabular-nums font-semibold text-xs">
                            {formatMoneyAmount(cust.confirmedOrderTotal, locale, cust.currencyCode)}{' '}
                            <bdi dir="ltr">{cust.currencyCode}</bdi>
                          </TableCell>
                          <TableCell>
                            <Badge variant={cust.isActive ? 'success' : 'neutral'}>
                              {cust.isActive ? (isAr ? 'نشط' : 'Active') : isAr ? 'معطل' : 'Inactive'}
                            </Badge>
                          </TableCell>
                          <TableCell className="text-end">
                            <Button
                              size="sm"
                              variant="ghost"
                              onClick={() => {
                                setProfileOrdersPage(1);
                                setSelectedCustomerId(cust.id);
                              }}
                            >
                              <Eye className="size-3.5" aria-hidden="true" />
                              <span>{isAr ? 'عرض' : 'View'}</span>
                            </Button>
                          </TableCell>
                        </TableRow>
                      ))}
                    </TableBody>
                  </Table>
                  </div>
                }
                mobileCards={
                  <div className="flex flex-col gap-2.5 px-4">
                    {customersPage.items.map(cust => (
                      <div
                        key={cust.id}
                        className="flex flex-col gap-2 rounded-[var(--radius-card)] border border-border bg-[var(--merchant-card-default)] p-3.5 text-xs"
                      >
                      <div className="flex items-start justify-between gap-2">
                        <div>
                          <div className="font-semibold text-foreground">{cust.displayName}</div>
                          <div dir="ltr" className="text-muted-foreground">
                            {cust.email ?? '—'}
                          </div>
                        </div>
                        <Badge variant={cust.isActive ? 'success' : 'neutral'}>
                          {cust.isActive ? (isAr ? 'نشط' : 'Active') : isAr ? 'معطل' : 'Inactive'}
                        </Badge>
                      </div>
                      <div className="flex justify-between text-muted-foreground">
                        <span>
                          {formatNumber(cust.totalOrders, locale)} {isAr ? 'طلب' : 'orders'}
                        </span>
                        <span className="font-semibold text-foreground tabular-nums">
                          {formatMoneyAmount(cust.confirmedOrderTotal, locale, cust.currencyCode)}{' '}
                          <bdi dir="ltr">{cust.currencyCode}</bdi>
                        </span>
                      </div>
                      <div className="flex justify-end">
                        <Button
                          size="sm"
                          variant="outline"
                          className="min-h-11 sm:min-h-8"
                          onClick={() => {
                            setProfileOrdersPage(1);
                            setSelectedCustomerId(cust.id);
                          }}
                        >
                          <Eye className="size-3.5" aria-hidden="true" />
                          <span>{isAr ? 'عرض الملف' : 'View Profile'}</span>
                        </Button>
                      </div>
                    </div>
                  ))}
                  </div>
                }
              />

              <div className="px-4 sm:px-6">
                <MerchantPagination
                  page={customersPage.page}
                  totalPages={totalPages}
                  totalCount={totalCount}
                  loading={loading}
                  onPageChange={nextPage => setPage(Math.max(1, nextPage))}
                />
              </div>
            </>
          )}
        </CardContent>
      </Card>
    </section>
  );
}
