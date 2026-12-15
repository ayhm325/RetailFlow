import { Eye } from 'lucide-react';
import { FulfillmentStatus, OrderStatus, type OrderDto } from '@/api/contracts';
import { Button } from '@/components/ui/button';
import { canCollectCodPayment, canMarkDeliveryFailed, getNextPrimaryFulfillmentStep } from './merchant-order-rules';

export interface MerchantOrderActionsProps {
  order: OrderDto;
  isAr: boolean;
  isBusy: boolean;
  onConfirm: (order: OrderDto) => void;
  onReject: (order: OrderDto) => void;
  onAdvanceFulfillment: (order: OrderDto, nextStatus: FulfillmentStatus) => void;
  onMarkDeliveryFailed: (order: OrderDto) => void;
  onCollectPayment: (order: OrderDto) => void;
  onOpenDetails: (order: OrderDto) => void;
}

export function MerchantOrderActions({
  order,
  isAr,
  isBusy,
  onConfirm,
  onReject,
  onAdvanceFulfillment,
  onMarkDeliveryFailed,
  onCollectPayment,
  onOpenDetails,
}: MerchantOrderActionsProps) {
  const nextFulfillment = getNextPrimaryFulfillmentStep(order, isAr);

  return (
    <div className="flex flex-wrap items-center gap-1">
      {order.orderStatus === OrderStatus.Pending && (
        <>
          <Button size="sm" className="min-h-8 px-2.5 text-xs" specularProps={{ webgl: false }} disabled={isBusy} onClick={() => onConfirm(order)}>
            {isAr ? 'تأكيد' : 'Confirm'}
          </Button>
          <Button size="sm" variant="destructive" className="min-h-8 px-2.5 text-xs" specularProps={{ webgl: false }} disabled={isBusy} onClick={() => onReject(order)}>
            {isAr ? 'رفض' : 'Reject'}
          </Button>
        </>
      )}

      {nextFulfillment && (
        <Button
          size="sm"
          variant="secondary"
          className="min-h-8 px-2.5 text-xs"
          specularProps={{ webgl: false }}
          disabled={isBusy}
          onClick={() => onAdvanceFulfillment(order, nextFulfillment.nextStatus)}
        >
          {nextFulfillment.label}
        </Button>
      )}

      {canMarkDeliveryFailed(order) && (
        <Button size="sm" variant="outline" className="min-h-8 px-2.5 text-xs" specularProps={{ webgl: false }} disabled={isBusy} onClick={() => onMarkDeliveryFailed(order)}>
          {isAr ? 'تعذر التوصيل' : 'Mark Failed'}
        </Button>
      )}

      {canCollectCodPayment(order) && (
        <Button size="sm" effect="specular" className="min-h-8 px-2.5 text-xs" specularProps={{ webgl: false }} disabled={isBusy} onClick={() => onCollectPayment(order)}>
          {isAr ? 'تحصيل الدفع' : 'Collect COD'}
        </Button>
      )}

      <Button
        size="sm"
        variant="ghost"
        className="min-h-8 px-2.5 text-xs"
        specularProps={{ webgl: false }}
        onClick={() => onOpenDetails(order)}
        aria-label={isAr ? `تفاصيل الطلب ${order.orderNumber}` : `Order details for ${order.orderNumber}`}
      >
        <Eye className="size-3.5" aria-hidden="true" />
        <span>{isAr ? 'التفاصيل' : 'Details'}</span>
      </Button>
    </div>
  );
}
