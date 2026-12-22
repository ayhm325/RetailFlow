import type { DeliveryFailureReasonCode } from '../common';

export const InventoryAdjustmentOperationType = {
  WriteOffDamaged: 1,
  WriteOffLost: 2,
  InitialStock: 3,
  ManualIncrease: 4,
  ManualDecrease: 5,
  OrderCommitted: 6,
} as const;
export type InventoryAdjustmentOperationType =
  (typeof InventoryAdjustmentOperationType)[keyof typeof InventoryAdjustmentOperationType];

export interface MerchantInventoryMovementDto {
  id: string;
  productId: string;
  productName: string;
  sku: string | null;
  productArchived: boolean;
  operationType: InventoryAdjustmentOperationType;
  onHandDelta: number;
  reservedDelta: number;
  reasonCode: DeliveryFailureReasonCode | null;
  note: string | null;
  orderId: string | null;
  orderNumber: string | null;
  orderItemId: string | null;
  fulfillmentAttemptItemId: string | null;
  actorDisplayName: string | null;
  occurredAtUtc: string;
  variantId?: string | null;
  variantSku?: string | null;
  variantSummary?: string | null;
}

export interface MerchantPagedInventoryMovementsDto {
  items: MerchantInventoryMovementDto[];
  totalCount: number;
  page: number;
  pageSize: number;
}

export interface MerchantStockMovementSummaryDto {
  id: string;
  productId: string;
  productName: string;
  sku: string | null;
  operationType: number;
  onHandDelta: number;
  reservedDelta: number;
  reasonCode: number | null;
  note: string | null;
  orderId: string | null;
  orderNumber: string | null;
  occurredAtUtc: string;
  variantId?: string | null;
  variantSku?: string | null;
  variantSummary?: string | null;
}

export const StockCountStatus = {
  Draft: 1,
  Counting: 2,
  PendingReview: 3,
  Completed: 4,
  Cancelled: 5,
  CompletedWithExceptions: 6,
} as const;
export type StockCountStatus = (typeof StockCountStatus)[keyof typeof StockCountStatus];

export const StockCountLineStatus = {
  PendingCount: 1,
  Counted: 2,
  ApprovedApplied: 3,
  Rejected: 4,
} as const;
export type StockCountLineStatus = (typeof StockCountLineStatus)[keyof typeof StockCountLineStatus];

export const VarianceReasonCode = {
  None: 0,
  Miscount: 1,
  Damaged: 2,
  Shrinkage: 3,
  ReceivingCorrection: 4,
  Other: 5,
} as const;
export type VarianceReasonCode = (typeof VarianceReasonCode)[keyof typeof VarianceReasonCode];

export interface StockCountLineDto {
  id: string;
  productId: string;
  variantId: string | null;
  productName: string;
  sku: string | null;
  snapshotOnHand: number;
  snapshotReserved: number;
  countedOnHand: number | null;
  varianceAtCount: number | null;
  liveOnHandAtReconciliation: number | null;
  appliedAdjustmentDelta: number | null;
  inventoryAdjustmentId: string | null;
  lineStatus: StockCountLineStatus;
  decisionNote: string | null;
  observedOnHand?: number | null;
  observedReserved?: number | null;
  countObservedAtUtc?: string | null;
  hasActiveLease?: boolean;
  leaseOwnerUserId?: string | null;
  leaseExpiresAtUtc?: string | null;
  varianceReasonCode?: VarianceReasonCode | null;
  reconciledByUserId?: string | null;
  reconciledAtUtc?: string | null;
}

export interface StockCountSessionDto {
  id: string;
  countReference: string;
  status: StockCountStatus;
  note: string | null;
  createdByUserId: string;
  createdAtUtc: string;
  completedByUserId: string | null;
  completedAtUtc: string | null;
  lines: StockCountLineDto[];
  version: string;
  totalEligibleItems?: number;
  includedItems?: number;
  excludedItems?: number;
  nextCursorInventoryItemId?: string | null;
}

export interface PagedStockCountsResponse {
  items: StockCountSessionDto[];
  totalCount: number;
  page: number;
  pageSize: number;
  totalPages: number;
}
