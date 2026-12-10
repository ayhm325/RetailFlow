import { apiRequest } from './client';
import {
  AppRole,
  type AcceptMerchantInvitationCommand,
  type AddProductImageCommand,
  type AdvanceFulfillmentCommand,
  type AuthMessageResponse,
  type AuthenticatedUserDto,
  type CartDto,
  type CatalogCategoriesResponse,
  type CatalogFilterFacetsDto,
  type CatalogProductDetailsDto,
  type CatalogProductsResponse,
  type CatalogSort,
  type StoreBrandDto,
  type ConfirmEmailCommand,
  type CreateCategoryCommand,
  type CreateBrandCommand,
  type CreateDeliveryZoneCommand,
  type CreateMerchantInvitationCommand,
  type CreateProductCommand,
  type CreateStoreCommand,
  type UpdatePlatformStoreCommand,
  type FulfillmentMode,
  type MerchantCategoryDto,
  type MerchantBrandDto,
  type MerchantDeliveryZoneDto,
  type MerchantPagedProductsDto,
  type MerchantProductDto,
  type MerchantProductImageDto,
  type OrderDto,
  type PagedOrdersResponse,
  type PublicOrderTrackingDto,
  type PagedPlatformStoresDto,
  type PlatformMerchantAccountDto,
  type PlatformMerchantInvitationDto,
  type PlatformOverviewDto,
  type PlatformStoreDetailsDto,
  type PlatformStoreDto,
  type PlatformStoreListQuery,
  type ProductStatus,
  type PublicDeliveryZonesResponse,
  type PublicStoreIdentityDto,
  type ResetPasswordCommand,
  type ResolveInventoryDispositionRequest,
  type UpdateCategoryCommand,
  type UpdateBrandCommand,
  type UpdateDeliveryDestinationCommand,
  type UpdateDeliveryZoneCommand,
  type UpdateFulfillmentOptionsCommand,
  type UpdateProductCommand,
  type UpdateStoreAddressesCommand,
  type UpdateStoreBrandingCommand,
} from './contracts';

const enc = (value: string) => encodeURIComponent(value.trim());

type RawAuthenticatedUser = Omit<AuthenticatedUserDto, 'role' | 'storeId'> & {
  role: AppRole | string;
  storeId?: string | null;
};

function normalizeAppRole(raw: AppRole | string): AppRole {
  if (typeof raw === 'number') return raw;
  const cleaned = raw.trim().toLowerCase();
  if (cleaned === 'merchantowner' || cleaned === '2') return AppRole.MerchantOwner;
  if (cleaned === 'platformadmin' || cleaned === '3') return AppRole.PlatformAdmin;
  return AppRole.Customer;
}

function normalizeAuthenticatedUser(raw: RawAuthenticatedUser): AuthenticatedUserDto {
  return {
    userId: raw.userId,
    storeId: raw.storeId ?? null,
    email: raw.email,
    displayName: raw.displayName,
    role: normalizeAppRole(raw.role),
    ...(raw.mfaRequiredForPlatformAccess !== undefined
      ? { mfaRequiredForPlatformAccess: raw.mfaRequiredForPlatformAccess }
      : {}),
  };
}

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
      minPrice?: number;
      maxPrice?: number;
      inStock?: boolean;
      manufacturer?: string[];
      cpuBrand?: string[];
      gpuBrand?: string[];
      ramCapacity?: string[];
      ramType?: string[];
      ssdCapacity?: string[];
      brandSlug?: string;
      onSale?: boolean;
      featuredOnly?: boolean;
    },
    signal?: AbortSignal
  ) => {
    const query = new URLSearchParams();
    if (params.page) query.set('page', String(params.page));
    if (params.pageSize) query.set('pageSize', String(params.pageSize));
    if (params.search?.trim()) query.set('search', params.search.trim());
    if (params.categorySlug) query.set('categorySlug', params.categorySlug);
    if (params.sort) query.set('sort', params.sort);
    if (params.minPrice !== undefined) query.set('minPrice', String(params.minPrice));
    if (params.maxPrice !== undefined) query.set('maxPrice', String(params.maxPrice));
    if (params.inStock !== undefined) query.set('inStock', String(params.inStock));
    for (const value of params.manufacturer ?? []) query.append('manufacturer', value);
    for (const value of params.cpuBrand ?? []) query.append('cpuBrand', value);
    for (const value of params.gpuBrand ?? []) query.append('gpuBrand', value);
    for (const value of params.ramCapacity ?? []) query.append('ramCapacity', value);
    for (const value of params.ramType ?? []) query.append('ramType', value);
    for (const value of params.ssdCapacity ?? []) query.append('ssdCapacity', value);
    if (params.brandSlug) query.set('brandSlug', params.brandSlug);
    if (params.onSale !== undefined) query.set('onSale', String(params.onSale));
    if (params.featuredOnly !== undefined) query.set('featuredOnly', String(params.featuredOnly));
    const qs = query.toString();
    return apiRequest<CatalogProductsResponse>(
      `/api/stores/${enc(slug)}/catalog/products${qs ? `?${qs}` : ''}`,
      { signal }
    );
  },

  getBrands: (slug: string, signal?: AbortSignal) =>
    apiRequest<StoreBrandDto[]>(`/api/stores/${enc(slug)}/catalog/brands`, { signal }),

  getCatalogFilters: (slug: string, categorySlug?: string, signal?: AbortSignal) => {
    const query = categorySlug ? `?categorySlug=${enc(categorySlug)}` : '';
    return apiRequest<CatalogFilterFacetsDto>(`/api/stores/${enc(slug)}/catalog/filters${query}`, { signal });
  },

  getProductDetails: (slug: string, productId: string, signal?: AbortSignal) =>
    apiRequest<CatalogProductDetailsDto>(
      `/api/stores/${enc(slug)}/catalog/products/${enc(productId)}`,
      { signal }
    ),
};

export const storeAuthApi = {
  me: (slug: string, signal?: AbortSignal) =>
    apiRequest<RawAuthenticatedUser>(`/api/stores/${enc(slug)}/auth/me`, {
      signal,
      notifyOn401: false,
    }).then(normalizeAuthenticatedUser),

  login: (
    slug: string,
    payload: { email: string; password: string; twoFactorCode?: string; recoveryCode?: string }
  ) =>
    apiRequest<RawAuthenticatedUser>(`/api/stores/${enc(slug)}/auth/login`, {
      method: 'POST',
      body: payload,
    }).then(normalizeAuthenticatedUser),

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

  acceptInvitation: (slug: string, payload: AcceptMerchantInvitationCommand) =>
    apiRequest<RawAuthenticatedUser>(`/api/stores/${enc(slug)}/auth/accept-invitation`, {
      method: 'POST',
      body: payload,
    }).then(normalizeAuthenticatedUser),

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
    payload: { fulfillmentMode: FulfillmentMode; deliveryZoneId?: string | null; deliveryAddress?: string | null; customerPhone?: string | null },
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

  getOrder: (slug: string, orderId: string, signal?: AbortSignal) =>
    apiRequest<OrderDto>(`/api/stores/${enc(slug)}/orders/${enc(orderId)}`, { signal }),

  trackOrder: (slug: string, payload: { orderNumber: string; phoneNumber: string }) =>
    apiRequest<PublicOrderTrackingDto>(`/api/stores/${enc(slug)}/orders/track`, { method: 'POST', body: payload, notifyOn401: false }),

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
      method: 'POST', body: payload,
    }),

  updateBrand: (slug: string, brandId: string, payload: UpdateBrandCommand, version?: string) =>
    apiRequest<MerchantBrandDto>(`/api/stores/${enc(slug)}/merchant/brands/${enc(brandId)}`, {
      method: 'PUT', body: payload,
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

export const platformApi = {
  me: (signal?: AbortSignal) =>
    apiRequest<RawAuthenticatedUser>('/api/platform/auth/me', {
      signal,
      notifyOn401: false,
    }).then(normalizeAuthenticatedUser),

  login: (payload: { email: string; password: string; twoFactorCode?: string; recoveryCode?: string }) =>
    apiRequest<RawAuthenticatedUser>('/api/platform/auth/login', {
      method: 'POST',
      body: payload,
    }).then(normalizeAuthenticatedUser),

  logout: () => apiRequest<void>('/api/platform/auth/logout', { method: 'POST' }),

  forgotPassword: (payload: { email: string }) =>
    apiRequest<AuthMessageResponse>('/api/platform/auth/forgot-password', {
      method: 'POST',
      body: payload,
    }),

  setupTwoFactor: (payload: { currentPassword: string }) =>
    apiRequest<{ sharedKey: string; authenticatorUri: string; expiresAtUtc: string }>(
      '/api/platform/auth/2fa/setup',
      { method: 'POST', body: payload },
    ),

  enableTwoFactor: (payload: { code: string }) =>
    apiRequest<{ recoveryCodes: string[] }>('/api/platform/auth/2fa/enable', {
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

  getOverview: (signal?: AbortSignal) =>
    apiRequest<PlatformOverviewDto>('/api/platform/overview', { signal }),

  listStores: (params: PlatformStoreListQuery = {}, signal?: AbortSignal) => {
    const query = new URLSearchParams();
    if (params.page) query.set('page', String(params.page));
    if (params.pageSize) query.set('pageSize', String(params.pageSize));
    if (params.search?.trim()) query.set('search', params.search.trim());
    if (params.status != null) query.set('status', String(params.status));
    if (params.storeType != null) query.set('storeType', String(params.storeType));
    if (params.sort) query.set('sort', params.sort);
    const qs = query.toString();
    return apiRequest<PagedPlatformStoresDto>(`/api/platform/stores${qs ? `?${qs}` : ''}`, {
      signal,
    });
  },

  getStoreDetails: (storeId: string, signal?: AbortSignal) =>
    apiRequest<PlatformStoreDetailsDto>(`/api/platform/stores/${enc(storeId)}`, { signal }),

  listStoreMerchants: (storeId: string, signal?: AbortSignal) =>
    apiRequest<PlatformMerchantAccountDto[]>(
      `/api/platform/stores/${enc(storeId)}/merchants`,
      { signal },
    ),

  listStoreInvitations: (storeId: string, signal?: AbortSignal) =>
    apiRequest<PlatformMerchantInvitationDto[]>(
      `/api/platform/stores/${enc(storeId)}/invitations`,
      { signal },
    ),

  createStore: (payload: CreateStoreCommand) =>
    apiRequest<PlatformStoreDto>('/api/platform/stores', { method: 'POST', body: payload }),

  updateStore: (storeId: string, payload: UpdatePlatformStoreCommand) =>
    apiRequest<PlatformStoreDetailsDto>(`/api/platform/stores/${enc(storeId)}`, {
      method: 'PUT',
      body: payload,
    }),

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

  inviteMerchantOwner: (storeId: string, payload: CreateMerchantInvitationCommand) =>
    apiRequest<PlatformMerchantInvitationDto>(
      `/api/platform/stores/${enc(storeId)}/invitations`,
      { method: 'POST', body: payload },
    ),

  resendMerchantInvitation: (storeId: string, invitationId: string) =>
    apiRequest<PlatformMerchantInvitationDto>(
      `/api/platform/stores/${enc(storeId)}/invitations/${enc(invitationId)}/resend`,
      { method: 'POST' },
    ),

  revokeMerchantInvitation: (storeId: string, invitationId: string) =>
    apiRequest<void>(
      `/api/platform/stores/${enc(storeId)}/invitations/${enc(invitationId)}/revoke`,
      { method: 'POST' },
    ),

  deactivateUser: (userId: string) =>
    apiRequest<void>(`/api/platform/users/${enc(userId)}/deactivate`, { method: 'POST' }),
};
