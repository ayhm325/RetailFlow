import { apiRequest } from '../client';
import type {
  AddProductImageCommand,
  AdvanceFulfillmentCommand,
  CreateBrandCommand,
  CreateCategoryCommand,
  CreateDeliveryZoneCommand,
  CreateProductCommand,
  MerchantBrandDto,
  MerchantCategoryDto,
  MerchantDeliveryZoneDto,
  MerchantPagedProductsDto,
  MerchantProductDto,
  MerchantProductImageDto,
  OrderDto,
  PagedOrdersResponse,
  ProductStatus,
  ResolveInventoryDispositionRequest,
  UpdateBrandCommand,
  UpdateCategoryCommand,
  UpdateDeliveryDestinationCommand,
  UpdateDeliveryZoneCommand,
  UpdateFulfillmentOptionsCommand,
  UpdateProductCommand,
  UpdateStoreAddressesCommand,
  UpdateStoreBadgePolicyCommand,
  UpdateStoreBrandingCommand,
} from '../contracts';
import { enc } from './shared';

export const merchantApi = {
  getCustomerCount: (slug: string, signal?: AbortSignal) =>
    apiRequest<{ registeredCustomers: number }>(
      `/api/stores/${enc(slug)}/merchant/customers/count`,
      { signal }
    ),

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

  getBrands: (slug: string, signal?: AbortSignal) =>
    apiRequest<MerchantBrandDto[]>(`/api/stores/${enc(slug)}/merchant/brands`, { signal }),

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

  getProducts: (slug: string, status?: ProductStatus, page = 1, pageSize = 20, signal?: AbortSignal) => {
    const query = new URLSearchParams({ page: String(page), pageSize: String(pageSize) });
    if (status) query.set('status', String(status));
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

  getOrders: (slug: string, page = 1, pageSize = 20, signal?: AbortSignal) => {
    const query = new URLSearchParams({ page: String(page), pageSize: String(pageSize) });
    return apiRequest<PagedOrdersResponse>(
      `/api/stores/${enc(slug)}/merchant/orders?${query.toString()}`,
      { signal }
    );
  },

  getOrderById: (slug: string, orderId: string, signal?: AbortSignal) =>
    apiRequest<OrderDto>(`/api/stores/${enc(slug)}/merchant/orders/${enc(orderId)}`, { signal }),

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

  updateBranding: (slug: string, payload: UpdateStoreBrandingCommand) =>
    apiRequest<void>(`/api/stores/${enc(slug)}/merchant/branding`, {
      method: 'PUT',
      body: payload,
    }),

  updateAddresses: (slug: string, payload: UpdateStoreAddressesCommand) =>
    apiRequest<void>(`/api/stores/${enc(slug)}/merchant/addresses`, {
      method: 'PUT',
      body: payload,
    }),

  updateFulfillmentOptions: (slug: string, payload: UpdateFulfillmentOptionsCommand) =>
    apiRequest<void>(`/api/stores/${enc(slug)}/merchant/fulfillment-options`, {
      method: 'PUT',
      body: payload,
    }),

  updateBadgePolicy: (slug: string, payload: UpdateStoreBadgePolicyCommand) =>
    apiRequest<void>(`/api/stores/${enc(slug)}/merchant/badge-policy`, {
      method: 'PUT',
      body: payload,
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
