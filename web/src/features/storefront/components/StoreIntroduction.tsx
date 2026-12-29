import { useState } from 'react';
import { ArrowRight } from 'lucide-react';
import type { PublicStoreIdentityDto } from '@/api/contracts';
import { Button } from '@/components/ui/button';
import { formatNumber } from '@/lib/format';

interface StoreIntroductionProps {
  store: PublicStoreIdentityDto;
  isAr: boolean;
  locale: string;
  totalCount?: number;
  onBrowseCatalog?: () => void;
}

/**
 * Vertical-neutral storefront introduction.
 * It uses only merchant-owned identity and public catalog/service data:
 * no default industry, campaign copy, or fabricated product imagery.
 */
export function StoreIntroduction({ store, isAr, locale, totalCount, onBrowseCatalog }: StoreIntroductionProps) {
  const [failedLogoUrl, setFailedLogoUrl] = useState<string | null>(null);
  const showLogo = Boolean(store.logoUrl && failedLogoUrl !== store.logoUrl);
  const storeInitial = store.storeName.trim().slice(0, 1) || 'S';

  return (
    <section aria-label={isAr ? 'مقدمة المتجر' : 'Store introduction'} className="rf-store-hero">
      <div className="rf-store-hero__inner">
        <div className="rf-store-hero__copy" dir={isAr ? 'rtl' : 'ltr'}>
          <span className="rf-store-hero__eyebrow">{isAr ? 'مرحباً بك في متجرنا' : 'WELCOME TO OUR STORE'}</span>
          <h1 className="rf-store-hero__title">
            <bdi dir="auto">{store.storeName}</bdi>
          </h1>
          <p className="rf-store-hero__description">
            {isAr
              ? 'اكتشف التشكيلة المتاحة، وتصفّح الأقسام، واعثر على ما يناسب احتياجاتك.'
              : 'Explore the collection, browse categories, and find what fits your needs.'}
          </p>

          <div className="rf-store-hero__facts" aria-label={isAr ? 'معلومات المتجر' : 'Store information'}>
            {totalCount !== undefined && (
              <span className="rf-store-hero__fact">
                <strong>{formatNumber(totalCount, locale)}</strong>
                <span>{isAr ? 'منتج متاح' : 'products'}</span>
              </span>
            )}
            {store.deliveryEnabled && (
              <span className="rf-store-hero__fact">{isAr ? 'التوصيل متاح' : 'Delivery available'}</span>
            )}
            {store.pickupEnabled && (
              <span className="rf-store-hero__fact">{isAr ? 'الاستلام من المتجر' : 'Store pickup'}</span>
            )}
          </div>

          {onBrowseCatalog && (
            <Button type="button" onClick={onBrowseCatalog} className="rf-store-hero__browse gap-2">
              {isAr ? 'تصفّح المنتجات' : 'Explore products'}
              <ArrowRight className="size-4 rtl:rotate-180" aria-hidden="true" />
            </Button>
          )}
        </div>

        <div className="rf-store-hero__visual" aria-hidden="true">
          {showLogo ? (
            <img
              className="rf-store-hero__logo"
              src={store.logoUrl!}
              alt=""
              width={176}
              height={176}
              decoding="async"
              onError={() => setFailedLogoUrl(store.logoUrl!)}
            />
          ) : (
            <span className="rf-store-hero__monogram">{storeInitial}</span>
          )}
        </div>
      </div>
    </section>
  );
}
