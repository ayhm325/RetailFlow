import { motion, useReducedMotion } from 'motion/react';
import { GitBranch } from 'lucide-react';
import { FulfillmentStatus, OrderStatus, PaymentStatus, type MerchantOrderPipelineDto } from '@/api/contracts';
import { Card, CardContent, CardDescription, CardHeader, CardTitle } from '@/components/ui/card';
import { formatNumber } from '@/lib/format';

interface MerchantOrderPipelineCardProps {
  pipeline: MerchantOrderPipelineDto;
  basePath: string;
  locale: string;
  isAr: boolean;
  onNavigate: (to: string) => void;
}

interface PipelineNode {
  key: string;
  label: string;
  count: number;
  dotColor: string;
  barColor: string;
  chipClass: string;
  href: string;
}

export function MerchantOrderPipelineCard({
  pipeline,
  basePath,
  locale,
  isAr,
  onNavigate,
}: MerchantOrderPipelineCardProps) {
  const prefersReduced = useReducedMotion();

  const commercialNodes: PipelineNode[] = [
    {
      key: 'c-pending',
      label: isAr ? 'قيد الانتظار' : 'Pending',
      count: pipeline.commercial.pending,
      dotColor: 'var(--merchant-warning)',
      barColor: 'var(--merchant-warning)',
      chipClass: 'border-[var(--merchant-warning)]/35 bg-[var(--merchant-warning-soft)]/70 hover:border-[var(--merchant-warning)]',
      href: `${basePath}/orders?orderStatus=${OrderStatus.Pending}`,
    },
    {
      key: 'c-confirmed',
      label: isAr ? 'مؤكد' : 'Confirmed',
      count: pipeline.commercial.confirmed,
      dotColor: 'var(--merchant-info)',
      barColor: 'var(--merchant-info)',
      chipClass: 'border-[var(--merchant-info)]/35 bg-[var(--merchant-info-soft)]/70 hover:border-[var(--merchant-info)]',
      href: `${basePath}/orders?orderStatus=${OrderStatus.Confirmed}`,
    },
    {
      key: 'c-completed',
      label: isAr ? 'مكتمل' : 'Completed',
      count: pipeline.commercial.completed,
      dotColor: 'var(--merchant-success)',
      barColor: 'var(--merchant-success)',
      chipClass: 'border-[var(--merchant-success)]/35 bg-[var(--merchant-success-soft)]/70 hover:border-[var(--merchant-success)]',
      href: `${basePath}/orders?orderStatus=${OrderStatus.Completed}`,
    },
    {
      key: 'c-rejected',
      label: isAr ? 'مرفوض' : 'Rejected',
      count: pipeline.commercial.rejected,
      dotColor: 'var(--merchant-danger)',
      barColor: 'var(--merchant-danger)',
      chipClass: 'border-[var(--merchant-danger)]/35 bg-[var(--merchant-danger-soft)]/70 hover:border-[var(--merchant-danger)]',
      href: `${basePath}/orders?orderStatus=${OrderStatus.Rejected}`,
    },
    {
      key: 'c-cancelled',
      label: isAr ? 'ملغي' : 'Cancelled',
      count: pipeline.commercial.cancelled,
      dotColor: 'var(--merchant-text-muted)',
      barColor: 'var(--merchant-text-muted)',
      chipClass: 'border-border bg-[var(--merchant-background)]/80 hover:border-[var(--merchant-text-secondary)]',
      href: `${basePath}/orders?orderStatus=${OrderStatus.Cancelled}`,
    },
  ];

  const fulfillmentNodes: PipelineNode[] = [
    {
      key: 'f-unfulfilled',
      label: isAr ? 'غير مجهز' : 'Unfulfilled',
      count: pipeline.fulfillment.unfulfilled,
      dotColor: 'var(--merchant-text-secondary)',
      barColor: 'var(--merchant-text-secondary)',
      chipClass: 'border-border bg-[var(--merchant-background)]/80 hover:border-[var(--merchant-text-secondary)]',
      href: `${basePath}/orders?fulfillmentStatus=${FulfillmentStatus.Unfulfilled}`,
    },
    {
      key: 'f-preparing',
      label: isAr ? 'قيد التجهيز' : 'Preparing',
      count: pipeline.fulfillment.preparing,
      dotColor: 'var(--merchant-info)',
      barColor: 'var(--merchant-info)',
      chipClass: 'border-[var(--merchant-info)]/35 bg-[var(--merchant-info-soft)]/70 hover:border-[var(--merchant-info)]',
      href: `${basePath}/orders?fulfillmentStatus=${FulfillmentStatus.Preparing}`,
    },
    {
      key: 'f-out',
      label: isAr ? 'خرج للتوصيل' : 'Out for Delivery',
      count: pipeline.fulfillment.outForDelivery,
      dotColor: 'var(--merchant-info)',
      barColor: 'var(--merchant-primary-hover)',
      chipClass: 'border-[var(--merchant-info)]/35 bg-[var(--merchant-info-soft)]/70 hover:border-[var(--merchant-info)]',
      href: `${basePath}/orders?fulfillmentStatus=${FulfillmentStatus.OutForDelivery}`,
    },
    {
      key: 'f-ready',
      label: isAr ? 'جاهز للاستلام' : 'Ready for Pickup',
      count: pipeline.fulfillment.readyForPickup,
      dotColor: 'var(--merchant-info)',
      barColor: 'var(--merchant-info)',
      chipClass: 'border-[var(--merchant-info)]/35 bg-[var(--merchant-info-soft)]/70 hover:border-[var(--merchant-info)]',
      href: `${basePath}/orders?fulfillmentStatus=${FulfillmentStatus.ReadyForPickup}`,
    },
    {
      key: 'f-delivered',
      label: isAr ? 'تم التوصيل' : 'Delivered',
      count: pipeline.fulfillment.delivered,
      dotColor: 'var(--merchant-success)',
      barColor: 'var(--merchant-success)',
      chipClass: 'border-[var(--merchant-success)]/35 bg-[var(--merchant-success-soft)]/70 hover:border-[var(--merchant-success)]',
      href: `${basePath}/orders?fulfillmentStatus=${FulfillmentStatus.Delivered}`,
    },
    {
      key: 'f-pickedup',
      label: isAr ? 'تم الاستلام' : 'Picked Up',
      count: pipeline.fulfillment.pickedUp,
      dotColor: 'var(--merchant-success)',
      barColor: 'var(--merchant-primary-active)',
      chipClass: 'border-[var(--merchant-success)]/35 bg-[var(--merchant-success-soft)]/70 hover:border-[var(--merchant-success)]',
      href: `${basePath}/orders?fulfillmentStatus=${FulfillmentStatus.PickedUp}`,
    },
    {
      key: 'f-failed',
      label: isAr ? 'فشل التوصيل' : 'Failed',
      count: pipeline.fulfillment.failed,
      dotColor: 'var(--merchant-danger)',
      barColor: 'var(--merchant-danger)',
      chipClass: 'border-[var(--merchant-danger)]/35 bg-[var(--merchant-danger-soft)]/70 hover:border-[var(--merchant-danger)]',
      href: `${basePath}/orders?fulfillmentStatus=${FulfillmentStatus.Failed}`,
    },
    {
      key: 'f-cancelled',
      label: isAr ? 'تنفيذ ملغي' : 'Cancelled',
      count: pipeline.fulfillment.cancelled,
      dotColor: 'var(--merchant-text-muted)',
      barColor: 'var(--merchant-text-muted)',
      chipClass: 'border-border bg-[var(--merchant-background)]/80 hover:border-[var(--merchant-text-secondary)]',
      href: `${basePath}/orders?fulfillmentStatus=${FulfillmentStatus.Cancelled}`,
    },
  ];

  const paymentNodes: PipelineNode[] = [
    {
      key: 'p-pending',
      label: isAr ? 'COD معلق' : 'COD Pending',
      count: pipeline.payment.pending,
      dotColor: 'var(--merchant-warning)',
      barColor: 'var(--merchant-warning)',
      chipClass: 'border-[var(--merchant-warning)]/35 bg-[var(--merchant-warning-soft)]/70 hover:border-[var(--merchant-warning)]',
      href: `${basePath}/orders?paymentStatus=${PaymentStatus.Pending}`,
    },
    {
      key: 'p-collected',
      label: isAr ? 'تم التحصيل' : 'Collected',
      count: pipeline.payment.collected,
      dotColor: 'var(--merchant-success)',
      barColor: 'var(--merchant-success)',
      chipClass: 'border-[var(--merchant-success)]/35 bg-[var(--merchant-success-soft)]/70 hover:border-[var(--merchant-success)]',
      href: `${basePath}/orders?paymentStatus=${PaymentStatus.Collected}`,
    },
    {
      key: 'p-voided',
      label: isAr ? 'ملغي الدفع' : 'Voided',
      count: pipeline.payment.voided,
      dotColor: 'var(--merchant-text-muted)',
      barColor: 'var(--merchant-text-muted)',
      chipClass: 'border-border bg-[var(--merchant-background)]/80 hover:border-[var(--merchant-text-secondary)]',
      href: `${basePath}/orders?paymentStatus=${PaymentStatus.Voided}`,
    },
  ];

  const renderGroup = (title: string, nodes: PipelineNode[]) => {
    const total = nodes.reduce((sum, n) => sum + n.count, 0);

    return (
      <div className="space-y-2.5 rounded-xl border border-border/80 bg-[var(--merchant-background)]/55 p-3.5">
        <div className="flex items-center justify-between gap-2">
          <h3 className="text-xs font-semibold tracking-wide text-foreground">
            {title}
          </h3>
          <span className="rounded-full border border-border bg-[var(--merchant-surface)] px-2 py-0.5 text-[11px] font-semibold text-muted-foreground tabular-nums">
            {formatNumber(total, locale)} {isAr ? 'طلب' : 'total'}
          </span>
        </div>

        {/* Animated Segmented Distribution Bar */}
        <div
          aria-hidden="true"
          className="flex h-2 w-full overflow-hidden rounded-full bg-[var(--merchant-surface)] p-0.5"
        >
          {total === 0 ? (
            <div className="h-full w-full rounded-full bg-border/50" />
          ) : (
            nodes
              .filter(n => n.count > 0)
              .map(n => {
                const pct = (n.count / total) * 100;
                return (
                  <motion.div
                    key={n.key}
                    initial={prefersReduced ? false : { width: 0 }}
                    animate={{ width: `${pct}%` }}
                    transition={{ duration: 0.45, ease: [0.22, 1, 0.36, 1] }}
                    style={{ backgroundColor: n.barColor }}
                    className="h-full first:rounded-s-full last:rounded-e-full"
                  />
                );
              })
          )}
        </div>

        {/* Interactive Status Chips */}
        <div className="flex flex-wrap gap-1.5">
          {nodes.map(node => (
            <button
              key={node.key}
              type="button"
              onClick={() => onNavigate(node.href)}
              className={`group inline-flex items-center gap-2 rounded-full border px-3 py-1.5 text-xs transition-[transform,filter,border-color] duration-150 hover:-translate-y-0.5 hover:brightness-110 ${node.chipClass}`}
            >
              <span
                aria-hidden="true"
                className="size-2 shrink-0 rounded-full"
                style={{ backgroundColor: node.dotColor }}
              />
              <span className="font-medium text-foreground">{node.label}</span>
              <span className="rounded-full bg-black/25 px-1.5 py-0.5 font-mono text-[11px] font-bold text-foreground tabular-nums">
                {formatNumber(node.count, locale)}
              </span>
            </button>
          ))}
        </div>
      </div>
    );
  };

  return (
    <Card data-testid="order-pipeline-card" className="h-full">
      <CardHeader className="pb-3">
        <CardTitle className="flex items-center gap-2 text-[15px] font-semibold">
          <GitBranch className="size-4 text-[var(--merchant-primary)]" aria-hidden="true" />
          <span>{isAr ? 'مسار الطلبات (3 أبعاد مستقلة)' : 'Order Pipeline'}</span>
        </CardTitle>
        <CardDescription className="text-[12px]">
          {isAr
            ? 'لقطة حية لتوزيع الطلبات عبر الدورة التجارية والتنفيذ والتحصيل. اضغط أي حالة للتصفية.'
            : 'Live distribution across commercial, fulfillment, and payment stages. Click any status to filter.'}
        </CardDescription>
      </CardHeader>
      <CardContent className="space-y-3">
        {renderGroup(isAr ? '1. الدورة التجارية للطلب' : '1. Commercial State', commercialNodes)}
        {renderGroup(isAr ? '2. مراحل التنفيذ والتوصيل' : '2. Fulfillment State', fulfillmentNodes)}
        {renderGroup(isAr ? '3. حالة تحصيل الدفع' : '3. Payment State', paymentNodes)}
      </CardContent>
    </Card>
  );
}
