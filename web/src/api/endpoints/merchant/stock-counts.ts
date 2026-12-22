import { apiRequest } from '../../client';
import { enc } from '../shared';
import type {
  PagedStockCountsResponse,
  StockCountSessionDto,
} from '../../contracts';

export const merchantStockCountsApi = {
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
