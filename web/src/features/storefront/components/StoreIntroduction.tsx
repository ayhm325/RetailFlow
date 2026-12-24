import { useState } from 'react';
import { ArrowRight, ChevronLeft, ChevronRight } from 'lucide-react';
import type { PublicStoreIdentityDto } from '@/api/contracts';
import { Button } from '@/components/ui/button';
import { isNexaCoreStore } from '@/lib/store-brand';

interface StoreIntroductionProps {
  store: PublicStoreIdentityDto;
  isAr: boolean;
  locale: string;
  totalCount?: number;
  onBrowseCatalog?: () => void;
}

const nexaSlides = [
  {
    image: '/images/nexacore/hero-banner.webp',
    eyebrow: { ar: 'أجهزة ومكوّنات وملحقات', en: 'PC COMPONENTS & ACCESSORIES' },
    title: { ar: 'ارتقِ بتجربتك التقنية مع', en: 'Build a better setup with' },
    description: {
      ar: 'اكتشف أجهزة الكمبيوتر ومكوّناتها وملحقات الألعاب والعمل، واختر ما يناسب استخدامك.',
      en: 'Explore computers, components, and gaming or work accessories for your setup.',
    },
  },
  {
    image: '/images/nexacore/hero-monitors.webp',
    eyebrow: { ar: 'الشاشات وأجهزة العرض', en: 'MONITORS & DISPLAYS' },
    title: { ar: 'صورة أوضح. تجربة أقوى.', en: 'See every detail.' },
    description: {
      ar: 'اكتشف شاشات الألعاب والعمل بمقاسات وتقنيات تناسب إعدادك.',
      en: 'Explore monitors for gaming and work, with sizes and features for your setup.',
    },
  },
  {
    image: '/images/nexacore/hero-gaming.webp',
    eyebrow: { ar: 'أجهزة الألعاب والتجميعات', en: 'GAMING SYSTEMS & GEAR' },
    title: { ar: 'جهّز منصتك للجيل القادم', en: 'Prepare your next setup.' },
    description: {
      ar: 'تسوّق التجميعات ومكوّنات الأداء وملحقات الألعاب في مكان واحد.',
      en: 'Shop gaming systems, performance components, and accessories in one place.',
    },
  },
];

export function StoreIntroduction({ store, isAr, onBrowseCatalog }: StoreIntroductionProps) {
  const [failedLogoUrl, setFailedLogoUrl] = useState<string | null>(null);
  const [activeSlide, setActiveSlide] = useState(0);
  const showLogo = Boolean(store.logoUrl && failedLogoUrl !== store.logoUrl);
  const isNexaCore = isNexaCoreStore(store, store.storeSlug);

  if (isNexaCore) {
    const slide = nexaSlides[activeSlide];
    const moveSlide = (direction: -1 | 1) => {
      setActiveSlide(current => (current + direction + nexaSlides.length) % nexaSlides.length);
    };

    return (
      <section className="rf-nexa-hero" aria-label={isAr ? 'واجهة المتجر' : 'Storefront hero'}>
        <img key={slide.image} className="rf-nexa-hero__background" src={slide.image} alt="" fetchPriority="high" decoding="async" />
        <div className="rf-nexa-hero__inner">
          <div className="rf-nexa-hero__copy" key={activeSlide} dir={isAr ? 'rtl' : 'ltr'}>
            <span className="rf-nexa-hero__eyebrow">{isAr ? slide.eyebrow.ar : slide.eyebrow.en}</span>
            <h1
              className="rf-nexa-hero__title"
              aria-label={`${isAr ? slide.title.ar : slide.title.en} ${store.storeName}`}
            >
              {isAr ? slide.title.ar : slide.title.en}{' '}
              <br />
              <bdi>{store.storeName}</bdi>
            </h1>
            <p className="rf-nexa-hero__description">{isAr ? slide.description.ar : slide.description.en}</p>
            {onBrowseCatalog && (
              <Button type="button" onClick={onBrowseCatalog} className="rf-nexa-hero__browse gap-2">
                {isAr ? 'تسوّق الآن' : 'Shop now'}
                <ArrowRight className="size-4 rtl:rotate-180" aria-hidden="true" />
              </Button>
            )}
          </div>

          <button type="button" className="rf-nexa-hero__arrow rf-nexa-hero__arrow--previous" onClick={() => moveSlide(-1)} aria-label={isAr ? 'الشريحة السابقة' : 'Previous slide'}>
            <ChevronLeft className="size-5 rtl:rotate-180" aria-hidden="true" />
          </button>
          <button type="button" className="rf-nexa-hero__arrow rf-nexa-hero__arrow--next" onClick={() => moveSlide(1)} aria-label={isAr ? 'الشريحة التالية' : 'Next slide'}>
            <ChevronRight className="size-5 rtl:rotate-180" aria-hidden="true" />
          </button>
          <div className="rf-nexa-hero__pagination" aria-label={isAr ? 'شرائح الواجهة' : 'Hero slides'}>
            {nexaSlides.map((item, index) => (
              <button
                key={item.eyebrow.en}
                type="button"
                className={index === activeSlide ? 'is-active' : ''}
                aria-label={isAr ? `الشريحة ${index + 1}` : `Slide ${index + 1}`}
                aria-pressed={index === activeSlide}
                onClick={() => setActiveSlide(index)}
              />
            ))}
          </div>
        </div>
      </section>
    );
  }

  return (
    <section aria-label={isAr ? 'مقدمة المتجر' : 'Store introduction'} className="rf-store-hero">
      <div className="h-1 w-full bg-primary" aria-hidden="true" />
      <div className="rf-store-hero__inner">
        <div className="rf-store-hero__copy" dir={isAr ? 'rtl' : 'ltr'}>
          <span className="rf-store-hero__eyebrow">{isAr ? 'تسوّق من المتجر' : 'SHOP THIS STORE'}</span>
          <h1 className="rf-store-hero__title"><bdi dir="auto">{store.storeName}</bdi></h1>
          <p className="rf-store-hero__description">{isAr ? 'اكتشف المنتجات واختر ما يناسبك.' : 'Discover products and find what works for you.'}</p>
          {onBrowseCatalog && <Button type="button" onClick={onBrowseCatalog} className="rf-store-hero__browse gap-2">{isAr ? 'تسوّق الآن' : 'Shop now'}<ArrowRight className="size-4 rtl:rotate-180" aria-hidden="true" /></Button>}
        </div>
        <div className="rf-store-hero__visual">
          {showLogo && <img src={store.logoUrl!} alt={store.storeName} onError={() => setFailedLogoUrl(store.logoUrl!)} />}
        </div>
      </div>
    </section>
  );
}
