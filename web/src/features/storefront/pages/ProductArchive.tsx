import { useEffect, useMemo, useRef, useState } from 'react';
import {
  ArrowLeft,
  ArrowRight,
  Check,
  ChevronDown,
  Filter,
  Package,
  Search,
  SlidersHorizontal,
  Tag,
  X,
} from 'lucide-react';
import type {
  AuthenticatedUserDto,
  CatalogCategoryDto,
  CatalogFilterFacetsDto,
  CatalogProductDetailsDto,
  CatalogProductSummaryDto,
  CatalogSort,
  PublicStoreIdentityDto,
  StoreBrandDto,
} from '@/api/contracts';
import type { ApiError } from '@/api/client';
import { customerApi, storePublicApi } from '@/api/endpoints';
import { ApiErrorBanner } from '@/components/shared/ApiErrorBanner';
import { StoreBreadcrumbs } from '@/components/shared/StoreBreadcrumbs';
import { StoreProductCard } from '@/features/storefront/components/StoreProductCard';
import { ProductDetailsDialog } from '@/features/storefront/components/ProductDetailsDialog';
import { Button } from '@/components/ui/button';
import { Input } from '@/components/ui/input';
import { Skeleton } from '@/components/ui/skeleton';
import { formatMoneyAmount, formatNumber } from '@/lib/format';
import { useSavedProducts } from '@/features/storefront/state/saved-products';
import { useCompareProducts } from '@/features/storefront/state/compare-products';
import { addGuestCartItem } from '@/features/cart';
import {
  completeCartAddOperation,
  getCartAddOperationId,
  releaseRejectedCartAddOperation,
} from '@/features/cart/state/cart-add-operation';
import { notifyCartUpdated } from '@/state/store-events';
import { rememberProductImage } from '@/features/catalog';

type FilterKey = 'manufacturer' | 'cpuBrand' | 'gpuBrand' | 'ramCapacity' | 'ramType' | 'ssdCapacity';
type ActiveFilters = Record<FilterKey, string[]>;

const EMPTY_FILTERS: ActiveFilters = {
  manufacturer: [], cpuBrand: [], gpuBrand: [], ramCapacity: [], ramType: [], ssdCapacity: [],
};

function cx(...values: Array<string | false | null | undefined>) {
  return values.filter(Boolean).join(' ');
}

function PageHeading({
  eyebrow, title, description, count, isAr, icon: Icon,
}: {
  eyebrow: string; title: string; description: string; count?: number; isAr: boolean; icon?: typeof Package;
}) {
  return (
    <header className="rf-commerce-heading">
      <div className="rf-commerce-heading__copy">
        <span className="rf-commerce-eyebrow">{eyebrow}</span>
        <h1>{title}</h1>
        <p>{description}</p>
      </div>
      {typeof count === 'number' && (
        <div className="rf-commerce-heading__count">
          {Icon && <Icon className="size-5" aria-hidden="true" />}
          <strong>{formatNumber(count, 'en')}</strong>
          <span>{isAr ? 'عنصر' : 'items'}</span>
        </div>
      )}
    </header>
  );
}

function FilterGroup({
  title, items, selected, onToggle, searchable = false, isAr = false, showBadgeCount = false,
}: {
  title: string;
  items: Array<{ value: string; label: string; count?: number }>;
  selected: string[];
  onToggle: (value: string) => void;
  searchable?: boolean;
  isAr?: boolean;
  showBadgeCount?: boolean;
}) {
  const [expanded, setExpanded] = useState(true);
  const [search, setSearch] = useState('');
  const canSearch = searchable || items.length > 8;
  const visibleItems = canSearch ? items.filter(item => item.label.toLowerCase().includes(search.toLowerCase())) : items;
  if (items.length === 0) return null;
  return (
    <section className="rf-commerce-filter-group">
      <button type="button" className="rf-commerce-filter-group__trigger" onClick={() => setExpanded(value => !value)} aria-expanded={expanded}>
        <span className="rf-commerce-filter-group__title">
          <span>{title}</span>
          {showBadgeCount && <em className="rf-commerce-filter-group__badge">{formatNumber(items.length, 'en')}</em>}
        </span>
        <ChevronDown className={cx('size-4 transition-transform', expanded && 'rotate-180')} />
      </button>
      {expanded && <div className="rf-commerce-filter-group__items">
        {canSearch && <label className="rf-commerce-filter-search"><Search className="size-3.5" /><input value={search} onChange={event => setSearch(event.target.value)} placeholder={isAr ? `ابحث في ${title}…` : `Search ${title.toLowerCase()}…`} /></label>}
        {visibleItems.map(item => (
          <label className="rf-commerce-check" key={item.value}>
            <input type="checkbox" checked={selected.includes(item.value)} onChange={() => onToggle(item.value)} />
            <span className="rf-commerce-check__box"><Check className="size-3" /></span>
            <span className="rf-commerce-check__label">{item.label}</span>
            {typeof item.count === 'number' && <small>{formatNumber(item.count, 'en')}</small>}
          </label>
        ))}
      </div>}
    </section>
  );
}

function storeCurrency(items?: CatalogProductSummaryDto[]) {
  return items?.[0]?.currencyCode ?? 'JOD';
}

export default function ProductArchive({
  slug, store, view, entitySlug, isAr, locale, onNavigate, user,
}: {
  slug: string; store: PublicStoreIdentityDto | null; view: 'shop' | 'category' | 'brand' | 'deals' | 'new-arrivals'; entitySlug?: string;
  isAr: boolean; locale: string; onNavigate: (to: string) => void; user: AuthenticatedUserDto | null;
}) {
  const [categories, setCategories] = useState<CatalogCategoryDto[]>([]);
  const [brands, setBrands] = useState<StoreBrandDto[]>([]);
  const [facets, setFacets] = useState<CatalogFilterFacetsDto | null>(null);
  const [products, setProducts] = useState<{ items: CatalogProductSummaryDto[]; totalCount: number; totalPages: number } | null>(null);
  const [page, setPage] = useState(1);
  const [pageSize, setPageSize] = useState(15);
  const [sort, setSort] = useState<CatalogSort>(view === 'deals' ? 'discount' : view === 'new-arrivals' ? 'newest' : 'random');
  const [randomSeed, setRandomSeed] = useState<number>(() => Math.floor(Math.random() * 1_000_000_000) + 1);
  const nextRandomSeed = () => Math.floor(Math.random() * 1_000_000_000) + 1;
  const [search, setSearch] = useState('');
  const [minPrice, setMinPrice] = useState('');
  const [maxPrice, setMaxPrice] = useState('');
  const [debouncedSearch, setDebouncedSearch] = useState('');
  const [debouncedMinPrice, setDebouncedMinPrice] = useState('');
  const [debouncedMaxPrice, setDebouncedMaxPrice] = useState('');
  const [availability, setAvailability] = useState<'all' | 'in-stock' | 'out-of-stock'>('all');
  const [saleOnly, setSaleOnly] = useState(view === 'deals');
  const [quickViewDetail, setQuickViewDetail] = useState<CatalogProductDetailsDto | null>(null);
  const [quickViewGalleryIndex, setQuickViewGalleryIndex] = useState(0);
  const [quickViewLoading, setQuickViewLoading] = useState(false);
  const [filters, setFilters] = useState<ActiveFilters>(EMPTY_FILTERS);
  const [filtersOpen, setFiltersOpen] = useState(false);
  const [priceExpanded, setPriceExpanded] = useState(true);
  const [availabilityExpanded, setAvailabilityExpanded] = useState(true);
  const [completedLoadKey, setCompletedLoadKey] = useState<string | null>(null);
  const [error, setError] = useState<ApiError | null>(null);
  const [addingId, setAddingId] = useState<string | null>(null);
  const inFlightAddRef = useRef(new Set<string>());
  const [recentlyAddedId, setRecentlyAddedId] = useState<string | null>(null);
  const saved = useSavedProducts(slug, user);
  const compared = useCompareProducts(slug);
  const basePath = `/s/${encodeURIComponent(slug)}`;

  useEffect(() => {
    const timer = window.setTimeout(() => {
      setDebouncedSearch(search);
      setDebouncedMinPrice(minPrice);
      setDebouncedMaxPrice(maxPrice);
    }, 300);
    return () => window.clearTimeout(timer);
  }, [search, minPrice, maxPrice]);

  useEffect(() => {
    const controller = new AbortController();
    Promise.all([
      storePublicApi.getCategories(slug, controller.signal).catch(() => ({ storeName: '', storeSlug: slug, categories: [] })),
      storePublicApi.getBrands(slug, controller.signal).catch(() => []),
      storePublicApi.getCatalogFilters(slug, view === 'category' ? entitySlug : undefined, controller.signal).catch(() => null),
    ]).then(([categoryResult, brandResult, filterResult]) => {
      if (controller.signal.aborted) return;
      setCategories(categoryResult.categories);
      setBrands(brandResult);
      setFacets(filterResult);
    });
    return () => controller.abort();
  }, [slug, view, entitySlug]);

  const query = useMemo(() => {
    const rawMin = debouncedMinPrice.trim() ? Math.max(0, Number(debouncedMinPrice)) : undefined;
    const rawMax = debouncedMaxPrice.trim() ? Math.max(0, Number(debouncedMaxPrice)) : undefined;
    const safeMin = rawMin !== undefined && rawMax !== undefined ? Math.min(rawMin, rawMax) : rawMin;
    const safeMax = rawMin !== undefined && rawMax !== undefined ? Math.max(rawMin, rawMax) : rawMax;
    return {
      page,
      pageSize,
      search: debouncedSearch.trim() || undefined,
      categorySlug: view === 'category' ? entitySlug : undefined,
      brandSlug: view === 'brand' ? entitySlug : undefined,
      onSale: view === 'deals' || saleOnly ? true : undefined,
      sort,
      seed: sort === 'random' ? randomSeed : undefined,
      minPrice: safeMin,
      maxPrice: safeMax,
      inStock: availability === 'all' ? undefined : availability === 'in-stock',
      ...filters,
    };
  }, [page, pageSize, debouncedSearch, view, entitySlug, sort, randomSeed, debouncedMinPrice, debouncedMaxPrice, availability, filters, saleOnly]);
  const queryKey = JSON.stringify(query);
  const loadKey = `${slug}:${queryKey}`;
  const loading = completedLoadKey !== loadKey;

  useEffect(() => {
    const controller = new AbortController();
    storePublicApi.getProducts(slug, query, controller.signal).then(productResult => {
      if (controller.signal.aborted) return;
      setProducts(productResult);
      productResult.items.forEach(product => rememberProductImage(slug, product));
      setError(null);
    }).catch(err => {
      if (!controller.signal.aborted) setError(err as ApiError);
    }).finally(() => {
      if (!controller.signal.aborted) setCompletedLoadKey(loadKey);
    });
    return () => controller.abort();
  }, [slug, queryKey, query, view, entitySlug, loadKey]);

  const derivedBrands = useMemo<StoreBrandDto[]>(() => {
    if (brands.length) return brands;
    const names = [...new Set((products?.items ?? []).map(item => item.brandName).filter((name): name is string => Boolean(name)))];
    return names.map(name => ({ id: name, name, slug: name.toLowerCase().replace(/[^a-z0-9]+/g, '-').replace(/(^-|-$)/g, ''), logoUrl: null, description: null }));
  }, [brands, products]);

  const title = view === 'category'
    ? (categories.find(category => category.slug === entitySlug)?.name ?? entitySlug?.replace(/[-_]+/g, ' ') ?? (isAr ? 'القسم' : 'Category'))
    : view === 'brand'
      ? (derivedBrands.find(brand => brand.slug === entitySlug)?.name ?? entitySlug?.replace(/[-_]+/g, ' ') ?? (isAr ? 'العلامة التجارية' : 'Brand'))
      : view === 'deals' ? (isAr ? 'العروض والأسعار الخاصة' : 'Deals & special prices')
        : view === 'new-arrivals' ? (isAr ? 'وصل حديثاً' : 'New arrivals')
          : (isAr ? 'كل المنتجات' : 'Shop all products');
  const description = view === 'category'
    ? (categories.find(category => category.slug === entitySlug)?.description ?? (isAr ? `تصفح منتجات ${title} واختر ما يناسب احتياجك.` : `Explore ${title} products and find the right fit for your setup.`))
    : view === 'brand'
      ? (derivedBrands.find(brand => brand.slug === entitySlug)?.description ?? (isAr ? `تصفح منتجات ${title} المتاحة في المتجر.` : `Browse available ${title} products in the store.`))
      : view === 'deals' ? (isAr ? 'عروض الأسعار المخفّضة والمنتجات التي تشملها الحملات الحالية.' : 'Special prices and products included in current promotions.')
        : view === 'new-arrivals' ? (isAr ? 'أحدث الإضافات إلى كتالوج المتجر.' : 'The latest additions to the store catalog.')
          : (isAr ? 'استعرض الكتالوج الكامل واستخدم الفلاتر للوصول إلى المنتج المناسب.' : 'Browse the complete catalog and use filters to find the right product.');

  const toggleFilter = (key: FilterKey, value: string) => {
    setPage(1);
    setFilters(current => ({ ...current, [key]: current[key].includes(value) ? current[key].filter(item => item !== value) : [...current[key], value] }));
  };

  const clearFilters = () => {
    setSearch(''); setMinPrice(''); setMaxPrice(''); setAvailability('all'); setFilters(EMPTY_FILTERS); setSaleOnly(view === 'deals'); setSort(view === 'deals' ? 'discount' : view === 'new-arrivals' ? 'newest' : 'popular'); setPage(1); setPageSize(24);
  };
  const hasFilters = Boolean(search || minPrice || maxPrice || availability !== 'all' || saleOnly && view !== 'deals' || Object.values(filters).some(values => values.length));
  const openQuickView = async (productId: string) => {
    setQuickViewLoading(true);
    try { setQuickViewGalleryIndex(0); setQuickViewDetail(await storePublicApi.getProductDetails(slug, productId)); }
    catch (err) { setError(err as ApiError); }
    finally { setQuickViewLoading(false); }
  };

  const addToCart = async (productId: string) => {
    const product = products?.items.find(item => item.id === productId);
    if (product?.hasVariants) {
      onNavigate(`${basePath}/products/${encodeURIComponent(productId)}`);
      return;
    }
    if (inFlightAddRef.current.has(productId)) return;
    inFlightAddRef.current.add(productId);
    if (!user) {
      try {
        if (product) addGuestCartItem(slug, product, 1);
        setRecentlyAddedId(productId);
        window.setTimeout(() => setRecentlyAddedId(current => current === productId ? null : current), 1800);
      } finally { inFlightAddRef.current.delete(productId); }
      return;
    }
    setAddingId(productId);
    const operationLineKey = `${slug}:${user.userId}:${productId}:simple`;
    try {
      await customerApi.addCartItem(slug, { productId, quantity: 1 }, getCartAddOperationId(operationLineKey));
      completeCartAddOperation(operationLineKey);
      notifyCartUpdated(slug);
      setRecentlyAddedId(productId);
      window.setTimeout(() => setRecentlyAddedId(current => current === productId ? null : current), 1800);
    } catch (err) {
      releaseRejectedCartAddOperation(operationLineKey, err);
      setError(err as ApiError);
    } finally {
      setAddingId(null);
      inFlightAddRef.current.delete(productId);
    }
  };

  const brandFilterOptions = facets?.manufacturers?.length
    ? facets.manufacturers
    : derivedBrands.map(brand => ({ value: brand.slug, label: brand.name, count: brand.productCount }));
  const filterGroups: Array<{ key: FilterKey; title: string; items: Array<{ value: string; label: string; count?: number }> }> = [
    { key: 'manufacturer', title: isAr ? 'الشركة المصنّعة' : 'Manufacturers', items: brandFilterOptions },
    { key: 'cpuBrand', title: 'CPU Brand', items: facets?.cpuBrands ?? [] },
    { key: 'gpuBrand', title: 'GPU', items: facets?.gpuBrands ?? [] },
    { key: 'ramCapacity', title: isAr ? 'سعة الذاكرة RAM' : 'RAM Capacity', items: facets?.ramCapacities ?? [] },
    { key: 'ramType', title: 'RAM Type', items: facets?.ramTypes ?? [] },
    { key: 'ssdCapacity', title: 'SSD Capacity', items: facets?.ssdCapacities ?? [] },
  ];

  return (
    <main className="rf-commerce-page mx-auto">
      <StoreBreadcrumbs slug={slug} parent={{ label: isAr ? 'المتجر' : 'Store', href: basePath }} current={title} onNavigate={onNavigate} />
      <PageHeading eyebrow={view === 'deals' ? 'SPECIAL OFFERS' : view === 'new-arrivals' ? 'JUST LANDED' : (isAr ? 'تصفح الكتالوج' : 'EXPLORE THE CATALOG')} title={title} description={description} count={products?.totalCount} isAr={isAr} icon={view === 'deals' ? Tag : Package} />
      {view === 'category' && categories.find(category => category.slug === entitySlug)?.imageUrl && (
        <div className="rf-commerce-category-banner"><img src={categories.find(category => category.slug === entitySlug)?.imageUrl ?? ''} alt="" /><div><span>{isAr ? 'مجموعة مختارة' : 'CURATED DEPARTMENT'}</span><strong>{title}</strong></div></div>
      )}
      {view === 'category' && (
        <>
          <div className="rf-commerce-category-stats">
            <div><strong>{formatNumber(products?.totalCount ?? categories.find(category => category.slug === entitySlug)?.productCount ?? 0, locale)}</strong><span>{isAr ? 'إجمالي المنتجات' : 'Products in category'}</span></div>
            {typeof facets?.inStockCount === 'number' && <div><strong>{formatNumber(facets.inStockCount, locale)}</strong><span>{isAr ? 'متوفر الآن' : 'In stock'}</span></div>}
            {typeof facets?.outOfStockCount === 'number' && <div><strong>{formatNumber(facets.outOfStockCount, locale)}</strong><span>{isAr ? 'غير متوفر' : 'Out of stock'}</span></div>}
            {facets && <div><strong>{formatMoneyAmount(facets.priceRange.min, locale, storeCurrency(products?.items))} – {formatMoneyAmount(facets.priceRange.max, locale, storeCurrency(products?.items))}</strong><span>{isAr ? 'نطاق الأسعار' : 'Price range'}</span></div>}
          </div>
          {derivedBrands.length > 0 && <section className="rf-commerce-category-brands"><div><h2>{isAr ? 'تسوق حسب العلامة التجارية' : 'Shop by brand'}</h2><a href={`${basePath}/brands`} onClick={event => { event.preventDefault(); onNavigate(`${basePath}/brands`); }}>{isAr ? 'كل العلامات' : 'All brands'} <ArrowRight className="size-3.5" /></a></div><div>{derivedBrands.slice(0, 10).map(brand => <button type="button" key={brand.id} onClick={() => onNavigate(`${basePath}/brand/${encodeURIComponent(brand.slug)}`)}>{brand.logoUrl ? <img src={brand.logoUrl} alt="" loading="lazy" /> : <b>{brand.name.slice(0, 1).toUpperCase()}</b>}<span>{brand.name}</span></button>)}</div></section>}
        </>
      )}
      <ApiErrorBanner error={error} />
      <section className="rf-commerce-listing">
        <aside className={cx('rf-commerce-filters', filtersOpen && 'is-open')} aria-label={isAr ? 'فلاتر المنتجات' : 'Product filters'}>
          <div className="rf-commerce-filters__head"><h2><SlidersHorizontal className="size-4" />{isAr ? 'الفلاتر' : 'Filters'}</h2><button type="button" onClick={clearFilters}>{isAr ? 'مسح الكل' : 'Clear all'}</button></div>
          <div className="rf-commerce-price-filter">
            <button type="button" className="rf-commerce-filter-group__trigger" onClick={() => setPriceExpanded(value => !value)} aria-expanded={priceExpanded}>
              <span>{isAr ? 'السعر' : 'FILTER BY PRICE'}</span>
              <ChevronDown className={cx('size-4 transition-transform', priceExpanded && 'rotate-180')} />
            </button>
            {priceExpanded && (() => {
              const rangeMin = Math.floor(facets?.priceRange.min ?? 0);
              const rangeMax = Math.max(rangeMin + 1, Math.ceil(facets?.priceRange.max ?? 1000));
              const parsedMin = minPrice.trim() ? Number(minPrice) : rangeMin;
              const parsedMax = maxPrice.trim() ? Number(maxPrice) : rangeMax;
              const currentMin = Number.isFinite(parsedMin) ? Math.min(Math.max(parsedMin, rangeMin), rangeMax) : rangeMin;
              const currentMax = Number.isFinite(parsedMax) ? Math.max(Math.min(parsedMax, rangeMax), currentMin) : rangeMax;
              const span = Math.max(1, rangeMax - rangeMin);
              const startPct = ((currentMin - rangeMin) / span) * 100;
              const endPct = ((currentMax - rangeMin) / span) * 100;
              return (
                <>
                  <div className="rf-commerce-price-slider" dir={isAr ? 'rtl' : 'ltr'}>
                    <div className="rf-commerce-price-slider__track">
                      <div className="rf-commerce-price-slider__fill" style={{ insetInlineStart: `${startPct}%`, width: `${Math.max(0, endPct - startPct)}%` }} />
                    </div>
                    <input
                      type="range"
                      min={rangeMin}
                      max={rangeMax}
                      step="1"
                      value={currentMin}
                      aria-label={isAr ? 'الحد الأدنى للسعر' : 'Minimum price'}
                      onChange={event => {
                        const next = Math.min(Number(event.target.value), currentMax);
                        setMinPrice(next <= rangeMin ? '' : String(next));
                        setPage(1);
                      }}
                    />
                    <input
                      type="range"
                      min={rangeMin}
                      max={rangeMax}
                      step="1"
                      value={currentMax}
                      aria-label={isAr ? 'الحد الأعلى للسعر' : 'Maximum price'}
                      onChange={event => {
                        const next = Math.max(Number(event.target.value), currentMin);
                        setMaxPrice(next >= rangeMax ? '' : String(next));
                        setPage(1);
                      }}
                    />
                  </div>
                  <div className="rf-commerce-price-filter__inputs">
                    <label>
                      <span>{isAr ? 'من' : 'Min'}</span>
                      <Input
                        type="number"
                        min={rangeMin}
                        max={currentMax}
                        inputMode="decimal"
                        value={minPrice !== '' ? minPrice : (facets ? String(rangeMin) : '')}
                        onChange={event => {
                          const val = event.target.value;
                          if (!val.trim()) { setMinPrice(''); setPage(1); return; }
                          const next = Math.min(Math.max(Number(val), rangeMin), currentMax);
                          setMinPrice(next <= rangeMin ? '' : String(next));
                          setPage(1);
                        }}
                      />
                    </label>
                    <i>–</i>
                    <label>
                      <span>{isAr ? 'إلى' : 'Max'}</span>
                      <Input
                        type="number"
                        min={currentMin}
                        max={rangeMax}
                        inputMode="decimal"
                        value={maxPrice !== '' ? maxPrice : (facets ? String(rangeMax) : '')}
                        onChange={event => {
                          const val = event.target.value;
                          if (!val.trim()) { setMaxPrice(''); setPage(1); return; }
                          const next = Math.max(Math.min(Number(val), rangeMax), currentMin);
                          setMaxPrice(next >= rangeMax ? '' : String(next));
                          setPage(1);
                        }}
                      />
                    </label>
                  </div>
                  {facets && (
                    <div className="rf-commerce-price-filter__selected">
                      <span>{isAr ? 'المختار:' : 'Selected:'}</span>{' '}
                      <strong><bdi dir="ltr">{currentMin} – {currentMax} {storeCurrency(products?.items)}</bdi></strong>
                    </div>
                  )}
                </>
              );
            })()}
          </div>
          <div className="rf-commerce-filter-group">
            <button type="button" className="rf-commerce-filter-group__trigger" onClick={() => setAvailabilityExpanded(value => !value)} aria-expanded={availabilityExpanded}>
              <span>{isAr ? 'التوفر' : 'AVAILABILITY'}</span>
              <ChevronDown className={cx('size-4 transition-transform', availabilityExpanded && 'rotate-180')} />
            </button>
            {availabilityExpanded && (
              <div className="rf-commerce-filter-group__items">
                <label className="rf-commerce-check"><input type="radio" name="availability" checked={availability === 'all'} onChange={() => { setAvailability('all'); setPage(1); }} /><span className="rf-commerce-check__radio" /><span className="rf-commerce-check__label">{isAr ? 'الكل' : 'All products'}</span></label>
                <label className="rf-commerce-check"><input type="radio" name="availability" checked={availability === 'in-stock'} onChange={() => { setAvailability('in-stock'); setPage(1); }} /><span className="rf-commerce-check__radio" /><span className="rf-commerce-check__label">{isAr ? 'متوفر' : 'In Stock'}</span>{typeof facets?.inStockCount === 'number' && <small>{formatNumber(facets.inStockCount, 'en')}</small>}</label>
                <label className="rf-commerce-check"><input type="radio" name="availability" checked={availability === 'out-of-stock'} onChange={() => { setAvailability('out-of-stock'); setPage(1); }} /><span className="rf-commerce-check__radio" /><span className="rf-commerce-check__label">{isAr ? 'غير متوفر' : 'Out of Stock'}</span>{typeof facets?.outOfStockCount === 'number' && <small>{formatNumber(facets.outOfStockCount, 'en')}</small>}</label>
              </div>
            )}
          </div>
          {filterGroups.map(group => <FilterGroup key={group.key} title={group.title} items={group.items} selected={filters[group.key]} onToggle={value => toggleFilter(group.key, value)} searchable={group.key === 'manufacturer'} showBadgeCount={group.key === 'manufacturer'} isAr={isAr} />)}
          <div className="rf-commerce-filter-group"><h3>{isAr ? 'العروض' : 'Promotions'}</h3><label className="rf-commerce-check"><input type="checkbox" checked={view === 'deals' || saleOnly} disabled={view === 'deals'} onChange={event => { setSaleOnly(event.target.checked); setPage(1); }} /><span className="rf-commerce-check__box"><Check className="size-3" /></span><span className="rf-commerce-check__label">{isAr ? 'المنتجات المخفّضة فقط' : 'On sale only'}</span></label></div>
          <div className="rf-commerce-filter-footer"><span>{isAr ? 'الفلاتر تطبق على نتائج الكتالوج' : 'Filters apply to catalog results'}</span><Button size="sm" onClick={() => setFiltersOpen(false)} className="lg:hidden">{isAr ? 'عرض النتائج' : 'Show results'}</Button></div>
        </aside>

        <div className="rf-commerce-results">
          <div className="rf-commerce-toolbar">
            <div className="rf-commerce-toolbar__left"><Button variant="outline" size="sm" className="rf-commerce-filter-toggle lg:hidden" onClick={() => setFiltersOpen(value => !value)}><Filter className="size-4" />{isAr ? 'الفلاتر' : 'Filters'}</Button><span className="rf-commerce-results-count">{products ? (isAr ? `${formatNumber(products.totalCount, locale)} منتج` : `${formatNumber(products.totalCount, locale)} products`) : (isAr ? 'تحميل المنتجات…' : 'Loading products…')}</span></div>
            <div className="rf-commerce-toolbar__controls"><label className="rf-commerce-sort"><span>{isAr ? 'عرض' : 'Show'}</span><select value={pageSize} onChange={event => { setPageSize(Number(event.target.value)); setPage(1); }}>{[10, 15, 20, 25].map(size => <option key={size} value={size}>{size}</option>)}</select><ChevronDown className="size-3.5" /></label><label className="rf-commerce-sort"><span>{isAr ? 'ترتيب حسب' : 'Sort by'}</span><select value={sort} onChange={event => { const next = event.target.value as CatalogSort; setSort(next); if (next === 'random') setRandomSeed(nextRandomSeed()); setPage(1); }}><option value="random">{isAr ? 'عشوائي' : 'Random'}</option><option value="popular">{isAr ? 'الأكثر شعبية' : 'Popularity'}</option><option value="newest">{isAr ? 'الأحدث' : 'Newest'}</option><option value="discount">{isAr ? 'أعلى خصم' : 'Biggest discount'}</option><option value="price_asc">{isAr ? 'السعر: الأقل أولاً' : 'Price: Low to High'}</option><option value="price_desc">{isAr ? 'السعر: الأعلى أولاً' : 'Price: High to Low'}</option><option value="name_asc">A–Z</option><option value="name_desc">Z–A</option></select><ChevronDown className="size-3.5" /></label></div>
          </div>
          <div className="rf-commerce-search-row"><div className="rf-commerce-search-box"><Search className="size-4" /><Input value={search} onChange={event => { setSearch(event.target.value); setPage(1); }} placeholder={isAr ? 'ابحث في هذه النتائج…' : 'Search in these results…'} aria-label={isAr ? 'بحث ضمن النتائج' : 'Search within results'} /></div>{hasFilters && <Button size="sm" variant="ghost" onClick={clearFilters}><X className="size-3.5" />{isAr ? 'مسح الفلاتر' : 'Clear filters'}</Button>}</div>
          {loading ? <div className="rf-product-grid">{Array.from({ length: 8 }, (_, index) => <div key={index} className="rf-commerce-product-skeleton"><Skeleton className="aspect-square w-full" /><div className="space-y-2 p-3"><Skeleton className="h-3 w-1/3" /><Skeleton className="h-4 w-full" /><Skeleton className="h-5 w-1/2" /><Skeleton className="h-9 w-full" /></div></div>)}</div> : !products || products.items.length === 0 ? (
            <div className="rf-commerce-empty"><span><Package className="size-7" /></span><h2>{isAr ? 'لا توجد منتجات مطابقة' : 'No products found'}</h2><p>{isAr ? 'جرّب تغيير خيارات الفلترة أو كلمة البحث.' : 'Try adjusting your filters or search term.'}</p><Button variant="outline" onClick={clearFilters}>{isAr ? 'إعادة ضبط الفلاتر' : 'Reset filters'}</Button></div>
          ) : (
            <div className="rf-product-grid">
              {products.items.map(item => <StoreProductCard key={item.id} item={item} isAr={isAr} locale={locale} isAdding={addingId === item.id} isRecentlyAdded={recentlyAddedId === item.id} isSaved={saved.isSaved(item.id)} onToggleSaved={saved.toggle} onOpenDetails={id => onNavigate(`${basePath}/products/${encodeURIComponent(id)}`)} onQuickView={openQuickView} onOpenPage={id => onNavigate(`${basePath}/products/${encodeURIComponent(id)}`)} productHref={`${basePath}/products/${encodeURIComponent(item.id)}`} isCompared={compared.isCompared(item.id)} onToggleCompare={compared.toggle} onAddToCart={addToCart} newProductBadgeDays={store?.newProductBadgeDays} minDiscountBadgePercent={store?.minDiscountBadgePercent} />)}
            </div>
          )}
          {products && products.totalPages > 1 && <nav className="rf-commerce-pagination" aria-label={isAr ? 'صفحات المنتجات' : 'Product pages'}><Button size="sm" variant="outline" disabled={page <= 1} onClick={() => setPage(value => Math.max(1, value - 1))}><ArrowLeft className="size-4 rtl:rotate-180" />{isAr ? 'السابق' : 'Previous'}</Button><span>{formatNumber(page, locale)} / {formatNumber(products.totalPages, locale)}</span><Button size="sm" variant="outline" disabled={page >= products.totalPages} onClick={() => setPage(value => Math.min(products.totalPages, value + 1))}>{isAr ? 'التالي' : 'Next'}<ArrowRight className="size-4 rtl:rotate-180" /></Button></nav>}
        </div>
      </section>
      {quickViewLoading && <div className="rf-commerce-quick-view-loading" role="status">{isAr ? 'جارٍ تحميل تفاصيل المنتج…' : 'Loading product details…'}</div>}
      <ProductDetailsDialog
        detail={quickViewDetail}
        galleryIndex={quickViewGalleryIndex}
        onGalleryIndexChange={setQuickViewGalleryIndex}
        onClose={() => setQuickViewDetail(null)}
        onAddToCart={addToCart}
        onOpenProduct={productId => onNavigate(`${basePath}/products/${encodeURIComponent(productId)}`)}
        isAdding={Boolean(quickViewDetail && addingId === quickViewDetail.id)}
        isAr={isAr}
        locale={locale}
      />
    </main>
  );
}

