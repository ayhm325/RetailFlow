import type {
  DeliveryFailureReasonCode,
  FulfillmentMode,
  FulfillmentStatus,
  OrderStatus,
  PaymentStatus,
  ProductStatus,
  ReturnDisposition,
  StoreType,
} from './common';
import type {
  MerchantProductVariantOptionValueDto,
} from './catalog';
import type { OrderDto } from './cart-orders';

export interface CreateCategoryCommand {
  name: string;
  slug: string;
  sortOrder?: number;
  isActive?: boolean;
  parentCategoryId?: string | null;
  description?: string | null;
  imageUrl?: string | null;
  nameAr?: string | null;
  iconKey?: string | null;
  productCount?: number;
  childCategoryCount?: number;
}

export interface UpdateCategoryCommand {
  name: string;
  slug: string;
  sortOrder: number;
  isActive: boolean;
  parentCategoryId?: string | null;
  description?: string | null;
  imageUrl?: string | null;
  nameAr?: string | null;
  iconKey?: string | null;
  productCount?: number;
  childCategoryCount?: number;
}

export interface MerchantCategoryDto {
  id: string;
  storeId: string;
  name: string;
  slug: string;
  sortOrder: number;
  isActive: boolean;
  version: string;
  parentCategoryId?: string | null;
  description?: string | null;
  imageUrl?: string | null;
  nameAr?: string | null;
  iconKey?: string | null;
  productCount?: number;
  childCategoryCount?: number;
}

export interface CreateBrandCommand {
  name: string;
  slug: string;
  logoUrl?: string | null;
  description?: string | null;
  isActive?: boolean;
  sortOrder?: number;
}

export interface UpdateBrandCommand {
  name: string;
  slug: string;
  logoUrl?: string | null;
  description?: string | null;
  isActive: boolean;
  sortOrder: number;
}

export interface MerchantBrandDto {
  id: string;
  storeId: string;
  name: string;
  slug: string;
  logoUrl?: string | null;
  description?: string | null;
  isActive: boolean;
  sortOrder: number;
  version: string;
  productCount?: number;
}

export interface ProductSpecificationInput {
  groupName: string;
  name: string;
  value: string;
  sortOrder?: number;
}

export interface CreateProductCommand {
  categoryId: string;
  name: string;
  description?: string | null;
  sku?: string | null;
  price: number;
  initialStatus?: ProductStatus;
  initialOnHand?: number;
  brandId?: string | null;
  compareAtPrice?: number | null;
  isFeatured?: boolean;
  warranty?: string | null;
  specifications?: ProductSpecificationInput[] | null;
  hasVariants?: boolean;
  options?: MerchantProductOptionDto[] | null;
  variants?: MerchantProductVariantDto[] | null;
}

export interface MerchantProductOptionDto {
  id: string;
  name: string;
  sortOrder: number;
}

export interface MerchantProductVariantDto {
  id: string;
  productId: string;
  sku: string | null;
  combinationKey: string;
  optionSummary: string;
  price: number | null;
  effectivePrice: number;
  isActive: boolean;
  sortOrder: number;
  onHand: number;
  reserved: number;
  inventoryVersion?: string | null;
  version: string;
  optionValues: MerchantProductVariantOptionValueDto[];
}

export interface SaveProductVariantsCommand {
  hasVariants: boolean;
  options: Array<{ name: string; sortOrder: number }>;
  variants: Array<{
    id?: string | null;
    sku?: string | null;
    price?: number | null;
    isActive: boolean;
    sortOrder: number;
    onHand?: number | null;
    optionValues: Array<{ optionName: string; value: string }>;
    version?: string | null;
  }>;
}

export interface UpdateProductCommand {
  categoryId: string;
  name: string;
  description?: string | null;
  sku?: string | null;
  price: number;
  brandId?: string | null;
  compareAtPrice?: number | null;
  isFeatured?: boolean;
  warranty?: string | null;
  specifications?: ProductSpecificationInput[] | null;
  hasVariants?: boolean;
  options?: MerchantProductOptionDto[] | null;
  variants?: MerchantProductVariantDto[] | null;
}

export interface MerchantProductDto {
  id: string;
  storeId: string;
  categoryId: string;
  name: string;
  description: string | null;
  sku: string | null;
  price: number;
  currencyCode: string;
  status: ProductStatus;
  onHand: number;
  reserved: number;
  inventoryVersion?: string | null;
  productVersion: string;
  brandId?: string | null;
  compareAtPrice?: number | null;
  isFeatured?: boolean;
  warranty?: string | null;
  specifications?: ProductSpecificationInput[] | null;
  hasVariants?: boolean;
  options?: MerchantProductOptionDto[] | null;
  variants?: MerchantProductVariantDto[] | null;
}

export interface MerchantPagedProductsDto {
  items: MerchantProductDto[];
  totalCount: number;
  page: number;
  pageSize: number;
}

export interface CreateDeliveryZoneCommand {
  name: string;
  flatFee: number;
  isEnabled?: boolean;
}

export interface UpdateDeliveryZoneCommand {
  flatFee: number;
  isEnabled: boolean;
  name?: string | null;
}

export interface UpdateStoreBrandingCommand {
  name: string;
  logoUrl?: string | null;
  primaryColor?: string | null;
  contactEmail?: string | null;
  contactPhone?: string | null;
}

export interface UpdateStoreAddressesCommand {
  publicAddress?: string | null;
  fulfillmentAddress?: string | null;
}

export interface UpdateFulfillmentOptionsCommand {
  deliveryEnabled: boolean;
  pickupEnabled: boolean;
}

export interface UpdateStoreBadgePolicyCommand {
  newProductBadgeDays: number;
  minDiscountBadgePercent: number;
}

export interface UpdateStoreInventoryPolicyCommand {
  lowStockThreshold: number;
}

export interface MerchantInventoryPolicyDto {
  lowStockThreshold: number;
}

export interface MerchantCustomerDto {
  id: string;
  displayName: string;
  email: string | null;
  phoneNumber: string | null;
  emailConfirmed: boolean;
  isActive: boolean;
  registeredAtUtc: string;
  totalOrders: number;
  confirmedOrCompletedOrders: number;
  confirmedOrderTotal: number;
  currencyCode: string;
  firstOrderAtUtc: string | null;
  lastOrderAtUtc: string | null;
}

export interface MerchantPagedCustomersDto {
  items: MerchantCustomerDto[];
  totalCount: number;
  page: number;
  pageSize: number;
}

export interface MerchantStoreSettingsDto {
  storeId: string;
  storeName: string;
  storeType: StoreType;
  logoUrl: string | null;
  primaryColor: string | null;
  contactEmail: string | null;
  contactPhone: string | null;
  publicAddress: string | null;
  fulfillmentAddress: string | null;
  deliveryEnabled: boolean;
  pickupEnabled: boolean;
  newProductBadgeDays: number;
  minDiscountBadgePercent: number;
  lowStockThreshold: number;
  currencyCode: string;
  timeZoneId: string;
  storeVersion: string;
  settingsVersion: string;
}

export interface AddProductImageCommand {
  imageUrl: string;
  sortOrder?: number;
  altText?: string | null;
}

export interface MerchantProductImageDto {
  id: string;
  storeId: string;
  productId: string;
  imageUrl: string;
  altText: string | null;
  sortOrder: number;
}

export interface UpdateDeliveryDestinationCommand {
  deliveryZoneId: string;
  deliveryAddress: string;
}

export interface OrderItemDispositionRequest {
  orderItemId: string;
  disposition: ReturnDisposition;
  note?: string | null;
}

export interface ResolveInventoryDispositionRequest {
  fulfillmentAttemptId: string;
  items: OrderItemDispositionRequest[];
}

export interface MerchantDeliveryZoneDto {
  id: string;
  storeId: string;
  name: string;
  flatFee: number;
  isEnabled: boolean;
  createdAtUtc: string;
  version: string;
  orderCount?: number;
}

export interface AdvanceFulfillmentCommand {
  nextStatus: FulfillmentStatus;
  failureReasonCode?: DeliveryFailureReasonCode | null;
  failureNote?: string | null;
}

export const MerchantProductAvailabilityFilter = {
  All: 0,
  InStock: 1,
  OutOfStock: 2,
  LowStock: 3,
} as const;
export type MerchantProductAvailabilityFilter =
  (typeof MerchantProductAvailabilityFilter)[keyof typeof MerchantProductAvailabilityFilter];

export interface MerchantOperationalSnapshotDto {
  totalOrders: number;
  pendingCount: number;
  confirmedUnfulfilledCount: number;
  preparingCount: number;
  outForDeliveryCount: number;
  readyForPickupCount: number;
  deliveredAwaitingCodCount: number;
  pickedUpAwaitingCodCount: number;
  failedDeliveryCount: number;
  completedCount: number;
  cancelledCount: number;
  rejectedCount: number;
}

export interface MerchantInventorySnapshotDto {
  totalProducts: number;
  publishedProducts: number;
  draftProducts: number;
  archivedProducts: number;
  outOfStockCount: number;
  lowStockCount: number;
  totalReservedUnits: number;
  totalOnHandUnits?: number;
  totalAvailableUnits?: number;
  lowStockThreshold?: number;
  publishedOutOfStockCount?: number;
  publishedLowStockCount?: number;
  publishedHealthyCount?: number;
}

export interface MerchantStoreDirectorySnapshotDto {
  activeCategoriesCount: number;
  totalCategoriesCount: number;
  activeBrandsCount: number;
  enabledDeliveryZonesCount: number;
  totalDeliveryZonesCount: number;
  registeredCustomersCount: number;
}

export interface MerchantPeriodMetricsDto {
  periodSalesAmount: number;
  previousPeriodSalesAmount: number;
  salesTrendPercent: number | null;
  periodOrdersCount: number;
  previousPeriodOrdersCount: number;
  ordersTrendPercent: number | null;
  confirmedUnpaidCodExposure: number;
}

export interface DailySalesPointDto {
  date: string;
  salesAmount: number;
  ordersCount: number;
}

export interface TopSellingProductDto {
  productId: string;
  productName: string;
  sku: string | null;
  unitsSold: number;
  revenue: number;
  primaryImageUrl: string | null;
  availableStock?: number;
  isArchived?: boolean;
}

export type OverviewDatePreset =
  | 'today'
  | 'yesterday'
  | 'last7'
  | 'last30'
  | 'last90'
  | 'custom';

export type OverviewCompareMode = 'previous_period' | 'none';
export type OverviewTopProductsSort = 'units' | 'value';

export interface MerchantPeriodMetadataDto {
  preset: OverviewDatePreset | string;
  fromDate: string;
  toDate: string;
  totalDays: number;
  startUtc: string;
  endUtcExclusive: string;
  compareMode: OverviewCompareMode | string;
  previousFromDate: string | null;
  previousToDate: string | null;
  chartInterval: 'daily' | 'weekly' | 'monthly' | string;
}

export interface MerchantSalesKpisDto {
  confirmedProductSales: number;
  previousConfirmedProductSales: number | null;
  confirmedProductSalesTrendPercent: number | null;
  hasProductSalesBaseline: boolean;
  confirmedOrders: number;
  previousConfirmedOrders: number | null;
  confirmedOrdersTrendPercent: number | null;
  hasOrdersBaseline: boolean;
  averageOrderValue: number;
  previousAverageOrderValue: number | null;
  averageOrderValueTrendPercent: number | null;
  hasAovBaseline: boolean;
  unitsInConfirmedOrders: number;
  previousUnitsInConfirmedOrders: number | null;
  unitsTrendPercent: number | null;
  hasUnitsBaseline: boolean;
  currencyMinorUnit: number;
}

export interface CommercialOrderLifecycleCountsDto {
  pending: number;
  confirmed: number;
  completed: number;
  rejected: number;
  cancelled: number;
}

export interface FulfillmentPipelineCountsDto {
  unfulfilled: number;
  preparing: number;
  outForDelivery: number;
  readyForPickup: number;
  delivered: number;
  pickedUp: number;
  failed: number;
  cancelled: number;
}

export interface PaymentCollectionCountsDto {
  pending: number;
  collected: number;
  voided: number;
}

export interface MerchantOrderPipelineDto {
  commercial: CommercialOrderLifecycleCountsDto;
  fulfillment: FulfillmentPipelineCountsDto;
  payment: PaymentCollectionCountsDto;
}

export interface MerchantCodOperationalSnapshotDto {
  confirmedUnpaidCodExposure: number;
  awaitingCodOrderCount: number;
  awaitingCodOrderTotal: number;
  collectedOrderCount: number;
  collectedTotal: number;
  periodCollectedOrderCount?: number;
  periodCollectedTotal?: number;
}

export interface MerchantActionCenterItemDto {
  id: string;
  queueType: string;
  severity: 'critical' | 'high' | 'warning' | 'info' | string;
  priorityRank: number;
  affectedCount: number;
  oldestOccurredAtUtc: string | null;
  oldestAgeMinutes: number | null;
  oldestOrderNumber: string | null;
  oldestOrderId: string | null;
  reason: string | null;
  outstandingAmount: number | null;
  requiresAddressCorrection: boolean | null;
  attemptsUsed: number | null;
  maxAttempts: number | null;
  reservationExpiresAtUtc: string | null;
  targetRoute: string;
}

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

export interface MerchantOverviewSummaryDto {
  currencyCode: string;
  timeZoneId: string;
  periodDays: number;
  generatedAtUtc: string;
  operational: MerchantOperationalSnapshotDto;
  inventory: MerchantInventorySnapshotDto;
  directory: MerchantStoreDirectorySnapshotDto;
  periodMetrics: MerchantPeriodMetricsDto;
  salesSeries: DailySalesPointDto[];
  topProducts: TopSellingProductDto[];
  recentOrders: OrderDto[];
  periodMetadata?: MerchantPeriodMetadataDto | null;
  salesKpis?: MerchantSalesKpisDto | null;
  previousSalesSeries?: DailySalesPointDto[] | null;
  orderPipeline?: MerchantOrderPipelineDto | null;
  codSnapshot?: MerchantCodOperationalSnapshotDto | null;
  actionCenter?: MerchantActionCenterItemDto[] | null;
  recentStockMovements?: MerchantStockMovementSummaryDto[] | null;
}


export interface MerchantSavedOrderViewDefinitionDto {
  version: number;
  orderStatus?: OrderStatus | null;
  fulfillmentStatus?: FulfillmentStatus | null;
  paymentStatus?: PaymentStatus | null;
  fulfillmentMode?: FulfillmentMode | null;
  hasPendingDisposition?: boolean | null;
  fromDate?: string | null;
  toDate?: string | null;
  sortBy: 'createdAt' | 'orderNumber' | 'total' | 'orderStatus' | 'fulfillmentStatus' | 'paymentStatus';
  sortDir: 'asc' | 'desc';
}

export interface MerchantSavedOrderViewDto {
  id: string;
  name: string;
  definition: MerchantSavedOrderViewDefinitionDto;
  definitionVersion: number;
  isDefault: boolean;
  createdUtc: string;
  updatedUtc: string;
  version: string;
}

export interface CreateSavedOrderViewCommand {
  name: string;
  definition: MerchantSavedOrderViewDefinitionDto;
  isDefault?: boolean;
}

export interface UpdateSavedOrderViewCommand {
  name?: string;
  definition?: MerchantSavedOrderViewDefinitionDto;
}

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

export interface MerchantReportQueryParams {
  preset?: 'last7' | 'last30' | 'last90' | 'custom';
  fromDate?: string;
  toDate?: string;
  compare?: 'previous' | 'none';
}

export interface MerchantSalesByCategoryRowDto {
  categoryId: string;
  categoryName: string;
  orderCount: number;
  unitsSold: number;
  confirmedProductSales: number;
}

export interface MerchantSalesByProductRowDto {
  productId: string;
  productName: string;
  sku: string | null;
  unitsSold: number;
  confirmedProductSales: number;
}

export interface MerchantSalesReportDto {
  currencyCode: string;
  minorUnit: number;
  timeZoneId: string;
  preset: string;
  fromDate: string;
  toDate: string;
  previousFromDate: string | null;
  previousToDate: string | null;
  confirmedProductSales: number;
  previousConfirmedProductSales: number | null;
  confirmedOrders: number;
  previousConfirmedOrders: number | null;
  unitsSold: number;
  previousUnitsSold: number | null;
  averageOrderValue: number;
  previousAverageOrderValue: number | null;
  dailySeries: Array<{ date: string; salesAmount: number; ordersCount: number }>;
  byCategory: MerchantSalesByCategoryRowDto[];
  topProducts: MerchantSalesByProductRowDto[];
}

export interface MerchantOrdersBreakdownReportDto {
  currencyCode: string;
  minorUnit: number;
  timeZoneId: string;
  preset: string;
  fromDate: string;
  toDate: string;
  totalOrders: number;
  codCollectedAmount: number;
  confirmedUnpaidCodExposure: number;
  pendingAwaitingCodAmount: number;
  byOrderStatus: Array<{ orderStatus: OrderStatus; count: number; orderTotalSum: number }>;
  byFulfillmentStatus: Array<{ fulfillmentStatus: FulfillmentStatus; count: number }>;
  byPaymentStatus: Array<{ paymentStatus: PaymentStatus; count: number; orderTotalSum: number }>;
  byFulfillmentMode: Array<{ fulfillmentMode: FulfillmentMode; count: number; orderTotalSum: number }>;
}

export interface MerchantInventoryReportDto {
  timeZoneId: string;
  preset: string;
  fromDate: string;
  toDate: string;
  snapshot: MerchantInventorySnapshotDto;
  movementSummary: Array<{
    operationType: InventoryAdjustmentOperationType;
    eventCount: number;
    netQuantityDelta: number;
  }>;
  attentionProducts: Array<{
    productId: string;
    name: string;
    sku: string | null;
    onHand: number;
    reserved: number;
    available: number;
  }>;
}

export const BulkCatalogStateTarget = {
  Publish: 1,
  Draft: 2,
  Archive: 3,
} as const;
export type BulkCatalogStateTarget =
  (typeof BulkCatalogStateTarget)[keyof typeof BulkCatalogStateTarget];

export const BulkCatalogItemOutcomeStatus = {
  Succeeded: 1,
  NotFound: 2,
  Conflict412: 3,
  InvalidTransition: 4,
} as const;
export type BulkCatalogItemOutcomeStatus =
  (typeof BulkCatalogItemOutcomeStatus)[keyof typeof BulkCatalogItemOutcomeStatus];

export interface BulkCatalogStateCommand {
  targetState: BulkCatalogStateTarget;
  items: Array<{ productId: string; expectedVersion: string }>;
}

export interface BulkCatalogItemResultDto {
  productId: string;
  status: BulkCatalogItemOutcomeStatus;
  newVersion: string | null;
  errorMessage: string | null;
}

export interface BulkCatalogStateResponse {
  succeededCount: number;
  failedCount: number;
  results: BulkCatalogItemResultDto[];
}

export const CodLedgerEntryType = {
  Collection: 1,
  Adjustment: 2,
  Reversal: 3,
} as const;
export type CodLedgerEntryType = (typeof CodLedgerEntryType)[keyof typeof CodLedgerEntryType];

export const CashSessionStatus = {
  Open: 1,
  Closed: 2,
  ClosedWithVariance: 3,
} as const;
export type CashSessionStatus = (typeof CashSessionStatus)[keyof typeof CashSessionStatus];

export interface FinancialOverviewDto {
  currencyCode: string;
  minorUnit: number;
  expectedCodUncollectedAmount: number;
  totalLedgerCollectedAmount: number;
  unsettledCollectedAmount: number;
  totalSettledAmount: number;
  netVarianceAmount: number;
  openSessionsCount: number;
  discrepancySessionsCount: number;
}

export interface CodLedgerEntryDto {
  id: string;
  orderId: string;
  orderNumber: string;
  entryType: CodLedgerEntryType;
  expectedAmount: number;
  collectedAmount: number;
  currencyCode: string;
  collectionReference: string;
  parentEntryId: string | null;
  cashSessionId: string | null;
  actorUserId: string;
  reason: string | null;
  occurredAtUtc: string;
}

export interface PagedCodLedgerResponse {
  items: CodLedgerEntryDto[];
  totalCount: number;
  page: number;
  pageSize: number;
  totalPages: number;
}

export interface CashReconciliationSessionDto {
  id: string;
  sessionReference: string;
  status: CashSessionStatus;
  currencyCode: string;
  expectedAmount: number;
  countedRemittedAmount: number;
  varianceAmount: number;
  varianceReason: string | null;
  openedByUserId: string;
  openedAtUtc: string;
  closedByUserId: string | null;
  closedAtUtc: string | null;
  attachedEntriesCount: number;
  version: string;
}

export interface PagedCashSessionsResponse {
  items: CashReconciliationSessionDto[];
  totalCount: number;
  page: number;
  pageSize: number;
  totalPages: number;
}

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
