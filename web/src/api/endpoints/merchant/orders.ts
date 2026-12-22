import { apiRequest } from '../../client';
import { enc } from '../shared';
import type {
  AdvanceFulfillmentCommand,
  CreateSavedOrderViewCommand,
  MerchantSavedOrderViewDto,
  OrderDto,
  OrderStatusHistoryDto,
  PagedOrdersResponse,
  ResolveInventoryDispositionRequest,
  UpdateDeliveryDestinationCommand,
  UpdateSavedOrderViewCommand,
} from '../../contracts';
import type { MerchantOrdersFilterParams } from './types';

export const merchantOrdersApi = {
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
