import { apiRequest } from '../../client';
import { enc } from '../shared';
import type {
  MerchantOverviewSummaryDto,
} from '../../contracts';
import type { MerchantOverviewQueryParams } from './types';

export const merchantOverviewApi = {
  getOverviewSummary: (
    slug: string,
    daysOrParams: number | MerchantOverviewQueryParams = 30,
    signal?: AbortSignal
  ) => {
    const query = new URLSearchParams();
    if (typeof daysOrParams === 'number') {
      query.set('days', String(daysOrParams));
    } else {
      if (daysOrParams.preset) query.set('preset', daysOrParams.preset);
      if (daysOrParams.fromDate) query.set('fromDate', daysOrParams.fromDate);
      if (daysOrParams.toDate) query.set('toDate', daysOrParams.toDate);
      if (daysOrParams.compare) query.set('compare', daysOrParams.compare);
      if (daysOrParams.topProductsSort) query.set('topProductsSort', daysOrParams.topProductsSort);
      if (daysOrParams.days !== undefined) query.set('days', String(daysOrParams.days));
    }
    return apiRequest<MerchantOverviewSummaryDto>(
      `/api/stores/${enc(slug)}/merchant/overview/summary?${query.toString()}`,
      { signal }
    );
  },
};
