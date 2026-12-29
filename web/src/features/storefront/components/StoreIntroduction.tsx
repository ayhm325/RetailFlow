import { useState } from 'react';
import { ArrowRight } from 'lucide-react';
import type { PublicStoreIdentityDto } from '@/api/contracts';
import { Button } from '@/components/ui/button';

interface StoreIntroductionProps {
  store: PublicStoreIdentityDto;
  isAr: boolean;
  locale: string;
  totalCount?: number;
  onBrowseCatalog?: () => void;
}

/**
 * Generic, vertical-neutral storefront hero driven strictly by the resolved
 * store identity (`store.storeName` and optional `store.logoUrl`).
 */
export function StoreIntroduction({ store, isAr, onBrowseCatalog }: StoreIntroductionProps) {
  const [failedLogoUrl, setFailedLogoUrl] = useState<string | null>(null);
  const showLogo = Boolean(store.logoUrl && failedLogoUrl !== store.logoUrl);

  return (
    <section aria-label={isAr ? 'مقدمة المتجر' : 'Store introduction'} className="rf-store-hero">
      <div className="h-1 w-full bg-primary" aria-hidden="true" />
      <div className="rf-store-hero__inner">
        <div className="rf-store-hero__copy" dir={isAr ? 'rtl' : 'ltr'}>
          <span className="rf-store-hero__eyebrow">{isAr ? 'تسوّق من المتجر' : 'SHOP THIS STORE'}</span>
          <h1 className="rf-store-hero__title">
            <bdi dir="auto">{store.storeName}</bdi>
          </h1>
          <p className="rf-store-hero__description">
            {isAr
              ? 'اكتشف المنتجات والأقسام والعروض المتوفرة واختر ما يناسبك.'
              : 'Discover products, categories, and offers available in this store.'}
          </p>
          {onBrowseCatalog && (
            <Button type="button" onClick={onBrowseCatalog} className="rf-store-hero__browse gap-2">
              {isAr ? 'تسوّق الآن' : 'Shop now'}
              <ArrowRight className="size-4 rtl:rotate-180" aria-hidden="true" />
            </Button>
          )}
        </div>
        <div className="rf-store-hero__visual">
          {showLogo && (
            <img
              src={store.logoUrl!}
              alt={store.storeName}
              onError={() => setFailedLogoUrl(store.logoUrl!)}
            />
          )}
        </div>
      </div>
    </section>
  );
}
