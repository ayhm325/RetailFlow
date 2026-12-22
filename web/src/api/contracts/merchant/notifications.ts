export const MerchantNotificationEventType = {
  NewOrderPlaced: 1,
  OrderCancelledByCustomer: 2,
  DeliveryFailed: 3,
  CodPaymentCollected: 4,
  OrderReservationExpired: 5,
} as const;
export type MerchantNotificationEventType =
  (typeof MerchantNotificationEventType)[keyof typeof MerchantNotificationEventType];

export const MerchantNotificationSeverity = {
  Info: 1,
  Warning: 2,
  Critical: 3,
} as const;
export type MerchantNotificationSeverity =
  (typeof MerchantNotificationSeverity)[keyof typeof MerchantNotificationSeverity];

export interface MerchantNotificationDto {
  id: string;
  eventType: MerchantNotificationEventType;
  severity: MerchantNotificationSeverity;
  resourceType: string;
  resourceId: string;
  titleKey: string;
  bodyKey: string;
  data: Record<string, string>;
  createdAtUtc: string;
  readAtUtc: string | null;
  isRead: boolean;
}

export interface PagedMerchantNotificationsResponse {
  items: MerchantNotificationDto[];
  totalCount: number;
  unreadCount: number;
  page: number;
  pageSize: number;
  totalPages: number;
}

export interface MerchantNotificationUnreadCountDto {
  unreadCount: number;
}
