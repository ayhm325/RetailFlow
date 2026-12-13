import { useState } from 'react';
import { ArrowLeftRight, Check, GitCompareArrows, X } from 'lucide-react';
import type { CatalogProductSummaryDto } from '@/api/contracts';
import { Badge } from '@/components/ui/badge';
import { Button } from '@/components/ui/button';
import {
  Dialog,
  DialogContent,
  DialogDescription,
  DialogHeader,
  DialogTitle,
} from '@/components/ui/dialog';
import { formatMoneyAmount } from '@/lib/format';

interface ProductCompareBarProps {
  items: CatalogProductSummaryDto[];
  isAr: boolean;
  locale: string;
  onRemove: (productId: string) => void;
  onClear: () => void;
}

export function ProductCompareBar({ items, isAr, locale, onRemove, onClear }: ProductCompareBarProps) {
  const [open, setOpen] = useState(false);

  if (items.length === 0) return null;

  return (
    <>
      <aside className="rf-compare-bar" aria-label={isAr ? 'مقارنة المنتجات' : 'Product comparison'}>
        <div className="rf-compare-bar__summary">
          <span className="rf-compare-bar__icon"><GitCompareArrows className="size-5" aria-hidden="true" /></span>
          <div>
            <strong>{isAr ? 'مقارنة المنتجات' : 'Compare products'}</strong>
            <small>{isAr ? `${items.length} من 4 منتجات محددة` : `${items.length} of 4 products selected`}</small>
          </div>
        </div>
        <div className="rf-compare-bar__items">
          {items.map(item => (
            <span className="rf-compare-chip" key={item.id}>
              <span>{item.name}</span>
              <button type="button" onClick={() => onRemove(item.id)} aria-label={isAr ? `إزالة ${item.name} من المقارنة` : `Remove ${item.name} from comparison`}><X className="size-3.5" /></button>
            </span>
          ))}
        </div>
        <div className="rf-compare-bar__actions">
          <Button size="sm" variant="ghost" onClick={onClear}>{isAr ? 'مسح' : 'Clear'}</Button>
          <Button size="sm" disabled={items.length < 2} onClick={() => setOpen(true)} className="gap-2">
            <ArrowLeftRight className="size-4" aria-hidden="true" />
            {isAr ? 'قارن الآن' : 'Compare now'}
          </Button>
        </div>
      </aside>

      <Dialog open={open} onOpenChange={setOpen}>
        <DialogContent className="rf-compare-dialog sm:max-w-5xl">
          <DialogHeader>
            <DialogTitle>{isAr ? 'مقارنة المنتجات' : 'Compare products'}</DialogTitle>
            <DialogDescription>
              {isAr
                ? 'تعرض المقارنة المعلومات المتاحة حاليًا في كتالوج المتجر.'
                : 'This comparison uses the product information currently available in the store catalog.'}
            </DialogDescription>
          </DialogHeader>
          <div className="rf-compare-table-wrap">
            <table className="rf-compare-table">
              <thead>
                <tr>
                  <th scope="col">{isAr ? 'الخاصية' : 'Feature'}</th>
                  {items.map(item => (
                    <th scope="col" key={item.id}>
                      <div className="rf-compare-table__product">
                        <span>{item.name}</span>
                        <button type="button" onClick={() => onRemove(item.id)} aria-label={isAr ? `إزالة ${item.name}` : `Remove ${item.name}`}><X className="size-3.5" /></button>
                      </div>
                    </th>
                  ))}
                </tr>
              </thead>
              <tbody>
                <tr>
                  <th scope="row">{isAr ? 'القسم' : 'Category'}</th>
                  {items.map(item => <td key={item.id}>{item.categoryName}</td>)}
                </tr>
                <tr>
                  <th scope="row">{isAr ? 'السعر' : 'Price'}</th>
                  {items.map(item => (
                    <td key={item.id} className="font-bold tabular-nums">
                      {formatMoneyAmount(item.price, locale, item.currencyCode)} <bdi dir="ltr">{item.currencyCode}</bdi>
                    </td>
                  ))}
                </tr>
                <tr>
                  <th scope="row">{isAr ? 'التوفر' : 'Availability'}</th>
                  {items.map(item => (
                    <td key={item.id}>
                      <Badge variant={item.isAvailable ? 'success' : 'warning'} className="gap-1">
                        {item.isAvailable ? <Check className="size-3" /> : <X className="size-3" />}
                        {item.isAvailable ? (isAr ? 'متوفر' : 'In stock') : (isAr ? 'غير متوفر' : 'Out of stock')}
                      </Badge>
                    </td>
                  ))}
                </tr>
              </tbody>
            </table>
          </div>
          <p className="rf-compare-note">
            {isAr
              ? 'المقارنة التقنية التفصيلية (المعالج، الذاكرة، السعة، المنافذ وغيرها) تحتاج حقول مواصفات منظمة في بيانات المنتج.'
              : 'Detailed technical comparison (CPU, memory, storage, ports, and more) requires structured specification fields in the product data.'}
          </p>
        </DialogContent>
      </Dialog>
    </>
  );
}

