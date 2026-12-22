import type {
  FulfillmentMode,
  FulfillmentStatus,
  InventoryAdjustmentOperationType,
  MerchantProductAvailabilityFilter,
  OrderStatus,
  OverviewCompareMode,
  OverviewDatePreset,
  OverviewTopProductsSort,
  PaymentStatus,
} from '../../contracts';

export interface MerchantProductsFilterParams {
  categoryId?: string;
  brandId?: string;
  availabilityStatus?: MerchantProductAvailabilityFilter;
  hasReservations?: boolean;
  q?: string;
}

export type MerchantOrderSortField =
  | 'createdAt'
  | 'orderNumber'
  | 'total'
  | 'orderStatus'
  | 'fulfillmentStatus'
  | 'paymentStatus';

export type MerchantOrderSortDirection = 'asc' | 'desc';

export interface MerchantOrdersFilterParams {
  orderStatus?: OrderStatus;
  fulfillmentStatus?: FulfillmentStatus;
  paymentStatus?: PaymentStatus;
  fulfillmentMode?: FulfillmentMode;
  hasPendingDisposition?: boolean;
  q?: string;
  fromUtc?: string;
  toUtc?: string;
  sortBy?: MerchantOrderSortField;
  sortDir?: MerchantOrderSortDirection;
}

export interface MerchantOverviewQueryParams {
  days?: number;
  preset?: OverviewDatePreset;
  fromDate?: string;
  toDate?: string;
  compare?: OverviewCompareMode;
  topProductsSort?: OverviewTopProductsSort;
}

export interface MerchantInventoryMovementsFilterParams {
  productId?: string;
  operationType?: InventoryAdjustmentOperationType;
  orderId?: string;
  fromUtc?: string;
  toUtc?: string;
  q?: string;
}

export interface MerchantCustomersFilterParams {
  q?: string;
  hasOrders?: boolean;
  isActive?: boolean;
}
