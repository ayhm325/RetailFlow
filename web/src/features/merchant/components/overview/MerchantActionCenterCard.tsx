import { AlertTriangle, CheckCircle2, ClipboardList, Info, ShieldAlert } from 'lucide-react';
import type { MerchantActionCenterItemDto } from '@/api/contracts';
import { Badge } from '@/components/ui/badge';
import { Button } from '@/components/ui/button';
import { Card, CardContent, CardDescription, CardHeader, CardTitle } from '@/components/ui/card';
import { formatMoneyAmount, formatNumber } from '@/lib/format';

interface MerchantActionCenterCardProps {
  items: MerchantActionCenterItemDto[];
  basePath: string;
  currencyCode: string;
  locale: string;
  isAr: boolean;
  loading?: boolean;
  onNavigate: (to: string) => void;
  onOpenOrderById?: (orderId: string) => void;
}

function formatAge(minutes: number | null, isAr: boolean, locale: string): string | null {
  if (minutes === null || minutes < 0) return null;
  if (minutes < 60) {
    return isAr ? `منذ ${formatNumber(minutes, locale)} د` : `${formatNumber(minutes, locale)}m ago`;
  }
  const hours = Math.floor(minutes / 60);
  if (hours < 24) {
    return isAr ? `منذ ${formatNumber(hours, locale)} س` : `${formatNumber(hours, locale)}h ago`;
  }
  const days = Math.floor(hours / 24);
  return isAr ? `منذ ${formatNumber(days, locale)} ي` : `${formatNumber(days, locale)}d ago`;
}

function getSeverityBadge(severity: string, isAr: boolean) {
  switch (severity) {
    case 'critical':
      return { variant: 'destructive' as const, label: isAr ? 'حرج' : 'Critical', Icon: ShieldAlert };
    case 'high':
      return { variant: 'warning' as const, label: isAr ? 'عالي' : 'High', Icon: AlertTriangle };
    case 'warning':
      return { variant: 'warning' as const, label: isAr ? 'تنبيه' : 'Warning', Icon: AlertTriangle };
    default:
      return { variant: 'info' as const, label: isAr ? 'إعداد' : 'Setup', Icon: Info };
  }
}

function getQueueTitle(item: MerchantActionCenterItemDto, isAr: boolean, locale: string): string {
  const count = formatNumber(item.affectedCount, locale);
  switch (item.queueType) {
    case 'failed_delivery':
      return isAr ? `${count} توصيل متعثر يتطلب استرداد` : `${count} failed deliveries requiring recovery`;
    case 'pending_disposition':
      return isAr ? `${count} محاولة بانتظار تسوية المخزون` : `${count} failed/cancelled attempts awaiting disposition`;
    case 'delayed_fulfillment':
      return isAr ? `${count} طلب متأخر عن وقت التجهيز/التوصيل` : `${count} orders exceeding fulfillment SLA`;
    case 'awaiting_cod':
      return isAr ? `${count} طلب مُسلّم بانتظار تحصيل COD` : `${count} delivered/picked-up orders awaiting COD`;
    case 'pending_confirmation':
      return isAr ? `${count} طلب معلق بانتظار التأكيد` : `${count} pending orders awaiting confirmation`;
    case 'out_of_stock':
      return isAr ? `${count} منتج منشور نافد المخزون` : `${count} published products out of stock`;
    case 'low_stock':
      return isAr ? `${count} منتج منشور منخفض المخزون` : `${count} published products low on stock`;
    case 'store_setup':
      if (item.reason === 'DeliveryWithoutActiveZones') {
        return isAr ? 'التوصيل مفعّل بدون مناطق توصيل نشطة' : 'Delivery enabled with 0 active delivery zones';
      }
      if (item.reason === 'NoPublishedProducts') {
        return isAr ? 'لا توجد منتجات منشورة في المتجر' : 'No published products in storefront';
      }
      return isAr ? 'العنوان العام للمتجر غير مكتمل' : 'Public store address not configured';
    default:
      return item.id;
  }
}

export function MerchantActionCenterCard({
  items,
  basePath,
  currencyCode,
  locale,
  isAr,
  loading = false,
  onNavigate,
  onOpenOrderById,
}: MerchantActionCenterCardProps) {
  return (
    <Card data-testid="action-center-card">
      <CardHeader className="pb-3">
        <CardTitle className="flex items-center gap-2 text-lg">
          <ClipboardList className="size-4 text-primary" aria-hidden="true" />
          <span>{isAr ? 'مركز الإجراءات التشغيلية' : 'Action Center'}</span>
        </CardTitle>
        <CardDescription className="text-[13px]">
          {isAr
            ? 'أولويات المتجر الفعلية مرتبة حسب الخطورة وأقدم حالة غير محلولة.'
            : 'Store-wide operational queues prioritized by severity and oldest unresolved occurrence.'}
        </CardDescription>
      </CardHeader>
      <CardContent>
        {loading && items.length === 0 ? (
          <p className="text-xs text-muted-foreground">
            {isAr ? 'جارٍ فحص حالة العمليات...' : 'Checking store operational queues...'}
          </p>
        ) : items.length === 0 ? (
          <div className="flex items-center gap-3 rounded-[var(--radius-control)] border border-[var(--merchant-success)] bg-[var(--merchant-success-soft)] p-4 text-xs text-[var(--merchant-success)]">
            <CheckCircle2 className="size-5 shrink-0 text-[var(--merchant-success)]" aria-hidden="true" />
            <p>
              {isAr
                ? 'لا توجد مهام تشغيلية معلقة أو تنبيهات مخزون عبر المتجر حالياً.'
                : 'All caught up — no unresolved operational queues or stock alerts across the store.'}
            </p>
          </div>
        ) : (
          <ul className="grid grid-cols-1 gap-2.5 md:grid-cols-2">
            {items.map(item => {
              const sev = getSeverityBadge(item.severity, isAr);
              const age = formatAge(item.oldestAgeMinutes, isAr, locale);
              const canOpenOrderDirectly =
                Boolean(onOpenOrderById && item.oldestOrderId) &&
                (item.queueType === 'failed_delivery' || item.queueType === 'pending_disposition');

              return (
                <li
                  key={item.id}
                  className="flex flex-col justify-between gap-2.5 rounded-[var(--radius-control)] border border-border bg-well/60 p-3 text-xs"
                >
                  <div className="space-y-1.5">
                    <div className="flex flex-wrap items-center justify-between gap-2">
                      <Badge variant={sev.variant}>
                        <sev.Icon className="size-3" aria-hidden="true" />
                        <span>{sev.label}</span>
                      </Badge>
                      {age && <span className="text-[11px] text-muted-foreground">{age}</span>}
                    </div>
                    <p className="font-semibold text-foreground">{getQueueTitle(item, isAr, locale)}</p>
                    <div className="flex flex-wrap gap-x-3 gap-y-1 text-[11px] text-muted-foreground">
                      {item.oldestOrderNumber && (
                        <span>
                          {isAr ? 'الأقدم:' : 'Oldest:'}{' '}
                          <bdi dir="ltr" className="font-mono text-foreground">
                            {item.oldestOrderNumber}
                          </bdi>
                        </span>
                      )}
                      {item.outstandingAmount !== null && item.outstandingAmount > 0 && (
                        <span>
                          {isAr ? 'المبلغ المستحق:' : 'Outstanding:'}{' '}
                          <bdi dir="ltr" className="font-mono text-[var(--merchant-accent-gold)]">
                            {formatMoneyAmount(item.outstandingAmount, locale, currencyCode)} {currencyCode}
                          </bdi>
                        </span>
                      )}
                      {item.attemptsUsed !== null && item.maxAttempts !== null && (
                        <span>
                          {isAr ? 'المحاولات:' : 'Attempts:'} {formatNumber(item.attemptsUsed, locale)}/{formatNumber(item.maxAttempts, locale)}
                        </span>
                      )}
                      {item.requiresAddressCorrection && (
                        <span className="text-[var(--merchant-danger)]">
                          {isAr ? 'يتطلب تصحيح العنوان' : 'Address correction required'}
                        </span>
                      )}
                    </div>
                  </div>

                  <div className="flex flex-wrap items-center gap-2 pt-1">
                    {canOpenOrderDirectly ? (
                      <Button
                        type="button"
                        size="sm"
                        variant="outline"
                        className="min-h-8 text-[11px]"
                        onClick={() => onOpenOrderById!(item.oldestOrderId!)}
                      >
                        {isAr ? 'فتح الاسترداد' : 'Open Recovery'}
                      </Button>
                    ) : null}
                    <Button
                      type="button"
                      size="sm"
                      variant={canOpenOrderDirectly ? 'ghost' : 'outline'}
                      className="min-h-8 text-[11px]"
                      onClick={() => onNavigate(`${basePath}/${item.targetRoute}`)}
                    >
                      {isAr ? 'عرض القائمة' : 'View Queue'}
                    </Button>
                  </div>
                </li>
              );
            })}
          </ul>
        )}
      </CardContent>
    </Card>
  );
}
