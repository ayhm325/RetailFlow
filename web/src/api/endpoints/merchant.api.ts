import { merchantOverviewApi } from './merchant/overview';
import { merchantCustomersApi } from './merchant/customers';
import { merchantCatalogApi } from './merchant/catalog';
import { merchantOrdersApi } from './merchant/orders';
import { merchantSettingsApi } from './merchant/settings';
import { merchantNotificationsAndReportsApi } from './merchant/notifications-and-reports';
import { merchantFinanceApi } from './merchant/finance';
import { merchantReturnsApi } from './merchant/returns';
import { merchantStockCountsApi } from './merchant/stock-counts';
import { merchantOwnersApi } from './merchant/owners';
import { merchantTeamApi } from './merchant/team';

export {
  type StoreTeamMemberDto,
  type AvailableAccountMemberDto,
  type StoreTeamDto,
  type AddStoreStaffPayload,
} from './merchant/team';

export {
  type MerchantProductsFilterParams,
  type MerchantOrderSortField,
  type MerchantOrderSortDirection,
  type MerchantOrdersFilterParams,
  type MerchantOverviewQueryParams,
  type MerchantInventoryMovementsFilterParams,
  type MerchantCustomersFilterParams,
} from './merchant/types';

export const merchantApi = {
  ...merchantOverviewApi,
  ...merchantCustomersApi,
  ...merchantCatalogApi,
  ...merchantOrdersApi,
  ...merchantSettingsApi,
  ...merchantNotificationsAndReportsApi,
  ...merchantFinanceApi,
  ...merchantReturnsApi,
  ...merchantStockCountsApi,
  ...merchantOwnersApi,
  ...merchantTeamApi,
};
