import { Package } from 'lucide-react';
import { formatNumber } from '@/lib/format';

export function PageHeading({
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
