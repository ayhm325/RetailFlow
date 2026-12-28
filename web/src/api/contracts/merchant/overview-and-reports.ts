import type { FulfillmentMode, FulfillmentStatus, OrderStatus, PaymentStatus } from '../common';
import type { OrderDto } from '../cart-orders';
import type { InventoryAdjustmentOperationType, MerchantStockMovementSummaryDto } from './inventory-and-stock-counts';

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
  unitsCount?: number;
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
