import { apiRequest } from '../client';
import type {
  AddProductImageCommand,
  AdvanceFulfillmentCommand,
  CreateBrandCommand,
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
  MerchantOverviewSummaryDto,
  MerchantPagedCustomersDto,
  MerchantPagedInventoryMovementsDto,
  MerchantPagedProductsDto,
  MerchantProductAvailabilityFilter,
  MerchantProductDto,
  MerchantProductImageDto,
  MerchantStoreSettingsDto,
  OrderDto,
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

export interface MerchantOrdersFilterParams {
  orderStatus?: OrderStatus;
  fulfillmentStatus?: FulfillmentStatus;
  paymentStatus?: PaymentStatus;
  fulfillmentMode?: FulfillmentMode;
  hasPendingDisposition?: boolean;
  q?: string;
  fromUtc?: string;
  toUtc?: string;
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
};
