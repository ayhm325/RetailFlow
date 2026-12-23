import { useDocumentMeta } from '@/lib/document-meta';
import { lazy, useEffect, useState, type FormEvent } from 'react';
import {
  ArrowRight,
  BadgeCheck,
  CheckCircle2,
  ChevronRight,
  CircleHelp,
  Info,
  ListFilter,
  LockKeyhole,
  Package,
  RefreshCw,
  Search,
  ShieldCheck,
  Star,
  Truck,
  UserRound,
  X,
  GitCompareArrows,
  ClipboardList,
  BookOpen,
  Headphones,
  PackageCheck,
  Mail,
  MapPin,
  Phone,
} from 'lucide-react';
import type {
  AuthenticatedUserDto,
  CatalogCategoryDto,
  CatalogProductDetailsDto,
  PublicOrderTrackingDto,
  PublicStoreIdentityDto,
  StoreBrandDto,
} from '@/api/contracts';
import type { ApiError } from '@/api/client';
import { customerApi, storePublicApi } from '@/api/endpoints';
import { ApiErrorBanner } from '@/components/shared/ApiErrorBanner';
import { PageHeading } from './StoreCommercePageHeading';
import { ProductImage } from '@/components/shared/ProductImage';
import { StoreBreadcrumbs } from '@/components/shared/StoreBreadcrumbs';
import { CustomerAccountView } from '@/features/storefront/components/CustomerAccountView';
import { Badge } from '@/components/ui/badge';
import { Button } from '@/components/ui/button';
import { Card, CardContent, CardDescription, CardHeader, CardTitle } from '@/components/ui/card';
import { Input } from '@/components/ui/input';
import { Skeleton } from '@/components/ui/skeleton';
import { useAppPreferences } from '@/lib/app-preferences';
import { formatDateTime, formatMoneyAmount, formatNumber } from '@/lib/format';
import { getCategoryIcon } from '@/features/storefront/components/category-icon';
import { useCompareProducts } from '@/features/storefront/state/compare-products';
import type { StoreCommerceView } from '../types';

const ProductArchive = lazy(() => import('./ProductArchive'));

interface StoreCommercePagesProps {
  slug: string;
  store: PublicStoreIdentityDto | null;
  user: AuthenticatedUserDto | null;
  view: StoreCommerceView;
  entitySlug?: string;
  onNavigate: (to: string) => void;
}

const PAGE_COPY: Record<Exclude<StoreCommerceView, 'shop' | 'category' | 'brand'>, { en: string; ar: string; descriptionEn: string; descriptionAr: string }> = {
  categories: { en: 'Shop by category', ar: 'تسوق حسب القسم', descriptionEn: 'Explore every department and find the right part for your setup.', descriptionAr: 'اكتشف أقسام المتجر واختر المنتجات المناسبة لاحتياجاتك.' },
  brands: { en: 'Shop by brand', ar: 'تسوق حسب العلامة التجارية', descriptionEn: 'Browse the brands available in the NexaCore catalog.', descriptionAr: 'تصفح العلامات التجارية والمنتجات المتوفرة في كتالوج NexaCore.' },
  deals: { en: 'Deals & special prices', ar: 'العروض والأسعار الخاصة', descriptionEn: 'Explore products with an active promotional price.', descriptionAr: 'اكتشف المنتجات التي لديها سعر ترويجي فعّال.' },
  'new-arrivals': { en: 'New arrivals', ar: 'وصل حديثاً', descriptionEn: 'Discover the latest products added to the catalog.', descriptionAr: 'اكتشف أحدث المنتجات التي تمت إضافتها إلى المتجر.' },
  compare: { en: 'Product comparison', ar: 'مقارنة المنتجات', descriptionEn: 'Compare products side by side before you decide.', descriptionAr: 'قارن المنتجات جنباً إلى جنب قبل اتخاذ قرار الشراء.' },
  track: { en: 'Track your order', ar: 'تتبع طلبك', descriptionEn: 'Enter your order number and phone number to see the latest order status.', descriptionAr: 'أدخل رقم الطلب ورقم الهاتف لمشاهدة آخر تحديثات حالة طلبك.' },
  account: { en: 'My account', ar: 'حسابي', descriptionEn: 'Manage your profile, saved items, and orders.', descriptionAr: 'تابع بيانات حسابك وطلباتك والمنتجات المحفوظة.' },
  about: { en: 'About NexaCore', ar: 'عن NexaCore', descriptionEn: 'Technology, carefully selected for your everyday work and play.', descriptionAr: 'تقنية مختارة بعناية لتجعل العمل والترفيه أفضل.' },
  'return-policy': { en: 'Returns & exchanges', ar: 'سياسة الإرجاع والاستبدال', descriptionEn: 'Review the store return and exchange terms before placing an order.', descriptionAr: 'اطلع على شروط الإرجاع والاستبدال قبل إتمام طلبك.' },
  'privacy-policy': { en: 'Privacy policy', ar: 'سياسة الخصوصية', descriptionEn: 'Learn how account and order information is handled.', descriptionAr: 'تعرف على كيفية التعامل مع بيانات الحساب والطلبات.' },
  terms: { en: 'Terms & conditions', ar: 'الشروط والأحكام', descriptionEn: 'The terms that apply when browsing and purchasing from this store.', descriptionAr: 'الشروط التي تنظم تصفح المتجر وعمليات الشراء.' },
};


function CategoriesPage({ slug, isAr, onNavigate }: { slug: string; isAr: boolean; onNavigate: (to: string) => void }) {
  const [categories, setCategories] = useState<CatalogCategoryDto[]>([]);
  const [loading, setLoading] = useState(true);
  const [error, setError] = useState<ApiError | null>(null);
  useEffect(() => {
    const controller = new AbortController();
    storePublicApi.getCategories(slug, controller.signal)
      .then(result => { if (!controller.signal.aborted) setCategories(result.categories); })
      .catch(err => { if (!controller.signal.aborted) setError(err as ApiError); })
      .finally(() => { if (!controller.signal.aborted) setLoading(false); });
    return () => controller.abort();
  }, [slug]);
  const rootCategories = categories.filter(category => !category.parentCategoryId);
  const orphanCategories = categories.filter(category => category.parentCategoryId && !categories.some(parent => parent.id === category.parentCategoryId));
  const visibleRoots = [...rootCategories, ...orphanCategories];
  return <main className="rf-commerce-page mx-auto"><StoreBreadcrumbs slug={slug} current={isAr ? 'الأقسام' : 'Categories'} onNavigate={onNavigate} /><PageHeading eyebrow="DEPARTMENTS" title={isAr ? 'تسوق حسب القسم' : 'Shop by category'} description={isAr ? 'ابدأ من القسم الأقرب لما تبحث عنه.' : 'Start with the department closest to what you are looking for.'} count={visibleRoots.length} isAr={isAr} icon={ListFilter} /><ApiErrorBanner error={error} />{loading ? <div className="rf-commerce-category-grid">{Array.from({ length: 8 }, (_, i) => <Skeleton key={i} className="h-44 rounded-2xl" />)}</div> : <div className="rf-commerce-category-grid">{visibleRoots.map(category => { const Icon = getCategoryIcon(category.name, category.slug); const children = categories.filter(child => child.parentCategoryId === category.id).sort((a, b) => a.sortOrder - b.sortOrder || a.name.localeCompare(b.name)); return <section key={category.id} className="rf-commerce-category-group"><button type="button" className="rf-commerce-category-card" onClick={() => onNavigate(`/s/${encodeURIComponent(slug)}/category/${encodeURIComponent(category.slug)}`)}><span className="rf-commerce-category-card__image">{category.imageUrl ? <img src={category.imageUrl} alt="" loading="lazy" /> : <Icon className="size-10" />}</span><span className="rf-commerce-category-card__copy"><b>{isAr ? category.nameAr || category.name : category.name}</b><small>{formatNumber(category.productCount ?? 0, 'en')} {isAr ? 'منتج' : 'products'}</small></span><ChevronRight className="size-5 rtl:rotate-180" /></button>{children.length > 0 && <div className="rf-commerce-category-group__children">{children.map(child => <a key={child.id} href={`/s/${encodeURIComponent(slug)}/category/${encodeURIComponent(child.slug)}`} onClick={event => { event.preventDefault(); onNavigate(`/s/${encodeURIComponent(slug)}/category/${encodeURIComponent(child.slug)}`); }}>{isAr ? child.nameAr || child.name : child.name}<small>{formatNumber(child.productCount ?? 0, 'en')}</small></a>)}</div>}</section>; })}</div>}</main>;
}

function BrandsPage({ slug, store, isAr, onNavigate, entitySlug, user }: { slug: string; store: PublicStoreIdentityDto | null; isAr: boolean; onNavigate: (to: string) => void; entitySlug?: string; user: AuthenticatedUserDto | null }) {
  const [brands, setBrands] = useState<StoreBrandDto[]>([]);
  const [search, setSearch] = useState('');
  const [loading, setLoading] = useState(true);
  useEffect(() => {
    const controller = new AbortController();
    storePublicApi.getBrands(slug, controller.signal).then(result => { if (!controller.signal.aborted) setBrands(result); }).catch(() => { if (!controller.signal.aborted) setBrands([]); }).finally(() => { if (!controller.signal.aborted) setLoading(false); });
    return () => controller.abort();
  }, [slug]);
  const activeBrands = brands.filter(brand => (brand.productCount ?? 0) > 0);
  const filtered = activeBrands.filter(brand => brand.name.toLowerCase().includes(search.toLowerCase()));
  if (entitySlug) return <ProductArchive slug={slug} store={store} view="brand" entitySlug={entitySlug} isAr={isAr} locale={isAr ? 'ar-JO' : 'en-US'} onNavigate={onNavigate} user={user} />;
  return <main className="rf-commerce-page mx-auto"><StoreBreadcrumbs slug={slug} current={isAr ? 'العلامات التجارية' : 'Brands'} onNavigate={onNavigate} /><PageHeading eyebrow="BRANDS DIRECTORY" title={isAr ? 'تسوق حسب العلامة التجارية' : 'Shop by brand'} description={isAr ? 'اكتشف الشركات والعلامات التجارية المتوفرة في المتجر.' : 'Explore manufacturers and brands available in the store.'} count={activeBrands.length} isAr={isAr} icon={BadgeCheck} /><div className="rf-commerce-brand-tools"><div className="rf-commerce-search-box"><Search className="size-4" /><Input value={search} onChange={event => setSearch(event.target.value)} placeholder={isAr ? 'ابحث عن علامة تجارية…' : 'Search brands…'} /></div><span>{isAr ? 'ترتيب أبجدي' : 'A–Z directory'}</span></div>{loading ? <div className="rf-commerce-brand-grid">{Array.from({ length: 12 }, (_, i) => <Skeleton className="h-36 rounded-2xl" key={i} />)}</div> : filtered.length === 0 ? <div className="rf-commerce-empty"><span><BadgeCheck className="size-7" /></span><h2>{isAr ? 'لا توجد علامات تجارية بعد' : 'No brands available yet'}</h2><p>{isAr ? 'ستظهر العلامات التجارية عند ربط دليل العلامات التجارية بالكتالوج.' : 'Brands will appear when the catalog brand directory is connected.'}</p></div> : <div className="rf-commerce-brand-grid">{filtered.sort((a, b) => a.name.localeCompare(b.name)).map(brand => <button type="button" key={brand.id} className="rf-commerce-brand-card" onClick={() => onNavigate(`/s/${encodeURIComponent(slug)}/brand/${encodeURIComponent(brand.slug)}`)}><span className="rf-commerce-brand-card__logo">{brand.logoUrl ? <img src={brand.logoUrl} alt={`${brand.name} logo`} loading="lazy" /> : <b>{brand.name.slice(0, 1).toUpperCase()}</b>}</span><strong>{brand.name}</strong><small>{typeof brand.productCount === 'number' ? `${brand.productCount} ${isAr ? 'منتج' : 'products'}` : (isAr ? 'استكشف المنتجات' : 'Explore products')}</small><ArrowRight className="size-4 rtl:rotate-180" /></button>)}</div>}</main>;
}

function ComparePage({ slug, isAr, locale, onNavigate }: { slug: string; isAr: boolean; locale: string; onNavigate: (to: string) => void }) {
  const compared = useCompareProducts(slug);
  const comparedProducts = compared.products;
  const detailsKey = `${slug}:${comparedProducts.map(item => item.id).join('|')}`;
  const [detailsState, setDetailsState] = useState<{ key: string; value: Record<string, CatalogProductDetailsDto> } | null>(null);
  const details = detailsState?.key === detailsKey ? detailsState.value : {};
  useEffect(() => {
    if (comparedProducts.length === 0) return;
    const controller = new AbortController();
    Promise.all(comparedProducts.map(async item => {
      try { return await storePublicApi.getProductDetails(slug, item.id, controller.signal); }
      catch { return null; }
    })).then(results => {
      if (controller.signal.aborted) return;
      setDetailsState({
        key: detailsKey,
        value: Object.fromEntries(results.filter((item): item is CatalogProductDetailsDto => item !== null).map(item => [item.id, item])),
      });
    });
    return () => controller.abort();
  }, [slug, comparedProducts, detailsKey]);
  const specKeys = [...new Set(compared.products.flatMap(item => [
    ...Object.keys(item.specifications ?? {}),
    ...(details[item.id]?.specificationGroups ?? []).flatMap(group => group.items.map(spec => spec.label)),
  ]))];
  return <main className="rf-commerce-page mx-auto"><StoreBreadcrumbs slug={slug} current={isAr ? 'مقارنة المنتجات' : 'Compare products'} onNavigate={onNavigate} /><PageHeading eyebrow="COMPARE BEFORE YOU BUY" title={isAr ? 'مقارنة المنتجات' : 'Product comparison'} description={isAr ? 'اعرض المواصفات والأسعار والتوفر لكل منتج جنباً إلى جنب.' : 'Review specifications, prices, and availability side by side.'} count={compared.count} isAr={isAr} icon={GitCompareArrows} />{compared.count === 0 ? <div className="rf-commerce-empty"><span><GitCompareArrows className="size-7" /></span><h2>{isAr ? 'لم تضف منتجات للمقارنة' : 'No products to compare'}</h2><p>{isAr ? 'استخدم زر المقارنة في بطاقات المنتجات لإضافتها إلى هذه الصفحة.' : 'Use the compare control on product cards to add items here.'}</p><Button onClick={() => onNavigate(`/s/${encodeURIComponent(slug)}`)}>{isAr ? 'تصفح المنتجات' : 'Browse products'}</Button></div> : <><div className="rf-commerce-compare-actions"><span>{isAr ? 'يمكنك مقارنة أربعة منتجات كحد أقصى.' : 'Compare up to four products at a time.'}</span><Button variant="outline" size="sm" onClick={compared.clear}><X className="size-4" />{isAr ? 'مسح المقارنة' : 'Clear comparison'}</Button></div><div className="rf-commerce-compare-wrap"><table className="rf-commerce-compare"><thead><tr><th>{isAr ? 'الخاصية' : 'Feature'}</th>{compared.products.map(product => <th key={product.id}><div className="rf-commerce-compare__product"><button type="button" onClick={() => onNavigate(`/s/${encodeURIComponent(slug)}/products/${encodeURIComponent(product.id)}`)}><ProductImage src={product.primaryImageUrl} alt={product.name} emptyLabel={isAr ? "لا توجد صورة" : "No image"} unavailableLabel={isAr ? "تعذر تحميل الصورة" : "Image unavailable"} aspectClassName="aspect-square" imageClassName="object-contain" /><b>{product.name}</b></button><button className="rf-commerce-compare__remove" type="button" aria-label={isAr ? 'إزالة المنتج' : 'Remove product'} onClick={() => compared.remove(product.id)}><X className="size-4" /></button></div></th>)}</tr></thead><tbody><tr><th>{isAr ? 'السعر' : 'Price'}</th>{compared.products.map(item => <td key={item.id}><strong>{formatMoneyAmount(item.price, locale, item.currencyCode)} <bdi>{item.currencyCode}</bdi></strong>{item.regularPrice && item.regularPrice > item.price && <del>{formatMoneyAmount(item.regularPrice, locale, item.currencyCode)}</del>}</td>)}</tr><tr><th>{isAr ? 'الفئة' : 'Category'}</th>{compared.products.map(item => <td key={item.id}>{item.categoryName}</td>)}</tr><tr><th>{isAr ? 'العلامة التجارية' : 'Brand'}</th>{compared.products.map(item => <td key={item.id}>{item.brandName ?? '—'}</td>)}</tr><tr><th>{isAr ? 'التوفر' : 'Availability'}</th>{compared.products.map(item => <td key={item.id}><Badge variant={item.isAvailable ? 'success' : 'warning'}>{item.isAvailable ? (isAr ? 'متوفر' : 'In stock') : (isAr ? 'غير متوفر' : 'Out of stock')}</Badge></td>)}</tr><tr><th>{isAr ? 'التقييم' : 'Rating'}</th>{compared.products.map(item => <td key={item.id}>{typeof item.rating === 'number' ? <span className="rf-commerce-rating"><Star className="size-3.5" fill="currentColor" />{item.rating.toFixed(1)} ({item.reviewCount ?? 0})</span> : '—'}</td>)}</tr><tr><th>{isAr ? 'الضمان' : 'Warranty'}</th>{compared.products.map(item => <td key={item.id}>{details[item.id]?.warranty ?? '—'}</td>)}</tr><tr><th>{isAr ? 'الوصف' : 'Description'}</th>{compared.products.map(item => <td key={item.id}>{details[item.id]?.description ?? item.shortDescription ?? '—'}</td>)}</tr>{specKeys.map(key => <tr key={key}><th>{key}</th>{compared.products.map(item => { const groupValue = (details[item.id]?.specificationGroups ?? []).flatMap(group => group.items).find(spec => spec.label === key)?.value; return <td key={item.id}>{String(item.specifications?.[key] ?? groupValue ?? '—')}</td>; })}</tr>)}</tbody></table></div></>}</main>;
}

function TrackOrderPage({ slug, isAr, onNavigate }: { slug: string; isAr: boolean; onNavigate: (to: string) => void }) {
  const [orderNumber, setOrderNumber] = useState('');
  const [phone, setPhone] = useState('');
  const [order, setOrder] = useState<PublicOrderTrackingDto | null>(null);
  const [loading, setLoading] = useState(false);
  const [error, setError] = useState<string | null>(null);
  const submit = async (event: FormEvent) => {
    event.preventDefault();
    if (!orderNumber.trim() || !phone.trim()) { setError(isAr ? 'أدخل رقم الطلب ورقم الهاتف.' : 'Enter both the order number and phone number.'); return; }
    setLoading(true); setError(null); setOrder(null);
    try { setOrder(await customerApi.trackOrder(slug, { orderNumber: orderNumber.trim(), phoneNumber: phone.trim() })); }
    catch { setError(isAr ? 'لم نتمكن من العثور على الطلب. تحقق من البيانات وحاول مرة أخرى.' : 'We could not find the order. Check your details and try again.'); }
    finally { setLoading(false); }
  };
  const orderStatus = (value: number) => ({ 1: isAr ? 'قيد الانتظار' : 'Pending', 2: isAr ? 'مؤكد' : 'Confirmed', 3: isAr ? 'مكتمل' : 'Completed', 4: isAr ? 'مرفوض' : 'Rejected', 5: isAr ? 'ملغي' : 'Cancelled' }[value] ?? (isAr ? 'غير معروف' : 'Unknown'));
  const fulfillmentStatus = (value: number) => ({ 1: isAr ? 'بانتظار التجهيز' : 'Unfulfilled', 2: isAr ? 'قيد التجهيز' : 'Preparing', 3: isAr ? 'خرج للتوصيل' : 'Out for delivery', 4: isAr ? 'جاهز للاستلام' : 'Ready for pickup', 5: isAr ? 'تم التوصيل' : 'Delivered', 6: isAr ? 'تم الاستلام' : 'Picked up', 7: isAr ? 'تعثر التوصيل' : 'Delivery failed', 8: isAr ? 'ملغي' : 'Cancelled' }[value] ?? (isAr ? 'غير معروف' : 'Unknown'));
  const orderHistory = order?.statusHistory ?? [];
  const hasConfirmation = Boolean(order && ([2, 3].includes(order.orderStatus) || orderHistory.some(item => [2, 3].includes(item.toOrderStatus))));
  const hasPreparation = Boolean(order && ([2, 3, 4, 5, 6].includes(order.fulfillmentStatus) || orderHistory.some(item => [2, 3, 4, 5, 6].includes(item.toFulfillmentStatus))));
  const hasDispatch = Boolean(order && (order.fulfillmentMode === 1
    ? ([3, 5].includes(order.fulfillmentStatus) || orderHistory.some(item => item.toFulfillmentStatus === 3) || order.deliveryAttempts.some(item => Boolean(item.dispatchedAtUtc)))
    : ([4, 6].includes(order.fulfillmentStatus) || orderHistory.some(item => item.toFulfillmentStatus === 4))));
  const hasDeliveryCompletion = Boolean(order && (order.fulfillmentMode === 1
    ? (order.fulfillmentStatus === 5 || orderHistory.some(item => item.toFulfillmentStatus === 5))
    : (order.fulfillmentStatus === 6 || orderHistory.some(item => item.toFulfillmentStatus === 6))));
  return <main className="rf-commerce-page mx-auto"><StoreBreadcrumbs slug={slug} current={isAr ? 'تتبع الطلب' : 'Track order'} onNavigate={onNavigate} /><PageHeading eyebrow="ORDER STATUS" title={isAr ? 'تتبع طلبك' : 'Track your order'} description={isAr ? 'استخدم رقم الطلب ورقم الهاتف المرتبط به لمعرفة آخر حالة.' : 'Use the order number and associated phone number to check the latest status.'} isAr={isAr} icon={PackageCheck} /><div className="rf-commerce-track-layout"><Card className="rf-commerce-track-card"><CardHeader><CardTitle>{isAr ? 'بيانات الطلب' : 'Order details'}</CardTitle><CardDescription>{isAr ? 'أدخل المعلومات كما تظهر في رسالة تأكيد الطلب.' : 'Enter the information shown in your order confirmation.'}</CardDescription></CardHeader><CardContent><form onSubmit={submit} className="space-y-4"><label className="rf-commerce-field"><span>{isAr ? 'رقم الطلب' : 'Order number'}</span><Input value={orderNumber} onChange={event => setOrderNumber(event.target.value)} placeholder="RF-YYYYMMDD-XXXXXXXX" dir="ltr" /></label><label className="rf-commerce-field"><span>{isAr ? 'رقم الهاتف' : 'Phone number'}</span><Input value={phone} onChange={event => setPhone(event.target.value)} placeholder="07X XXX XXXX" dir="ltr" /></label>{error && <p role="alert" className="text-sm font-semibold text-destructive">{error}</p>}<Button type="submit" className="h-11 w-full gap-2" disabled={loading}>{loading ? <RefreshCw className="size-4 animate-spin" /> : <Search className="size-4" />}{isAr ? 'تتبع الطلب' : 'Track order'}</Button></form></CardContent></Card><aside className="rf-commerce-track-help"><span><ShieldCheck className="size-6" /></span><h2>{isAr ? 'بياناتك بأمان' : 'Your details stay secure'}</h2><p>{isAr ? 'يُستخدم رقم الهاتف ورقم الطلب للتحقق من إمكانية عرض حالة الطلب فقط.' : 'Your phone number and order number are used only to verify access to order information.'}</p><div><CircleHelp className="size-4" />{isAr ? 'هل تحتاج إلى مساعدة؟ تواصل مع فريق الدعم.' : 'Need help? Contact the store support team.'}</div></aside></div>{order && <section className="rf-commerce-order-result">
    <div className="rf-commerce-order-result__header">
      <div><span>{isAr ? 'رقم الطلب' : 'Order number'}</span><h2>{order.orderNumber}</h2></div>
      <Badge variant={order.orderStatus === 4 || order.orderStatus === 5 ? 'destructive' : 'success'}>{orderStatus(order.orderStatus)}</Badge>
    </div>
    <div className="rf-commerce-order-result__status-grid">
      <div><span>{isAr ? 'حالة التجهيز والتوصيل' : 'Fulfillment'}</span><strong>{fulfillmentStatus(order.fulfillmentStatus)}</strong></div>
      <div><span>{isAr ? 'حالة الدفع' : 'Payment'}</span><strong>{order.paymentStatus === 2 ? (isAr ? 'تم التحصيل' : 'Collected') : order.paymentStatus === 3 ? (isAr ? 'ملغي' : 'Voided') : (isAr ? 'بانتظار التحصيل' : 'Pending')}</strong></div>
      <div><span>{isAr ? 'طريقة الاستلام' : 'Fulfillment method'}</span><strong>{order.fulfillmentMode === 1 ? (isAr ? 'توصيل' : 'Delivery') : (isAr ? 'استلام' : 'Pickup')}</strong></div>
    </div>
    <div className="rf-commerce-order-result__steps">
      <div className="is-done"><span><CheckCircle2 /></span><b>{isAr ? 'تم استلام الطلب' : 'Order received'}</b></div>
      <div className={hasConfirmation ? 'is-done' : ''}><span><ClipboardList /></span><b>{isAr ? 'تأكيد الطلب' : 'Order confirmed'}</b></div>
      <div className={hasPreparation ? 'is-done' : ''}><span><Package /></span><b>{isAr ? 'قيد التجهيز' : 'Preparing'}</b></div>
      <div className={hasDispatch ? 'is-done' : ''}><span><Truck /></span><b>{order.fulfillmentMode === 1 ? (isAr ? 'خرج للتوصيل' : 'Out for delivery') : (isAr ? 'جاهز للاستلام' : 'Ready for pickup')}</b></div>
      <div className={hasDeliveryCompletion ? 'is-done' : ''}><span><CheckCircle2 /></span><b>{order.fulfillmentMode === 1 ? (isAr ? 'تم التوصيل' : 'Delivered') : (isAr ? 'تم الاستلام' : 'Picked up')}</b></div>
    </div>
    {order.statusHistory.length > 0 && <div className="rf-commerce-order-history">
      <h3>{isAr ? 'سجل تحديثات الطلب' : 'Order activity'}</h3>
      <ol>{order.statusHistory.map((entry, index) => <li key={`${entry.occurredAtUtc}-${index}`}>
        <span className="rf-commerce-order-history__dot" />
        <div><b>{entry.toFulfillmentStatus !== 1 ? fulfillmentStatus(entry.toFulfillmentStatus) : orderStatus(entry.toOrderStatus)}</b><time className="tabular-nums">{formatDateTime(new Date(entry.occurredAtUtc), isAr ? 'ar-JO' : 'en-US')}</time></div>
      </li>)}</ol>
    </div>}
    {order.deliveryAttempts.length > 0 && <div className="rf-commerce-order-attempts"><h3>{isAr ? 'محاولات التوصيل' : 'Delivery attempts'}</h3>{order.deliveryAttempts.map((attempt, index) => <div key={`${attempt.attemptNumber ?? index}-${attempt.preparedAtUtc}`}><b>{isAr ? `المحاولة ${attempt.attemptNumber ?? index + 1}` : `Attempt ${attempt.attemptNumber ?? index + 1}`}</b><span>{attempt.status === 1 ? (isAr ? 'تم التجهيز' : 'Prepared') : attempt.status === 2 ? (isAr ? 'تم الإرسال' : 'Dispatched') : attempt.status === 3 ? (isAr ? 'تم التوصيل' : 'Delivered') : attempt.status === 4 ? (isAr ? 'تعثر التوصيل' : 'Failed') : (isAr ? 'أغلقت المحاولة' : 'Closed')}</span></div>)}</div>}
    <div className="rf-commerce-order-result__meta"><span>{isAr ? 'تاريخ الطلب' : 'Placed on'} <bdi className="tabular-nums">{formatDateTime(new Date(order.createdAtUtc), isAr ? 'ar-JO' : 'en-US')}</bdi></span><span>{isAr ? 'الإجمالي' : 'Total'} <strong className="tabular-nums">{formatMoneyAmount(order.total, isAr ? 'ar-JO' : 'en-US', order.currencyCode)}</strong></span></div>
  </section>}</main>;
}

function InformationPage({ slug, view, isAr, store, onNavigate }: { slug: string; view: 'about' | 'return-policy' | 'privacy-policy' | 'terms'; isAr: boolean; store: PublicStoreIdentityDto | null; onNavigate: (to: string) => void }) {
  const page = PAGE_COPY[view];
  useDocumentMeta({
    title: `${isAr ? page.ar : page.en} | ${store?.storeName ?? slug}`,
    description: isAr ? page.descriptionAr : page.descriptionEn,
  });
  const sections: Record<typeof view, Array<{ titleEn: string; titleAr: string; bodyEn: string; bodyAr: string }>> = {
    about: [
      {
        titleEn: 'Who we are',
        titleAr: 'من نحن',
        bodyEn: 'NexaCore is a specialized technology and PC hardware storefront built for builders, gamers, creators, and professionals. We curate CPUs, graphics cards, motherboards, memory, storage, monitors, and peripherals with transparent pricing and live stock visibility.',
        bodyAr: 'NexaCore متجر تقني متخصّص في أجهزة الكمبيوتر ومكوّنات الهاردوير وملحقات الألعاب والعمل. نوفّر المعالجات وكروت الشاشة واللوحات الأم والذاكرة ووحدات التخزين والشاشات والملحقات بأسعار واضحة وحالة توفر محدّثة لحظيًا.',
      },
      {
        titleEn: 'Smart discovery & side-by-side comparison',
        titleAr: 'تصفح ذكي ومقارنة دقيقة للمواصفات',
        bodyEn: 'Every category offers tailored specification filters—such as CPU brand, GPU model, VRAM, memory type, and storage capacity—alongside a side-by-side comparison table so you can verify compatibility and value before ordering.',
        bodyAr: 'يوفر كل قسم فلاتر مخصّصة حسب المواصفات التقنية—مثل الشركة المصنّعة، نوع المعالج، كرت الشاشة، حجم الذاكرة، وسعة التخزين—إلى جانب أداة مقارنة مباشرة بين المنتجات للتأكد من التوافق والقيمة قبل الشراء.',
      },
      {
        titleEn: 'Fulfilment & order tracking',
        titleAr: 'التوصيل والاستلام وتتبع الطلبات',
        bodyEn: store?.deliveryEnabled && store?.pickupEnabled
          ? 'Both local delivery and store pickup are supported. Delivery zones, fees, and pickup instructions are shown clearly at checkout, and every order receives a tracking number you can follow anytime.'
          : store?.deliveryEnabled
            ? 'Local delivery is enabled with transparent zone fees calculated at checkout. Every confirmed order receives a tracking number for real-time status updates.'
            : store?.pickupEnabled
              ? 'Store pickup is available—place your order online and track preparation until it is ready for collection.'
              : 'Order status and fulfilment updates can be tracked anytime from the Order Tracking page using your order number and phone number.',
        bodyAr: store?.deliveryEnabled && store?.pickupEnabled
          ? 'نوفر خياري التوصيل والاستلام من المتجر، مع عرض المناطق والرسوم بوضوح أثناء إتمام الطلب، وتزويد كل طلب برقم تتبع لمتابعة حالته أولًا بأول.'
          : store?.deliveryEnabled
            ? 'خدمة التوصيل مفعّلة مع احتساب الرسوم حسب المنطقة بوضوح عند الدفع، مع إمكانية تتبع حالة الطلب في أي وقت برقم الطلب ورقم الهاتف.'
            : store?.pickupEnabled
              ? 'يتوفر الاستلام المباشر من المتجر؛ اطلب عبر الموقع وتابع تجهيز طلبك حتى يصبح جاهزًا للاستلام.'
              : 'يمكنك متابعة حالة أي طلب في أي وقت من صفحة تتبع الطلب باستخدام رقم الطلب ورقم الهاتف.',
      },
      {
        titleEn: 'Direct customer care',
        titleAr: 'دعم فني وخدمة عملاء مباشرة',
        bodyEn: 'Need advice on component compatibility or help with an existing order? Reach our team directly via the phone number, email, or address listed in this sidebar and footer.',
        bodyAr: 'هل تحتاج مساعدة في التأكد من توافق القطع أو متابعة طلب حالي؟ تواصل معنا مباشرة عبر الهاتف أو البريد الإلكتروني أو العنوان الظاهر في هذه الصفحة وفي التذييل.',
      },
    ],
    'return-policy': [
      {
        titleEn: 'Eligibility & product condition',
        titleAr: 'شروط الأهلية وحالة المنتج',
        bodyEn: 'Items eligible for return or exchange must be unused, undamaged, and accompanied by all original manufacturer packaging, manuals, accessories, serial labels, and proof of purchase (order number or invoice). Opened consumables, software licenses, or physically damaged hardware due to misuse are excluded.',
        bodyAr: 'للقبول في الإرجاع أو الاستبدال يجب أن يكون المنتج بحالته الأصلية دون استخدام أو تلف، مع كامل التغليف الأصلي والملحقات والكتيّبات والملصقات التسلسلية وإثبات الشراء (رقم الطلب أو الفاتورة). تُستثنى التراخيص البرمجية والمستهلكات المفتوحة أو الأعطال الناتجة عن سوء الاستخدام.',
      },
      {
        titleEn: 'Defective or wrong items (DOA)',
        titleAr: 'المنتجات المعيبة أو غير المطابقة عند الاستلام',
        bodyEn: 'If you receive an incorrect item, missing component, or hardware that is dead on arrival, notify customer support immediately upon delivery with your order number and clear photos or a brief video of the issue so we can prioritize inspection and replacement.',
        bodyAr: 'في حال استلام منتج خاطئ أو ناقص أو به عيب مصنعي عند الاستلام، يرجى إبلاغ خدمة العملاء فورًا مع تزويدنا برقم الطلب وصور أو فيديو يوضح المشكلة لمنح طلبك أولوية الفحص والاستبدال.',
      },
      {
        titleEn: 'How to submit a return request',
        titleAr: 'خطوات تقديم طلب الإرجاع',
        bodyEn: '1) Contact us via phone or email with your order number and reason for return. 2) Wait for confirmation and return instructions before sending any item back. 3) Pack the item securely inside its original box and outer protective packaging.',
        bodyAr: '1) تواصل معنا عبر الهاتف أو البريد الإلكتروني مع ذكر رقم الطلب وسبب الإرجاع. 2) انتظر تأكيد الموافقة وتعليمات الإرجاع قبل شحن المنتج. 3) غلّف المنتج جيدًا داخل عبوته الأصلية مع حماية خارجية مناسبة.',
      },
      {
        titleEn: 'Inspection, refunds & warranty',
        titleAr: 'الفحص والاسترداد والضمان',
        bodyEn: 'Returned items undergo technical inspection upon receipt. Once approved, refunds or store exchanges are processed according to your original payment method and the store’s active policy. Manufacturer warranty terms apply where specified on the product page.',
        bodyAr: 'تخضع المنتجات المرتجعة لفحص فني عند الاستلام؛ وبمجرد اعتماد الطلب يتم تنفيذ الاستبدال أو استرداد المبلغ وفق وسيلة الدفع الأصلية والسياسة المعتمدة. تسري أحكام ضمان الشركة المصنّعة حيثما ذُكرت في صفحة المنتج.',
      },
    ],
    'privacy-policy': [
      {
        titleEn: 'Information we collect',
        titleAr: 'البيانات التي نجمعها',
        bodyEn: 'We collect only the information needed to operate your account and fulfil orders: your name, email address, phone number, delivery address, order history, and saved/compared product preferences.',
        bodyAr: 'نجمع فقط البيانات اللازمة لإدارة حسابك وتنفيذ طلباتك، وتشمل: الاسم، البريد الإلكتروني، رقم الهاتف، عنوان التوصيل، سجل الطلبات، وقوائم المفضلة والمقارنة.',
      },
      {
        titleEn: 'How we use your data',
        titleAr: 'كيف نستخدم بياناتك',
        bodyEn: 'Your information is used strictly to authenticate your session, verify and deliver orders, provide order-tracking updates, process support or return requests, and improve storefront reliability.',
        bodyAr: 'تُستخدم بياناتك حصرًا لتأمين تسجيل الدخول، وتأكيد الطلبات وتوصيلها، وإتاحة تتبع حالة الطلب، ومعالجة استفسارات الدعم والإرجاع، وتحسين موثوقية المتجر.',
      },
      {
        titleEn: 'Security, sessions & payment safety',
        titleAr: 'أمن البيانات والجلسات ومعلومات الدفع',
        bodyEn: 'Authenticated sessions and sensitive account actions are protected by transport encryption, CSRF safeguards, and role-based access controls. Payment details are handled exclusively through configured, approved payment channels and are never exposed in plain text.',
        bodyAr: 'تُحمى جلسات الدخول والعمليات الحساسة بتشفير الاتصال (HTTPS) وحماية CSRF وضوابط صلاحيات صارمة، كما تُعالج بيانات الدفع حصريًا عبر القنوات المعتمدة ولا تُخزّن أو تُعرض كنص مكشوف.',
      },
      {
        titleEn: 'Cookies & browser storage',
        titleAr: 'ملفات تعريف الارتباط والتخزين المحلي',
        bodyEn: 'This store uses only strictly necessary cookies for authentication sessions, CSRF protection, and account security (including MFA verification). No third-party advertising or cross-site analytics tracking cookies are used. Browser local storage is used strictly for your guest cart, saved/compared items, recently viewed products, and language preference.',
        bodyAr: 'يستخدم المتجر ملفات تعريف الارتباط الضرورية فقط لإدارة جلسة الدخول وحماية CSRF والتحقق الأمني (بما في ذلك التحقق الثنائي MFA)، ولا يستخدم حالياً أي ملفات تتبّع أو إعلانات لطرف ثالث. يُستخدم التخزين المحلي في المتصفح فقط لسلة الزائر وقوائم المفضلة والمقارنة والمنتجات التي شاهدتها مؤخراً وتفضيل اللغة.',
      },
      {
        titleEn: 'Store isolation & retention',
        titleAr: 'عزل بيانات المتاجر وفترة الاحتفاظ',
        bodyEn: 'Your customer data is isolated within the store you interact with and is not shared with other merchants on the platform. Order and account records are retained only as long as needed to fulfil orders, handle returns/warranties, satisfy operational security requirements, or comply with applicable record-keeping obligations.',
        bodyAr: 'تُعزل بياناتك داخل نطاق المتجر الذي تتعامل معه ولا تُشارك مع متاجر أخرى على المنصة. ويُحتفظ بسجلات الطلبات والحساب للمدة اللازمة فقط لتنفيذ الطلبات ومعالجة الإرجاع والضمان ومتطلبات الأمان والالتزامات النظامية المطبقة.',
      },
      {
        titleEn: 'Your rights & data requests',
        titleAr: 'حقوقك والتحكم في بياناتك',
        bodyEn: 'You may review your order history from your account or request corrections to your contact details at any time by reaching out through the store’s official contact channels, subject to identity verification. Final store-specific legal and contact disclosures should be confirmed by the store owner.',
        bodyAr: 'يمكنك مراجعة سجل طلباتك من حسابك في أي وقت، أو التواصل معنا عبر قنوات المتجر الرسمية لتحديث بياناتك أو الاستفسار عنها بعد التحقق من الهوية. يُرجى اعتماد البيانات القانونية والتواصل النهائية الخاصة بالمتجر من قِبل صاحب المتجر.',
      },
    ],
    terms: [
      {
        titleEn: 'Catalog accuracy & pricing',
        titleAr: 'دقة الكتالوج والأسعار',
        bodyEn: 'We strive to keep product descriptions, technical specifications, images, stock levels, and prices accurate. In the event of a typographical or pricing error, the store reserves the right to clarify or cancel the affected item before dispatch.',
        bodyAr: 'نحرص على دقة المواصفات الفنية والصور وحالة التوفر والأسعار المعروضة. وفي حال حدوث خطأ مطبعي أو تسعيري غير مقصود، يحق للمتجر التواصل مع العميل لتوضيح الحالة أو إلغاء البند المتأثر قبل الشحن.',
      },
      {
        titleEn: 'Order acceptance & stock validation',
        titleAr: 'تأكيد الطلبات والتحقق من المخزون',
        bodyEn: 'Placing an order constitutes an offer to purchase subject to final stock verification, payment validation, and delivery zone confirmation. An order is considered confirmed once verified by the store.',
        bodyAr: 'يمثّل إرسال الطلب رغبة في الشراء تخضع للتحقق النهائي من توفر المخزون وصحة الدفع وتغطية منطقة التوصيل، ويُعد الطلب مؤكدًا بعد اعتماده من المتجر.',
      },
      {
        titleEn: 'Accounts & acceptable use',
        titleAr: 'الحسابات والاستخدام النظامي للمتجر',
        bodyEn: 'Customers are responsible for maintaining the confidentiality of their login credentials and providing accurate delivery contact details. Automated scraping, abuse of rate limits, or fraudulent order activity is strictly prohibited.',
        bodyAr: 'يتحمل العميل مسؤولية الحفاظ على سرية بيانات دخوله وتقديم معلومات تواصل وتوصيل صحيحة. ويُحظر أي استخدام غير مشروع للموقع أو محاولة إساءة استخدام الطلبات أو تجاوز حدود الأمان.',
      },
      {
        titleEn: 'Delivery, Cash on Delivery & cancellation',
        titleAr: 'التوصيل والدفع عند الاستلام والإلغاء',
        bodyEn: 'Delivery availability and flat zone fees are shown during checkout before order submission. Where Cash on Delivery (COD) is offered, payment is due upon receipt. Cancellation eligibility depends on the order status and the store’s active fulfilment policy.',
        bodyAr: 'تظهر خيارات التوصيل ورسوم المناطق بوضوح عند إتمام الطلب قبل التأكيد. وفي الطلبات التي تدعم الدفع عند الاستلام (COD)، يُسدّد المبلغ عند الاستلام. وتخضع إمكانية الإلغاء لحالة الطلب وسياسة التجهيز المعتمدة لدى المتجر.',
      },
      {
        titleEn: 'Warranties, liability & policy updates',
        titleAr: 'الضمان وحدود المسؤولية وتحديث الشروط',
        bodyEn: 'Products carry the warranty terms stated on their detail page or manufacturer documentation. Store-specific delivery, return, and privacy policies form an integral part of these terms. The store owner is responsible for confirming any jurisdiction-specific legal disclosures, tax registration details, or final policy amendments.',
        bodyAr: 'تخضع المنتجات لشروط الضمان الموضحة في صفحة كل منتج أو وثائق الشركة المصنّعة، وتُعد سياسات التوصيل والإرجاع والخصوصية جزءًا مكملًا لهذه الشروط والأحكام. ويتولى صاحب المتجر اعتماد أي إفصاحات قانونية أو بيانات ضريبية أو تعديلات خاصة بالاختصاص القضائي المعتمد.',
      },
    ],
  };
  const metaByView: Record<typeof view, {
    eyebrow: string;
    icon: typeof Info;
    asideSummaryAr: string;
    asideSummaryEn: string;
    highlights: Array<{ icon: typeof ShieldCheck; ar: string; en: string }>;
  }> = {
    about: {
      eyebrow: 'ABOUT NEXACORE',
      icon: Info,
      asideSummaryAr: 'منصة متخصصة بأجهزة الكمبيوتر ومكوّناتها وملحقات الألعاب والعمل.',
      asideSummaryEn: 'Your dedicated store for PCs, hardware components, and gaming gear.',
      highlights: [
        { icon: Package, ar: 'مكوّنات أصلية ومواصفات موثّقة', en: 'Verified hardware specifications' },
        { icon: GitCompareArrows, ar: 'أدوات مقارنة سريعة قبل الشراء', en: 'Side-by-side product comparison' },
        { icon: Headphones, ar: 'دعم مباشر لطلباتك واستفساراتك', en: 'Direct store support channels' },
      ],
    },
    'return-policy': {
      eyebrow: 'RETURNS & EXCHANGES',
      icon: RefreshCw,
      asideSummaryAr: 'إجراءات واضحة لطلبات الإرجاع والاستبدال وفحص المنتجات.',
      asideSummaryEn: 'Clear guidelines for return eligibility, inspection, and exchanges.',
      highlights: [
        { icon: PackageCheck, ar: 'الاحتفاظ بالتغليف الأصلي وإثبات الشراء', en: 'Keep original packaging & receipt' },
        { icon: RefreshCw, ar: 'التنسيق المسبق قبل إعادة شحن المنتج', en: 'Confirm instructions before shipping' },
        { icon: ShieldCheck, ar: 'فحص سريع ومعالجة شفافة للطلبات', en: 'Transparent inspection & resolution' },
      ],
    },
    'privacy-policy': {
      eyebrow: 'PRIVACY & DATA PROTECTION',
      icon: LockKeyhole,
      asideSummaryAr: 'التزام كامل بحصر استخدام بياناتك في تنفيذ الطلبات وحماية الحساب.',
      asideSummaryEn: 'Your personal and order details are used strictly for order fulfilment.',
      highlights: [
        { icon: LockKeyhole, ar: 'حماية بيانات الدخول والطلبات', en: 'Protected account & order records' },
        { icon: ShieldCheck, ar: 'معالجة الدفع عبر مزودين معتمدين فقط', en: 'Approved payment providers only' },
        { icon: UserRound, ar: 'التحكم الكامل بمعلومات حسابك', en: 'Request updates after verification' },
      ],
    },
    terms: {
      eyebrow: 'TERMS & CONDITIONS',
      icon: BookOpen,
      asideSummaryAr: 'القواعد المنظّمة لاستخدام المتجر وتأكيد الطلبات والتوفر.',
      asideSummaryEn: 'Guidelines governing storefront browsing, orders, and availability.',
      highlights: [
        { icon: ClipboardList, ar: 'تأكيد الأسعار والمخزون عند إتمام الطلب', en: 'Final confirmation at checkout' },
        { icon: Truck, ar: 'تطبيق شروط التوصيل والاستلام المعروضة', en: 'Store delivery & pickup terms apply' },
        { icon: ShieldCheck, ar: 'استخدام آمن وقانوني لحسابك', en: 'Responsible & lawful account use' },
      ],
    },
  };
  const meta = metaByView[view];
  const PageIcon = meta.icon;
  return (
    <main className="rf-commerce-page mx-auto">
      <StoreBreadcrumbs slug={slug} current={isAr ? page.ar : page.en} onNavigate={onNavigate} />
      <PageHeading eyebrow={meta.eyebrow} title={isAr ? page.ar : page.en} description={isAr ? page.descriptionAr : page.descriptionEn} isAr={isAr} icon={PageIcon} />
      <div className="rf-commerce-information-layout">
        <aside className="rf-commerce-information-aside">
          <img src="/brand/nexacore/logo.svg" alt="NexaCore" />
          <p>{isAr ? meta.asideSummaryAr : meta.asideSummaryEn}</p>
          {meta.highlights.map(item => {
            const HighlightIcon = item.icon;
            return <div key={item.en}><HighlightIcon />{isAr ? item.ar : item.en}</div>;
          })}
          {store?.contactPhone && <div><Phone /><a href={`tel:${store.contactPhone}`} dir="ltr">{store.contactPhone}</a></div>}
          {store?.contactEmail && <div><Mail /><a href={`mailto:${store.contactEmail}`}>{store.contactEmail}</a></div>}
          {store?.publicAddress && <div><MapPin /><span>{store.publicAddress}</span></div>}
        </aside>
        <article className="rf-commerce-information-content">
          {sections[view].map((section, index) => (
            <section key={section.titleEn}>
              <span>0{index + 1}</span>
              <div>
                <h2>{isAr ? section.titleAr : section.titleEn}</h2>
                <p>{isAr ? section.bodyAr : section.bodyEn}</p>
              </div>
            </section>
          ))}
        </article>
      </div>
    </main>
  );
}

export function StoreCommercePages({ slug, store, user, view, entitySlug, onNavigate }: StoreCommercePagesProps) {
  const { isAr, locale } = useAppPreferences();
  if (view === 'categories') return <CategoriesPage slug={slug} isAr={isAr} onNavigate={onNavigate} />;
  if (view === 'brands' || view === 'brand') return <BrandsPage slug={slug} store={store} isAr={isAr} onNavigate={onNavigate} user={user} entitySlug={view === 'brand' ? entitySlug : undefined} />;
  if (view === 'shop' || view === 'category' || view === 'deals' || view === 'new-arrivals') return <ProductArchive slug={slug} store={store} view={view} entitySlug={entitySlug} isAr={isAr} locale={locale} onNavigate={onNavigate} user={user} />;
  if (view === 'compare') return <ComparePage slug={slug} isAr={isAr} locale={locale} onNavigate={onNavigate} />;
  if (view === 'track') return <TrackOrderPage slug={slug} isAr={isAr} onNavigate={onNavigate} />;
  if (view === 'account') return <CustomerAccountView slug={slug} user={user} onNavigate={onNavigate} />;
  return <InformationPage slug={slug} view={view} isAr={isAr} store={store} onNavigate={onNavigate} />;
}
