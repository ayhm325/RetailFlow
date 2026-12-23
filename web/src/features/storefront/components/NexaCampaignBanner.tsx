import { ArrowRight, Cpu, Laptop, Monitor, Smartphone } from 'lucide-react';

interface NexaCampaignBannerProps {
  isAr: boolean;
  onBrowseDeals: () => void;
}

export function NexaCampaignBanner({ isAr, onBrowseDeals }: NexaCampaignBannerProps) {
  return (
    <section className="rf-nexa-campaign" aria-label={isAr ? 'حملة عروض المتجر' : 'Store campaign'}>
      <div className="rf-nexa-campaign__content">
        <span className="rf-nexa-campaign__eyebrow">{isAr ? 'اختيارات تقنية تستحق الاكتشاف' : 'CURATED TECH PICKS'}</span>
        <h2><span>NEXA</span> CORE PICKS</h2>
        <p>{isAr ? 'اكتشف اختيارات من أجهزة الألعاب والمكونات والشاشات والملحقات.' : 'Explore selected gaming PCs, components, monitors, and accessories.'}</p>
        <button type="button" onClick={onBrowseDeals}>
          {isAr ? 'اكتشف العروض' : 'Explore offers'} <ArrowRight className="size-4 rtl:rotate-180" aria-hidden="true" />
        </button>
      </div>
      <div className="rf-nexa-campaign__products" aria-hidden="true">
        <div className="rf-nexa-campaign__product rf-nexa-campaign__product--monitor"><Monitor /></div>
        <div className="rf-nexa-campaign__product rf-nexa-campaign__product--cpu"><Cpu /></div>
        <div className="rf-nexa-campaign__product rf-nexa-campaign__product--laptop"><Laptop /></div>
        <div className="rf-nexa-campaign__product rf-nexa-campaign__product--phone"><Smartphone /></div>
        <span className="rf-nexa-campaign__glow" />
      </div>
      <div className="rf-nexa-campaign__edge" />
    </section>
  );
}
