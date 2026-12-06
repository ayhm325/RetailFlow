import { apiRequest } from './client';
import type {
  AuthMessageResponse,
  AuthenticatedUserDto,
  CartDto,
  CatalogCategoriesResponse,
  CatalogProductDetailsDto,
  CatalogProductsResponse,
  CatalogSort,
  ConfirmEmailCommand,
  CreateStoreCommand,
  FulfillmentMode,
  MerchantCategoryDto,
  MerchantDeliveryZoneDto,
  MerchantPagedProductsDto,
  MerchantProductDto,
  OrderDto,
  PagedOrdersResponse,
  PlatformStoreDto,
  ProductStatus,
  PublicDeliveryZonesResponse,
  PublicStoreIdentityDto,
  ResetPasswordCommand,
} from './contracts';

const enc = (value: string) => encodeURIComponent(value.trim());

export const storePublicApi = {
  getIdentity: (slug: string, signal?: AbortSignal) =>
    apiRequest<PublicStoreIdentityDto>(`/api/stores/${enc(slug)}`, { signal }),

  getDeliveryZones: (slug: string, signal?: AbortSignal) =>
    apiRequest<PublicDeliveryZonesResponse>(`/api/stores/${enc(slug)}/delivery-zones`, { signal }),

  getCategories: (slug: string, signal?: AbortSignal) =>
    apiRequest<CatalogCategoriesResponse>(`/api/stores/${enc(slug)}/catalog/categories`, { signal }),

  getProducts: (
    slug: string,
    params: {
      page?: number;
      pageSize?: number;
      search?: string;
      categorySlug?: string;
      sort?: CatalogSort;
    },
    signal?: AbortSignal
  ) => {
    const query = new URLSearchParams();
    if (params.page) query.set('page', String(params.page));
    if (params.pageSize) query.set('pageSize', String(params.pageSize));
    if (params.search?.trim()) query.set('search', params.search.trim());
    if (params.categorySlug) query.set('categorySlug', params.categorySlug);
    if (params.sort) query.set('sort', params.sort);
    const qs = query.toString();
    return apiRequest<CatalogProductsResponse>(
      `/api/stores/${enc(slug)}/catalog/products${qs ? `?${qs}` : ''}`,
      { signal }
    );
  },

  getProductDetails: (slug: string, productId: string, signal?: AbortSignal) =>
    apiRequest<CatalogProductDetailsDto>(
      `/api/stores/${enc(slug)}/catalog/products/${enc(productId)}`,
      { signal }
    ),
};

export const storeAuthApi = {
  me: (slug: string, signal?: AbortSignal) =>
    apiRequest<AuthenticatedUserDto>(`/api/stores/${enc(slug)}/auth/me`, {
      signal,
      notifyOn401: false,
    }),

  login: (
    slug: string,
    payload: { email: string; password: string; twoFactorCode?: string; recoveryCode?: string }
  ) =>
    apiRequest<AuthenticatedUserDto>(`/api/stores/${enc(slug)}/auth/login`, {
      method: 'POST',
      body: payload,
    }),

  register: (
    slug: string,
    payload: { email: string; displayName: string; password: string }
  ) =>
    apiRequest<AuthMessageResponse>(`/api/stores/${enc(slug)}/auth/register`, {
      method: 'POST',
      body: payload,
    }),

  logout: (slug: string) =>
    apiRequest<void>(`/api/stores/${enc(slug)}/auth/logout`, { method: 'POST' }),

  forgotPassword: (slug: string, payload: { email: string }) =>
    apiRequest<AuthMessageResponse>(`/api/stores/${enc(slug)}/auth/forgot-password`, {
      method: 'POST',
      body: payload,
    }),

  confirmEmail: (slug: string, payload: ConfirmEmailCommand) =>
    apiRequest<void>(`/api/stores/${enc(slug)}/auth/confirm-email`, {
      method: 'POST',
      body: payload,
    }),

  resetPassword: (slug: string, payload: ResetPasswordCommand) =>
    apiRequest<void>(`/api/stores/${enc(slug)}/auth/reset-password`, {
      method: 'POST',
      body: payload,
    }),
};

export const customerApi = {
  getCart: (slug: string, signal?: AbortSignal) =>
    apiRequest<CartDto>(`/api/stores/${enc(slug)}/cart`, { signal }),

  upsertCartItem: (slug: string, payload: { productId: string; quantity: number }, version?: string) =>
    apiRequest<CartDto>(`/api/stores/${enc(slug)}/cart/items`, {
      method: 'PUT',
      body: payload,
      headers: version ? { 'If-Match': `"${version}"` } : undefined,
    }),

  removeCartItem: (slug: string, productId: string) =>
    apiRequest<CartDto>(`/api/stores/${enc(slug)}/cart/items/${enc(productId)}`, {
      method: 'DELETE',
    }),

  clearCart: (slug: string) =>
    apiRequest<void>(`/api/stores/${enc(slug)}/cart`, { method: 'DELETE' }),

  checkout: (
    slug: string,
    payload: { fulfillmentMode: FulfillmentMode; deliveryZoneId?: string | null; deliveryAddress?: string | null },
    idempotencyKey: string
  ) =>
    apiRequest<OrderDto>(`/api/stores/${enc(slug)}/checkout`, {
      method: 'POST',
      body: payload,
      headers: { 'Idempotency-Key': idempotencyKey },
    }),

  getOrders: (slug: string, page = 1, pageSize = 20, signal?: AbortSignal) => {
    const query = new URLSearchParams({ page: String(page), pageSize: String(pageSize) });
    return apiRequest<PagedOrdersResponse>(
      `/api/stores/${enc(slug)}/orders?${query.toString()}`,
      { signal }
    );
  },

  cancelOrder: (slug: string, orderId: string, reason?: string, version?: string) =>
    apiRequest<OrderDto>(`/api/stores/${enc(slug)}/orders/${enc(orderId)}/cancel`, {
      method: 'POST',
      body: { reason: reason ?? null },
      headers: version ? { 'If-Match': `"${version}"` } : undefined,
    }),
};

export const merchantApi = {
  getCategories: (slug: string, signal?: AbortSignal) =>
    apiRequest<MerchantCategoryDto[]>(`/api/stores/${enc(slug)}/merchant/categories`, { signal }),

  createCategory: (slug: string, payload: { name: string; slug: string; sortOrder?: number; isActive?: boolean }) =>
    apiRequest<MerchantCategoryDto>(`/api/stores/${enc(slug)}/merchant/categories`, {
      method: 'POST',
      body: payload,
    }),

  getProducts: (slug: string, status?: ProductStatus, page = 1, pageSize = 20, signal?: AbortSignal) => {
    const query = new URLSearchParams({ page: String(page), pageSize: String(pageSize) });
    if (status) query.set('status', String(status));
    return apiRequest<MerchantPagedProductsDto>(
      `/api/stores/${enc(slug)}/merchant/products?${query.toString()}`,
      { signal }
    );
  },

  createProduct: (
    slug: string,
    payload: {
      categoryId: string;
      name: string;
      description?: string | null;
      sku?: string | null;
      price: number;
      initialStatus?: ProductStatus;
      initialOnHand?: number;
    }
  ) =>
    apiRequest<MerchantProductDto>(`/api/stores/${enc(slug)}/merchant/products`, {
      method: 'POST',
      body: payload,
    }),

  publishProduct: (slug: string, productId: string) =>
    apiRequest<void>(`/api/stores/${enc(slug)}/merchant/products/${enc(productId)}/publish`, {
      method: 'POST',
    }),

  archiveProduct: (slug: string, productId: string) =>
    apiRequest<void>(`/api/stores/${enc(slug)}/merchant/products/${enc(productId)}/archive`, {
      method: 'POST',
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

  confirmOrder: (slug: string, orderId: string, version?: string) =>
    apiRequest<OrderDto>(`/api/stores/${enc(slug)}/merchant/orders/${enc(orderId)}/confirm`, {
      method: 'POST',
      headers: version ? { 'If-Match': `"${version}"` } : undefined,
    }),

  rejectOrder: (slug: string, orderId: string, reason?: string, version?: string) =>
    apiRequest<OrderDto>(`/api/stores/${enc(slug)}/merchant/orders/${enc(orderId)}/reject`, {
      method: 'POST',
      body: { reason: reason ?? null },
      headers: version ? { 'If-Match': `"${version}"` } : undefined,
    }),

  collectPayment: (slug: string, orderId: string, version?: string) =>
    apiRequest<OrderDto>(`/api/stores/${enc(slug)}/merchant/orders/${enc(orderId)}/collect-payment`, {
      method: 'POST',
      headers: version ? { 'If-Match': `"${version}"` } : undefined,
    }),

  getDeliveryZones: (slug: string, signal?: AbortSignal) =>
    apiRequest<MerchantDeliveryZoneDto[]>(`/api/stores/${enc(slug)}/merchant/delivery-zones`, { signal }),
};

export const platformApi = {
  me: (signal?: AbortSignal) =>
    apiRequest<AuthenticatedUserDto>('/api/platform/auth/me', { signal, notifyOn401: false }),

  login: (payload: { email: string; password: string; twoFactorCode?: string; recoveryCode?: string }) =>
    apiRequest<AuthenticatedUserDto>('/api/platform/auth/login', { method: 'POST', body: payload }),

  logout: () => apiRequest<void>('/api/platform/auth/logout', { method: 'POST' }),

  forgotPassword: (payload: { email: string }) =>
    apiRequest<AuthMessageResponse>('/api/platform/auth/forgot-password', {
      method: 'POST',
      body: payload,
    }),

  confirmEmail: (payload: ConfirmEmailCommand) =>
    apiRequest<void>('/api/platform/auth/confirm-email', {
      method: 'POST',
      body: payload,
    }),

  resetPassword: (payload: ResetPasswordCommand) =>
    apiRequest<void>('/api/platform/auth/reset-password', {
      method: 'POST',
      body: payload,
    }),

  createStore: (payload: CreateStoreCommand) =>
    apiRequest<PlatformStoreDto>('/api/platform/stores', { method: 'POST', body: payload }),

  approveStore: (storeId: string) =>
    apiRequest<void>(`/api/platform/stores/${enc(storeId)}/approve`, { method: 'POST' }),

  rejectStore: (storeId: string, reason?: string) =>
    apiRequest<void>(`/api/platform/stores/${enc(storeId)}/reject`, {
      method: 'POST',
      body: { reason: reason ?? null },
    }),

  suspendStore: (storeId: string, reason?: string) =>
    apiRequest<void>(`/api/platform/stores/${enc(storeId)}/suspend`, {
      method: 'POST',
      body: { reason: reason ?? null },
    }),

  assignMerchantOwner: (
    storeId: string,
    payload: { email: string; displayName: string; password: string }
  ) =>
    apiRequest<void>(`/api/platform/stores/${enc(storeId)}/merchant-owner`, {
      method: 'POST',
      body: payload,
    }),
};
