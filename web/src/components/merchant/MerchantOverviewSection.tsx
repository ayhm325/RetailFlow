import { useCallback, useEffect, useState } from 'react';
import {
  AlertTriangle,
  ArrowRight,
  CheckCircle2,
  FolderTree,
  MapPin,
  Package,
  RefreshCw,
  ShoppingCart,
  Store,
} from 'lucide-react';
import type { ApiError } from '@/api/client';
import {
  FulfillmentStatus,
  OrderStatus,
  StoreType,
  type MerchantCategoryDto,
  type MerchantDeliveryZoneDto,
  type MerchantPagedProductsDto,
  type PagedOrdersResponse,
  type PublicStoreIdentityDto,
} from '@/api/contracts';
import { merchantApi } from '@/api/endpoints';
import { Badge } from '@/components/ui/badge';
import { Button } from '@/components/ui/button';
import {
  Card,
  CardContent,
  CardDescription,
  CardFooter,
  CardHeader,
  CardTitle,
} from '@/components/ui/card';
import { Skeleton } from '@/components/ui/skeleton';
import { useAppPreferences } from '@/lib/app-preferences';
import { formatDateTime, formatMoneyAmount, formatNumber } from '@/lib/format';
import {
  getFulfillmentModeLabel,
  getFulfillmentStatusLabel,
  getFulfillmentStatusVariant,
} from '@/lib/order-labels';
import {
  getOrderStatusPresentation,
  getProductStatusPresentation,
  isAbortError,
  toApiError,
} from './merchant-labels';

interface SettledSlice<T> {
  settledKey: string;
  data: T | null;
  error: ApiError | null;
}

const INITIAL_SETTLED = {
  settledKey: '',
  data: null,
  error: null,
} as const;

interface ActionItem {
  id: string;
  title: string;
  detail: string;
  actionLabel: string;
  href: string;
  tone: 'warning' | 'destructive';
}

export function MerchantOverviewSection({
  slug,
  store,
  onNavigate,
}: {
  slug: string;
  store?: PublicStoreIdentityDto | null;
  onNavigate: (to: string) => void;
}) {
  const { isAr, locale } = useAppPreferences();
  const base = `/s/${encodeURIComponent(slug)}/merchant`;

  const [productsState, setProductsState] =
    useState<SettledSlice<MerchantPagedProductsDto>>(INITIAL_SETTLED);
  const [ordersState, setOrdersState] =
    useState<SettledSlice<PagedOrdersResponse>>(INITIAL_SETTLED);
  const [categoriesState, setCategoriesState] =
    useState<SettledSlice<MerchantCategoryDto[]>>(INITIAL_SETTLED);
  const [zonesState, setZonesState] =
    useState<SettledSlice<MerchantDeliveryZoneDto[]>>(INITIAL_SETTLED);

  const [productsTick, setProductsTick] = useState(0);
  const [ordersTick, setOrdersTick] = useState(0);
  const [categoriesTick, setCategoriesTick] = useState(0);
  const [zonesTick, setZonesTick] = useState(0);

  const productsKey = `${slug}:products:${productsTick}`;
  const ordersKey = `${slug}:orders:${ordersTick}`;
  const categoriesKey = `${slug}:categories:${categoriesTick}`;
  const zonesKey = `${slug}:zones:${zonesTick}`;

  const productsSlice = {
    loading: productsState.settledKey !== productsKey,
    data: productsState.data,
    error: productsState.settledKey === productsKey ? productsState.error : null,
  };
  const ordersSlice = {
    loading: ordersState.settledKey !== ordersKey,
    data: ordersState.data,
    error: ordersState.settledKey === ordersKey ? ordersState.error : null,
  };
  const categoriesSlice = {
    loading: categoriesState.settledKey !== categoriesKey,
    data: categoriesState.data,
    error: categoriesState.settledKey === categoriesKey ? categoriesState.error : null,
  };
  const zonesSlice = {
    loading: zonesState.settledKey !== zonesKey,
    data: zonesState.data,
    error: zonesState.settledKey === zonesKey ? zonesState.error : null,
  };

  const refreshAll = useCallback(() => {
    setProductsTick(t => t + 1);
    setOrdersTick(t => t + 1);
    setCategoriesTick(t => t + 1);
    setZonesTick(t => t + 1);
  }, []);

  useEffect(() => {
    let ignore = false;
    const controller = new AbortController();

    merchantApi
      .getProducts(slug, undefined, 1, 5, controller.signal)
      .then(data => {
        if (ignore || controller.signal.aborted) return;
        setProductsState({ settledKey: productsKey, data, error: null });
      })
      .catch(err => {
        if (ignore || controller.signal.aborted || isAbortError(err)) return;
        setProductsState(prev => ({
          settledKey: productsKey,
          data: prev.data,
          error: toApiError(err, 'Failed to load products summary'),
        }));
      });

    return () => {
      ignore = true;
      controller.abort();
    };
  }, [slug, productsKey]);

  useEffect(() => {
    let ignore = false;
    const controller = new AbortController();

    merchantApi
      .getOrders(slug, 1, 5, controller.signal)
      .then(data => {
        if (ignore || controller.signal.aborted) return;
        setOrdersState({ settledKey: ordersKey, data, error: null });
      })
      .catch(err => {
        if (ignore || controller.signal.aborted || isAbortError(err)) return;
        setOrdersState(prev => ({
          settledKey: ordersKey,
          data: prev.data,
          error: toApiError(err, 'Failed to load orders summary'),
        }));
      });

    return () => {
      ignore = true;
      controller.abort();
    };
  }, [slug, ordersKey]);

  useEffect(() => {
    let ignore = false;
    const controller = new AbortController();

    merchantApi
      .getCategories(slug, controller.signal)
      .then(data => {
        if (ignore || controller.signal.aborted) return;
        setCategoriesState({
          settledKey: categoriesKey,
          data: Array.isArray(data) ? data : [],
          error: null,
        });
      })
      .catch(err => {
        if (ignore || controller.signal.aborted || isAbortError(err)) return;
        setCategoriesState(prev => ({
          settledKey: categoriesKey,
          data: prev.data,
          error: toApiError(err, 'Failed to load categories summary'),
        }));
      });

    return () => {
      ignore = true;
      controller.abort();
    };
  }, [slug, categoriesKey]);

  useEffect(() => {
    let ignore = false;
    const controller = new AbortController();

    merchantApi
      .getDeliveryZones(slug, controller.signal)
      .then(data => {
        if (ignore || controller.signal.aborted) return;
        setZonesState({
          settledKey: zonesKey,
          data: Array.isArray(data) ? data : [],
          error: null,
        });
      })
      .catch(err => {
        if (ignore || controller.signal.aborted || isAbortError(err)) return;
        setZonesState(prev => ({
          settledKey: zonesKey,
          data: prev.data,
          error: toApiError(err, 'Failed to load delivery zones summary'),
        }));
      });

    return () => {
      ignore = true;
      controller.abort();
    };
  }, [slug, zonesKey]);

  const enabledZonesCount = zonesSlice.data
    ? zonesSlice.data.filter(z => z.isEnabled).length
    : 0;
  const activeCategoriesCount = categoriesSlice.data
    ? categoriesSlice.data.filter(c => c.isActive).length
    : 0;

  // Derive truthful Action Required items strictly from loaded slices
  const actionItems: ActionItem[] = [];
  if (ordersSlice.data && !ordersSlice.error) {
    const pendingInRecent = ordersSlice.data.items.filter(
      o => o.orderStatus === OrderStatus.Pending
    ).length;
    if (pendingInRecent > 0) {
      actionItems.push({
        id: 'pending-orders',
        title: isAr
          ? `${formatNumber(pendingInRecent, locale)} طلبات قيد الانتظار (من أحدث الطلبات)`
          : `${formatNumber(pendingInRecent, locale)} pending ${pendingInRecent === 1 ? 'order' : 'orders'} in recent activity`,
        detail: isAr
          ? 'تحتاج إلى مراجعة وتأكيد التاجر للمتابعة في التنفيذ.'
          : 'Awaiting merchant confirmation before fulfillment preparation.',
        actionLabel: isAr ? 'مراجعة الطلبات' : 'Review Orders',
        href: `${base}/orders`,
        tone: 'warning',
      });
    }

    const failedInRecent = ordersSlice.data.items.filter(
      o => o.fulfillmentStatus === FulfillmentStatus.Failed
    ).length;
    if (failedInRecent > 0) {
      actionItems.push({
        id: 'failed-deliveries',
        title: isAr
          ? `${formatNumber(failedInRecent, locale)} توصيل متعذّر يتطلب متابعة`
          : `${formatNumber(failedInRecent, locale)} failed ${failedInRecent === 1 ? 'delivery' : 'deliveries'} requiring follow-up`,
        detail: isAr
          ? 'تحقق من سبب التعذّر أو أعد المحاولة من قسم الطلبات.'
          : 'Inspect the failure reason or schedule recovery from Orders.',
        actionLabel: isAr ? 'فتح الطلبات' : 'Open Orders',
        href: `${base}/orders`,
        tone: 'destructive',
      });
    }
  }

  if (store?.deliveryEnabled && zonesSlice.data && !zonesSlice.error && enabledZonesCount === 0) {
    actionItems.push({
      id: 'no-active-zones',
      title: isAr
        ? 'التوصيل مفعّل بدون مناطق توصيل نشطة'
        : 'Delivery is enabled with 0 active zones',
      detail: isAr
        ? 'أضف أو فعّل منطقة توصيل واحدة على الأقل ليتمكن العملاء من اختيار التوصيل.'
        : 'Enable at least one delivery zone so customers can complete delivery checkout.',
      actionLabel: isAr ? 'إعداد المناطق' : 'Configure Zones',
      href: `${base}/zones`,
      tone: 'warning',
    });
  }

  if (productsSlice.data && !productsSlice.error && productsSlice.data.totalCount === 0) {
    actionItems.push({
      id: 'empty-catalog',
      title: isAr ? 'الكتالوج لا يحتوي على منتجات بعد' : 'No products in catalog yet',
      detail: isAr
        ? 'أضف منتجاتك الأولى لتظهر في واجهة المتجر للعملاء.'
        : 'Add your first product to make items available on the storefront.',
      actionLabel: isAr ? 'إضافة منتج' : 'Add Product',
      href: `${base}/products`,
      tone: 'warning',
    });
  }

  const allSlicesReady =
    !ordersSlice.loading &&
    !productsSlice.loading &&
    !categoriesSlice.loading &&
    !zonesSlice.loading &&
    !ordersSlice.error &&
    !productsSlice.error &&
    !categoriesSlice.error &&
    !zonesSlice.error;

  return (
    <div className="space-y-6">
      {/* Workbench Header */}
      <header className="flex flex-col gap-4 border-b border-border/80 pb-5 sm:flex-row sm:items-end sm:justify-between">
        <div className="space-y-2">
          <div className="flex flex-wrap items-center gap-2">
            <span className="text-[11px] font-semibold tracking-wider text-accent uppercase">
              {isAr ? 'مساحة عمل التاجر' : 'Merchant Workbench'}
            </span>
            <span className="text-border" aria-hidden="true">
              •
            </span>
            <span className="font-mono text-xs text-muted-foreground">
              <bdi dir="ltr">/{slug}</bdi>
            </span>
            {store?.currencyCode && (
              <>
                <span className="text-border" aria-hidden="true">
                  •
                </span>
                <span className="text-xs font-semibold text-muted-foreground">
                  <bdi dir="ltr">{store.currencyCode}</bdi>
                </span>
              </>
            )}
          </div>

          <div className="flex flex-wrap items-center gap-3">
            <span className="inline-flex size-9 items-center justify-center rounded-[var(--radius-control)] border border-border bg-card text-primary shadow-xs">
              <Store className="size-4" aria-hidden="true" />
            </span>
            <h1 className="text-2xl font-bold tracking-tight text-foreground sm:text-3xl">
              <bdi dir="auto">{store?.storeName ?? slug}</bdi>
            </h1>
          </div>

          <p className="max-w-2xl text-sm text-muted-foreground">
            {isAr
              ? 'ملخص العمليات الفورية للمتجر استناداً إلى بيانات الطلبات والكتالوج ومناطق التوصيل المعتمدة.'
              : 'Live operational overview derived directly from your store catalog, orders, and delivery configuration.'}
          </p>

          {store && (
            <div className="flex flex-wrap items-center gap-2 pt-0.5">
              <Badge variant="outline" className="bg-card">
                {store.storeType === StoreType.Physical
                  ? isAr
                    ? 'متجر فعلي وإلكتروني'
                    : 'Physical & Online Store'
                  : isAr
                    ? 'متجر إلكتروني فقط'
                    : 'Online-Only Store'}
              </Badge>
              <Badge variant={store.deliveryEnabled ? 'success' : 'outline'}>
                {store.deliveryEnabled
                  ? isAr
                    ? 'التوصيل مفعّل'
                    : 'Delivery Enabled'
                  : isAr
                    ? 'التوصيل معطّل'
                    : 'Delivery Disabled'}
              </Badge>
              <Badge variant={store.pickupEnabled ? 'success' : 'outline'}>
                {store.pickupEnabled
                  ? isAr
                    ? 'الاستلام من المتجر مفعّل'
                    : 'Pickup Enabled'
                  : isAr
                    ? 'الاستلام غير مفعّل'
                    : 'Pickup Disabled'}
              </Badge>
            </div>
          )}
        </div>

        <div className="flex flex-wrap items-center gap-2 sm:shrink-0">
          <Button size="sm" variant="outline" className="bg-card" onClick={refreshAll}>
            <RefreshCw className="size-3.5" aria-hidden="true" />
            <span>{isAr ? 'تحديث الملخص' : 'Refresh Summary'}</span>
          </Button>
          <Button
            size="sm"
            variant="default"
            onClick={() => onNavigate(`/s/${encodeURIComponent(slug)}`)}
          >
            <span>{isAr ? 'عرض واجهة المتجر' : 'View Storefront'}</span>
            <ArrowRight className="size-3.5 rtl:rotate-180" aria-hidden="true" />
          </Button>
        </div>
      </header>

      {/* 4 Independent Authoritative KPI Cards */}
      <section aria-label={isAr ? 'مؤشرات المتجر الأساسية' : 'Key Store Counts'}>
        <div className="grid grid-cols-1 gap-4 sm:grid-cols-2 xl:grid-cols-4">
          {/* Orders KPI */}
          <Card interactive data-testid="kpi-orders-card" className="justify-between border-border bg-card">
            <CardHeader className="pb-2">
              <div className="flex items-center justify-between gap-2">
                <CardDescription className="text-xs font-semibold tracking-wide uppercase">
                  {isAr ? 'إجمالي الطلبات' : 'Total Orders'}
                </CardDescription>
                <ShoppingCart className="size-4 text-accent" aria-hidden="true" />
              </div>
              {ordersSlice.loading && !ordersSlice.data ? (
                <Skeleton className="mt-1 h-8 w-20" aria-label={isAr ? 'جارٍ التحميل' : 'Loading'} />
              ) : ordersSlice.error ? (
                <div role="alert" className="space-y-2 pt-1">
                  <p className="text-xs font-medium text-destructive">
                    {isAr ? 'تعذر تحميل عدد الطلبات.' : 'Could not load orders count.'}
                  </p>
                  <Button
                    size="sm"
                    variant="outline"
                    onClick={() => setOrdersTick(t => t + 1)}
                  >
                    <RefreshCw className="size-3" aria-hidden="true" />
                    <span>{isAr ? 'إعادة المحاولة' : 'Retry'}</span>
                  </Button>
                </div>
              ) : (
                <CardTitle data-testid="kpi-orders-value" className="text-3xl font-bold tabular-nums">
                  {formatNumber(ordersSlice.data?.totalCount ?? 0, locale)}
                </CardTitle>
              )}
            </CardHeader>
            <CardFooter className="border-t border-border/50 pt-2.5">
              <Button
                size="sm"
                variant="ghost"
                className="w-full justify-between px-2 text-xs"
                onClick={() => onNavigate(`${base}/orders`)}
              >
                <span>{isAr ? 'إدارة الطلبات' : 'Manage Orders'}</span>
                <ArrowRight className="size-3.5 rtl:rotate-180" aria-hidden="true" />
              </Button>
            </CardFooter>
          </Card>

          {/* Products KPI */}
          <Card interactive data-testid="kpi-products-card" className="justify-between border-border bg-card">
            <CardHeader className="pb-2">
              <div className="flex items-center justify-between gap-2">
                <CardDescription className="text-xs font-semibold tracking-wide uppercase">
                  {isAr ? 'إجمالي المنتجات' : 'Total Products'}
                </CardDescription>
                <Package className="size-4 text-accent" aria-hidden="true" />
              </div>
              {productsSlice.loading && !productsSlice.data ? (
                <Skeleton className="mt-1 h-8 w-20" aria-label={isAr ? 'جارٍ التحميل' : 'Loading'} />
              ) : productsSlice.error ? (
                <div role="alert" className="space-y-2 pt-1">
                  <p className="text-xs font-medium text-destructive">
                    {isAr ? 'تعذر تحميل عدد المنتجات.' : 'Could not load products count.'}
                  </p>
                  <Button
                    size="sm"
                    variant="outline"
                    onClick={() => setProductsTick(t => t + 1)}
                  >
                    <RefreshCw className="size-3" aria-hidden="true" />
                    <span>{isAr ? 'إعادة المحاولة' : 'Retry'}</span>
                  </Button>
                </div>
              ) : (
                <CardTitle data-testid="kpi-products-value" className="text-3xl font-bold tabular-nums">
                  {formatNumber(productsSlice.data?.totalCount ?? 0, locale)}
                </CardTitle>
              )}
            </CardHeader>
            <CardFooter className="border-t border-border/50 pt-2.5">
              <Button
                size="sm"
                variant="ghost"
                className="w-full justify-between px-2 text-xs"
                onClick={() => onNavigate(`${base}/products`)}
              >
                <span>{isAr ? 'المنتجات والمخزون' : 'Products & Inventory'}</span>
                <ArrowRight className="size-3.5 rtl:rotate-180" aria-hidden="true" />
              </Button>
            </CardFooter>
          </Card>

          {/* Categories KPI */}
          <Card interactive data-testid="kpi-categories-card" className="justify-between border-border bg-card">
            <CardHeader className="pb-2">
              <div className="flex items-center justify-between gap-2">
                <CardDescription className="text-xs font-semibold tracking-wide uppercase">
                  {isAr ? 'التصنيفات' : 'Categories'}
                </CardDescription>
                <FolderTree className="size-4 text-accent" aria-hidden="true" />
              </div>
              {categoriesSlice.loading && !categoriesSlice.data ? (
                <Skeleton className="mt-1 h-8 w-20" aria-label={isAr ? 'جارٍ التحميل' : 'Loading'} />
              ) : categoriesSlice.error ? (
                <div role="alert" className="space-y-2 pt-1">
                  <p className="text-xs font-medium text-destructive">
                    {isAr ? 'تعذر تحميل التصنيفات.' : 'Could not load categories.'}
                  </p>
                  <Button
                    size="sm"
                    variant="outline"
                    onClick={() => setCategoriesTick(t => t + 1)}
                  >
                    <RefreshCw className="size-3" aria-hidden="true" />
                    <span>{isAr ? 'إعادة المحاولة' : 'Retry'}</span>
                  </Button>
                </div>
              ) : (
                <div className="space-y-0.5">
                  <CardTitle data-testid="kpi-categories-value" className="text-3xl font-bold tabular-nums">
                    {formatNumber(categoriesSlice.data?.length ?? 0, locale)}
                  </CardTitle>
                  <p className="text-xs text-muted-foreground tabular-nums">
                    {formatNumber(activeCategoriesCount, locale)}{' '}
                    {isAr ? 'نشط' : 'active'}
                  </p>
                </div>
              )}
            </CardHeader>
            <CardFooter className="border-t border-border/50 pt-2.5">
              <Button
                size="sm"
                variant="ghost"
                className="w-full justify-between px-2 text-xs"
                onClick={() => onNavigate(`${base}/categories`)}
              >
                <span>{isAr ? 'إدارة التصنيفات' : 'Manage Categories'}</span>
                <ArrowRight className="size-3.5 rtl:rotate-180" aria-hidden="true" />
              </Button>
            </CardFooter>
          </Card>

          {/* Delivery Zones KPI */}
          <Card interactive data-testid="kpi-zones-card" className="justify-between border-border bg-card">
            <CardHeader className="pb-2">
              <div className="flex items-center justify-between gap-2">
                <CardDescription className="text-xs font-semibold tracking-wide uppercase">
                  {isAr ? 'مناطق التوصيل' : 'Delivery Zones'}
                </CardDescription>
                <MapPin className="size-4 text-accent" aria-hidden="true" />
              </div>
              {zonesSlice.loading && !zonesSlice.data ? (
                <Skeleton className="mt-1 h-8 w-20" aria-label={isAr ? 'جارٍ التحميل' : 'Loading'} />
              ) : zonesSlice.error ? (
                <div role="alert" className="space-y-2 pt-1">
                  <p className="text-xs font-medium text-destructive">
                    {isAr ? 'تعذر تحميل مناطق التوصيل.' : 'Could not load delivery zones.'}
                  </p>
                  <Button
                    size="sm"
                    variant="outline"
                    onClick={() => setZonesTick(t => t + 1)}
                  >
                    <RefreshCw className="size-3" aria-hidden="true" />
                    <span>{isAr ? 'إعادة المحاولة' : 'Retry'}</span>
                  </Button>
                </div>
              ) : (
                <div className="space-y-0.5">
                  <CardTitle data-testid="kpi-zones-value" className="text-3xl font-bold tabular-nums">
                    {formatNumber(zonesSlice.data?.length ?? 0, locale)}
                  </CardTitle>
                  <p className="text-xs text-muted-foreground tabular-nums">
                    {formatNumber(enabledZonesCount, locale)}{' '}
                    {isAr ? 'مفعّلة' : 'enabled'}
                  </p>
                </div>
              )}
            </CardHeader>
            <CardFooter className="border-t border-border/50 pt-2.5">
              <Button
                size="sm"
                variant="ghost"
                className="w-full justify-between px-2 text-xs"
                onClick={() => onNavigate(`${base}/zones`)}
              >
                <span>{isAr ? 'إدارة المناطق' : 'Manage Zones'}</span>
                <ArrowRight className="size-3.5 rtl:rotate-180" aria-hidden="true" />
              </Button>
            </CardFooter>
          </Card>
        </div>
      </section>

      {/* Action Required Section (Strictly derived from loaded slices) */}
      {(actionItems.length > 0 || allSlicesReady) && (
        <section aria-label={isAr ? 'إجراءات مطلوبة' : 'Action Required'}>
          {actionItems.length > 0 ? (
            <Card className="border-warn-ink/30 bg-card">
              <CardHeader className="border-b border-border/70 pb-3.5">
                <div className="flex items-center gap-2">
                  <AlertTriangle className="size-4 text-warn-ink" aria-hidden="true" />
                  <CardTitle className="text-base font-bold text-foreground">
                    {isAr ? 'يتطلب انتباهك' : 'Action Required'}
                  </CardTitle>
                </div>
              </CardHeader>
              <CardContent className="divide-y divide-border/70 pt-3">
                {actionItems.map(item => (
                  <div
                    key={item.id}
                    className="flex flex-col gap-3 py-3 first:pt-0 last:pb-0 sm:flex-row sm:items-center sm:justify-between"
                  >
                    <div className="space-y-0.5">
                      <p className="text-sm font-semibold text-foreground">{item.title}</p>
                      <p className="text-xs text-muted-foreground">{item.detail}</p>
                    </div>
                    <Button
                      type="button"
                      size="sm"
                      variant={item.tone === 'destructive' ? 'destructive' : 'outline'}
                      className="shrink-0 self-start sm:self-center"
                      onClick={() => onNavigate(item.href)}
                    >
                      <span>{item.actionLabel}</span>
                      <ArrowRight className="size-3.5 rtl:rotate-180" aria-hidden="true" />
                    </Button>
                  </div>
                ))}
              </CardContent>
            </Card>
          ) : (
            <div
              role="status"
              className="flex items-center gap-2.5 rounded-[var(--radius-control)] border border-ok-ink/25 bg-ok-bg/70 px-4 py-3 text-sm font-medium text-ok-ink"
            >
              <CheckCircle2 className="size-4 shrink-0" aria-hidden="true" />
              <span>
                {isAr
                  ? 'لا توجد إجراءات معلقة في أحدث الطلبات أو إعدادات المتجر.'
                  : 'All caught up — no pending actions in recent orders or store configuration.'}
              </span>
            </div>
          )}
        </section>
      )}

      {/* Verified Recent Previews (sorted OrderByDescending(CreatedAtUtc) in OrderService & MerchantCatalogService) */}
      <div className="grid grid-cols-1 gap-5 lg:grid-cols-2">
        {/* Recent Orders Preview */}
        <Card className="border-border bg-card">
          <CardHeader className="flex flex-row items-center justify-between gap-2 border-b border-border/70 pb-4">
            <div>
              <CardTitle className="text-base font-bold">{isAr ? 'أحدث الطلبات' : 'Recent Orders'}</CardTitle>
              <CardDescription className="text-xs">
                {isAr
                  ? 'مرتبة تنازلياً حسب وقت الإنشاء من الخادم.'
                  : 'Ordered newest first by server creation timestamp.'}
              </CardDescription>
            </div>
            <Button size="sm" variant="outline" onClick={() => onNavigate(`${base}/orders`)}>
              {isAr ? 'كل الطلبات' : 'All Orders'}
            </Button>
          </CardHeader>
          <CardContent className="pt-4">
            {ordersSlice.loading && !ordersSlice.data ? (
              <div className="space-y-2.5">
                <Skeleton className="h-12 w-full" />
                <Skeleton className="h-12 w-full" />
                <Skeleton className="h-12 w-full" />
              </div>
            ) : ordersSlice.error ? (
              <div role="alert" className="flex items-center justify-between gap-3 rounded-[var(--radius-control)] bg-well p-3 text-sm">
                <span className="text-destructive">
                  {ordersSlice.error.detail || ordersSlice.error.message}
                </span>
                <Button size="sm" variant="outline" onClick={() => setOrdersTick(t => t + 1)}>
                  {isAr ? 'إعادة المحاولة' : 'Retry'}
                </Button>
              </div>
            ) : !ordersSlice.data || ordersSlice.data.items.length === 0 ? (
              <div className="rounded-[var(--radius-control)] border border-dashed border-border bg-well/45 p-6 text-center">
                <p className="text-sm font-medium text-foreground">
                  {isAr ? 'لا توجد طلبات مسجلة حتى الآن.' : 'No orders placed yet.'}
                </p>
                <p className="mt-1 text-xs text-muted-foreground">
                  {isAr
                    ? 'تأكد من نشر منتجاتك وتفعيل منطقة توصيل واحدة على الأقل لاستقبال الطلبات.'
                    : 'Publish your products and enable at least one delivery zone to start receiving orders.'}
                </p>
              </div>
            ) : (
              <ul className="divide-y divide-border/70">
                {ordersSlice.data.items.map(order => {
                  const st = getOrderStatusPresentation(order.orderStatus, isAr);
                  return (
                    <li
                      key={order.id}
                      className="flex flex-wrap items-center justify-between gap-3 py-3 first:pt-0 last:pb-0 text-sm"
                    >
                      <div className="min-w-0 space-y-1">
                        <div className="flex flex-wrap items-center gap-2">
                          <span className="font-mono font-semibold text-foreground">
                            <bdi dir="ltr">{order.orderNumber}</bdi>
                          </span>
                          <span className="text-xs text-muted-foreground">
                            {getFulfillmentModeLabel(order.fulfillmentMode, isAr)}
                          </span>
                        </div>
                        <div className="text-xs text-muted-foreground">
                          {formatDateTime(new Date(order.createdAtUtc), locale, {
                            dateStyle: 'short',
                            timeStyle: 'short',
                          })}
                        </div>
                      </div>

                      <div className="flex flex-wrap items-center gap-2">
                        <span className="font-semibold text-foreground tabular-nums">
                          {formatMoneyAmount(order.total, locale, order.currencyCode)}{' '}
                          <bdi dir="ltr" className="text-xs text-muted-foreground">
                            {order.currencyCode}
                          </bdi>
                        </span>
                        <Badge variant={st.variant}>{st.label}</Badge>
                        <Badge variant={getFulfillmentStatusVariant(order.fulfillmentStatus)}>
                          {getFulfillmentStatusLabel(order.fulfillmentStatus, isAr)}
                        </Badge>
                      </div>
                    </li>
                  );
                })}
              </ul>
            )}
          </CardContent>
        </Card>

        {/* Recent Products Preview */}
        <Card className="border-border bg-card">
          <CardHeader className="flex flex-row items-center justify-between gap-2 border-b border-border/70 pb-4">
            <div>
              <CardTitle className="text-base font-bold">{isAr ? 'أحدث المنتجات' : 'Recent Products'}</CardTitle>
              <CardDescription className="text-xs">
                {isAr
                  ? 'مرتبة تنازلياً حسب تاريخ الإضافة في الكتالوج.'
                  : 'Ordered newest first by catalog creation timestamp.'}
              </CardDescription>
            </div>
            <Button size="sm" variant="outline" onClick={() => onNavigate(`${base}/products`)}>
              {isAr ? 'إدارة الكتالوج' : 'Manage Catalog'}
            </Button>
          </CardHeader>
          <CardContent className="pt-4">
            {productsSlice.loading && !productsSlice.data ? (
              <div className="space-y-2.5">
                <Skeleton className="h-12 w-full" />
                <Skeleton className="h-12 w-full" />
                <Skeleton className="h-12 w-full" />
              </div>
            ) : productsSlice.error ? (
              <div role="alert" className="flex items-center justify-between gap-3 rounded-[var(--radius-control)] bg-well p-3 text-sm">
                <span className="text-destructive">
                  {productsSlice.error.detail || productsSlice.error.message}
                </span>
                <Button size="sm" variant="outline" onClick={() => setProductsTick(t => t + 1)}>
                  {isAr ? 'إعادة المحاولة' : 'Retry'}
                </Button>
              </div>
            ) : !productsSlice.data || productsSlice.data.items.length === 0 ? (
              <div className="space-y-3 rounded-[var(--radius-control)] border border-dashed border-border bg-well/45 p-6 text-center">
                <div>
                  <p className="text-sm font-medium text-foreground">
                    {isAr ? 'لم يتم إنشاء أي منتجات بعد.' : 'No products in your catalog yet.'}
                  </p>
                  <p className="mt-1 text-xs text-muted-foreground">
                    {isAr
                      ? 'أنشئ تصنيفاً أولاً ثم أضف منتجاتك وحدد المخزون المتاح.'
                      : 'Create a category first, then add your products and initial stock.'}
                  </p>
                </div>
                <div className="flex flex-wrap justify-center gap-2">
                  <Button
                    size="sm"
                    variant="outline"
                    onClick={() => onNavigate(`${base}/categories`)}
                  >
                    {isAr ? 'إضافة تصنيف' : 'Add Category'}
                  </Button>
                  <Button size="sm" onClick={() => onNavigate(`${base}/products`)}>
                    {isAr ? 'إضافة منتج' : 'Add Product'}
                  </Button>
                </div>
              </div>
            ) : (
              <ul className="divide-y divide-border/70">
                {productsSlice.data.items.map(prod => {
                  const st = getProductStatusPresentation(prod.status, isAr);
                  const available = Math.max(0, prod.onHand - prod.reserved);
                  return (
                    <li
                      key={prod.id}
                      className="flex flex-wrap items-center justify-between gap-3 py-3 first:pt-0 last:pb-0 text-sm"
                    >
                      <div className="min-w-0 space-y-1">
                        <div className="truncate font-medium text-foreground">{prod.name}</div>
                        <div className="flex flex-wrap items-center gap-2 text-xs text-muted-foreground">
                          {prod.sku && (
                            <span className="font-mono">
                              <bdi dir="ltr">{prod.sku}</bdi>
                            </span>
                          )}
                          <span className="tabular-nums">
                            {isAr ? 'المتاح:' : 'Available:'} {formatNumber(available, locale)}
                          </span>
                        </div>
                      </div>
                      <div className="flex items-center gap-2">
                        <span className="font-semibold text-foreground tabular-nums">
                          {formatMoneyAmount(prod.price, locale, prod.currencyCode)}{' '}
                          <bdi dir="ltr" className="text-xs text-muted-foreground">
                            {prod.currencyCode}
                          </bdi>
                        </span>
                        <Badge variant={st.variant}>{st.label}</Badge>
                      </div>
                    </li>
                  );
                })}
              </ul>
            )}
          </CardContent>
        </Card>
      </div>
    </div>
  );
}
