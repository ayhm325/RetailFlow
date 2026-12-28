import { GitBranch } from 'lucide-react';
import {
  FulfillmentStatus,
  OrderStatus,
  PaymentStatus,
  type MerchantOrderPipelineDto,
} from '@/api/contracts';
import { Card, CardContent, CardDescription, CardHeader, CardTitle } from '@/components/ui/card';
import { formatNumber } from '@/lib/format';
import { MerchantCategoryBar } from '../shared/charts';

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

        {/* Tremor-style Segmented Status Distribution Bar */}
        <MerchantCategoryBar
          segments={rows.map(r => ({
            key: r.key,
            label: r.label,
            value: r.count,
            color: r.barColor,
          }))}
          locale={locale}
          isAr={isAr}
          showLegend={false}
          ariaLabel={
            isAr
              ? `${title}: ${rows.filter(r => r.count > 0).map(r => `${r.label} ${formatNumber(r.count, locale)}`).join('، ') || 'لا توجد طلبات'}`
              : `${title}: ${rows.filter(r => r.count > 0).map(r => `${r.label} ${formatNumber(r.count, locale)}`).join(', ') || 'no orders'}`
          }
        />

        {/* Crisp aligned rows: indicator bar + label | count | % */}
        <ul className="space-y-0.5">
          {rows.map(row => {
            const pct = total > 0 ? Math.round((row.count / total) * 100) : 0;
            return (
              <li key={row.key}>
                <button
                  type="button"
                  onClick={() => onNavigate(row.href)}
                  className="flex min-h-10 w-full items-center justify-between gap-2 rounded-lg px-2 py-1.5 text-xs transition-colors hover:bg-[var(--merchant-surface-hover)] focus-visible:outline-2 focus-visible:outline-ring sm:min-h-0"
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
    <Card data-testid="order-pipeline-card" className="rf-card-default flex h-full flex-col overflow-hidden py-0">
      <CardHeader className="border-b border-border px-5 py-4">
        <CardTitle className="flex items-center gap-2 text-[15px] font-semibold">
          <GitBranch className="size-4 text-[var(--merchant-primary)]" aria-hidden="true" />
          <span>{isAr ? 'مسار الطلبات' : 'Order Pipeline'}</span>
        </CardTitle>
        <CardDescription className="text-[12px]">
          {isAr
            ? 'توزيع الطلبات عبر الأبعاد المستقلة — اضغط أي حالة للتصفية المباشرة.'
            : 'Independent order status distributions — click any status to filter Orders.'}
        </CardDescription>
      </CardHeader>
      <CardContent className="flex flex-1 flex-col justify-between gap-5 px-5 py-4">
        <div className="grid grid-cols-1 gap-5 sm:grid-cols-2">
          {renderSection(isAr ? 'الدورة التجارية' : 'Commercial State', commercialRows)}
          {renderSection(isAr ? 'مراحل التنفيذ والتوصيل' : 'Fulfillment State', fulfillmentRows)}
        </div>
        <div className="space-y-2 border-t border-border pt-3.5">
          <div className="flex items-center justify-between gap-2">
            <h3 className="text-[11px] font-semibold tracking-wide text-muted-foreground">
              {isAr ? 'حالة الدفع (COD)' : 'Payment State'}
            </h3>
            <span className="text-[11px] font-medium text-muted-foreground tabular-nums">
              {formatNumber(paymentPending + paymentCollected + paymentVoided, locale)} {isAr ? 'طلب' : 'total'}
            </span>
          </div>
          <div className="grid grid-cols-3 divide-x divide-border overflow-hidden rounded-xl border border-border bg-[var(--merchant-surface-secondary)]/45 text-center rtl:divide-x-reverse">
            <button
              type="button"
              onClick={() => onNavigate(`${basePath}/orders?paymentStatus=${PaymentStatus.Pending}`)}
              className="min-h-12 px-2 py-2.5 transition-colors hover:bg-[var(--merchant-warning-soft)]/55 focus-visible:outline-2 focus-visible:outline-inset focus-visible:outline-ring"
            >
              <p className="text-sm font-bold text-[var(--merchant-warning)] tabular-nums">
                {formatNumber(paymentPending, locale)}
              </p>
              <p className="mt-0.5 text-[10.5px] font-medium text-muted-foreground">{isAr ? 'COD معلق' : 'Pending'}</p>
            </button>
            <button
              type="button"
              onClick={() => onNavigate(`${basePath}/orders?paymentStatus=${PaymentStatus.Collected}`)}
              className="min-h-12 px-2 py-2.5 transition-colors hover:bg-[var(--merchant-success-soft)]/55 focus-visible:outline-2 focus-visible:outline-inset focus-visible:outline-ring"
            >
              <p className="text-sm font-bold text-[var(--merchant-success)] tabular-nums">
                {formatNumber(paymentCollected, locale)}
              </p>
              <p className="mt-0.5 text-[10.5px] font-medium text-muted-foreground">{isAr ? 'محصّل' : 'Collected'}</p>
            </button>
            <button
              type="button"
              onClick={() => onNavigate(`${basePath}/orders?paymentStatus=${PaymentStatus.Voided}`)}
              className="min-h-12 px-2 py-2.5 transition-colors hover:bg-[var(--merchant-surface-hover)] focus-visible:outline-2 focus-visible:outline-inset focus-visible:outline-ring"
            >
              <p className="text-sm font-bold text-muted-foreground tabular-nums">
                {formatNumber(paymentVoided, locale)}
              </p>
              <p className="mt-0.5 text-[10.5px] font-medium text-muted-foreground">{isAr ? 'ملغي الدفع' : 'Voided'}</p>
            </button>
          </div>
        </div>
      </CardContent>
    </Card>
  );
}
