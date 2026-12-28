import type { CSSProperties, MouseEvent } from 'react';
import { motion, useReducedMotion } from 'motion/react';
import { ArrowUpRight, Edit3, Package, Trash2 } from 'lucide-react';
import type { MerchantBrandDto } from '@/api/contracts';
import { formatNumber } from '@/lib/format';

function brandHue(value: string) {
  let hash = 0;
  for (let i = 0; i < value.length; i += 1) hash = (hash * 31 + value.charCodeAt(i)) >>> 0;
  return hash % 360;
}

function brandInitials(value: string) {
  const parts = value.trim().split(/\s+/).filter(Boolean);
  const letters = parts.length > 1 ? parts[0][0] + parts[1][0] : value.trim().slice(0, 2);
  return letters.toUpperCase();
}

function trackSpotlight(event: MouseEvent<HTMLElement>) {
  const rect = event.currentTarget.getBoundingClientRect();
  event.currentTarget.style.setProperty('--rf-brand-mx', `${event.clientX - rect.left}px`);
  event.currentTarget.style.setProperty('--rf-brand-my', `${event.clientY - rect.top}px`);
}

type MerchantBrandCardProps = {
  brand: MerchantBrandDto;
  index: number;
  maxProductCount: number;
  isAr: boolean;
  locale: string;
  onEdit: () => void;
  onDelete: () => void;
  onOpenProducts?: () => void;
};

export function MerchantBrandCard({
  brand, index, maxProductCount, isAr, locale, onEdit, onDelete, onOpenProducts,
}: MerchantBrandCardProps) {
  const reduceMotion = useReducedMotion();
  const productCount = brand.productCount ?? 0;
  const productCountLabel = isAr
    ? `${formatNumber(productCount, locale)} منتج`
    : `${formatNumber(productCount, locale)} products`;
  const share = maxProductCount > 0 ? Math.max(productCount > 0 ? 6 : 0, (productCount / maxProductCount) * 100) : 0;
  const style = { '--rf-brand-hue': brandHue(brand.slug || brand.name) } as CSSProperties;

  const countContent = (
    <>
      <Package className="size-3.5 shrink-0" aria-hidden="true" />
      <span>{productCountLabel}</span>
      {onOpenProducts && <ArrowUpRight className="rf-brand-card__count-arrow size-3 shrink-0" aria-hidden="true" />}
    </>
  );

  return (
    <motion.article
      className={`rf-brand-card group${brand.isActive ? '' : ' is-inactive'}`}
      style={style}
      onMouseMove={trackSpotlight}
      initial={reduceMotion ? false : { opacity: 0, y: 14 }}
      animate={{ opacity: 1, y: 0 }}
      transition={{ duration: 0.35, delay: reduceMotion ? 0 : Math.min(index, 12) * 0.035, ease: [0.22, 1, 0.36, 1] }}
    >
      <span className="rf-brand-card__spotlight" aria-hidden="true" />

      <div className="rf-brand-card__top">
        <div className="rf-brand-card__logo">
          {brand.logoUrl ? (
            <img src={brand.logoUrl} alt="" width={56} height={56} loading="lazy" decoding="async" />
          ) : (
            <span className="rf-brand-card__monogram" aria-hidden="true">{brandInitials(brand.name)}</span>
          )}
        </div>

        <div className="rf-brand-card__meta">
          <div className="rf-brand-card__title-row">
            <strong className="rf-brand-card__name">{brand.name}</strong>
            <div className="rf-brand-card__actions">
              <button type="button" className="rf-brand-card__action" aria-label={isAr ? `تعديل ${brand.name}` : `Edit ${brand.name}`} onClick={onEdit}>
                <Edit3 className="size-3.5" aria-hidden="true" />
              </button>
              <button type="button" className="rf-brand-card__action rf-brand-card__action--danger" aria-label={isAr ? `حذف ${brand.name}` : `Delete ${brand.name}`} onClick={onDelete}>
                <Trash2 className="size-3.5" aria-hidden="true" />
              </button>
            </div>
          </div>
          <p className="rf-brand-card__slug"><bdi dir="ltr">/{brand.slug}</bdi></p>
          <span className={`rf-brand-card__status${brand.isActive ? ' is-active' : ''}`}>
            <span className="rf-brand-card__status-dot" aria-hidden="true" />
            {brand.isActive ? (isAr ? 'نشطة' : 'Active') : isAr ? 'معطلة' : 'Inactive'}
          </span>
        </div>
      </div>

      <p className="rf-brand-card__description">
        {brand.description || (isAr ? 'لا يوجد وصف' : 'No description')}
      </p>

      <div className="rf-brand-card__footer">
        <div className="rf-brand-card__meter" aria-hidden="true">
          <span style={{ inlineSize: `${share}%` }} />
        </div>
        <div className="rf-brand-card__footer-row">
          <span className="rf-brand-card__order">
            {isAr ? 'الترتيب:' : 'Order:'}{' '}
            <strong>{formatNumber(brand.sortOrder, locale)}</strong>
          </span>
          {onOpenProducts ? (
            <button type="button" className={`rf-brand-card__count${productCount > 0 ? ' has-products' : ''}`} onClick={onOpenProducts}>
              {countContent}
            </button>
          ) : (
            <span className={`rf-brand-card__count${productCount > 0 ? ' has-products' : ''}`}>{countContent}</span>
          )}
        </div>
      </div>
    </motion.article>
  );
}
