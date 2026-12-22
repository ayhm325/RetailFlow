import { apiRequest } from '../../client';
import { enc } from '../shared';
import type {
  CashReconciliationSessionDto,
  CodLedgerEntryType,
  FinancialOverviewDto,
  PagedCashSessionsResponse,
  PagedCodLedgerResponse,
} from '../../contracts';

export const merchantFinanceApi = {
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
};
