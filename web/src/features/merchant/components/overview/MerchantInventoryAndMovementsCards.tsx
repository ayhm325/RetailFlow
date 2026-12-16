import { ArrowRight, Boxes, History, Package } from 'lucide-react';
import type {
  MerchantInventorySnapshotDto,
  MerchantStockMovementSummaryDto,
} from '@/api/contracts';
import { Badge } from '@/components/ui/badge';
import { Button } from '@/components/ui/button';
import { Card, CardContent, CardDescription, CardHeader, CardTitle } from '@/components/ui/card';
import { formatDateTime, formatNumber } from '@/lib/format';

interface MerchantInventoryAndMovementsCardsProps {
  inventory: MerchantInventorySnapshotDto;
  movements: MerchantStockMovementSummaryDto[];
  basePath: string;
  locale: string;
  isAr: boolean;
  onNavigate: (to: string) => void;
}

function getMovementLabel(opType: number, isAr: boolean): { label: string; variant: 'success' | 'warning' | 'destructive' | 'info' } {
  switch (opType) {
    case 1:
      return { label: isAr ? 'شطب (تالف)' : 'Write-off (Damaged)', variant: 'destructive' };
    case 2:
      return { label: isAr ? 'شطب (مفقود)' : 'Write-off (Lost)', variant: 'destructive' };
    case 3:
      return { label: isAr ? 'مخزون ابتدائي' : 'Initial Stock', variant: 'info' };
    case 4:
      return { label: isAr ? 'إضافة يدوية' : 'Manual Restock', variant: 'success' };
    case 5:
      return { label: isAr ? 'تخفيض يدوي' : 'Manual Correction', variant: 'warning' };
    case 6:
      return { label: isAr ? 'تسليم طلب' : 'Order Committed', variant: 'info' };
    default:
      return { label: isAr ? 'تعديل مخزون' : 'Stock Movement', variant: 'info' };
  }
}

export function MerchantInventoryAndMovementsCards({
  inventory,
  movements,
  basePath,
  locale,
  isAr,
  onNavigate,
}: MerchantInventoryAndMovementsCardsProps) {
  const threshold = inventory.lowStockThreshold ?? 5;
  const onHand = inventory.totalOnHandUnits ?? 0;
  const reserved = inventory.totalReservedUnits ?? 0;
  const available = inventory.totalAvailableUnits ?? Math.max(0, onHand - reserved);
  const pubOos = inventory.publishedOutOfStockCount ?? inventory.outOfStockCount;
  const pubLow = inventory.publishedLowStockCount ?? inventory.lowStockCount;
  const pubHealthy = inventory.publishedHealthyCount ?? Math.max(0, inventory.publishedProducts - pubOos - pubLow);

  return (
    <div className="grid grid-cols-1 gap-4 lg:grid-cols-12">
      <Card className="lg:col-span-5" data-testid="inventory-snapshot-card">
        <CardHeader className="pb-3">
          <CardTitle className="flex items-center gap-2 text-lg">
            <Boxes className="size-4 text-[var(--merchant-accent-gold)]" aria-hidden="true" />
            <span>{isAr ? 'ملخص المخزون الفعلي' : 'Inventory Snapshot'}</span>
          </CardTitle>
          <CardDescription className="text-[13px]">
            {isAr
              ? `إجمالي الوحدات (المنتجات والمتغيرات): المتاح = الفعلي − المحجوز • أعداد الحالة للمنتجات المنشورة (حد التنبيه: ≤ ${formatNumber(threshold, locale)})`
              : `Total units (products & variants): Available = On Hand − Reserved • Status counts by published product (threshold: ≤ ${formatNumber(threshold, locale)})`}
          </CardDescription>
        </CardHeader>
        <CardContent className="space-y-4">
          <div className="grid grid-cols-3 gap-2.5 text-center">
            <div className="rounded-[var(--radius-control)] border border-border bg-well/50 p-3">
              <p className="text-[11px] text-muted-foreground">{isAr ? 'الفعلي' : 'On Hand'}</p>
              <p className="mt-1 text-lg font-extrabold tabular-nums text-foreground">
                {formatNumber(onHand, locale)}
              </p>
            </div>
            <div className="rounded-[var(--radius-control)] border border-border bg-well/50 p-3">
              <p className="text-[11px] text-muted-foreground">{isAr ? 'المحجوز' : 'Reserved'}</p>
              <p className="mt-1 text-lg font-extrabold tabular-nums text-[var(--merchant-warning)]">
                {formatNumber(reserved, locale)}
              </p>
            </div>
            <div className="rounded-[var(--radius-control)] border border-border bg-well/50 p-3">
              <p className="text-[11px] text-muted-foreground">{isAr ? 'المتاح' : 'Available'}</p>
              <p className="mt-1 text-lg font-extrabold tabular-nums text-[var(--merchant-success)]">
                {formatNumber(available, locale)}
              </p>
            </div>
          </div>

          <div className="space-y-2 text-xs">
            <button
              type="button"
              onClick={() => onNavigate(`${basePath}/products?status=2&availabilityStatus=2`)}
              className="flex w-full items-center justify-between rounded-[var(--radius-control)] border border-[var(--merchant-danger)] bg-[var(--merchant-danger-soft)] px-3 py-2 text-start transition-colors hover:brightness-110"
            >
              <span className="font-medium text-[var(--merchant-danger)]">
                {isAr ? 'منشور — نافد المخزون (≤ 0)' : 'Published — Out of Stock (≤ 0)'}
              </span>
              <span className="font-mono font-bold text-[var(--merchant-danger)]">{formatNumber(pubOos, locale)}</span>
            </button>
            <button
              type="button"
              onClick={() => onNavigate(`${basePath}/products?status=2&availabilityStatus=3`)}
              className="flex w-full items-center justify-between rounded-[var(--radius-control)] border border-[var(--merchant-warning)] bg-[var(--merchant-warning-soft)] px-3 py-2 text-start transition-colors hover:brightness-110"
            >
              <span className="font-medium text-[var(--merchant-warning)]">
                {isAr
                  ? `منشور — مخزون منخفض (1–${formatNumber(threshold, locale)})`
                  : `Published — Low Stock (1–${formatNumber(threshold, locale)})`}
              </span>
              <span className="font-mono font-bold text-[var(--merchant-warning)]">{formatNumber(pubLow, locale)}</span>
            </button>
            <button
              type="button"
              onClick={() => onNavigate(`${basePath}/products?status=2&availabilityStatus=1`)}
              className="flex w-full items-center justify-between rounded-[var(--radius-control)] border border-[var(--merchant-success)] bg-[var(--merchant-success-soft)] px-3 py-2 text-start transition-colors hover:brightness-110"
            >
              <span className="font-medium text-[var(--merchant-success)]">
                {isAr
                  ? `منشور — متوفر (> ${formatNumber(threshold, locale)})`
                  : `Published — Healthy (> ${formatNumber(threshold, locale)})`}
              </span>
              <span className="font-mono font-bold text-[var(--merchant-success)]">{formatNumber(pubHealthy, locale)}</span>
            </button>
          </div>
        </CardContent>
      </Card>

      <Card className="lg:col-span-7" data-testid="recent-stock-movements-card">
        <CardHeader className="pb-3">
          <CardTitle className="flex items-center gap-2 text-lg">
            <History className="size-4 text-[var(--merchant-info)]" aria-hidden="true" />
            <span>{isAr ? 'أحدث حركات المخزون الفعلي' : 'Recent Stock Movements'}</span>
          </CardTitle>
          <CardDescription className="text-[13px]">
            {isAr
              ? 'آخر 5 تغييرات فعلية مسجلة في سجل المخزون (لا تشمل الحجوزات المؤقتة).'
              : 'Latest 5 physical On-Hand ledger movements (excludes reservation-only holds).'}
          </CardDescription>
        </CardHeader>
        <CardContent className="space-y-3">
          {movements.length === 0 ? (
            <div className="flex items-center gap-3 rounded-[var(--radius-control)] border border-dashed border-border bg-well/40 p-5 text-xs text-muted-foreground">
              <Package className="size-5 shrink-0" aria-hidden="true" />
              <p>
                {isAr
                  ? 'لا توجد حركات مخزون فعلي مسجلة حتى الآن.'
                  : 'No physical stock movements recorded yet.'}
              </p>
            </div>
          ) : (
            <ul className="divide-y divide-white/5 text-xs">
              {movements.map(mov => {
                const pres = getMovementLabel(mov.operationType, isAr);
                const sign = mov.onHandDelta > 0 ? '+' : '';
                return (
                  <li key={mov.id} className="py-2.5 first:pt-0 last:pb-0">
                    <button
                      type="button"
                      onClick={() => onNavigate(`${basePath}/products?q=${encodeURIComponent(mov.variantSku || mov.sku || mov.productName)}`)}
                      className="flex w-full items-center justify-between gap-3 rounded-md px-1 py-1 text-start transition-colors hover:bg-secondary"
                    >
                      <div className="min-w-0 space-y-1">
                        <div className="flex flex-wrap items-center gap-2">
                          <span className="truncate font-semibold text-foreground">{mov.productName}</span>
                          <Badge variant={pres.variant}>{pres.label}</Badge>
                        </div>
                        {(mov.variantSku || mov.variantSummary) && (
                          <div className="text-[11px] font-medium text-foreground/80">
                            {[mov.variantSku, mov.variantSummary].filter(Boolean).join(' · ')}
                          </div>
                        )}
                        <div className="flex flex-wrap gap-x-2 text-[11px] text-muted-foreground">
                          <span>
                            {formatDateTime(new Date(mov.occurredAtUtc), locale, {
                              dateStyle: 'short',
                              timeStyle: 'short',
                            })}
                          </span>
                          {mov.orderNumber && (
                            <span className="font-mono">
                              • <bdi dir="ltr">{mov.orderNumber}</bdi>
                            </span>
                          )}
                          {mov.note && <span>• {mov.note}</span>}
                        </div>
                      </div>
                      <span
                        className={`shrink-0 font-mono text-sm font-bold tabular-nums ${
                          mov.onHandDelta > 0 ? 'text-[var(--merchant-success)]' : 'text-[var(--merchant-danger)]'
                        }`}
                      >
                        <bdi dir="ltr">
                          {sign}
                          {formatNumber(mov.onHandDelta, locale)}
                        </bdi>
                      </span>
                    </button>
                  </li>
                );
              })}
            </ul>
          )}

          <Button
            size="sm"
            variant="ghost"
            className="w-full justify-between text-xs text-[var(--merchant-danger)] hover:bg-[var(--merchant-danger-soft)] hover:text-[var(--merchant-danger)]"
            onClick={() => onNavigate(`${basePath}/products`)}
          >
            <span>{isAr ? 'إدارة المنتجات والمخزون' : 'Manage Products & Inventory'}</span>
            <ArrowRight className="size-3.5 rtl:rotate-180" aria-hidden="true" />
          </Button>
        </CardContent>
      </Card>
    </div>
  );
}
