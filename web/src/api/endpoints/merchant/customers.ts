import { apiRequest } from '../../client';
import { enc } from '../shared';
import type {
  MerchantCustomerDto,
  MerchantPagedCustomersDto,
  PagedOrdersResponse,
} from '../../contracts';
import type { MerchantCustomersFilterParams } from './types';

export const merchantCustomersApi = {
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
};
