export const ReturnRequestStatus = {
  Requested: 1,
  Approved: 2,
  Rejected: 3,
  Received: 4,
  Inspected: 5,
  Completed: 6,
} as const;
export type ReturnRequestStatus = (typeof ReturnRequestStatus)[keyof typeof ReturnRequestStatus];

export const ReturnItemDisposition = {
  PendingInspection: 0,
  Restockable: 1,
  Damaged: 2,
  Unsellable: 3,
  Quarantined: 4,
} as const;
export type ReturnItemDisposition = (typeof ReturnItemDisposition)[keyof typeof ReturnItemDisposition];

export const ReturnRefundStatus = {
  Requested: 1,
  Approved: 2,
  PendingManualCod: 3,
  Completed: 4,
  BlockedNoProvider: 5,
  Failed: 6,
} as const;
export type ReturnRefundStatus = (typeof ReturnRefundStatus)[keyof typeof ReturnRefundStatus];

export interface RestockTargetVariantDto {
  variantId: string;
  sku: string | null;
  optionSummary: string;
}

export interface CustomerReturnItemDto {
  id: string;
  orderItemId: string;
  productId: string;
  variantId: string | null;
  restockedVariantId?: string | null;
  requiresRestockTarget?: boolean;
  availableRestockTargets?: RestockTargetVariantDto[];
  productName: string;
  unitPrice: number;
  quantity: number;
  disposition: ReturnItemDisposition;
}

export interface CustomerReturnDto {
  id: string;
  orderId: string;
  orderNumber: string;
  customerId: string;
  returnNumber: string;
  status: ReturnRequestStatus;
  reason: string;
  rejectionReason: string | null;
  currencyCode: string;
  eligibleRefundAmount: number;
  refundStatus: ReturnRefundStatus;
  refundReference: string | null;
  createdAtUtc: string;
  updatedAtUtc: string;
  completedAtUtc: string | null;
  items: CustomerReturnItemDto[];
  version: string;
}

export interface PagedCustomerReturnsResponse {
  items: CustomerReturnDto[];
  totalCount: number;
  page: number;
  pageSize: number;
  totalPages: number;
}
