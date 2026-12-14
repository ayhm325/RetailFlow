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
  Users,
} from 'lucide-react';
import {
  StoreType,
  type PublicStoreIdentityDto,
} from '@/api/contracts';
import { Badge } from '@/components/ui/badge';
import { Button } from '@/components/ui/button';
import {
  Card,
  CardContent,
  CardDescription,
  CardHeader,
  CardTitle,
} from '@/components/ui/card';
import { Skeleton } from '@/components/ui/skeleton';
import { useAppPreferences } from '@/lib/app-preferences';
import { useMerchantOverviewData } from '../hooks/useMerchantOverviewData';
import { buildMerchantOverviewViewModel } from '../view-models/merchant-overview.view-model';
import { formatDateTime, formatMoneyAmount, formatNumber } from '@/lib/format';
import {
  getFulfillmentModeLabel,
  getFulfillmentStatusLabel,
  getFulfillmentStatusVariant,
} from '@/lib/order-labels';
import {
  getOrderStatusPresentation,
} from './merchant-labels';
import { getProductStatusPresentation } from '../view-models/merchant-status.view-model';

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
  const {
    productsSlice,
    ordersSlice,
    categoriesSlice,
    zonesSlice,
    customersSlice,
    refreshAll,
    retryProducts,
    retryOrders,
    retryCategories,
    retryZones,
    retryCustomers,
  } = useMerchantOverviewData(slug);
  const base = `/s/${encodeURIComponent(slug)}/merchant`;
  const { enabledZonesCount, activeCategoriesCount, actionItems, allSlicesReady } =
    buildMerchantOverviewViewModel({
      slug,
      isAr,
      locale,
      deliveryEnabled: Boolean(store?.deliveryEnabled),
      productsSlice,
      ordersSlice,
      categoriesSlice,
      zonesSlice,
    });

  return (
    <div className="space-y-6">
      {/* Workbench Header */}
      <header className="relative overflow-hidden rounded-[var(--radius-card)] border border-border bg-card p-5 shadow-[var(--shadow-ambient)] sm:p-6">
        <div
          aria-hidden="true"
          className="pointer-events-none absolute inset-x-0 top-0 h-1 bg-gradient-to-r from-primary via-accent to-primary/60"
        />
        <div className="flex flex-col gap-4 sm:flex-row sm:items-end sm:justify-between">
        <div className="space-y-2">
          <div className="flex flex-wrap items-center gap-2">
            <span className="text-[11px] font-semibold tracking-wider text-[#8f5936] uppercase">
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
        </div>
      </header>

      {/* 5 Independent Authoritative KPI Cards */}
      <section aria-label={isAr ? 'مؤشرات المتجر الأساسية' : 'Key Store Counts'}>
        <div className="grid grid-cols-1 gap-3.5 sm:grid-cols-2 lg:grid-cols-3 xl:grid-cols-5">
          {/* Orders KPI */}
          <Card interactive data-testid="kpi-orders-card" className="justify-between rounded-3xl border-border/80 bg-card p-4">
            <div className="flex items-start justify-between gap-3">
              <div className="min-w-0 space-y-1">
                <CardDescription className="text-xs font-semibold text-muted-foreground">
                  {isAr ? 'إجمالي الطلبات' : 'Total Orders'}
                </CardDescription>
                {ordersSlice.loading && !ordersSlice.data ? (
                  <Skeleton className="h-8 w-16 rounded-xl" aria-label={isAr ? 'جارٍ التحميل' : 'Loading'} />
                ) : ordersSlice.error ? (
                  <div role="alert" className="space-y-1.5 pt-1">
                    <p className="text-xs font-medium text-destructive">
                      {isAr ? 'تعذر تحميل عدد الطلبات.' : 'Could not load orders count.'}
                    </p>
                    <Button size="sm" variant="outline" className="h-7 rounded-full px-2.5 text-xs" onClick={retryOrders}>
                      <RefreshCw className="size-3" aria-hidden="true" />
                      <span>{isAr ? 'إعادة المحاولة' : 'Retry'}</span>
                    </Button>
                  </div>
                ) : (
                  <CardTitle data-testid="kpi-orders-value" className="text-2xl font-bold tabular-nums">
                    {formatNumber(ordersSlice.data?.totalCount ?? 0, locale)}
                  </CardTitle>
                )}
              </div>
              <span className="inline-flex size-10 shrink-0 items-center justify-center rounded-full bg-primary/10 text-primary">
                <ShoppingCart className="size-4" aria-hidden="true" />
              </span>
            </div>
            <div className="mt-3 pt-2">
              <button
                type="button"
                onClick={() => onNavigate(`${base}/orders`)}
                className="inline-flex w-full cursor-pointer items-center justify-between rounded-full bg-well/70 px-3 py-1.5 text-xs font-medium text-foreground transition-colors hover:bg-well"
              >
                <span>{isAr ? 'إدارة الطلبات' : 'Manage Orders'}</span>
                <ArrowRight className="size-3.5 rtl:rotate-180" aria-hidden="true" />
              </button>
            </div>
          </Card>

          {/* Products KPI */}
          <Card interactive data-testid="kpi-products-card" className="justify-between rounded-3xl border-border/80 bg-card p-4">
            <div className="flex items-start justify-between gap-3">
              <div className="min-w-0 space-y-1">
                <CardDescription className="text-xs font-semibold text-muted-foreground">
                  {isAr ? 'إجمالي المنتجات' : 'Total Products'}
                </CardDescription>
                {productsSlice.loading && !productsSlice.data ? (
                  <Skeleton className="h-8 w-16 rounded-xl" aria-label={isAr ? 'جارٍ التحميل' : 'Loading'} />
                ) : productsSlice.error ? (
                  <div role="alert" className="space-y-1.5 pt-1">
                    <p className="text-xs font-medium text-destructive">
                      {isAr ? 'تعذر تحميل عدد المنتجات.' : 'Could not load products count.'}
                    </p>
                    <Button size="sm" variant="outline" className="h-7 rounded-full px-2.5 text-xs" onClick={retryProducts}>
                      <RefreshCw className="size-3" aria-hidden="true" />
                      <span>{isAr ? 'إعادة المحاولة' : 'Retry'}</span>
                    </Button>
                  </div>
                ) : (
                  <CardTitle data-testid="kpi-products-value" className="text-2xl font-bold tabular-nums">
                    {formatNumber(productsSlice.data?.totalCount ?? 0, locale)}
                  </CardTitle>
                )}
              </div>
              <span className="inline-flex size-10 shrink-0 items-center justify-center rounded-full bg-accent/15 text-accent">
                <Package className="size-4" aria-hidden="true" />
              </span>
            </div>
            <div className="mt-3 pt-2">
              <button
                type="button"
                onClick={() => onNavigate(`${base}/products`)}
                className="inline-flex w-full cursor-pointer items-center justify-between rounded-full bg-well/70 px-3 py-1.5 text-xs font-medium text-foreground transition-colors hover:bg-well"
              >
                <span>{isAr ? 'المنتجات والمخزون' : 'Products & Inventory'}</span>
                <ArrowRight className="size-3.5 rtl:rotate-180" aria-hidden="true" />
              </button>
            </div>
          </Card>

          {/* Registered Customers KPI */}
          <Card interactive data-testid="kpi-customers-card" className="justify-between rounded-3xl border-border/80 bg-card p-4">
            <div className="flex items-start justify-between gap-3">
              <div className="min-w-0 space-y-1">
                <CardDescription className="text-xs font-semibold text-muted-foreground">
                  {isAr ? 'العملاء المسجلون' : 'Registered Customers'}
                </CardDescription>
                {customersSlice.loading && !customersSlice.data ? (
                  <Skeleton className="h-8 w-16 rounded-xl" aria-label={isAr ? 'جارٍ التحميل' : 'Loading'} />
                ) : customersSlice.error ? (
                  <div role="alert" className="space-y-1.5 pt-1">
                    <p className="text-xs font-medium text-destructive">
                      {isAr ? 'تعذر تحميل عدد العملاء.' : 'Could not load customers count.'}
                    </p>
                    <Button size="sm" variant="outline" className="h-7 rounded-full px-2.5 text-xs" onClick={retryCustomers}>
                      <RefreshCw className="size-3" aria-hidden="true" />
                      <span>{isAr ? 'إعادة المحاولة' : 'Retry'}</span>
                    </Button>
                  </div>
                ) : (
                  <CardTitle data-testid="kpi-customers-value" className="text-2xl font-bold tabular-nums">
                    {formatNumber(customersSlice.data?.registeredCustomers ?? 0, locale)}
                  </CardTitle>
                )}
              </div>
              <span className="inline-flex size-10 shrink-0 items-center justify-center rounded-full bg-[var(--ok-bg)] text-[var(--ok-ink)]">
                <Users className="size-4" aria-hidden="true" />
              </span>
            </div>
            <div className="mt-3 pt-2">
              <span className="inline-flex w-full items-center justify-between rounded-full bg-well/50 px-3 py-1.5 text-xs font-medium text-muted-foreground">
                <span>{isAr ? 'حسابات المتجر' : 'Store Accounts'}</span>
                <Users className="size-3.5" aria-hidden="true" />
              </span>
            </div>
          </Card>

          {/* Categories KPI */}
          <Card interactive data-testid="kpi-categories-card" className="justify-between rounded-3xl border-border/80 bg-card p-4">
            <div className="flex items-start justify-between gap-3">
              <div className="min-w-0 space-y-1">
                <CardDescription className="text-xs font-semibold text-muted-foreground">
                  {isAr ? 'التصنيفات' : 'Categories'}
                </CardDescription>
                {categoriesSlice.loading && !categoriesSlice.data ? (
                  <Skeleton className="h-8 w-16 rounded-xl" aria-label={isAr ? 'جارٍ التحميل' : 'Loading'} />
                ) : categoriesSlice.error ? (
                  <div role="alert" className="space-y-1.5 pt-1">
                    <p className="text-xs font-medium text-destructive">
                      {isAr ? 'تعذر تحميل التصنيفات.' : 'Could not load categories.'}
                    </p>
                    <Button size="sm" variant="outline" className="h-7 rounded-full px-2.5 text-xs" onClick={retryCategories}>
                      <RefreshCw className="size-3" aria-hidden="true" />
                      <span>{isAr ? 'إعادة المحاولة' : 'Retry'}</span>
                    </Button>
                  </div>
                ) : (
                  <div className="flex items-baseline gap-2">
                    <CardTitle data-testid="kpi-categories-value" className="text-2xl font-bold tabular-nums">
                      {formatNumber(categoriesSlice.data?.length ?? 0, locale)}
                    </CardTitle>
                    <span className="text-xs text-muted-foreground tabular-nums">
                      ({formatNumber(activeCategoriesCount, locale)} {isAr ? 'نشط' : 'active'})
                    </span>
                  </div>
                )}
              </div>
              <span className="inline-flex size-10 shrink-0 items-center justify-center rounded-full bg-primary/10 text-primary">
                <FolderTree className="size-4" aria-hidden="true" />
              </span>
            </div>
            <div className="mt-3 pt-2">
              <button
                type="button"
                onClick={() => onNavigate(`${base}/categories`)}
                className="inline-flex w-full cursor-pointer items-center justify-between rounded-full bg-well/70 px-3 py-1.5 text-xs font-medium text-foreground transition-colors hover:bg-well"
              >
                <span>{isAr ? 'إدارة التصنيفات' : 'Manage Categories'}</span>
                <ArrowRight className="size-3.5 rtl:rotate-180" aria-hidden="true" />
              </button>
            </div>
          </Card>

          {/* Delivery Zones KPI */}
          <Card interactive data-testid="kpi-zones-card" className="justify-between rounded-3xl border-border/80 bg-card p-4">
            <div className="flex items-start justify-between gap-3">
              <div className="min-w-0 space-y-1">
                <CardDescription className="text-xs font-semibold text-muted-foreground">
                  {isAr ? 'مناطق التوصيل' : 'Delivery Zones'}
                </CardDescription>
                {zonesSlice.loading && !zonesSlice.data ? (
                  <Skeleton className="h-8 w-16 rounded-xl" aria-label={isAr ? 'جارٍ التحميل' : 'Loading'} />
                ) : zonesSlice.error ? (
                  <div role="alert" className="space-y-1.5 pt-1">
                    <p className="text-xs font-medium text-destructive">
                      {isAr ? 'تعذر تحميل مناطق التوصيل.' : 'Could not load delivery zones.'}
                    </p>
                    <Button size="sm" variant="outline" className="h-7 rounded-full px-2.5 text-xs" onClick={retryZones}>
                      <RefreshCw className="size-3" aria-hidden="true" />
                      <span>{isAr ? 'إعادة المحاولة' : 'Retry'}</span>
                    </Button>
                  </div>
                ) : (
                  <div className="flex items-baseline gap-2">
                    <CardTitle data-testid="kpi-zones-value" className="text-2xl font-bold tabular-nums">
                      {formatNumber(zonesSlice.data?.length ?? 0, locale)}
                    </CardTitle>
                    <span className="text-xs text-muted-foreground tabular-nums">
                      ({formatNumber(enabledZonesCount, locale)} {isAr ? 'مفعّلة' : 'enabled'})
                    </span>
                  </div>
                )}
              </div>
              <span className="inline-flex size-10 shrink-0 items-center justify-center rounded-full bg-accent/15 text-accent">
                <MapPin className="size-4" aria-hidden="true" />
              </span>
            </div>
            <div className="mt-3 pt-2">
              <button
                type="button"
                onClick={() => onNavigate(`${base}/zones`)}
                className="inline-flex w-full cursor-pointer items-center justify-between rounded-full bg-well/70 px-3 py-1.5 text-xs font-medium text-foreground transition-colors hover:bg-well"
              >
                <span>{isAr ? 'إدارة المناطق' : 'Manage Zones'}</span>
                <ArrowRight className="size-3.5 rtl:rotate-180" aria-hidden="true" />
              </button>
            </div>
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
                <Button size="sm" variant="outline" onClick={retryOrders}>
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
                <Button size="sm" variant="outline" onClick={retryProducts}>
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
