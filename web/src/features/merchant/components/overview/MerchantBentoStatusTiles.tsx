import { ArrowUpRight, Boxes } from 'lucide-react';
import { Button } from '@/components/ui/button';
import { formatNumber } from '@/lib/format';

export function MerchantBentoInventoryTile({
  onHand,
  reserved,
  available,
  outOfStock,
  lowStock,
  locale,
  isAr,
  onOpenCatalog,
  onOpenOutOfStock,
  onOpenLowStock,
}: {
  onHand: number;
  reserved: number;
  available: number;
  outOfStock: number;
  lowStock: number;
  locale: string;
  isAr: boolean;
  onOpenCatalog: () => void;
  onOpenOutOfStock: () => void;
  onOpenLowStock: () => void;
}) {
  const total = Math.max(onHand, reserved + available);
  const reservedPct = total > 0 ? (reserved / total) * 100 : 0;
  const availablePct = total > 0 ? (available / total) * 100 : 0;

  const stats = [
    { key: 'on-hand', label: isAr ? 'الفعلي' : 'On Hand', value: onHand, tone: 'ink' },
    { key: 'reserved', label: isAr ? 'المحجوز' : 'Reserved', value: reserved, tone: 'warning' },
    { key: 'available', label: isAr ? 'المتاح' : 'Available', value: available, tone: 'primary' },
  ] as const;

  return (
    <div className="flex h-full flex-col justify-between gap-2.5 text-start">
      <div className="flex items-center justify-between gap-2">
        <h2 className="flex items-center gap-2 text-[15px] font-semibold text-foreground">
          <Boxes className="size-4 text-[var(--merchant-accent-gold)]" aria-hidden="true" />
          <span>{isAr ? 'تنبيهات وحالة المخزون' : 'Inventory Alerts & Stock'}</span>
        </h2>
        <Button
          type="button"
          size="sm"
          variant="ghost"
          className="h-6 px-2 text-xs text-[var(--merchant-primary)]"
          onClick={onOpenCatalog}
        >
          <span>{isAr ? 'الكتالوج' : 'Catalog'}</span>
          <ArrowUpRight className="size-3.5 rtl:-scale-x-100" aria-hidden="true" />
        </Button>
      </div>

      <div
        role="img"
        aria-label={
          isAr
            ? `توزيع المخزون: ${formatNumber(available, locale)} متاح، ${formatNumber(reserved, locale)} محجوز من إجمالي ${formatNumber(total, locale)} وحدة`
            : `Stock distribution: ${formatNumber(available, locale)} available, ${formatNumber(reserved, locale)} reserved out of ${formatNumber(total, locale)} units`
        }
        className="rf-bento-meter"
      >
        <span className="rf-bento-meter__seg" data-tone="warning" style={{ width: `${reservedPct}%` }} />
        <span className="rf-bento-meter__seg" data-tone="primary" style={{ width: `${availablePct}%` }} />
      </div>

      {/* Cohesive grouped 3-metric stock strip (zero nested miniature cards) */}
      <div className="grid grid-cols-3 divide-x divide-[var(--merchant-card-soft-border)] overflow-hidden rounded-xl border border-[var(--merchant-card-soft-border)] bg-white/75 rtl:divide-x-reverse">
        {stats.map(stat => (
          <div key={stat.key} className="px-3 py-2.5 text-start" data-tone={stat.tone}>
            <span className="flex items-center gap-1.5 text-[11px] text-muted-foreground">
              <span className="rf-bento-stat__dot" aria-hidden="true" />
              {stat.label}
            </span>
            <span className="mt-0.5 block text-[15px] font-bold text-foreground tabular-nums">
              {formatNumber(stat.value, locale)}
            </span>
          </div>
        ))}
      </div>

      <div className="flex flex-wrap items-center gap-2 text-xs">
        <button type="button" onClick={onOpenOutOfStock} className="rf-bento-chip" data-tone="danger">
          <span>{isAr ? 'نافد:' : 'Out of Stock:'}</span>
          <span className="font-bold">{formatNumber(outOfStock, locale)}</span>
        </button>
        <button type="button" onClick={onOpenLowStock} className="rf-bento-chip" data-tone="warning">
          <span>{isAr ? 'منخفض:' : 'Low Stock:'}</span>
          <span className="font-bold">{formatNumber(lowStock, locale)}</span>
        </button>
      </div>
    </div>
  );
}
