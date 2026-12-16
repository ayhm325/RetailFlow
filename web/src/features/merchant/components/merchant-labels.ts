import {
  AlertCircle,
  AlertTriangle,
  BadgeCheck,
  Ban,
  Banknote,
  Boxes,
  Check,
  CheckCircle2,
  CircleDashed,
  Clock,
  HelpCircle,
  Lock,
  Package,
  PackageCheck,
  RotateCcw,
  Store,
  Trash2,
  Truck,
  Unlock,
  XCircle,
  type LucideIcon,
} from 'lucide-react';
import { ApiError } from '@/api/client';
import {
  DeliveryFailureCategory,
  DeliveryFailureReasonCode,
  FulfillmentAttemptStatus,
  FulfillmentMode,
  FulfillmentStatus,
  InventoryReservationStatus,
  OrderReservationSummary,
  OrderStatus,
  PaymentStatus,
} from '@/api/contracts';

export type BadgeTone =
  | 'default'
  | 'secondary'
  | 'success'
  | 'warning'
  | 'destructive'
  | 'outline'
  | 'info'
  | 'neutral';

export interface StatusPresentation {
  label: string;
  variant: BadgeTone;
  icon: LucideIcon;
}

export function getOrderStatusPresentation(status: OrderStatus, isAr: boolean): StatusPresentation {
  switch (status) {
    case OrderStatus.Pending:
      return { label: isAr ? 'قيد الانتظار' : 'Pending', variant: 'warning', icon: Clock };
    case OrderStatus.Confirmed:
      return { label: isAr ? 'مؤكد' : 'Confirmed', variant: 'info', icon: CheckCircle2 };
    case OrderStatus.Completed:
      return { label: isAr ? 'مكتمل' : 'Completed', variant: 'success', icon: BadgeCheck };
    case OrderStatus.Rejected:
      return { label: isAr ? 'مرفوض' : 'Rejected', variant: 'destructive', icon: XCircle };
    case OrderStatus.Cancelled:
      return { label: isAr ? 'ملغي' : 'Cancelled', variant: 'neutral', icon: Ban };
    default:
      return { label: isAr ? 'غير معروف' : 'Unknown', variant: 'neutral', icon: HelpCircle };
  }
}

export function getFulfillmentStatusPresentation(
  status: FulfillmentStatus,
  isAr: boolean
): StatusPresentation {
  switch (status) {
    case FulfillmentStatus.Unfulfilled:
      return { label: isAr ? 'غير مُجهز' : 'Unfulfilled', variant: 'neutral', icon: CircleDashed };
    case FulfillmentStatus.Preparing:
      return { label: isAr ? 'قيد التجهيز' : 'Preparing', variant: 'info', icon: Package };
    case FulfillmentStatus.OutForDelivery:
      return { label: isAr ? 'خرج للتوصيل' : 'Out for Delivery', variant: 'info', icon: Truck };
    case FulfillmentStatus.ReadyForPickup:
      return { label: isAr ? 'جاهز للاستلام' : 'Ready for Pickup', variant: 'info', icon: Store };
    case FulfillmentStatus.Delivered:
      return { label: isAr ? 'تم التوصيل' : 'Delivered', variant: 'success', icon: PackageCheck };
    case FulfillmentStatus.PickedUp:
      return { label: isAr ? 'تم الاستلام' : 'Picked Up', variant: 'success', icon: PackageCheck };
    case FulfillmentStatus.Failed:
      return { label: isAr ? 'فشل التوصيل' : 'Delivery Failed', variant: 'destructive', icon: AlertTriangle };
    case FulfillmentStatus.Cancelled:
      return { label: isAr ? 'تنفيذ ملغي' : 'Cancelled', variant: 'neutral', icon: Ban };
    default:
      return { label: isAr ? 'غير معروف' : 'Unknown', variant: 'neutral', icon: HelpCircle };
  }
}

export function getPaymentStatusPresentation(
  status: PaymentStatus,
  isAr: boolean
): StatusPresentation {
  switch (status) {
    case PaymentStatus.Pending:
      return { label: isAr ? 'الدفع عند الاستلام (معلق)' : 'COD Pending', variant: 'warning', icon: Banknote };
    case PaymentStatus.Collected:
      return { label: isAr ? 'تم التحصيل' : 'Collected', variant: 'success', icon: CheckCircle2 };
    case PaymentStatus.Voided:
      return { label: isAr ? 'ملغي الدفع' : 'Voided', variant: 'neutral', icon: Ban };
    default:
      return { label: isAr ? 'غير معروف' : 'Unknown', variant: 'neutral', icon: HelpCircle };
  }
}

export function getFulfillmentModeLabel(mode: FulfillmentMode, isAr: boolean): string {
  switch (mode) {
    case FulfillmentMode.Delivery:
      return isAr ? 'توصيل' : 'Delivery';
    case FulfillmentMode.Pickup:
      return isAr ? 'استلام من المتجر' : 'Store Pickup';
    default:
      return isAr ? 'غير محدد' : 'Unspecified';
  }
}

export function getOrderReservationSummaryPresentation(
  summary: OrderReservationSummary,
  isAr: boolean
): StatusPresentation {
  switch (summary) {
    case OrderReservationSummary.Active:
      return { label: isAr ? 'حجز نشط' : 'Active Reservation', variant: 'info', icon: Lock };
    case OrderReservationSummary.ReturnPending:
      return { label: isAr ? 'بانتظار إرجاع المخزون' : 'Return Pending', variant: 'warning', icon: RotateCcw };
    case OrderReservationSummary.PartiallyResolved:
      return { label: isAr ? 'تسوية جزئية' : 'Partially Resolved', variant: 'warning', icon: RotateCcw };
    case OrderReservationSummary.Settled:
      return { label: isAr ? 'مغلق' : 'Settled', variant: 'success', icon: Check };
    default:
      return { label: isAr ? 'غير معروف' : 'Unknown', variant: 'neutral', icon: HelpCircle };
  }
}

export function getItemReservationStatusPresentation(
  status: InventoryReservationStatus,
  isAr: boolean
): StatusPresentation {
  switch (status) {
    case InventoryReservationStatus.Active:
      return { label: isAr ? 'محجوز' : 'Reserved', variant: 'info', icon: Lock };
    case InventoryReservationStatus.ReturnPending:
      return { label: isAr ? 'مرتجع معلق' : 'Return Pending', variant: 'warning', icon: RotateCcw };
    case InventoryReservationStatus.Released:
      return { label: isAr ? 'مُحرر' : 'Released', variant: 'neutral', icon: Unlock };
    case InventoryReservationStatus.Committed:
      return { label: isAr ? 'مُثبّت' : 'Committed', variant: 'success', icon: Check };
    case InventoryReservationStatus.WrittenOff:
      return { label: isAr ? 'مشطوب' : 'Written Off', variant: 'destructive', icon: Trash2 };
    default:
      return { label: isAr ? 'غير معروف' : 'Unknown', variant: 'neutral', icon: HelpCircle };
  }
}

export function getItemReservationStatusLabel(
  status: InventoryReservationStatus,
  isAr: boolean
): string {
  return getItemReservationStatusPresentation(status, isAr).label;
}

export function getInventoryAvailabilityPresentation(
  availableQuantity: number,
  isAr: boolean
): StatusPresentation {
  if (!Number.isFinite(availableQuantity)) {
    return { label: isAr ? 'غير معروف' : 'Unknown', variant: 'neutral', icon: HelpCircle };
  }
  if (availableQuantity > 0) {
    return { label: isAr ? 'متوفر' : 'In Stock', variant: 'success', icon: Boxes };
  }
  return { label: isAr ? 'نفد المخزون' : 'Out of Stock', variant: 'warning', icon: AlertCircle };
}

export function getAttemptStatusPresentation(
  status: FulfillmentAttemptStatus,
  isAr: boolean
): StatusPresentation {
  switch (status) {
    case FulfillmentAttemptStatus.Prepared:
      return { label: isAr ? 'تم التجهيز' : 'Prepared', variant: 'info', icon: Package };
    case FulfillmentAttemptStatus.Dispatched:
      return { label: isAr ? 'أُرسل للتوصيل' : 'Dispatched', variant: 'info', icon: Truck };
    case FulfillmentAttemptStatus.Delivered:
      return { label: isAr ? 'تم التسليم' : 'Delivered', variant: 'success', icon: PackageCheck };
    case FulfillmentAttemptStatus.Failed:
      return { label: isAr ? 'فشلت المحاولة' : 'Failed', variant: 'destructive', icon: AlertTriangle };
    case FulfillmentAttemptStatus.Abandoned:
      return { label: isAr ? 'متوقف' : 'Abandoned', variant: 'neutral', icon: Ban };
    case FulfillmentAttemptStatus.Cancelled:
      return { label: isAr ? 'ملغاة' : 'Cancelled', variant: 'neutral', icon: Ban };
    default:
      return { label: isAr ? 'غير معروف' : 'Unknown', variant: 'neutral', icon: HelpCircle };
  }
}

export function getDeliveryFailureCategoryLabel(
  category: DeliveryFailureCategory | null | undefined,
  isAr: boolean
): string {
  switch (category) {
    case DeliveryFailureCategory.Temporary:
      return isAr ? 'مؤقت (قابل لإعادة المحاولة)' : 'Temporary (Retryable)';
    case DeliveryFailureCategory.RequiresCorrection:
      return isAr ? 'يتطلب تصحيح العنوان/التواصل' : 'Requires Correction';
    case DeliveryFailureCategory.NonRecoverable:
      return isAr ? 'غير قابل للاسترداد' : 'Non-Recoverable';
    default:
      return '';
  }
}

export interface FailureReasonOption {
  code: DeliveryFailureReasonCode;
  labelAr: string;
  labelEn: string;
}

export const DELIVERY_FAILURE_REASON_OPTIONS: readonly FailureReasonOption[] = [
  {
    code: DeliveryFailureReasonCode.CustomerUnavailable,
    labelAr: 'العميل غير متواجد',
    labelEn: 'Customer unavailable',
  },
  {
    code: DeliveryFailureReasonCode.NoAnswer,
    labelAr: 'لا يوجد رد من العميل',
    labelEn: 'No answer',
  },
  {
    code: DeliveryFailureReasonCode.RescheduleRequested,
    labelAr: 'طلب العميل تأجيل الموعد',
    labelEn: 'Reschedule requested',
  },
  {
    code: DeliveryFailureReasonCode.IncompleteAddress,
    labelAr: 'العنوان غير مكتمل',
    labelEn: 'Incomplete address',
  },
  {
    code: DeliveryFailureReasonCode.WrongPhoneNumber,
    labelAr: 'رقم الهاتف غير صحيح',
    labelEn: 'Wrong phone number',
  },
  {
    code: DeliveryFailureReasonCode.AccessRestricted,
    labelAr: 'تعذر الوصول للموقع',
    labelEn: 'Access restricted',
  },
  {
    code: DeliveryFailureReasonCode.CustomerRefused,
    labelAr: 'رفض العميل استلام الطلب',
    labelEn: 'Customer refused delivery',
  },
  {
    code: DeliveryFailureReasonCode.FraudSuspected,
    labelAr: 'اشتباه في الطلب',
    labelEn: 'Suspected fraud',
  },
  {
    code: DeliveryFailureReasonCode.RestrictedArea,
    labelAr: 'منطقة خارج نطاق التغطية',
    labelEn: 'Restricted area',
  },
  {
    code: DeliveryFailureReasonCode.DamagedInTransit,
    labelAr: 'تلف أثناء النقل',
    labelEn: 'Damaged in transit',
  },
  {
    code: DeliveryFailureReasonCode.LostInTransit,
    labelAr: 'فقدان أثناء النقل',
    labelEn: 'Lost in transit',
  },
];

export function getDeliveryFailureReasonLabel(
  code: DeliveryFailureReasonCode | null | undefined,
  isAr: boolean
): string {
  if (!code) return '';
  const match = DELIVERY_FAILURE_REASON_OPTIONS.find(o => o.code === code);
  if (match) return isAr ? match.labelAr : match.labelEn;
  if (code === DeliveryFailureReasonCode.LegacyUnknown) {
    return isAr ? 'سبب غير محدد' : 'Unspecified failure';
  }
  return isAr ? 'سبب آخر' : 'Other reason';
}

const CONCURRENCY_CODES = new Set([
  'order_concurrency_conflict',
  'order_precondition_failed',
  'precondition_required',
  'inventory_concurrency_conflict',
  'concurrency_conflict',
]);

export function isAbortError(err: unknown): boolean {
  return (
    (err instanceof DOMException && err.name === 'AbortError') ||
    (err instanceof Error && err.name === 'AbortError')
  );
}

export function isConcurrencyConflictError(err: unknown): boolean {
  if (!(err instanceof ApiError)) return false;
  if (err.status === 412 || err.status === 428) return true;
  if (err.status === 409 && err.code && CONCURRENCY_CODES.has(err.code)) return true;
  return false;
}

export function toApiError(err: unknown, fallbackMessage: string): ApiError {
  if (err instanceof ApiError) return err;
  if (err instanceof Error) return new ApiError(0, { detail: err.message }, err.message);
  return new ApiError(0, { detail: fallbackMessage }, fallbackMessage);
}
