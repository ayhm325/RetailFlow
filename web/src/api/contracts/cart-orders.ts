import type {
  DeliveryFailureCategory,
  DeliveryFailureReasonCode,
  FulfillmentAttemptStatus,
  FulfillmentMode,
  FulfillmentStatus,
  InventoryReservationStatus,
  OrderReservationSummary,
  OrderStatus,
  PaymentStatus,
  ReturnDisposition,
} from './common';

export interface CartItemDto {
  productId: string;
  productName: string;
  sku: string | null;
  unitPrice: number;
  quantity: number;
  lineTotal: number;
  isAvailable: boolean;
  variantId?: string | null;
  variantSummary?: string | null;
  mergeOperationId?: string;
}

export interface CartDto {
  storeId: string;
  customerId: string;
  currencyCode: string;
  subtotal: number;
  items: CartItemDto[];
  version?: string;
}

export interface OrderItemDto {
  productId: string;
  productName: string;
  sku: string | null;
  unitPrice: number;
  quantity: number;
  lineTotal: number;
  reservationStatus: InventoryReservationStatus;
  orderItemId: string;
  variantId?: string | null;
  variantSummary?: string | null;
}

export interface FulfillmentAttemptItemDto {
  id: string;
  orderItemId: string;
  productId: string;
  quantity: number;
  returnDisposition: ReturnDisposition;
  returnedAtUtc: string | null;
  resolvedAtUtc: string | null;
  resolvedByUserId: string | null;
  resolutionNote: string | null;
}

export interface FulfillmentAttemptDto {
  id: string;
  attemptNumber: number | null;
  status: FulfillmentAttemptStatus;
  isActive: boolean;
  preparedAtUtc: string;
  dispatchedAtUtc: string | null;
  deliveredAtUtc: string | null;
  failedAtUtc: string | null;
  cancelledAtUtc: string | null;
  failureReasonCode: DeliveryFailureReasonCode | null;
  failureCategory: DeliveryFailureCategory | null;
  failureNote: string | null;
  resolvedAtUtc: string | null;
  resolvedByUserId: string | null;
  resolutionNote: string | null;
  items: FulfillmentAttemptItemDto[];
}

export interface OrderStatusHistoryDto {
  id: string;
  actorRole: string;
  actorDisplayName?: string | null;
  fromOrderStatus: OrderStatus | null;
  toOrderStatus: OrderStatus;
  fromFulfillmentStatus: FulfillmentStatus | null;
  toFulfillmentStatus: FulfillmentStatus;
  note?: string | null;
  occurredAtUtc: string;
}

export interface OrderDto {
  id: string;
  storeId: string;
  customerId: string;
  orderNumber: string;
  fulfillmentMode: FulfillmentMode;
  orderStatus: OrderStatus;
  fulfillmentStatus: FulfillmentStatus;
  paymentStatus: PaymentStatus;
  currencyCode: string;
  subtotal: number;
  deliveryFee: number;
  total: number;
  deliveryZoneId: string | null;
  deliveryZoneName: string | null;
  deliveryAddress: string | null;
  cancellationReason: string | null;
  createdAtUtc: string;
  reservationExpiresAtUtc: string;
  items: OrderItemDto[];
  reservationSummary: OrderReservationSummary;
  version: string;
  fulfillmentAttempts: FulfillmentAttemptDto[] | null;
  customerPhone?: string | null;
  customerDisplayName?: string | null;
  history?: OrderStatusHistoryDto[] | null;
}

export interface PublicOrderTrackingHistoryDto {
  fromOrderStatus: OrderStatus | null;
  toOrderStatus: OrderStatus;
  fromFulfillmentStatus: FulfillmentStatus | null;
  toFulfillmentStatus: FulfillmentStatus;
  occurredAtUtc: string;
}

export interface PublicFulfillmentAttemptTrackingDto {
  attemptNumber: number | null;
  status: FulfillmentAttemptStatus;
  preparedAtUtc: string;
  dispatchedAtUtc: string | null;
  deliveredAtUtc: string | null;
  failedAtUtc: string | null;
}

export interface PublicOrderTrackingDto {
  orderNumber: string;
  fulfillmentMode: FulfillmentMode;
  orderStatus: OrderStatus;
  fulfillmentStatus: FulfillmentStatus;
  paymentStatus: PaymentStatus;
  currencyCode: string;
  total: number;
  createdAtUtc: string;
  statusHistory: PublicOrderTrackingHistoryDto[];
  deliveryAttempts: PublicFulfillmentAttemptTrackingDto[];
}

export interface PagedOrdersResponse {
  page: number;
  pageSize: number;
  totalCount: number;
  totalPages: number;
  items: OrderDto[];
}
