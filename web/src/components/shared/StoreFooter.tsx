import { ArrowUp, Mail, MapPin, PackageSearch, Phone, ShieldCheck, Store, Tag, Truck } from 'lucide-react';
import { useEffect, useState } from 'react';
import type { MouseEvent } from 'react';
import type { CatalogCategoryDto, PublicStoreIdentityDto } from '@/api/contracts';
import { storePublicApi } from '@/api/endpoints';
import { shouldHandleSpaNavigation } from '@/lib/navigation';
import { useAppPreferences } from '@/lib/app-preferences';
import { isNexaCoreStore } from '@/lib/store-brand';
import { getMotionSafeScrollBehavior } from '@/lib/motion';

interface StoreFooterProps {
  slug: string;
  store?: PublicStoreIdentityDto | null;
  onNavigate: (to: string) => void;
}

export function StoreFooter({ slug, store, onNavigate }: StoreFooterProps) {
  const { isAr } = useAppPreferences();
  const basePath = `/s/${encodeURIComponent(slug)}`;
  const currentYear = new Date().getFullYear();
  const isNexaCore = isNexaCoreStore(store, slug);
  const [categories, setCategories] = useState<CatalogCategoryDto[]>([]);

  useEffect(() => {
    const controller = new AbortController();
    storePublicApi.getCategories(slug, controller.signal)
      .then(result => {
        if (!controller.signal.aborted) setCategories([...result.categories].sort((a, b) => a.sortOrder - b.sortOrder));
      })
      .catch(() => {
        if (!controller.signal.aborted) setCategories([]);
      });
    return () => controller.abort();
  }, [slug]);


  const localLink = (to: string) => (event: MouseEvent<HTMLAnchorElement>) => {
    if (!shouldHandleSpaNavigation(event)) return;
    event.preventDefault();
    onNavigate(to);
    window.scrollTo({ top: 0, behavior: 'auto' });
  };

  return (
    <footer className={`rf-store-footer ${isNexaCore ? "rf-store-footer--nexacore" : ""}`}>
      <div className="rf-store-footer__topline" />
      <div className={`mx-auto max-w-[90rem] px-4 sm:px-6 ${isNexaCore ? "py-6 lg:py-7" : "py-10 lg:py-14"}`}>
        <div className={`rf-footer-grid rf-footer-grid--complete grid gap-7 sm:grid-cols-2 lg:gap-8`}>
          <section className="rf-footer-intro space-y-4">
            <a href={basePath} onClick={localLink(basePath)} className="rf-footer-brand">
              <span className="rf-footer-brand__mark">{isNexaCore ? <img src="/brand/nexacore/logo-compact.svg" alt="" /> : <Store className="size-5" />}</span>
              <span><bdi dir="auto">{store?.storeName ?? 'RetailFlow'}</bdi><small>{isNexaCore ? (isAr ? 'كل ما يحتاجه عالمك التقني' : 'YOUR TECH. OUR CORE.') : (isAr ? 'المتجر الإلكتروني' : 'ONLINE STORE')}</small></span>
            </a>
            <p className="max-w-sm text-sm leading-7 text-[var(--sidebar-muted)]">
              {isAr
                ? 'اكتشف منتجاتك التقنية، قارن المواصفات، واحفظ اختياراتك وأكمل طلبك بسهولة.'
                : 'Discover your next tech upgrade, compare product specifications, save your picks, and complete your order with ease.'}
            </p>
            <div className="rf-footer-contact-badges">
              {store?.deliveryEnabled && <span><Truck className="size-3.5" />{isAr ? 'خيارات توصيل' : 'Delivery options'}</span>}
              {store?.pickupEnabled && <span><Store className="size-3.5" />{isAr ? 'استلام متاح' : 'Pickup available'}</span>}
              <span><ShieldCheck className="size-3.5" />{isAr ? 'تسوق آمن' : 'Secure shopping'}</span>
            </div>
          </section>

          <nav aria-label={isAr ? 'روابط المتجر' : 'Shop links'} className="space-y-4">
            <h2 className="rf-store-footer__heading">{isAr ? 'تسوق' : 'Shop'}</h2>
            <ul className="rf-store-footer__links">
              <li><a href={`${basePath}/shop`} onClick={localLink(`${basePath}/shop`)}>{isAr ? 'كل المنتجات' : 'Shop all products'}</a></li>
              <li><a href={`${basePath}/categories`} onClick={localLink(`${basePath}/categories`)}>{isAr ? 'الأقسام' : 'Categories'}</a></li>
              <li><a href={`${basePath}/brands`} onClick={localLink(`${basePath}/brands`)}>{isAr ? 'العلامات التجارية' : 'Brands'}</a></li>
              <li><a href={`${basePath}/deals`} onClick={localLink(`${basePath}/deals`)}>{isAr ? 'العروض' : 'Best offers'}</a></li>
              <li><a href={`${basePath}/new-arrivals`} onClick={localLink(`${basePath}/new-arrivals`)}>{isAr ? 'وصل حديثاً' : 'New arrivals'}</a></li>
            </ul>
          </nav>

          <nav aria-label={isAr ? 'الأقسام' : 'Categories'} className="space-y-4">
            <h2 className="rf-store-footer__heading">{isAr ? 'الأقسام' : 'Categories'}</h2>
            <ul className="rf-store-footer__links">
              {categories.slice(0, 7).map(category => {
                const target = `${basePath}/category/${encodeURIComponent(category.slug)}`;
                return <li key={category.id}><a href={target} onClick={localLink(target)}>{isAr ? category.nameAr || category.name : category.name}</a></li>;
              })}
              {categories.length === 0 && <li><a href={`${basePath}/categories`} onClick={localLink(`${basePath}/categories`)}>{isAr ? 'عرض جميع الأقسام' : 'Browse categories'}</a></li>}
            </ul>
          </nav>

          <nav aria-label={isAr ? 'خدمة العملاء' : 'Customer care'} className="space-y-4">
            <h2 className="rf-store-footer__heading">{isAr ? 'خدمة العملاء' : 'Customer care'}</h2>
            <ul className="rf-store-footer__links">
              <li><a href={`${basePath}/account`} onClick={localLink(`${basePath}/account`)}>{isAr ? 'حسابي' : 'My account'}</a></li>
              <li><a href={`${basePath}/saved`} onClick={localLink(`${basePath}/saved`)}>{isAr ? 'قائمة المفضلة' : 'Wishlist'}</a></li>
              <li><a href={`${basePath}/compare`} onClick={localLink(`${basePath}/compare`)}>{isAr ? 'مقارنة المنتجات' : 'Compare products'}</a></li>
              <li><a href={`${basePath}/cart`} onClick={localLink(`${basePath}/cart`)}>{isAr ? 'سلة التسوق' : 'Shopping cart'}</a></li>
              <li><a href={`${basePath}/checkout`} onClick={localLink(`${basePath}/checkout`)}>{isAr ? 'إتمام الطلب' : 'Checkout'}</a></li>
              <li><a href={`${basePath}/track`} onClick={localLink(`${basePath}/track`)}>{isAr ? 'تتبع الطلب' : 'Order tracking'}</a></li>
            </ul>
          </nav>

          <nav aria-label={isAr ? 'معلومات المتجر' : 'Information'} className="space-y-4">
            <h2 className="rf-store-footer__heading">{isAr ? 'معلومات' : 'Information'}</h2>
            <ul className="rf-store-footer__links">
              <li><a href={`${basePath}/about`} onClick={localLink(`${basePath}/about`)}>{isAr ? 'من نحن' : 'About us'}</a></li>
              <li><a href={`${basePath}/return-policy`} onClick={localLink(`${basePath}/return-policy`)}>{isAr ? 'سياسة الإرجاع' : 'Return policy'}</a></li>
              <li><a href={`${basePath}/privacy-policy`} onClick={localLink(`${basePath}/privacy-policy`)}>{isAr ? 'سياسة الخصوصية' : 'Privacy policy'}</a></li>
              <li><a href={`${basePath}/terms`} onClick={localLink(`${basePath}/terms`)}>{isAr ? 'الشروط والأحكام' : 'Terms & conditions'}</a></li>
            </ul>
          </nav>

          <section className="space-y-4">
            <h2 className="rf-store-footer__heading">{isAr ? 'تواصل معنا' : 'Contact us'}</h2>
            <ul className="rf-footer-contact">
              {store?.contactPhone && <li><Phone className="size-4" /><a href={`tel:${store.contactPhone}`} dir="ltr">{store.contactPhone}</a></li>}
              {store?.contactEmail && <li><Mail className="size-4" /><a href={`mailto:${store.contactEmail}`}>{store.contactEmail}</a></li>}
              {store?.publicAddress && <li><MapPin className="size-4 shrink-0" /><span>{store.publicAddress}</span></li>}
              {!store?.contactPhone && !store?.contactEmail && !store?.publicAddress && (
                <li className="text-sm text-[var(--sidebar-muted)]">{isAr ? 'بيانات التواصل غير متاحة حالياً.' : 'Contact details are not available yet.'}</li>
              )}
            </ul>
            <div className="rf-footer-explore-shortcuts">
              <a href={`${basePath}/categories`} onClick={localLink(`${basePath}/categories`)}><PackageSearch className="size-4" />{isAr ? 'تصفح الأقسام' : 'Browse departments'}</a>
              <a href={`${basePath}/deals`} onClick={localLink(`${basePath}/deals`)}><Tag className="size-4" />{isAr ? 'اكتشف العروض' : 'Explore offers'}</a>
            </div>
          </section>
        </div>

        <div className={`rf-store-footer__bottom ${isNexaCore ? "mt-6" : "mt-10"} flex flex-col gap-4 pt-5 sm:flex-row sm:items-center sm:justify-between`}>
          <p>© {currentYear} <bdi dir="auto">{store?.storeName ?? 'RetailFlow'}</bdi>. {isAr ? 'جميع الحقوق محفوظة.' : 'All rights reserved.'}</p>
          <div className="flex items-center justify-between gap-4 sm:justify-end">
            <span>{isAr ? 'مدعوم بواسطة' : 'Powered by'} <b className="text-[var(--specular-rim)]">RetailFlow</b></span>
            <button type="button" onClick={() => window.scrollTo({ top: 0, behavior: getMotionSafeScrollBehavior() })} className="rf-footer-top" aria-label={isAr ? 'العودة إلى الأعلى' : 'Back to top'}><ArrowUp className="size-4" /></button>
          </div>
        </div>
      </div>
    </footer>
  );
}
