import { useEffect, useState, type FormEvent } from 'react';
import { FolderTree, Home, MapPin, Package, ShoppingCart } from 'lucide-react';
import type { ApiError } from '@/api/client';
import {
  AppRole,
  OrderStatus,
  PaymentStatus,
  ProductStatus,
  type AuthenticatedUserDto,
  type MerchantCategoryDto,
  type MerchantDeliveryZoneDto,
  type MerchantProductDto,
  type PagedOrdersResponse,
} from '@/api/contracts';
import { merchantApi } from '@/api/endpoints';
import { MerchantSidebar, type MerchantNavItem } from '@/components/navigation/MerchantSidebar';
import { ApiErrorBanner } from '@/components/shared/ApiErrorBanner';
import { Badge } from '@/components/ui/badge';
import { Button } from '@/components/ui/button';
import { Card, CardContent, CardDescription, CardHeader, CardTitle } from '@/components/ui/card';
import {
  Dialog,
  DialogContent,
  DialogHeader,
  DialogTitle,
  DialogTrigger,
} from '@/components/ui/dialog';
import { Input } from '@/components/ui/input';
import { Label } from '@/components/ui/label';
import { NumericInput } from '@/components/ui/numeric-input';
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
  TableCell,
  TableHead,
  TableHeader,
  TableRow,
} from '@/components/ui/table';
import { useAppPreferences } from '@/lib/app-preferences';
import { formatNumber } from '@/lib/format';

interface MerchantDashboardPageProps {
  slug: string;
  section: string;
  user: AuthenticatedUserDto | null;
  onNavigate: (to: string) => void;
}

export function MerchantDashboardPage({
  slug,
  section,
  user,
  onNavigate,
}: MerchantDashboardPageProps) {
  const { isAr, locale } = useAppPreferences();
  const [products, setProducts] = useState<MerchantProductDto[]>([]);
  const [categories, setCategories] = useState<MerchantCategoryDto[]>([]);
  const [ordersPage, setOrdersPage] = useState<PagedOrdersResponse | null>(null);
  const [ordersPageNum, setOrdersPageNum] = useState(1);
  const [zones, setZones] = useState<MerchantDeliveryZoneDto[]>([]);
  const [statusFilter, setStatusFilter] = useState<string>('all');
  const [loading, setLoading] = useState(true);
  const [error, setError] = useState<ApiError | null>(null);

  const [newProdOpen, setNewProdOpen] = useState(false);
  const [prodName, setProdName] = useState('');
  const [prodSku, setProdSku] = useState('');
  const [prodPrice, setProdPrice] = useState('10');
  const [prodStock, setProdStock] = useState('5');
  const [prodCategoryId, setProdCategoryId] = useState('');

  const [newCatOpen, setNewCatOpen] = useState(false);
  const [catName, setCatName] = useState('');
  const [catSlug, setCatSlug] = useState('');

  const isMerchant = user?.role === AppRole.MerchantOwner;
  const [reloadTick, setReloadTick] = useState(0);
  const loadData = () => setReloadTick(t => t + 1);

  useEffect(() => {
    if (!isMerchant) return;
    const controller = new AbortController();
    Promise.all([
      merchantApi.getProducts(
        slug,
        statusFilter === 'all' ? undefined : (Number(statusFilter) as ProductStatus),
        1,
        50,
        controller.signal
      ),
      merchantApi.getCategories(slug, controller.signal),
      merchantApi.getOrders(slug, ordersPageNum, 20, controller.signal),
      merchantApi.getDeliveryZones(slug, controller.signal),
    ])
      .then(([prodRes, catRes, ordRes, zoneRes]) => {
        if (controller.signal.aborted) return;
        setProducts(prodRes.items);
        setCategories(catRes);
        setProdCategoryId(prev => prev || catRes[0]?.id || '');
        setOrdersPage(ordRes);
        setZones(zoneRes);
        setError(null);
      })
      .catch(err => {
        if (!controller.signal.aborted) setError(err as ApiError);
      })
      .finally(() => {
        if (!controller.signal.aborted) setLoading(false);
      });
    return () => controller.abort();
  }, [slug, isMerchant, statusFilter, ordersPageNum, reloadTick]);

  if (!user || !isMerchant) {
    return (
      <main className="mx-auto max-w-xl p-6">
        <Card>
          <CardHeader>
            <CardTitle>{isAr ? 'لوحة التاجر' : 'Merchant Dashboard'}</CardTitle>
            <CardDescription>
              {isAr
                ? 'يتطلب الوصول تسجيل الدخول بحساب مالك المتجر (MerchantOwner).'
                : 'Access requires signing in with a MerchantOwner account.'}
            </CardDescription>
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

  const base = `/s/${encodeURIComponent(slug)}/merchant`;
  const navItems: MerchantNavItem[] = [
    { id: 'overview', label: isAr ? 'نظرة عامة' : 'Overview', href: `${base}/overview`, icon: Home },
    { id: 'orders', label: isAr ? 'الطلبات' : 'Orders', href: `${base}/orders`, icon: ShoppingCart },
    { id: 'products', label: isAr ? 'المنتجات' : 'Products', href: `${base}/products`, icon: Package },
    { id: 'categories', label: isAr ? 'التصنيفات' : 'Categories', href: `${base}/categories`, icon: FolderTree },
    { id: 'zones', label: isAr ? 'مناطق التوصيل' : 'Delivery Zones', href: `${base}/zones`, icon: MapPin },
  ];

  const handleCreateProduct = async (e: FormEvent) => {
    e.preventDefault();
    if (!prodCategoryId || !prodName.trim()) return;
    try {
      await merchantApi.createProduct(slug, {
        categoryId: prodCategoryId,
        name: prodName.trim(),
        sku: prodSku.trim() || null,
        price: Number(prodPrice) || 0,
        initialOnHand: Number.parseInt(prodStock || '0', 10),
        initialStatus: ProductStatus.Draft,
      });
      setNewProdOpen(false);
      setProdName('');
      setProdSku('');
      loadData();
    } catch (err) {
      setError(err as ApiError);
    }
  };

  const handleCreateCategory = async (e: FormEvent) => {
    e.preventDefault();
    if (!catName.trim() || !catSlug.trim()) return;
    try {
      await merchantApi.createCategory(slug, {
        name: catName.trim(),
        slug: catSlug.trim().toLowerCase(),
      });
      setNewCatOpen(false);
      setCatName('');
      setCatSlug('');
      loadData();
    } catch (err) {
      setError(err as ApiError);
    }
  };

  return (
    <div className="mx-auto flex max-w-7xl flex-col gap-6 p-4 sm:p-6 md:flex-row md:items-start">
      <MerchantSidebar
        brandName={slug}
        items={navItems}
        activePath={`${base}/${section}`}
        onNavigate={onNavigate}
        labels={{
          navAriaLabel: isAr ? 'تنقل لوحة التاجر' : 'Merchant Navigation',
          expandSidebar: isAr ? 'توسيع القائمة الجانبية' : 'Expand sidebar',
          collapseSidebar: isAr ? 'طي القائمة الجانبية' : 'Collapse sidebar',
          openMobileMenu: isAr ? 'فتح قائمة التاجر' : 'Open merchant menu',
          closeMobileMenu: isAr ? 'إغلاق قائمة التاجر' : 'Close merchant menu',
        }}
      />

      <main className="min-w-0 flex-1 space-y-5">
        <ApiErrorBanner error={error} />

        {section === 'overview' && (
          <div className="grid grid-cols-1 gap-4 sm:grid-cols-3">
            <Card interactive>
              <CardHeader>
                <CardDescription>{isAr ? 'المنتجات' : 'Products'}</CardDescription>
                <CardTitle className="text-2xl">{formatNumber(products.length, locale)}</CardTitle>
              </CardHeader>
            </Card>
            <Card interactive>
              <CardHeader>
                <CardDescription>{isAr ? 'الطلبات' : 'Orders'}</CardDescription>
                <CardTitle className="text-2xl">
                  {formatNumber(ordersPage?.totalCount ?? 0, locale)}
                </CardTitle>
              </CardHeader>
            </Card>
            <Card interactive>
              <CardHeader>
                <CardDescription>{isAr ? 'مناطق التوصيل' : 'Delivery Zones'}</CardDescription>
                <CardTitle className="text-2xl">{formatNumber(zones.length, locale)}</CardTitle>
              </CardHeader>
            </Card>
          </div>
        )}

        {section === 'orders' && (
          <Card>
            <CardHeader className="flex-row items-center justify-between">
              <CardTitle>{isAr ? 'إدارة الطلبات' : 'Order Management'}</CardTitle>
              {ordersPage && (
                <span className="text-xs text-muted-foreground">
                  {formatNumber(ordersPage.totalCount, locale)} {isAr ? 'طلب' : 'orders'}
                </span>
              )}
            </CardHeader>
            <CardContent className="space-y-4">
              {loading ? (
                <p className="text-sm text-muted-foreground">{isAr ? 'جارٍ التحميل...' : 'Loading...'}</p>
              ) : !ordersPage || ordersPage.items.length === 0 ? (
                <p className="py-6 text-center text-sm text-muted-foreground">
                  {isAr ? 'لا توجد طلبات حتى الآن.' : 'No orders yet.'}
                </p>
              ) : (
                <>
                  <Table>
                    <TableHeader>
                      <TableRow>
                        <TableHead>{isAr ? 'رقم الطلب' : 'Order #'}</TableHead>
                        <TableHead>{isAr ? 'الحالة' : 'Status'}</TableHead>
                        <TableHead>{isAr ? 'الإجمالي' : 'Total'}</TableHead>
                        <TableHead>{isAr ? 'الإجراءات' : 'Actions'}</TableHead>
                      </TableRow>
                    </TableHeader>
                    <TableBody>
                      {ordersPage.items.map(o => (
                      <TableRow key={o.id}>
                        <TableCell className="font-mono font-semibold">
                          <bdi dir="ltr">{o.orderNumber}</bdi>
                        </TableCell>
                        <TableCell>
                          <Badge variant="outline">{o.orderStatus}</Badge>
                        </TableCell>
                        <TableCell>
                          {formatNumber(o.total, locale)} <bdi dir="ltr">{o.currencyCode}</bdi>
                        </TableCell>
                        <TableCell className="flex flex-wrap gap-1.5">
                          {o.orderStatus === OrderStatus.Pending && (
                            <>
                              <Button
                                size="sm"
                                onClick={async () => {
                                  await merchantApi.confirmOrder(slug, o.id, o.version);
                                  loadData();
                                }}
                              >
                                {isAr ? 'تأكيد' : 'Confirm'}
                              </Button>
                              <Button
                                size="sm"
                                variant="destructive"
                                onClick={async () => {
                                  await merchantApi.rejectOrder(slug, o.id, undefined, o.version);
                                  loadData();
                                }}
                              >
                                {isAr ? 'رفض' : 'Reject'}
                              </Button>
                            </>
                          )}
                          {o.orderStatus === OrderStatus.Confirmed &&
                            o.paymentStatus === PaymentStatus.Pending && (
                              <Button
                                size="sm"
                                variant="secondary"
                                onClick={async () => {
                                  await merchantApi.collectPayment(slug, o.id, o.version);
                                  loadData();
                                }}
                              >
                                {isAr ? 'تحصيل الدفع' : 'Collect Payment'}
                              </Button>
                            )}
                        </TableCell>
                      </TableRow>
                    ))}
                    </TableBody>
                  </Table>

                  {ordersPage.totalPages > 1 && (
                    <div className="flex items-center justify-center gap-3">
                      <Button
                        size="sm"
                        variant="outline"
                        disabled={ordersPageNum <= 1}
                        onClick={() => setOrdersPageNum(p => Math.max(1, p - 1))}
                      >
                        {isAr ? 'السابق' : 'Previous'}
                      </Button>
                      <span className="text-sm font-medium">
                        {formatNumber(ordersPage.page, locale)} / {formatNumber(ordersPage.totalPages, locale)}
                      </span>
                      <Button
                        size="sm"
                        variant="outline"
                        disabled={ordersPageNum >= ordersPage.totalPages}
                        onClick={() => setOrdersPageNum(p => p + 1)}
                      >
                        {isAr ? 'التالي' : 'Next'}
                      </Button>
                    </div>
                  )}
                </>
              )}
            </CardContent>
          </Card>
        )}

        {section === 'products' && (
          <Card>
            <CardHeader className="flex-row flex-wrap items-center justify-between gap-3">
              <CardTitle>{isAr ? 'المنتجات والمخزون' : 'Products & Inventory'}</CardTitle>
              <div className="flex flex-wrap items-center gap-2">
                <Select value={statusFilter} onValueChange={setStatusFilter}>
                  <SelectTrigger className="w-[150px]">
                    <SelectValue />
                  </SelectTrigger>
                  <SelectContent>
                    <SelectItem value="all">{isAr ? 'الكل' : 'All'}</SelectItem>
                    <SelectItem value={String(ProductStatus.Draft)}>{isAr ? 'مسودة' : 'Draft'}</SelectItem>
                    <SelectItem value={String(ProductStatus.Published)}>{isAr ? 'منشور' : 'Published'}</SelectItem>
                    <SelectItem value={String(ProductStatus.Archived)}>{isAr ? 'مؤرشف' : 'Archived'}</SelectItem>
                  </SelectContent>
                </Select>

                <Dialog open={newProdOpen} onOpenChange={setNewProdOpen}>
                  <DialogTrigger asChild>
                    <Button size="sm" effect="specular">
                      {isAr ? 'منتج جديد' : 'New Product'}
                    </Button>
                  </DialogTrigger>
                  <DialogContent>
                    <DialogHeader>
                      <DialogTitle>{isAr ? 'إنشاء منتج جديد' : 'Create Product'}</DialogTitle>
                    </DialogHeader>
                    <form onSubmit={handleCreateProduct} className="space-y-3">
                      <div className="space-y-1">
                        <Label>{isAr ? 'التصنيف' : 'Category'}</Label>
                        <Select value={prodCategoryId} onValueChange={setProdCategoryId}>
                          <SelectTrigger>
                            <SelectValue />
                          </SelectTrigger>
                          <SelectContent>
                            {categories.map(c => (
                              <SelectItem key={c.id} value={c.id}>
                                {c.name}
                              </SelectItem>
                            ))}
                          </SelectContent>
                        </Select>
                      </div>
                      <div className="space-y-1">
                        <Label htmlFor="mProdName">{isAr ? 'اسم المنتج' : 'Name'}</Label>
                        <Input id="mProdName" value={prodName} onChange={e => setProdName(e.target.value)} required />
                      </div>
                      <div className="space-y-1">
                        <Label htmlFor="mProdSku">SKU</Label>
                        <Input id="mProdSku" dir="ltr" value={prodSku} onChange={e => setProdSku(e.target.value)} />
                      </div>
                      <div className="grid grid-cols-2 gap-3">
                        <div className="space-y-1">
                          <Label htmlFor="mProdPrice">{isAr ? 'السعر' : 'Price'}</Label>
                          <NumericInput id="mProdPrice" value={prodPrice} onValueChange={setProdPrice} />
                        </div>
                        <div className="space-y-1">
                          <Label htmlFor="mProdStock">{isAr ? 'المخزون' : 'On Hand'}</Label>
                          <NumericInput
                            id="mProdStock"
                            allowDecimal={false}
                            value={prodStock}
                            onValueChange={setProdStock}
                          />
                        </div>
                      </div>
                      <Button type="submit" className="w-full">
                        {isAr ? 'حفظ' : 'Save'}
                      </Button>
                    </form>
                  </DialogContent>
                </Dialog>
              </div>
            </CardHeader>
            <CardContent>
              <Table>
                <TableHeader>
                  <TableRow>
                    <TableHead>{isAr ? 'الاسم' : 'Name'}</TableHead>
                    <TableHead>{isAr ? 'السعر' : 'Price'}</TableHead>
                    <TableHead>{isAr ? 'المتاح' : 'On Hand'}</TableHead>
                    <TableHead>{isAr ? 'الحالة' : 'Status'}</TableHead>
                    <TableHead>{isAr ? 'إجراءات' : 'Actions'}</TableHead>
                  </TableRow>
                </TableHeader>
                <TableBody>
                  {products.map(p => (
                    <TableRow key={p.id}>
                      <TableCell className="font-medium">{p.name}</TableCell>
                      <TableCell>
                        {formatNumber(p.price, locale)} <bdi dir="ltr">{p.currencyCode}</bdi>
                      </TableCell>
                      <TableCell>{formatNumber(p.onHand, locale)}</TableCell>
                      <TableCell>
                        <Badge variant={p.status === ProductStatus.Published ? 'success' : 'outline'}>
                          {p.status}
                        </Badge>
                      </TableCell>
                      <TableCell className="flex flex-wrap gap-1.5">
                        {p.status !== ProductStatus.Published && (
                          <Button
                            size="sm"
                            onClick={async () => {
                              await merchantApi.publishProduct(slug, p.id);
                              loadData();
                            }}
                          >
                            {isAr ? 'نشر' : 'Publish'}
                          </Button>
                        )}
                        {p.status !== ProductStatus.Archived && (
                          <Button
                            size="sm"
                            variant="outline"
                            onClick={async () => {
                              await merchantApi.archiveProduct(slug, p.id);
                              loadData();
                            }}
                          >
                            {isAr ? 'أرشفة' : 'Archive'}
                          </Button>
                        )}
                      </TableCell>
                    </TableRow>
                  ))}
                </TableBody>
              </Table>
            </CardContent>
          </Card>
        )}

        {section === 'categories' && (
          <Card>
            <CardHeader className="flex-row items-center justify-between">
              <CardTitle>{isAr ? 'التصنيفات' : 'Categories'}</CardTitle>
              <Dialog open={newCatOpen} onOpenChange={setNewCatOpen}>
                <DialogTrigger asChild>
                  <Button size="sm">{isAr ? 'تصنيف جديد' : 'New Category'}</Button>
                </DialogTrigger>
                <DialogContent>
                  <DialogHeader>
                    <DialogTitle>{isAr ? 'إضافة تصنيف' : 'Create Category'}</DialogTitle>
                  </DialogHeader>
                  <form onSubmit={handleCreateCategory} className="space-y-3">
                    <div className="space-y-1">
                      <Label htmlFor="mCatName">{isAr ? 'الاسم' : 'Name'}</Label>
                      <Input id="mCatName" value={catName} onChange={e => setCatName(e.target.value)} required />
                    </div>
                    <div className="space-y-1">
                      <Label htmlFor="mCatSlug">Slug</Label>
                      <Input id="mCatSlug" dir="ltr" value={catSlug} onChange={e => setCatSlug(e.target.value)} required />
                    </div>
                    <Button type="submit" className="w-full">
                      {isAr ? 'إنشاء' : 'Create'}
                    </Button>
                  </form>
                </DialogContent>
              </Dialog>
            </CardHeader>
            <CardContent>
              <Table>
                <TableHeader>
                  <TableRow>
                    <TableHead>{isAr ? 'الاسم' : 'Name'}</TableHead>
                    <TableHead>Slug</TableHead>
                    <TableHead>{isAr ? 'الترتيب' : 'Order'}</TableHead>
                  </TableRow>
                </TableHeader>
                <TableBody>
                  {categories.map(c => (
                    <TableRow key={c.id}>
                      <TableCell>{c.name}</TableCell>
                      <TableCell>
                        <bdi dir="ltr">{c.slug}</bdi>
                      </TableCell>
                      <TableCell>{formatNumber(c.sortOrder, locale)}</TableCell>
                    </TableRow>
                  ))}
                </TableBody>
              </Table>
            </CardContent>
          </Card>
        )}

        {section === 'zones' && (
          <Card>
            <CardHeader>
              <CardTitle>{isAr ? 'مناطق التوصيل' : 'Delivery Zones'}</CardTitle>
            </CardHeader>
            <CardContent>
              <Table>
                <TableHeader>
                  <TableRow>
                    <TableHead>{isAr ? 'المنطقة' : 'Zone'}</TableHead>
                    <TableHead>{isAr ? 'الرسوم' : 'Flat Fee'}</TableHead>
                  </TableRow>
                </TableHeader>
                <TableBody>
                  {zones.map(z => (
                    <TableRow key={z.id}>
                      <TableCell>{z.name}</TableCell>
                      <TableCell>{formatNumber(z.flatFee, locale)}</TableCell>
                    </TableRow>
                  ))}
                </TableBody>
              </Table>
            </CardContent>
          </Card>
        )}
      </main>
    </div>
  );
}
