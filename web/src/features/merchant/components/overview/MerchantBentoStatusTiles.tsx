import type { ReactNode } from 'react';
import { Activity, AlertTriangle, ArrowUpRight, Boxes, CheckCircle2 } from 'lucide-react';
import type { MerchantOverviewSummaryDto } from '@/api/contracts';
import { Badge } from '@/components/ui/badge';
import { Button } from '@/components/ui/button';
import { formatNumber } from '@/lib/format';

type ActionItem = NonNullable<MerchantOverviewSummaryDto['actionCenter']>[number];

export function MerchantBentoOperationsTile({
  actionItems,
  locale,
  isAr,
  onHandle,
}: {
  actionItems: ActionItem[];
  locale: string;
  isAr: boolean;
  onHandle: () => void;
}) {
  const topAction = actionItems[0] ?? null;
  const needsAttention = actionItems.length > 0;

  return (
    <div
      className="rf-bento-ops flex h-full flex-col justify-between gap-2 text-start"
      data-state={needsAttention ? 'alert' : 'clear'}
    >
      <div className="flex items-start justify-between gap-2">
        <span className="flex items-center gap-2">
          <span className="rf-bento-pulse" aria-hidden="true" />
          <span className="rf-bento-eyebrow">{isAr ? 'ملخص العمليات' : 'Operational Pulse'}</span>
        </span>
        {needsAttention ? (
          <Badge variant="warning">
            <AlertTriangle className="size-3" aria-hidden="true" />
            <span>{formatNumber(actionItems.length, locale)}</span>
          </Badge>
        ) : (
          <Badge variant="success">
            <CheckCircle2 className="size-3" aria-hidden="true" />
            <span>{isAr ? 'مستقر' : 'Clear'}</span>
          </Badge>
        )}
      </div>

      <div className="space-y-1">
        <p className="text-sm font-semibold text-foreground">
          {needsAttention
            ? isAr
              ? `${formatNumber(actionItems.length, locale)} مسارات تحتاج متابعة`
              : `${formatNumber(actionItems.length, locale)} queues need attention`
            : isAr
              ? 'لا توجد أولويات عاجلة'
              : 'All queues healthy'}
        </p>
        <p className="line-clamp-1 text-[12px] text-muted-foreground">
          {topAction
            ? topAction.oldestOrderNumber
              ? `${isAr ? 'الأقدم:' : 'Oldest:'} ${topAction.oldestOrderNumber}`
              : topAction.reason?.startsWith('BelowOrEqualThreshold:')
                ? (isAr
                    ? `منتجات وصلت إلى حد المخزون المنخفض (≤ ${topAction.reason.split(':')[1] ?? ''})`
                    : `Products at low stock threshold (≤ ${topAction.reason.split(':')[1] ?? ''})`)
                : topAction.reason
            : isAr
              ? 'التجهيز والمخزون ضمن الحدود'
              : 'Fulfillment & stock on track'}
        </p>
      </div>

      <Button
        type="button"
        size="sm"
        variant="outline"
        className="rf-bento-cta h-8 justify-center gap-1.5 text-xs"
        onClick={onHandle}
      >
        <span>{topAction ? (isAr ? 'معالجة الأولوية' : 'Handle Top Queue') : (isAr ? 'عرض الطلبات' : 'View Orders')}</span>
        <ArrowUpRight className="size-3.5 rtl:-scale-x-100" aria-hidden="true" />
      </Button>
    </div>
  );
}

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

export interface BentoActivityRecord {
  id: string;
  kind: 'order' | 'stock';
  icon: ReactNode;
  title: ReactNode;
  description: string;
  meta: string;
  onActivate: () => void;
}

export function MerchantBentoActivityTile({
  records,
  isAr,
}: {
  records: BentoActivityRecord[];
  isAr: boolean;
}) {
  return (
    <div className="flex h-full min-h-0 flex-col justify-start gap-2.5 text-start">
      <div className="flex items-center justify-between gap-2">
        <h2 className="flex items-center gap-2 text-[15px] font-semibold text-foreground">
          <Activity className="size-4 text-[var(--merchant-info)]" aria-hidden="true" />
          <span>{isAr ? 'النشاط التشغيلي الأخير' : 'Recent Operational Activity'}</span>
        </h2>
        <span className="text-[11px] text-[var(--merchant-text-muted)]">
          {isAr ? 'طلبات وحركات مخزون' : 'Orders & stock'}
        </span>
      </div>

      {records.length > 0 ? (
        <ul
          className="rf-bento-timeline min-h-0 flex-1 overflow-y-auto"
          aria-label={isAr ? 'النشاط التشغيلي الأخير' : 'Recent operational activity'}
        >
          {records.map(record => (
            <li key={record.id} className="rf-bento-timeline__item" data-kind={record.kind}>
              <span className="rf-bento-timeline__node" aria-hidden="true" />
              <button type="button" onClick={record.onActivate} className="rf-bento-timeline__card">
                <span className="rf-bento-timeline__icon" aria-hidden="true">
                  {record.icon}
                </span>
                <span className="min-w-0 flex-1">
                  <span className="block truncate text-xs font-semibold text-foreground">{record.title}</span>
                  <span className="block truncate text-[11px] text-muted-foreground">{record.description}</span>
                </span>
                <span className="shrink-0 text-[11px] text-[var(--merchant-text-muted)]">{record.meta}</span>
              </button>
            </li>
          ))}
        </ul>
      ) : (
        <p className="py-4 text-xs text-muted-foreground">
          {isAr ? 'لا يوجد نشاط تشغيلي مسجل في هذه الفترة.' : 'No recent operational activity recorded yet.'}
        </p>
      )}
    </div>
  );
}
