import {
  MerchantNotificationEventType,
  MerchantNotificationSeverity,
  type MerchantNotificationDto,
} from '@/api/contracts';

export interface LocalizedNotificationContent {
  title: string;
  body: string;
  severityLabel: string;
  href: string;
}

export function formatNotificationContent(
  notification: MerchantNotificationDto,
  slug: string,
  isAr: boolean
): LocalizedNotificationContent {
  const d = notification.data ?? {};
  const orderNumber = d.orderNumber ?? '';
  const total = d.total ?? '';
  const currency = d.currencyCode ?? '';
  const reasonCode = d.failureReasonCode ?? '';

  let title: string;
  let body: string;

  switch (notification.eventType) {
    case MerchantNotificationEventType.NewOrderPlaced:
      title = isAr ? `طلب جديد ${orderNumber}` : `New order ${orderNumber}`;
      body = isAr
        ? `تم استلام طلب جديد بقيمة ${total} ${currency}.`
        : `A new order of ${total} ${currency} has been placed.`;
      break;
    case MerchantNotificationEventType.OrderCancelledByCustomer:
      title = isAr ? `إلغاء الطلب ${orderNumber}` : `Order ${orderNumber} cancelled`;
      body = isAr
        ? 'قام العميل بإلغاء الطلب وإعادة تحرير الحجز.'
        : 'Customer cancelled the order and stock reservations were released.';
      break;
    case MerchantNotificationEventType.DeliveryFailed:
      title = isAr ? `تعذر توصيل الطلب ${orderNumber}` : `Delivery failed for ${orderNumber}`;
      body = isAr
        ? `فشلت محاولة التوصيل (${reasonCode}). يرجى مراجعة التصحيح أو التصرف بالمخزون.`
        : `Delivery attempt failed (${reasonCode}). Review destination or inventory disposition.`;
      break;
    case MerchantNotificationEventType.CodPaymentCollected:
      title = isAr ? `تحصيل الدفع عند الاستلام ${orderNumber}` : `COD collected for ${orderNumber}`;
      body = isAr
        ? `تم تأكيد تحصيل مبلغ ${total} ${currency} نقداً عند الاستلام.`
        : `Cash on delivery payment of ${total} ${currency} has been collected.`;
      break;
    case MerchantNotificationEventType.OrderReservationExpired:
      title = isAr ? `انتهاء حجز الطلب ${orderNumber}` : `Reservation expired for ${orderNumber}`;
      body = isAr
        ? 'انتهت مهلة الحجز المبدئي للطلب وتم تحرير الكمية.'
        : 'Pending order reservation expired and inventory was released.';
      break;
    default:
      title = isAr ? 'إشعار المتجر' : 'Store notification';
      body = isAr ? 'يوجد تحديث تشغيلي جديد.' : 'There is a new operational update.';
      break;
  }

  const severityLabel =
    notification.severity === MerchantNotificationSeverity.Critical
      ? isAr
        ? 'عاجل'
        : 'Critical'
      : notification.severity === MerchantNotificationSeverity.Warning
        ? isAr
          ? 'تنبيه'
          : 'Warning'
        : isAr
          ? 'معلومة'
          : 'Info';

  const base = `/s/${encodeURIComponent(slug)}/merchant`;
  const href =
    notification.resourceType === 'order' && notification.resourceId
      ? `${base}/orders?orderId=${encodeURIComponent(notification.resourceId)}`
      : `${base}/overview`;

  return { title, body, severityLabel, href };
}

export function formatRelativeNotificationTime(isoUtc: string, isAr: boolean): string {
  const date = new Date(isoUtc);
  if (Number.isNaN(date.getTime())) {
    return isoUtc;
  }

  const diffSeconds = Math.max(0, Math.floor((Date.now() - date.getTime()) / 1000));
  if (diffSeconds < 60) {
    return isAr ? 'الآن' : 'Just now';
  }
  const diffMinutes = Math.floor(diffSeconds / 60);
  if (diffMinutes < 60) {
    return isAr ? `منذ ${diffMinutes} د` : `${diffMinutes}m ago`;
  }
  const diffHours = Math.floor(diffMinutes / 60);
  if (diffHours < 24) {
    return isAr ? `منذ ${diffHours} س` : `${diffHours}h ago`;
  }
  const diffDays = Math.floor(diffHours / 24);
  if (diffDays < 7) {
    return isAr ? `منذ ${diffDays} ي` : `${diffDays}d ago`;
  }

  return new Intl.DateTimeFormat(isAr ? 'ar-JO' : 'en-US', {
    dateStyle: 'medium',
    timeStyle: 'short',
    numberingSystem: 'latn',
  }).format(date);
}
