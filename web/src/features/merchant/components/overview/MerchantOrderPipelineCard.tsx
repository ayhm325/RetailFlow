import { GitBranch } from 'lucide-react';
import {
  FulfillmentStatus,
  OrderStatus,
  PaymentStatus,
  type MerchantOrderPipelineDto,
} from '@/api/contracts';
import { Card, CardContent, CardDescription, CardHeader, CardTitle } from '@/components/ui/card';
import { formatNumber } from '@/lib/format';

interface MerchantOrderPipelineCardProps {
  pipeline: MerchantOrderPipelineDto;
  basePath: string;
  locale: string;
  isAr: boolean;
  onNavigate: (to: string) => void;
}

interface PipelineRow {
  key: string;
  label: string;
  count: number;
  barColor: string;
  href: string;
}

export function MerchantOrderPipelineCard({
  pipeline,
  basePath,
  locale,
  isAr,
  onNavigate,
}: MerchantOrderPipelineCardProps) {
  const commercialRows: PipelineRow[] = [
    {
      key: 'c-pending',
      label: isAr ? 'قيد الانتظار' : 'Pending',
      count: pipeline.commercial.pending,
      barColor: 'var(--merchant-warning)',
      href: `${basePath}/orders?orderStatus=${OrderStatus.Pending}`,
    },
    {
      key: 'c-confirmed',
      label: isAr ? 'مؤكد' : 'Confirmed',
      count: pipeline.commercial.confirmed,
      barColor: 'var(--merchant-info)',
      href: `${basePath}/orders?orderStatus=${OrderStatus.Confirmed}`,
    },
    {
      key: 'c-completed',
      label: isAr ? 'مكتمل' : 'Completed',
      count: pipeline.commercial.completed,
      barColor: 'var(--merchant-success)',
      href: `${basePath}/orders?orderStatus=${OrderStatus.Completed}`,
    },
    {
      key: 'c-rejected',
      label: isAr ? 'مرفوض' : 'Rejected',
      count: pipeline.commercial.rejected,
      barColor: 'var(--merchant-danger)',
      href: `${basePath}/orders?orderStatus=${OrderStatus.Rejected}`,
    },
    {
      key: 'c-cancelled',
      label: isAr ? 'ملغي' : 'Cancelled',
      count: pipeline.commercial.cancelled,
      barColor: 'var(--merchant-neutral)',
      href: `${basePath}/orders?orderStatus=${OrderStatus.Cancelled}`,
    },
  ];

  const fulfillmentRows: PipelineRow[] = [
    {
      key: 'f-unfulfilled',
      label: isAr ? 'غير مجهز' : 'Unfulfilled',
      count: pipeline.fulfillment.unfulfilled,
      barColor: 'var(--merchant-accent-amber)',
      href: `${basePath}/orders?fulfillmentStatus=${FulfillmentStatus.Unfulfilled}`,
    },
    {
      key: 'f-preparing',
      label: isAr ? 'قيد التجهيز' : 'Preparing',
      count: pipeline.fulfillment.preparing,
      barColor: 'var(--merchant-info)',
      href: `${basePath}/orders?fulfillmentStatus=${FulfillmentStatus.Preparing}`,
    },
    {
      key: 'f-out',
      label: isAr ? 'خرج للتوصيل' : 'Out for Delivery',
      count: pipeline.fulfillment.outForDelivery,
      barColor: 'var(--merchant-accent-gold)',
      href: `${basePath}/orders?fulfillmentStatus=${FulfillmentStatus.OutForDelivery}`,
    },
    {
      key: 'f-delivered',
      label: isAr ? 'تم التوصيل' : 'Delivered',
      count: pipeline.fulfillment.delivered + pipeline.fulfillment.pickedUp,
      barColor: 'var(--merchant-success)',
      href: `${basePath}/orders?fulfillmentStatus=${FulfillmentStatus.Delivered}`,
    },
    {
      key: 'f-failed',
      label: isAr ? 'فشل التوصيل' : 'Failed',
      count: pipeline.fulfillment.failed,
      barColor: 'var(--merchant-danger)',
      href: `${basePath}/orders?fulfillmentStatus=${FulfillmentStatus.Failed}`,
    },
  ];

  const paymentPending = pipeline.payment.pending;
  const paymentCollected = pipeline.payment.collected;
  const paymentVoided = pipeline.payment.voided;

  const renderSection = (title: string, rows: PipelineRow[]) => {
    const total = rows.reduce((sum, r) => sum + r.count, 0);
    return (
      <div className="space-y-2.5">
        <div className="flex items-center justify-between gap-2">
          <h3 className="text-[11px] font-semibold tracking-wide text-muted-foreground">
            {title}
          </h3>
          <span className="text-[11px] font-medium text-muted-foreground tabular-nums">
            {formatNumber(total, locale)} {isAr ? 'طلب' : 'total'}
          </span>
        </div>

        {/* Huephoria-style Segmented Status Bar */}
        <div
          aria-hidden="true"
          className="flex h-2.5 w-full gap-0.5 overflow-hidden rounded-full bg-muted p-0.5"
        >
          {total === 0 ? (
            <div className="h-full w-full rounded-full bg-border/50" />
          ) : (
            rows
              .filter(r => r.count > 0)
              .map(r => (
                <div
                  key={r.key}
                  style={{ width: `${(r.count / total) * 100}%`, backgroundColor: r.barColor }}
                  className="h-full rounded-[3px]"
                />
              ))
          )}
        </div>

        {/* Crisp aligned rows: indicator bar + label | count | % */}
        <ul className="space-y-0.5">
          {rows.map(row => {
            const pct = total > 0 ? Math.round((row.count / total) * 100) : 0;
            return (
              <li key={row.key}>
                <button
                  type="button"
                  onClick={() => onNavigate(row.href)}
                  className="flex w-full items-center justify-between gap-2 rounded-md px-2 py-1.5 text-xs transition-colors hover:bg-[var(--merchant-surface-hover)] focus-visible:outline-2 focus-visible:outline-ring"
                >
                  <span className="flex min-w-0 items-center gap-2">
                    <span
                      aria-hidden="true"
                      className="h-3 w-0.5 shrink-0 rounded-full"
                      style={{ backgroundColor: row.barColor }}
                    />
                    <span className="truncate font-medium text-foreground">{row.label}</span>
                  </span>
                  <span className="flex shrink-0 items-center gap-3 tabular-nums">
                    <span className="min-w-6 text-end font-semibold text-foreground">
                      {formatNumber(row.count, locale)}
                    </span>
                    <span className="min-w-9 text-end text-[11px] text-muted-foreground">
                      {formatNumber(pct, locale)}%
                    </span>
                  </span>
                </button>
              </li>
            );
          })}
        </ul>
      </div>
    );
  };

  return (
    <Card data-testid="order-pipeline-card" className="h-full">
      <CardHeader className="border-b border-border pb-3">
        <CardTitle className="flex items-center gap-2 text-[15px] font-semibold">
          <GitBranch className="size-4 text-[var(--merchant-primary)]" aria-hidden="true" />
          <span>{isAr ? 'مسار الطلبات' : 'Order Pipeline'}</span>
        </CardTitle>
        <CardDescription className="text-[12px]">
          {isAr
            ? 'اضغط أي حالة للتصفية المباشرة داخل الطلبات.'
            : 'Click any status to filter Orders directly.'}
        </CardDescription>
      </CardHeader>
      <CardContent className="flex flex-1 flex-col justify-between gap-4 pt-4">
        <div className="grid grid-cols-1 gap-5 sm:grid-cols-2">
          {renderSection(isAr ? 'الدورة التجارية' : 'Commercial State', commercialRows)}
          {renderSection(isAr ? 'مراحل التنفيذ والتوصيل' : 'Fulfillment State', fulfillmentRows)}
        </div>
        <div className="grid grid-cols-3 gap-2 border-t border-border pt-3 text-center">
          <button
            type="button"
            onClick={() => onNavigate(`${basePath}/orders?paymentStatus=${PaymentStatus.Pending}`)}
            className="rounded-lg border border-border bg-muted/50 px-2 py-2 transition-colors hover:border-[var(--merchant-warning)]"
          >
            <p className="text-sm font-bold text-[var(--merchant-warning)] tabular-nums">
              {formatNumber(paymentPending, locale)}
            </p>
            <p className="mt-0.5 text-[10px] text-muted-foreground">{isAr ? 'COD معلق' : 'Pending'}</p>
          </button>
          <button
            type="button"
            onClick={() => onNavigate(`${basePath}/orders?paymentStatus=${PaymentStatus.Collected}`)}
            className="rounded-lg border border-border bg-muted/50 px-2 py-2 transition-colors hover:border-[var(--merchant-success)]"
          >
            <p className="text-sm font-bold text-[var(--merchant-success)] tabular-nums">
              {formatNumber(paymentCollected, locale)}
            </p>
            <p className="mt-0.5 text-[10px] text-muted-foreground">{isAr ? 'محصّل' : 'Collected'}</p>
          </button>
          <button
            type="button"
            onClick={() => onNavigate(`${basePath}/orders?paymentStatus=${PaymentStatus.Voided}`)}
            className="rounded-lg border border-border bg-muted/50 px-2 py-2 transition-colors hover:border-[var(--merchant-text-secondary)]"
          >
            <p className="text-sm font-bold text-muted-foreground tabular-nums">
              {formatNumber(paymentVoided, locale)}
            </p>
            <p className="mt-0.5 text-[10px] text-muted-foreground">{isAr ? 'ملغي الدفع' : 'Voided'}</p>
          </button>
        </div>
      </CardContent>
    </Card>
  );
}
