import {
  FulfillmentMode,
  FulfillmentStatus,
  OrderStatus,
  PaymentStatus,
  type OrderDto,
} from '@/api/contracts';

export interface NextPrimaryFulfillmentStep {
  nextStatus: FulfillmentStatus;
  label: string;
}

export function canCollectCodPayment(order: OrderDto): boolean {
  return (
    order.orderStatus === OrderStatus.Confirmed &&
    order.paymentStatus === PaymentStatus.Pending &&
    (order.fulfillmentStatus === FulfillmentStatus.Delivered ||
      order.fulfillmentStatus === FulfillmentStatus.PickedUp)
  );
}

export function canMarkDeliveryFailed(order: OrderDto): boolean {
  return (
    order.orderStatus === OrderStatus.Confirmed &&
    order.fulfillmentMode === FulfillmentMode.Delivery &&
    order.fulfillmentStatus === FulfillmentStatus.OutForDelivery
  );
}

export function getNextPrimaryFulfillmentStep(
  order: OrderDto,
  isAr: boolean,
): NextPrimaryFulfillmentStep | null {
  if (order.orderStatus !== OrderStatus.Confirmed) return null;

  if (order.fulfillmentStatus === FulfillmentStatus.Unfulfilled) {
    return {
      nextStatus: FulfillmentStatus.Preparing,
      label: isAr ? 'بدء التجهيز' : 'Start Preparing',
    };
  }

  if (order.fulfillmentMode === FulfillmentMode.Delivery) {
    if (order.fulfillmentStatus === FulfillmentStatus.Preparing) {
      const attemptCount = (order.fulfillmentAttempts ?? []).filter(
        attempt => attempt.attemptNumber !== null,
      ).length;
      if (attemptCount >= 3) return null;
      return {
        nextStatus: FulfillmentStatus.OutForDelivery,
        label: isAr ? 'إرسال للتوصيل' : 'Dispatch Delivery',
      };
    }
    if (order.fulfillmentStatus === FulfillmentStatus.OutForDelivery) {
      return {
        nextStatus: FulfillmentStatus.Delivered,
        label: isAr ? 'تم التوصيل' : 'Mark Delivered',
      };
    }
  } else if (order.fulfillmentMode === FulfillmentMode.Pickup) {
    if (order.fulfillmentStatus === FulfillmentStatus.Preparing) {
      return {
        nextStatus: FulfillmentStatus.ReadyForPickup,
        label: isAr ? 'جاهز للاستلام' : 'Ready for Pickup',
      };
    }
    if (order.fulfillmentStatus === FulfillmentStatus.ReadyForPickup) {
      return {
        nextStatus: FulfillmentStatus.PickedUp,
        label: isAr ? 'تم الاستلام' : 'Mark Picked Up',
      };
    }
  }

  return null;
}
