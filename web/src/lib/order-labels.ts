import {
  FulfillmentMode,
  FulfillmentStatus,
  OrderStatus,
  PaymentStatus,
} from '@/api/contracts';

export function getOrderStatusLabel(status: OrderStatus, isAr: boolean): string {
  switch (status) {
    case OrderStatus.Pending:
      return isAr ? 'قيد الانتظار' : 'Pending';
    case OrderStatus.Confirmed:
      return isAr ? 'مؤكد' : 'Confirmed';
    case OrderStatus.Completed:
      return isAr ? 'مكتمل' : 'Completed';
    case OrderStatus.Rejected:
      return isAr ? 'مرفوض' : 'Rejected';
    case OrderStatus.Cancelled:
      return isAr ? 'ملغى' : 'Cancelled';
    default:
      return isAr ? 'غير معروف' : 'Unknown';
  }
}

export function getOrderStatusVariant(
  status: OrderStatus
): 'default' | 'secondary' | 'destructive' | 'outline' | 'success' | 'warning' {
  switch (status) {
    case OrderStatus.Completed:
      return 'success';
    case OrderStatus.Confirmed:
      return 'secondary';
    case OrderStatus.Pending:
      return 'warning';
    case OrderStatus.Rejected:
    case OrderStatus.Cancelled:
      return 'destructive';
    default:
      return 'outline';
  }
}

export function getFulfillmentStatusLabel(status: FulfillmentStatus, isAr: boolean): string {
  switch (status) {
    case FulfillmentStatus.Unfulfilled:
      return isAr ? 'لم يُجهّز بعد' : 'Unfulfilled';
    case FulfillmentStatus.Preparing:
      return isAr ? 'قيد التجهيز' : 'Preparing';
    case FulfillmentStatus.OutForDelivery:
      return isAr ? 'خرج للتوصيل' : 'Out for Delivery';
    case FulfillmentStatus.ReadyForPickup:
      return isAr ? 'جاهز للاستلام' : 'Ready for Pickup';
    case FulfillmentStatus.Delivered:
      return isAr ? 'تم التوصيل' : 'Delivered';
    case FulfillmentStatus.PickedUp:
      return isAr ? 'تم الاستلام' : 'Picked Up';
    case FulfillmentStatus.Failed:
      return isAr ? 'تعذّر التوصيل' : 'Delivery Failed';
    case FulfillmentStatus.Cancelled:
      return isAr ? 'ملغى' : 'Cancelled';
    default:
      return isAr ? 'غير معروف' : 'Unknown';
  }
}

export function getFulfillmentStatusVariant(
  status: FulfillmentStatus
): 'default' | 'secondary' | 'destructive' | 'outline' | 'success' | 'warning' {
  switch (status) {
    case FulfillmentStatus.Delivered:
    case FulfillmentStatus.PickedUp:
      return 'success';
    case FulfillmentStatus.Preparing:
    case FulfillmentStatus.OutForDelivery:
    case FulfillmentStatus.ReadyForPickup:
      return 'secondary';
    case FulfillmentStatus.Failed:
    case FulfillmentStatus.Cancelled:
      return 'destructive';
    default:
      return 'outline';
  }
}

export function getPaymentStatusLabel(status: PaymentStatus, isAr: boolean): string {
  switch (status) {
    case PaymentStatus.Pending:
      return isAr ? 'الدفع عند الاستلام (معلق)' : 'Cash on Delivery (Pending)';
    case PaymentStatus.Collected:
      return isAr ? 'تم التحصيل' : 'Collected';
    case PaymentStatus.Voided:
      return isAr ? 'ملغى' : 'Voided';
    default:
      return isAr ? 'غير معروف' : 'Unknown';
  }
}

export function getPaymentStatusVariant(
  status: PaymentStatus
): 'default' | 'secondary' | 'destructive' | 'outline' | 'success' | 'warning' {
  switch (status) {
    case PaymentStatus.Collected:
      return 'success';
    case PaymentStatus.Pending:
      return 'warning';
    case PaymentStatus.Voided:
      return 'destructive';
    default:
      return 'outline';
  }
}

export function getFulfillmentModeLabel(mode: FulfillmentMode, isAr: boolean): string {
  return mode === FulfillmentMode.Pickup
    ? isAr
      ? 'استلام من المتجر'
      : 'Store Pickup'
    : isAr
      ? 'توصيل للعنوان'
      : 'Delivery';
}
