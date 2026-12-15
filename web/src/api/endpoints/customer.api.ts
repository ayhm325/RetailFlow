import { apiRequest } from '../client';
import type {
  CartDto,
  FulfillmentMode,
  OrderDto,
  PagedOrdersResponse,
  PublicOrderTrackingDto,
} from '../contracts';
import { enc } from './shared';

export const customerApi = {
  getCart: (slug: string, signal?: AbortSignal) =>
    apiRequest<CartDto>(`/api/stores/${enc(slug)}/cart`, { signal }),

  upsertCartItem: (slug: string, payload: { productId: string; quantity: number; variantId?: string | null }, version?: string) =>
    apiRequest<CartDto>(`/api/stores/${enc(slug)}/cart/items`, {
      method: 'PUT',
      body: payload,
      headers: version ? { 'If-Match': `"${version}"` } : undefined,
    }),

  addCartItem: (slug: string, payload: { productId: string; quantity: number; variantId?: string | null }, operationId: string, version?: string) =>
    apiRequest<CartDto>(`/api/stores/${enc(slug)}/cart/items/add`, {
      method: 'POST',
      body: payload,
      headers: { 'Idempotency-Key': operationId, ...(version ? { 'If-Match': `"${version}"` } : {}) },
    }),

  removeCartItem: (slug: string, productId: string, variantId?: string | null) => {
    const query = variantId ? `?variantId=${encodeURIComponent(variantId)}` : '';
    return apiRequest<CartDto>(`/api/stores/${enc(slug)}/cart/items/${enc(productId)}${query}`, {
      method: 'DELETE',
    });
  },

  clearCart: (slug: string) =>
    apiRequest<void>(`/api/stores/${enc(slug)}/cart`, { method: 'DELETE' }),

  checkout: (
    slug: string,
    payload: {
      fulfillmentMode: FulfillmentMode;
      deliveryZoneId?: string | null;
      deliveryAddress?: string | null;
      customerPhone?: string | null;
    },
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
    apiRequest<PublicOrderTrackingDto>(`/api/stores/${enc(slug)}/orders/track`, {
      method: 'POST',
      body: payload,
      notifyOn401: false,
    }),

  cancelOrder: (slug: string, orderId: string, reason?: string, version?: string) =>
    apiRequest<OrderDto>(`/api/stores/${enc(slug)}/orders/${enc(orderId)}/cancel`, {
      method: 'POST',
      body: { reason: reason ?? null },
      headers: version ? { 'If-Match': `"${version}"` } : undefined,
    }),
};
