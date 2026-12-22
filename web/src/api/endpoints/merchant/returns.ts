import { apiRequest } from '../../client';
import { enc } from '../shared';
import type {
  CustomerReturnDto,
  PagedCustomerReturnsResponse,
  ReturnItemDisposition,
  ReturnRequestStatus,
} from '../../contracts';

export const merchantReturnsApi = {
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
};
