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
  toneClass: string;
  href: string;
}

export function MerchantOrderPipelineCard({
  pipeline,
  basePath,
  locale,
  isAr,
  onNavigate,
}: MerchantOrderPipelineCardProps) {
  const commercialNodes: PipelineNode[] = [
    {
      key: 'c-pending',
      label: isAr ? 'قيد الانتظار' : 'Pending',
      count: pipeline.commercial.pending,
      toneClass: 'border-[var(--merchant-warning)] bg-[var(--merchant-warning-soft)] text-[var(--merchant-warning)]',
      href: `${basePath}/orders?orderStatus=${OrderStatus.Pending}`,
    },
    {
      key: 'c-confirmed',
      label: isAr ? 'مؤكد' : 'Confirmed',
      count: pipeline.commercial.confirmed,
      toneClass: 'border-[var(--merchant-info)] bg-[var(--merchant-info-soft)] text-[var(--merchant-info)]',
      href: `${basePath}/orders?orderStatus=${OrderStatus.Confirmed}`,
    },
    {
      key: 'c-completed',
      label: isAr ? 'مكتمل' : 'Completed',
      count: pipeline.commercial.completed,
      toneClass: 'border-[var(--merchant-success)] bg-[var(--merchant-success-soft)] text-[var(--merchant-success)]',
      href: `${basePath}/orders?orderStatus=${OrderStatus.Completed}`,
    },
    {
      key: 'c-rejected',
      label: isAr ? 'مرفوض' : 'Rejected',
      count: pipeline.commercial.rejected,
      toneClass: 'border-[var(--merchant-danger)] bg-[var(--merchant-danger-soft)] text-[var(--merchant-danger)]',
      href: `${basePath}/orders?orderStatus=${OrderStatus.Rejected}`,
    },
    {
      key: 'c-cancelled',
      label: isAr ? 'ملغي' : 'Cancelled',
      count: pipeline.commercial.cancelled,
      toneClass: 'border-border bg-secondary text-muted-foreground',
      href: `${basePath}/orders?orderStatus=${OrderStatus.Cancelled}`,
    },
  ];

  const fulfillmentNodes: PipelineNode[] = [
    {
      key: 'f-unfulfilled',
      label: isAr ? 'غير مجهز' : 'Unfulfilled',
      count: pipeline.fulfillment.unfulfilled,
      toneClass: 'border-border bg-secondary text-foreground',
      href: `${basePath}/orders?fulfillmentStatus=${FulfillmentStatus.Unfulfilled}`,
    },
    {
      key: 'f-preparing',
      label: isAr ? 'قيد التجهيز' : 'Preparing',
      count: pipeline.fulfillment.preparing,
      toneClass: 'border-[var(--merchant-info)] bg-[var(--merchant-info-soft)] text-[var(--merchant-info)]',
      href: `${basePath}/orders?fulfillmentStatus=${FulfillmentStatus.Preparing}`,
    },
    {
      key: 'f-out',
      label: isAr ? 'خرج للتوصيل' : 'Out for Delivery',
      count: pipeline.fulfillment.outForDelivery,
      toneClass: 'border-[var(--merchant-info)] bg-[var(--merchant-info-soft)] text-[var(--merchant-info)]',
      href: `${basePath}/orders?fulfillmentStatus=${FulfillmentStatus.OutForDelivery}`,
    },
    {
      key: 'f-ready',
      label: isAr ? 'جاهز للاستلام' : 'Ready for Pickup',
      count: pipeline.fulfillment.readyForPickup,
      toneClass: 'border-[var(--merchant-info)] bg-[var(--merchant-info-soft)] text-[var(--merchant-info)]',
      href: `${basePath}/orders?fulfillmentStatus=${FulfillmentStatus.ReadyForPickup}`,
    },
    {
      key: 'f-delivered',
      label: isAr ? 'تم التوصيل' : 'Delivered',
      count: pipeline.fulfillment.delivered,
      toneClass: 'border-[var(--merchant-success)] bg-[var(--merchant-success-soft)] text-[var(--merchant-success)]',
      href: `${basePath}/orders?fulfillmentStatus=${FulfillmentStatus.Delivered}`,
    },
    {
      key: 'f-pickedup',
      label: isAr ? 'تم الاستلام' : 'Picked Up',
      count: pipeline.fulfillment.pickedUp,
      toneClass: 'border-[var(--merchant-success)] bg-[var(--merchant-success-soft)] text-[var(--merchant-success)]',
      href: `${basePath}/orders?fulfillmentStatus=${FulfillmentStatus.PickedUp}`,
    },
    {
      key: 'f-failed',
      label: isAr ? 'فشل التوصيل' : 'Failed',
      count: pipeline.fulfillment.failed,
      toneClass: 'border-[var(--merchant-danger)] bg-[var(--merchant-danger-soft)] text-[var(--merchant-danger)]',
      href: `${basePath}/orders?fulfillmentStatus=${FulfillmentStatus.Failed}`,
    },
    {
      key: 'f-cancelled',
      label: isAr ? 'تنفيذ ملغي' : 'Cancelled',
      count: pipeline.fulfillment.cancelled,
      toneClass: 'border-border bg-secondary text-muted-foreground',
      href: `${basePath}/orders?fulfillmentStatus=${FulfillmentStatus.Cancelled}`,
    },
  ];

  const paymentNodes: PipelineNode[] = [
    {
      key: 'p-pending',
      label: isAr ? 'COD معلق' : 'COD Pending',
      count: pipeline.payment.pending,
      toneClass: 'border-[var(--merchant-warning)] bg-[var(--merchant-warning-soft)] text-[var(--merchant-warning)]',
      href: `${basePath}/orders?paymentStatus=${PaymentStatus.Pending}`,
    },
    {
      key: 'p-collected',
      label: isAr ? 'تم التحصيل' : 'Collected',
      count: pipeline.payment.collected,
      toneClass: 'border-[var(--merchant-success)] bg-[var(--merchant-success-soft)] text-[var(--merchant-success)]',
      href: `${basePath}/orders?paymentStatus=${PaymentStatus.Collected}`,
    },
    {
      key: 'p-voided',
      label: isAr ? 'ملغي الدفع' : 'Voided',
      count: pipeline.payment.voided,
      toneClass: 'border-border bg-secondary text-muted-foreground',
      href: `${basePath}/orders?paymentStatus=${PaymentStatus.Voided}`,
    },
  ];

  const renderGroup = (title: string, nodes: PipelineNode[]) => (
    <div className="space-y-2">
      <h3 className="text-xs font-semibold uppercase tracking-wider text-muted-foreground">
        {title}
      </h3>
      <div className="grid grid-cols-2 gap-2 sm:grid-cols-4 lg:grid-cols-2 xl:grid-cols-4">
        {nodes.map(node => (
          <button
            key={node.key}
            type="button"
            onClick={() => onNavigate(node.href)}
            className={`flex flex-col items-start justify-between gap-1 rounded-[var(--radius-control)] border px-3 py-2 text-start transition-colors hover:brightness-110 ${node.toneClass}`}
          >
            <span className="text-[11px] font-medium leading-tight opacity-90">{node.label}</span>
            <span className="text-base font-extrabold tabular-nums">
              {formatNumber(node.count, locale)}
            </span>
          </button>
        ))}
      </div>
    </div>
  );

  return (
    <Card className="lg:col-span-5" data-testid="order-pipeline-card">
      <CardHeader className="pb-3">
        <CardTitle className="text-lg">
          {isAr ? 'مسار الطلبات (3 أبعاد مستقلة)' : 'Order Pipeline'}
        </CardTitle>
        <CardDescription className="text-[13px]">
          {isAr
            ? 'لقطة حالية لجميع طلبات المتجر مقسّمة إلى الدورة التجارية، التنفيذ، والتحصيل. اضغط أي حالة للتصفية.'
            : 'Store-wide snapshot across three independent dimensions. Click any status to filter Orders.'}
        </CardDescription>
      </CardHeader>
      <CardContent className="space-y-4">
        {renderGroup(isAr ? '1. الدورة التجارية للطلب' : '1. Commercial Order Lifecycle', commercialNodes)}
        {renderGroup(isAr ? '2. مراحل التنفيذ والتوصيل' : '2. Fulfillment Pipeline', fulfillmentNodes)}
        {renderGroup(isAr ? '3. حالة تحصيل الدفع' : '3. Payment Collection Status', paymentNodes)}
      </CardContent>
    </Card>
  );
}
