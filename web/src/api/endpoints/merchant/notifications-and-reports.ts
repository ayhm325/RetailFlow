import { apiRequest } from '../../client';
import { enc } from '../shared';
import type {
  MerchantInventoryReportDto,
  MerchantNotificationDto,
  MerchantNotificationUnreadCountDto,
  MerchantOrdersBreakdownReportDto,
  MerchantReportQueryParams,
  MerchantSalesReportDto,
  PagedMerchantNotificationsResponse,
} from '../../contracts';

export const merchantNotificationsAndReportsApi = {
  getNotifications: (
    slug: string,
    params?: { unreadOnly?: boolean; page?: number; pageSize?: number },
    signal?: AbortSignal
  ) => {
    const qs = new URLSearchParams();
    if (typeof params?.unreadOnly === 'boolean') qs.set('unreadOnly', String(params.unreadOnly));
    if (params?.page) qs.set('page', String(params.page));
    if (params?.pageSize) qs.set('pageSize', String(params.pageSize));
    const query = qs.toString();
    return apiRequest<PagedMerchantNotificationsResponse>(
      `/api/stores/${enc(slug)}/merchant/notifications${query ? `?${query}` : ''}`,
      { signal }
    );
  },

  getNotificationsUnreadCount: (slug: string, signal?: AbortSignal) =>
    apiRequest<MerchantNotificationUnreadCountDto>(
      `/api/stores/${enc(slug)}/merchant/notifications/unread-count`,
      { signal }
    ),

  markNotificationRead: (slug: string, notificationId: string) =>
    apiRequest<MerchantNotificationDto>(
      `/api/stores/${enc(slug)}/merchant/notifications/${enc(notificationId)}/read`,
      { method: 'POST' }
    ),

  markAllNotificationsRead: (slug: string) =>
    apiRequest<{ markedCount: number }>(`/api/stores/${enc(slug)}/merchant/notifications/read-all`, {
      method: 'POST',
    }),

  getSalesReport: (slug: string, params?: MerchantReportQueryParams, signal?: AbortSignal) => {
    const qs = new URLSearchParams();
    if (params?.preset) qs.set('preset', params.preset);
    if (params?.fromDate) qs.set('fromDate', params.fromDate);
    if (params?.toDate) qs.set('toDate', params.toDate);
    if (params?.compare) qs.set('compare', params.compare);
    const query = qs.toString();
    return apiRequest<MerchantSalesReportDto>(
      `/api/stores/${enc(slug)}/merchant/reports/sales${query ? `?${query}` : ''}`,
      { signal }
    );
  },

  getOrdersReport: (slug: string, params?: MerchantReportQueryParams, signal?: AbortSignal) => {
    const qs = new URLSearchParams();
    if (params?.preset) qs.set('preset', params.preset);
    if (params?.fromDate) qs.set('fromDate', params.fromDate);
    if (params?.toDate) qs.set('toDate', params.toDate);
    const query = qs.toString();
    return apiRequest<MerchantOrdersBreakdownReportDto>(
      `/api/stores/${enc(slug)}/merchant/reports/orders${query ? `?${query}` : ''}`,
      { signal }
    );
  },

  getInventoryReport: (slug: string, params?: MerchantReportQueryParams, signal?: AbortSignal) => {
    const qs = new URLSearchParams();
    if (params?.preset) qs.set('preset', params.preset);
    if (params?.fromDate) qs.set('fromDate', params.fromDate);
    if (params?.toDate) qs.set('toDate', params.toDate);
    const query = qs.toString();
    return apiRequest<MerchantInventoryReportDto>(
      `/api/stores/${enc(slug)}/merchant/reports/inventory${query ? `?${query}` : ''}`,
      { signal }
    );
  },
};
