import { apiRequest } from '../client';
import type {
  AddProductImageCommand,
  AdvanceFulfillmentCommand,
  BulkCatalogStateCommand,
  BulkCatalogStateResponse,
  CashReconciliationSessionDto,
  CodLedgerEntryType,
  CreateBrandCommand,
  CustomerReturnDto,
  FinancialOverviewDto,
  CreateCategoryCommand,
  CreateDeliveryZoneCommand,
  CreateProductCommand,
  FulfillmentMode,
  FulfillmentStatus,
  InventoryAdjustmentOperationType,
  MerchantBrandDto,
  MerchantCategoryDto,
  MerchantCustomerDto,
  MerchantDeliveryZoneDto,
  MerchantInventoryPolicyDto,
  MerchantInventoryReportDto,
  MerchantNotificationDto,
  MerchantNotificationUnreadCountDto,
  MerchantOrdersBreakdownReportDto,
  MerchantOverviewSummaryDto,
  MerchantPagedCustomersDto,
  MerchantPagedInventoryMovementsDto,
  MerchantPagedProductsDto,
  MerchantProductAvailabilityFilter,
  MerchantProductDto,
  MerchantProductImageDto,
  MerchantReportQueryParams,
  MerchantSalesReportDto,
  MerchantStoreSettingsDto,
  OrderDto,
  PagedCashSessionsResponse,
  PagedCodLedgerResponse,
  PagedCustomerReturnsResponse,
  PagedMerchantNotificationsResponse,
  PagedStockCountsResponse,
  ReturnItemDisposition,
  ReturnRequestStatus,
  StockCountSessionDto,
  OrderStatus,
  OrderStatusHistoryDto,
  OverviewCompareMode,
  OverviewDatePreset,
  OverviewTopProductsSort,
  PagedOrdersResponse,
  PaymentStatus,
  ProductStatus,
  ResolveInventoryDispositionRequest,
  SaveProductVariantsCommand,
  UpdateBrandCommand,
  UpdateCategoryCommand,
  UpdateDeliveryDestinationCommand,
  UpdateDeliveryZoneCommand,
  UpdateFulfillmentOptionsCommand,
  UpdateProductCommand,
  UpdateStoreAddressesCommand,
  UpdateStoreBadgePolicyCommand,
  UpdateStoreBrandingCommand,
  CreateSavedOrderViewCommand,
  MerchantSavedOrderViewDto,
  UpdateSavedOrderViewCommand,
  UpdateStoreInventoryPolicyCommand,
} from '../contracts';
import { enc } from './shared';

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

export const merchantApi = {
  getOverviewSummary: (
    slug: string,
    daysOrParams: number | MerchantOverviewQueryParams = 30,
    signal?: AbortSignal
  ) => {
    const query = new URLSearchParams();
    if (typeof daysOrParams === 'number') {
      query.set('days', String(daysOrParams));
    } else {
      if (daysOrParams.preset) query.set('preset', daysOrParams.preset);
      if (daysOrParams.fromDate) query.set('fromDate', daysOrParams.fromDate);
      if (daysOrParams.toDate) query.set('toDate', daysOrParams.toDate);
      if (daysOrParams.compare) query.set('compare', daysOrParams.compare);
      if (daysOrParams.topProductsSort) query.set('topProductsSort', daysOrParams.topProductsSort);
      if (daysOrParams.days !== undefined) query.set('days', String(daysOrParams.days));
    }
    return apiRequest<MerchantOverviewSummaryDto>(
      `/api/stores/${enc(slug)}/merchant/overview/summary?${query.toString()}`,
      { signal }
    );
  },

  getCustomerCount: (slug: string, signal?: AbortSignal) =>
    apiRequest<{ registeredCustomers: number }>(
      `/api/stores/${enc(slug)}/merchant/customers/count`,
      { signal }
    ),

  getCustomers: (
    slug: string,
    page = 1,
    pageSize = 20,
    signal?: AbortSignal,
    filters?: Omit<MerchantCustomersFilterParams, 'q'>
  ) => {
    const query = new URLSearchParams({ page: String(page), pageSize: String(pageSize) });
    if (filters?.hasOrders !== undefined) query.set('hasOrders', String(filters.hasOrders));
    if (filters?.isActive !== undefined) query.set('isActive', String(filters.isActive));
    return apiRequest<MerchantPagedCustomersDto>(
      `/api/stores/${enc(slug)}/merchant/customers?${query.toString()}`,
      { signal }
    );
  },

  searchCustomers: (
    slug: string,
    params: MerchantCustomersFilterParams & { page?: number; pageSize?: number },
    signal?: AbortSignal
  ) =>
    apiRequest<MerchantPagedCustomersDto>(`/api/stores/${enc(slug)}/merchant/customers/search`, {
      method: 'POST',
      body: {
        query: params.q?.trim() || null,
        hasOrders: params.hasOrders ?? null,
        isActive: params.isActive ?? null,
        page: params.page ?? 1,
        pageSize: params.pageSize ?? 20,
      },
      signal,
    }),

  getCustomerById: (slug: string, customerId: string, signal?: AbortSignal) =>
    apiRequest<MerchantCustomerDto>(
      `/api/stores/${enc(slug)}/merchant/customers/${enc(customerId)}`,
      { signal }
    ),

  getCustomerOrders: (
    slug: string,
    customerId: string,
    page = 1,
    pageSize = 20,
    signal?: AbortSignal
  ) => {
    const query = new URLSearchParams({ page: String(page), pageSize: String(pageSize) });
    return apiRequest<PagedOrdersResponse>(
      `/api/stores/${enc(slug)}/merchant/customers/${enc(customerId)}/orders?${query.toString()}`,
      { signal }
    );
  },

  getCategories: (slug: string, signal?: AbortSignal) =>
    apiRequest<MerchantCategoryDto[]>(`/api/stores/${enc(slug)}/merchant/categories`, { signal }),

  getCategoryById: (slug: string, categoryId: string, signal?: AbortSignal) =>
    apiRequest<MerchantCategoryDto>(
      `/api/stores/${enc(slug)}/merchant/categories/${enc(categoryId)}`,
      { signal }
    ),

  createCategory: (slug: string, payload: CreateCategoryCommand) =>
    apiRequest<MerchantCategoryDto>(`/api/stores/${enc(slug)}/merchant/categories`, {
      method: 'POST',
      body: payload,
    }),

  updateCategory: (
    slug: string,
    categoryId: string,
    payload: UpdateCategoryCommand,
    version?: string
  ) =>
    apiRequest<MerchantCategoryDto>(
      `/api/stores/${enc(slug)}/merchant/categories/${enc(categoryId)}`,
      {
        method: 'PUT',
        body: payload,
        headers: version ? { 'If-Match': `"${version}"` } : undefined,
      }
    ),

  deleteCategory: (slug: string, categoryId: string, version?: string) =>
    apiRequest<void>(
      `/api/stores/${enc(slug)}/merchant/categories/${enc(categoryId)}`,
      {
        method: 'DELETE',
        headers: version ? { 'If-Match': `"${version}"` } : undefined,
      }
    ),

  getBrands: (slug: string, signal?: AbortSignal) =>
    apiRequest<MerchantBrandDto[]>(`/api/stores/${enc(slug)}/merchant/brands`, { signal }),

  getBrandById: (slug: string, brandId: string, signal?: AbortSignal) =>
    apiRequest<MerchantBrandDto>(
      `/api/stores/${enc(slug)}/merchant/brands/${enc(brandId)}`,
      { signal }
    ),

  createBrand: (slug: string, payload: CreateBrandCommand) =>
    apiRequest<MerchantBrandDto>(`/api/stores/${enc(slug)}/merchant/brands`, {
      method: 'POST',
      body: payload,
    }),

  updateBrand: (slug: string, brandId: string, payload: UpdateBrandCommand, version?: string) =>
    apiRequest<MerchantBrandDto>(`/api/stores/${enc(slug)}/merchant/brands/${enc(brandId)}`, {
      method: 'PUT',
      body: payload,
      headers: version ? { 'If-Match': `"${version}"` } : undefined,
    }),

  deleteBrand: (slug: string, brandId: string, version?: string) =>
    apiRequest<void>(`/api/stores/${enc(slug)}/merchant/brands/${enc(brandId)}`, {
      method: 'DELETE',
      headers: version ? { 'If-Match': `"${version}"` } : undefined,
    }),

  getProducts: (
    slug: string,
    status?: ProductStatus,
    page = 1,
    pageSize = 20,
    signal?: AbortSignal,
    filters?: MerchantProductsFilterParams
  ) => {
    const query = new URLSearchParams({ page: String(page), pageSize: String(pageSize) });
    if (status) query.set('status', String(status));
    if (filters?.categoryId) query.set('categoryId', filters.categoryId);
    if (filters?.brandId) query.set('brandId', filters.brandId);
    if (filters?.availabilityStatus !== undefined && filters.availabilityStatus !== 0) {
      query.set('availabilityStatus', String(filters.availabilityStatus));
    }
    if (filters?.hasReservations !== undefined) {
      query.set('hasReservations', String(filters.hasReservations));
    }
    if (filters?.q?.trim()) query.set('q', filters.q.trim());
    return apiRequest<MerchantPagedProductsDto>(
      `/api/stores/${enc(slug)}/merchant/products?${query.toString()}`,
      { signal }
    );
  },

  getProductById: (slug: string, productId: string, signal?: AbortSignal) =>
    apiRequest<MerchantProductDto>(
      `/api/stores/${enc(slug)}/merchant/products/${enc(productId)}`,
      { signal }
    ),

  createProduct: (slug: string, payload: CreateProductCommand) =>
    apiRequest<MerchantProductDto>(`/api/stores/${enc(slug)}/merchant/products`, {
      method: 'POST',
      body: payload,
    }),

  updateProduct: (
    slug: string,
    productId: string,
    payload: UpdateProductCommand,
    version?: string
  ) =>
    apiRequest<MerchantProductDto>(
      `/api/stores/${enc(slug)}/merchant/products/${enc(productId)}`,
      {
        method: 'PUT',
        body: payload,
        headers: version ? { 'If-Match': `"${version}"` } : undefined,
      }
    ),

  saveProductVariants: (
    slug: string,
    productId: string,
    payload: SaveProductVariantsCommand,
    version?: string
  ) =>
    apiRequest<MerchantProductDto>(
      `/api/stores/${enc(slug)}/merchant/products/${enc(productId)}/variants`,
      {
        method: 'PUT',
        body: payload,
        headers: version ? { 'If-Match': `"${version}"` } : undefined,
      }
    ),

  setVariantInventory: (
    slug: string,
    productId: string,
    variantId: string,
    onHand: number,
    inventoryVersion?: string
  ) =>
    apiRequest<void>(
      `/api/stores/${enc(slug)}/merchant/products/${enc(productId)}/variants/${enc(variantId)}/inventory`,
      {
        method: 'PUT',
        body: { onHand },
        headers: inventoryVersion ? { 'If-Match': `"${inventoryVersion}"` } : undefined,
      }
    ),

  publishProduct: (slug: string, productId: string, version?: string) =>
    apiRequest<void>(`/api/stores/${enc(slug)}/merchant/products/${enc(productId)}/publish`, {
      method: 'POST',
      headers: version ? { 'If-Match': `"${version}"` } : undefined,
    }),

  moveProductToDraft: (slug: string, productId: string, version?: string) =>
    apiRequest<void>(`/api/stores/${enc(slug)}/merchant/products/${enc(productId)}/move-to-draft`, {
      method: 'POST',
      headers: version ? { 'If-Match': `"${version}"` } : undefined,
    }),

  archiveProduct: (slug: string, productId: string, version?: string) =>
    apiRequest<void>(`/api/stores/${enc(slug)}/merchant/products/${enc(productId)}/archive`, {
      method: 'POST',
      headers: version ? { 'If-Match': `"${version}"` } : undefined,
    }),

  setInventory: (slug: string, productId: string, onHand: number, expectedVersion?: string | null) =>
    apiRequest<void>(`/api/stores/${enc(slug)}/merchant/products/${enc(productId)}/inventory`, {
      method: 'PUT',
      body: { onHand },
      headers: expectedVersion ? { 'If-Match': `"${expectedVersion}"` } : undefined,
    }),

  getOrders: (
    slug: string,
    page = 1,
    pageSize = 20,
    signal?: AbortSignal,
    filters?: MerchantOrdersFilterParams
  ) => {
    const query = new URLSearchParams({ page: String(page), pageSize: String(pageSize) });
    if (filters?.orderStatus) query.set('orderStatus', String(filters.orderStatus));
    if (filters?.fulfillmentStatus) query.set('fulfillmentStatus', String(filters.fulfillmentStatus));
    if (filters?.paymentStatus) query.set('paymentStatus', String(filters.paymentStatus));
    if (filters?.fulfillmentMode) query.set('fulfillmentMode', String(filters.fulfillmentMode));
    if (filters?.hasPendingDisposition !== undefined) {
      query.set('hasPendingDisposition', String(filters.hasPendingDisposition));
    }
    if (filters?.q?.trim()) query.set('q', filters.q.trim());
    if (filters?.fromUtc) query.set('fromUtc', filters.fromUtc);
    if (filters?.toUtc) query.set('toUtc', filters.toUtc);
    if (filters?.sortBy) query.set('sortBy', filters.sortBy);
    if (filters?.sortDir) query.set('sortDir', filters.sortDir);
    return apiRequest<PagedOrdersResponse>(
      `/api/stores/${enc(slug)}/merchant/orders?${query.toString()}`,
      { signal }
    );
  },

  searchOrders: (
    slug: string,
    params: MerchantOrdersFilterParams & { page?: number; pageSize?: number },
    signal?: AbortSignal
  ) =>
    apiRequest<PagedOrdersResponse>(`/api/stores/${enc(slug)}/merchant/orders/search`, {
      method: 'POST',
      body: {
        orderStatus: params.orderStatus ?? null,
        fulfillmentStatus: params.fulfillmentStatus ?? null,
        paymentStatus: params.paymentStatus ?? null,
        fulfillmentMode: params.fulfillmentMode ?? null,
        hasPendingDisposition: params.hasPendingDisposition ?? null,
        query: params.q?.trim() || null,
        fromUtc: params.fromUtc ?? null,
        toUtc: params.toUtc ?? null,
        sortBy: params.sortBy ?? null,
        sortDir: params.sortDir ?? null,
        page: params.page ?? 1,
        pageSize: params.pageSize ?? 20,
      },
      signal,
    }),

  getOrderById: (slug: string, orderId: string, signal?: AbortSignal) =>
    apiRequest<OrderDto>(`/api/stores/${enc(slug)}/merchant/orders/${enc(orderId)}`, { signal }),

  getOrderHistory: (slug: string, orderId: string, maxCount = 200, signal?: AbortSignal) =>
    apiRequest<OrderStatusHistoryDto[]>(
      `/api/stores/${enc(slug)}/merchant/orders/${enc(orderId)}/history?maxCount=${maxCount}`,
      { signal }
    ),

  getSavedOrderViews: (slug: string, signal?: AbortSignal) =>
    apiRequest<MerchantSavedOrderViewDto[]>(
      `/api/stores/${enc(slug)}/merchant/orders/saved-views`,
      { signal }
    ),

  createSavedOrderView: (slug: string, payload: CreateSavedOrderViewCommand) =>
    apiRequest<MerchantSavedOrderViewDto>(
      `/api/stores/${enc(slug)}/merchant/orders/saved-views`,
      {
        method: 'POST',
        body: payload,
      }
    ),

  updateSavedOrderView: (
    slug: string,
    viewId: string,
    payload: UpdateSavedOrderViewCommand,
    expectedVersion?: string
  ) =>
    apiRequest<MerchantSavedOrderViewDto>(
      `/api/stores/${enc(slug)}/merchant/orders/saved-views/${enc(viewId)}`,
      {
        method: 'PUT',
        body: payload,
        headers: expectedVersion ? { 'If-Match': `"${expectedVersion}"` } : undefined,
      }
    ),

  duplicateSavedOrderView: (slug: string, viewId: string) =>
    apiRequest<MerchantSavedOrderViewDto>(
      `/api/stores/${enc(slug)}/merchant/orders/saved-views/${enc(viewId)}/duplicate`,
      { method: 'POST' }
    ),

  setSavedOrderViewDefault: (
    slug: string,
    viewId: string,
    isDefault: boolean,
    expectedVersion?: string
  ) =>
    apiRequest<MerchantSavedOrderViewDto>(
      `/api/stores/${enc(slug)}/merchant/orders/saved-views/${enc(viewId)}/default`,
      {
        method: 'PUT',
        body: { isDefault },
        headers: expectedVersion ? { 'If-Match': `"${expectedVersion}"` } : undefined,
      }
    ),

  deleteSavedOrderView: (slug: string, viewId: string, expectedVersion?: string) =>
    apiRequest<void>(
      `/api/stores/${enc(slug)}/merchant/orders/saved-views/${enc(viewId)}`,
      {
        method: 'DELETE',
        headers: expectedVersion ? { 'If-Match': `"${expectedVersion}"` } : undefined,
      }
    ),

  confirmOrder: (slug: string, orderId: string, version?: string) =>
    apiRequest<OrderDto>(`/api/stores/${enc(slug)}/merchant/orders/${enc(orderId)}/confirm`, {
      method: 'POST',
      headers: version ? { 'If-Match': `"${version}"` } : undefined,
    }),

  rejectOrder: (slug: string, orderId: string, reason: string, version?: string) => {
    const trimmed = reason.trim();
    if (!trimmed) {
      throw new Error('Rejection reason is required.');
    }
    return apiRequest<OrderDto>(`/api/stores/${enc(slug)}/merchant/orders/${enc(orderId)}/reject`, {
      method: 'POST',
      body: { reason: trimmed },
      headers: version ? { 'If-Match': `"${version}"` } : undefined,
    });
  },

  advanceFulfillment: (
    slug: string,
    orderId: string,
    payload: AdvanceFulfillmentCommand,
    version?: string
  ) =>
    apiRequest<OrderDto>(`/api/stores/${enc(slug)}/merchant/orders/${enc(orderId)}/fulfillment`, {
      method: 'POST',
      body: payload,
      headers: version ? { 'If-Match': `"${version}"` } : undefined,
    }),

  collectPayment: (slug: string, orderId: string, version?: string) =>
    apiRequest<OrderDto>(`/api/stores/${enc(slug)}/merchant/orders/${enc(orderId)}/collect-payment`, {
      method: 'POST',
      headers: version ? { 'If-Match': `"${version}"` } : undefined,
    }),

  getDeliveryZones: (slug: string, signal?: AbortSignal) =>
    apiRequest<MerchantDeliveryZoneDto[]>(`/api/stores/${enc(slug)}/merchant/delivery-zones`, { signal }),

  getDeliveryZoneById: (slug: string, zoneId: string, signal?: AbortSignal) =>
    apiRequest<MerchantDeliveryZoneDto>(
      `/api/stores/${enc(slug)}/merchant/delivery-zones/${enc(zoneId)}`,
      { signal }
    ),

  createDeliveryZone: (slug: string, payload: CreateDeliveryZoneCommand) =>
    apiRequest<MerchantDeliveryZoneDto>(`/api/stores/${enc(slug)}/merchant/delivery-zones`, {
      method: 'POST',
      body: payload,
    }),

  updateDeliveryZone: (
    slug: string,
    zoneId: string,
    payload: UpdateDeliveryZoneCommand,
    version?: string
  ) =>
    apiRequest<MerchantDeliveryZoneDto>(
      `/api/stores/${enc(slug)}/merchant/delivery-zones/${enc(zoneId)}`,
      {
        method: 'PUT',
        body: payload,
        headers: version ? { 'If-Match': `"${version}"` } : undefined,
      }
    ),

  deleteDeliveryZone: (slug: string, zoneId: string, version?: string) =>
    apiRequest<void>(
      `/api/stores/${enc(slug)}/merchant/delivery-zones/${enc(zoneId)}`,
      {
        method: 'DELETE',
        headers: version ? { 'If-Match': `"${version}"` } : undefined,
      }
    ),

  getSettings: (slug: string, signal?: AbortSignal) =>
    apiRequest<MerchantStoreSettingsDto>(`/api/stores/${enc(slug)}/merchant/settings`, { signal }),

  updateBranding: (slug: string, payload: UpdateStoreBrandingCommand, version?: string) =>
    apiRequest<MerchantStoreSettingsDto>(`/api/stores/${enc(slug)}/merchant/branding`, {
      method: 'PUT',
      body: payload,
      headers: version ? { 'If-Match': `"${version}"` } : undefined,
    }),

  updateAddresses: (slug: string, payload: UpdateStoreAddressesCommand, version?: string) =>
    apiRequest<MerchantStoreSettingsDto>(`/api/stores/${enc(slug)}/merchant/addresses`, {
      method: 'PUT',
      body: payload,
      headers: version ? { 'If-Match': `"${version}"` } : undefined,
    }),

  updateFulfillmentOptions: (
    slug: string,
    payload: UpdateFulfillmentOptionsCommand,
    version?: string
  ) =>
    apiRequest<MerchantStoreSettingsDto>(`/api/stores/${enc(slug)}/merchant/fulfillment-options`, {
      method: 'PUT',
      body: payload,
      headers: version ? { 'If-Match': `"${version}"` } : undefined,
    }),

  updateBadgePolicy: (slug: string, payload: UpdateStoreBadgePolicyCommand, version?: string) =>
    apiRequest<MerchantStoreSettingsDto>(`/api/stores/${enc(slug)}/merchant/badge-policy`, {
      method: 'PUT',
      body: payload,
      headers: version ? { 'If-Match': `"${version}"` } : undefined,
    }),

  getInventoryPolicy: (slug: string, signal?: AbortSignal) =>
    apiRequest<MerchantInventoryPolicyDto>(`/api/stores/${enc(slug)}/merchant/inventory-policy`, {
      signal,
    }),

  getInventoryMovements: (
    slug: string,
    page = 1,
    pageSize = 20,
    signal?: AbortSignal,
    filters?: MerchantInventoryMovementsFilterParams
  ) => {
    const query = new URLSearchParams({ page: String(page), pageSize: String(pageSize) });
    if (filters?.productId) query.set('productId', filters.productId);
    if (filters?.operationType) query.set('operationType', String(filters.operationType));
    if (filters?.orderId) query.set('orderId', filters.orderId);
    if (filters?.fromUtc) query.set('fromUtc', filters.fromUtc);
    if (filters?.toUtc) query.set('toUtc', filters.toUtc);
    if (filters?.q?.trim()) query.set('q', filters.q.trim());
    return apiRequest<MerchantPagedInventoryMovementsDto>(
      `/api/stores/${enc(slug)}/merchant/inventory/movements?${query.toString()}`,
      { signal }
    );
  },

  updateInventoryPolicy: (
    slug: string,
    payload: UpdateStoreInventoryPolicyCommand,
    version?: string
  ) =>
    apiRequest<MerchantStoreSettingsDto>(`/api/stores/${enc(slug)}/merchant/inventory-policy`, {
      method: 'PUT',
      body: payload,
      headers: version ? { 'If-Match': `"${version}"` } : undefined,
    }),

  getProductImages: (slug: string, productId: string, signal?: AbortSignal) =>
    apiRequest<MerchantProductImageDto[]>(
      `/api/stores/${enc(slug)}/merchant/products/${enc(productId)}/images`,
      { signal }
    ),

  addProductImage: (slug: string, productId: string, payload: AddProductImageCommand) =>
    apiRequest<MerchantProductImageDto>(
      `/api/stores/${enc(slug)}/merchant/products/${enc(productId)}/images`,
      {
        method: 'POST',
        body: payload,
      }
    ),

  removeProductImage: (slug: string, productId: string, imageId: string) =>
    apiRequest<void>(
      `/api/stores/${enc(slug)}/merchant/products/${enc(productId)}/images/${enc(imageId)}`,
      {
        method: 'DELETE',
      }
    ),

  updateDeliveryDestination: (
    slug: string,
    orderId: string,
    payload: UpdateDeliveryDestinationCommand,
    version: string
  ) =>
    apiRequest<OrderDto>(
      `/api/stores/${enc(slug)}/merchant/orders/${enc(orderId)}/delivery/destination`,
      {
        method: 'PUT',
        body: payload,
        headers: { 'If-Match': `"${version}"` },
      }
    ),

  resolveDeliveryCorrection: (
    slug: string,
    orderId: string,
    resolutionNote: string,
    version: string
  ) =>
    apiRequest<OrderDto>(
      `/api/stores/${enc(slug)}/merchant/orders/${enc(orderId)}/delivery/correction`,
      {
        method: 'POST',
        body: { resolutionNote },
        headers: { 'If-Match': `"${version}"` },
      }
    ),

  retryDelivery: (
    slug: string,
    orderId: string,
    note: string | null | undefined,
    idempotencyKey: string,
    version: string
  ) =>
    apiRequest<OrderDto>(
      `/api/stores/${enc(slug)}/merchant/orders/${enc(orderId)}/delivery/retry`,
      {
        method: 'POST',
        body: { note: note ?? null },
        headers: {
          'If-Match': `"${version}"`,
          'Idempotency-Key': idempotencyKey,
        },
      }
    ),

  cancelOrderByMerchant: (
    slug: string,
    orderId: string,
    reason: string,
    version: string
  ) =>
    apiRequest<OrderDto>(`/api/stores/${enc(slug)}/merchant/orders/${enc(orderId)}/cancel`, {
      method: 'POST',
      body: { reason },
      headers: { 'If-Match': `"${version}"` },
    }),

  resolveInventoryDisposition: (
    slug: string,
    orderId: string,
    payload: ResolveInventoryDispositionRequest,
    version: string
  ) =>
    apiRequest<OrderDto>(
      `/api/stores/${enc(slug)}/merchant/orders/${enc(orderId)}/inventory-disposition/resolve`,
      {
        method: 'POST',
        body: payload,
        headers: { 'If-Match': `"${version}"` },
      }
    ),

  getNotifications: (
    slug: string,
    params?: { unreadOnly?: boolean; page?: number; pageSize?: number },
    signal?: AbortSignal
  ) => {
    const qs = new URLSearchParams();
    if (typeof params?.unreadOnly === 'boolean') qs.set('unreadOnly', String(params.unreadOnly));
    if (params?.page) qs.set('page', String(params.page));
    if (params?.pageSize) qs.set('pageSize', String(params.pageSize));
    const query = qs.toString();
    return apiRequest<PagedMerchantNotificationsResponse>(
      `/api/stores/${enc(slug)}/merchant/notifications${query ? `?${query}` : ''}`,
      { signal }
    );
  },

  getNotificationsUnreadCount: (slug: string, signal?: AbortSignal) =>
    apiRequest<MerchantNotificationUnreadCountDto>(
      `/api/stores/${enc(slug)}/merchant/notifications/unread-count`,
      { signal }
    ),

  markNotificationRead: (slug: string, notificationId: string) =>
    apiRequest<MerchantNotificationDto>(
      `/api/stores/${enc(slug)}/merchant/notifications/${enc(notificationId)}/read`,
      { method: 'POST' }
    ),

  markAllNotificationsRead: (slug: string) =>
    apiRequest<{ markedCount: number }>(`/api/stores/${enc(slug)}/merchant/notifications/read-all`, {
      method: 'POST',
    }),

  getSalesReport: (slug: string, params?: MerchantReportQueryParams, signal?: AbortSignal) => {
    const qs = new URLSearchParams();
    if (params?.preset) qs.set('preset', params.preset);
    if (params?.fromDate) qs.set('fromDate', params.fromDate);
    if (params?.toDate) qs.set('toDate', params.toDate);
    if (params?.compare) qs.set('compare', params.compare);
    const query = qs.toString();
    return apiRequest<MerchantSalesReportDto>(
      `/api/stores/${enc(slug)}/merchant/reports/sales${query ? `?${query}` : ''}`,
      { signal }
    );
  },

  getOrdersReport: (slug: string, params?: MerchantReportQueryParams, signal?: AbortSignal) => {
    const qs = new URLSearchParams();
    if (params?.preset) qs.set('preset', params.preset);
    if (params?.fromDate) qs.set('fromDate', params.fromDate);
    if (params?.toDate) qs.set('toDate', params.toDate);
    const query = qs.toString();
    return apiRequest<MerchantOrdersBreakdownReportDto>(
      `/api/stores/${enc(slug)}/merchant/reports/orders${query ? `?${query}` : ''}`,
      { signal }
    );
  },

  getInventoryReport: (slug: string, params?: MerchantReportQueryParams, signal?: AbortSignal) => {
    const qs = new URLSearchParams();
    if (params?.preset) qs.set('preset', params.preset);
    if (params?.fromDate) qs.set('fromDate', params.fromDate);
    if (params?.toDate) qs.set('toDate', params.toDate);
    const query = qs.toString();
    return apiRequest<MerchantInventoryReportDto>(
      `/api/stores/${enc(slug)}/merchant/reports/inventory${query ? `?${query}` : ''}`,
      { signal }
    );
  },

  bulkUpdateProductState: (slug: string, payload: BulkCatalogStateCommand) =>
    apiRequest<BulkCatalogStateResponse>(`/api/stores/${enc(slug)}/merchant/products/bulk-state`, {
      method: 'POST',
      body: payload,
    }),

  exportProductsCsv: async (
    slug: string,
    filter: MerchantProductsFilterParams & { status?: ProductStatus }
  ) => {
    const response = await fetch(`/api/stores/${enc(slug)}/merchant/products/export`, {
      method: 'POST',
      credentials: 'include',
      headers: {
        'Content-Type': 'application/json',
        'X-CSRF': '1',
      },
      body: JSON.stringify({
        status: filter.status,
        categoryId: filter.categoryId,
        brandId: filter.brandId,
        availability: filter.availabilityStatus ?? 0,
        hasReservations: filter.hasReservations,
        query: filter.q,
      }),
    });
    if (!response.ok) {
      throw new Error(`CSV export failed with HTTP ${response.status}`);
    }
    return response.blob();
  },

  getFinancialOverview: (slug: string, signal?: AbortSignal) =>
    apiRequest<FinancialOverviewDto>(`/api/stores/${enc(slug)}/merchant/finance/overview`, { signal }),

  getCodLedger: (
    slug: string,
    params?: { orderId?: string; page?: number; pageSize?: number },
    signal?: AbortSignal
  ) => {
    const qs = new URLSearchParams();
    if (params?.orderId) qs.set('orderId', params.orderId);
    if (params?.page) qs.set('page', String(params.page));
    if (params?.pageSize) qs.set('pageSize', String(params.pageSize));
    const q = qs.toString();
    return apiRequest<PagedCodLedgerResponse>(
      `/api/stores/${enc(slug)}/merchant/finance/ledger${q ? `?${q}` : ''}`,
      { signal }
    );
  },

  recordCodAdjustment: (
    slug: string,
    payload: {
      orderId: string;
      parentEntryId?: string | null;
      entryType: CodLedgerEntryType;
      amountDelta: number;
      reason: string;
      idempotencyKey?: string;
    }
  ) =>
    apiRequest(`/api/stores/${enc(slug)}/merchant/finance/ledger/adjustments`, {
      method: 'POST',
      body: payload,
    }),

  getCashSessions: (slug: string, page = 1, pageSize = 20, signal?: AbortSignal) =>
    apiRequest<PagedCashSessionsResponse>(
      `/api/stores/${enc(slug)}/merchant/finance/sessions?page=${page}&pageSize=${pageSize}`,
      { signal }
    ),

  openCashSession: (
    slug: string,
    payload: { sessionReference?: string; ledgerEntryIds?: string[] }
  ) =>
    apiRequest<CashReconciliationSessionDto>(`/api/stores/${enc(slug)}/merchant/finance/sessions`, {
      method: 'POST',
      body: payload,
    }),

  closeCashSession: (
    slug: string,
    sessionId: string,
    payload: { countedRemittedAmount: number; varianceReason?: string },
    version: string
  ) =>
    apiRequest<CashReconciliationSessionDto>(
      `/api/stores/${enc(slug)}/merchant/finance/sessions/${enc(sessionId)}/close`,
      {
        method: 'POST',
        body: payload,
        headers: { 'If-Match': `"${version}"` },
      }
    ),

  getReturns: (
    slug: string,
    params?: { status?: ReturnRequestStatus; page?: number; pageSize?: number },
    signal?: AbortSignal
  ) => {
    const qs = new URLSearchParams();
    if (typeof params?.status === 'number') qs.set('status', String(params.status));
    if (params?.page) qs.set('page', String(params.page));
    if (params?.pageSize) qs.set('pageSize', String(params.pageSize));
    const q = qs.toString();
    return apiRequest<PagedCustomerReturnsResponse>(
      `/api/stores/${enc(slug)}/merchant/returns${q ? `?${q}` : ''}`,
      { signal }
    );
  },

  approveReturn: (slug: string, returnId: string, version: string) =>
    apiRequest<CustomerReturnDto>(`/api/stores/${enc(slug)}/merchant/returns/${enc(returnId)}/approve`, {
      method: 'POST',
      headers: { 'If-Match': `"${version}"` },
    }),

  rejectReturn: (slug: string, returnId: string, reason: string, version: string) =>
    apiRequest<CustomerReturnDto>(`/api/stores/${enc(slug)}/merchant/returns/${enc(returnId)}/reject`, {
      method: 'POST',
      body: { reason },
      headers: { 'If-Match': `"${version}"` },
    }),

  receiveReturn: (slug: string, returnId: string, version: string) =>
    apiRequest<CustomerReturnDto>(`/api/stores/${enc(slug)}/merchant/returns/${enc(returnId)}/receive`, {
      method: 'POST',
      headers: { 'If-Match': `"${version}"` },
    }),

  inspectReturn: (
    slug: string,
    returnId: string,
    items: Array<{
      returnItemId: string;
      disposition: ReturnItemDisposition;
      targetVariantId?: string | null;
    }>,
    version: string
  ) =>
    apiRequest<CustomerReturnDto>(`/api/stores/${enc(slug)}/merchant/returns/${enc(returnId)}/inspect`, {
      method: 'POST',
      body: { items },
      headers: { 'If-Match': `"${version}"` },
    }),

  recordManualCodRefund: (
    slug: string,
    returnId: string,
    payload: { refundReference: string; idempotencyKey: string },
    version: string
  ) =>
    apiRequest<CustomerReturnDto>(
      `/api/stores/${enc(slug)}/merchant/returns/${enc(returnId)}/refund-cod`,
      {
        method: 'POST',
        body: payload,
        headers: { 'If-Match': `"${version}"` },
      }
    ),

  getStockCounts: (slug: string, page = 1, pageSize = 20, signal?: AbortSignal) =>
    apiRequest<PagedStockCountsResponse>(
      `/api/stores/${enc(slug)}/merchant/stock-counts?page=${page}&pageSize=${pageSize}`,
      { signal }
    ),

  createStockCount: (
    slug: string,
    payload: {
      countReference?: string;
      note?: string;
      productIds?: string[];
      afterInventoryItemId?: string | null;
    }
  ) =>
    apiRequest<StockCountSessionDto>(`/api/stores/${enc(slug)}/merchant/stock-counts`, {
      method: 'POST',
      body: payload,
    }),

  submitStockCounts: (
    slug: string,
    sessionId: string,
    items: Array<{ lineId: string; countedOnHand: number }>,
    version: string
  ) =>
    apiRequest<StockCountSessionDto>(
      `/api/stores/${enc(slug)}/merchant/stock-counts/${enc(sessionId)}/counts`,
      {
        method: 'POST',
        body: { items },
        headers: { 'If-Match': `"${version}"` },
      }
    ),

  reconcileStockCount: (
    slug: string,
    sessionId: string,
    decisions: Array<{ lineId: string; approve: boolean; note?: string }>,
    version: string
  ) =>
    apiRequest<StockCountSessionDto>(
      `/api/stores/${enc(slug)}/merchant/stock-counts/${enc(sessionId)}/reconcile`,
      {
        method: 'POST',
        body: { decisions },
        headers: { 'If-Match': `"${version}"` },
      }
    ),

  cancelStockCount: (slug: string, sessionId: string, version: string) =>
    apiRequest<StockCountSessionDto>(
      `/api/stores/${enc(slug)}/merchant/stock-counts/${enc(sessionId)}/cancel`,
      {
        method: 'POST',
        headers: { 'If-Match': `"${version}"` },
      }
    ),

  beginStockCountLine: (slug: string, sessionId: string, lineId: string, version: string) =>
    apiRequest<StockCountSessionDto>(
      `/api/stores/${enc(slug)}/merchant/stock-counts/${enc(sessionId)}/lines/${enc(lineId)}/begin`,
      {
        method: 'POST',
        headers: { 'If-Match': `"${version}"` },
      }
    ),

  renewStockCountLine: (slug: string, sessionId: string, lineId: string, version: string) =>
    apiRequest<StockCountSessionDto>(
      `/api/stores/${enc(slug)}/merchant/stock-counts/${enc(sessionId)}/lines/${enc(lineId)}/renew`,
      {
        method: 'POST',
        headers: { 'If-Match': `"${version}"` },
      }
    ),

  submitStockCountLine: (
    slug: string,
    sessionId: string,
    lineId: string,
    payload: { countedOnHand: number; reasonCode?: number; note?: string | null },
    version: string
  ) =>
    apiRequest<StockCountSessionDto>(
      `/api/stores/${enc(slug)}/merchant/stock-counts/${enc(sessionId)}/lines/${enc(lineId)}/submit`,
      {
        method: 'POST',
        body: payload,
        headers: { 'If-Match': `"${version}"` },
      }
    ),

  cancelStockCountLine: (slug: string, sessionId: string, lineId: string, version: string) =>
    apiRequest<StockCountSessionDto>(
      `/api/stores/${enc(slug)}/merchant/stock-counts/${enc(sessionId)}/lines/${enc(lineId)}/cancel-lease`,
      {
        method: 'POST',
        headers: { 'If-Match': `"${version}"` },
      }
    ),
};
