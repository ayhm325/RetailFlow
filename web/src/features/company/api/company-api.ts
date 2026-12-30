import { apiRequest } from '@/api/client';
import type { StoreType } from '@/api/contracts';

export interface CompanyAccountDto {
  id: string;
  name: string;
  slug?: string;
  logoUrl?: string | null;
  status: number | string;
  foundingOwnerMembershipId: string | null;
}

export interface CompanyStoreDto {
  id: string;
  merchantAccountId: string;
  name: string;
  slug: string;
  storeType: StoreType | number | string;
  status: number | string;
  createdAtUtc: string;
}

export interface CompanyStoreManagerDto {
  storeMembershipId: string;
  storeId: string;
  merchantAccountMembershipId: string;
  userId: string;
  role: number | string;
  status: number | string;
  replacedStoreMembershipId: string | null;
}

export interface CreateCompanyStorePayload {
  name: string;
  slug: string;
  storeType: StoreType;
  currencyCode?: string;
  timeZoneId?: string;
  deliveryEnabled?: boolean;
  pickupEnabled?: boolean;
}

export interface AppointStoreManagerPayload {
  targetMerchantAccountMembershipId: string;
  expectedPreviousStoreMembershipId?: string | null;
  reason?: string;
}

export interface CompanyActiveManagerDto {
  storeMembershipId: string;
  merchantAccountMembershipId: string;
  userId: string;
  displayName: string;
  email: string;
}

export interface CompanyOverviewStoreDto extends CompanyStoreDto {
  activeManager: CompanyActiveManagerDto | null;
}

export interface CompanyOverviewMemberDto {
  merchantAccountMembershipId: string;
  userId: string;
  displayName: string;
  email: string;
  role: number | string;
  status: number | string;
}

export interface CompanyOverviewDto {
  account: CompanyAccountDto;
  stores: CompanyOverviewStoreDto[];
  members: CompanyOverviewMemberDto[];
}

export const companyApi = {
  getOverview(merchantAccountId: string, signal?: AbortSignal): Promise<CompanyOverviewDto> {
    return apiRequest<CompanyOverviewDto>(
      `/api/merchant-accounts/${encodeURIComponent(merchantAccountId)}/overview`,
      { signal }
    );
  },

  renameCompany(merchantAccountId: string, name: string): Promise<CompanyAccountDto> {
    return apiRequest<CompanyAccountDto>(
      `/api/merchant-accounts/${encodeURIComponent(merchantAccountId)}`,
      {
        method: 'PATCH',
        body: { name },
      }
    );
  },

  createPendingStore(
    merchantAccountId: string,
    payload: CreateCompanyStorePayload
  ): Promise<CompanyStoreDto> {
    return apiRequest<CompanyStoreDto>(
      `/api/merchant-accounts/${encodeURIComponent(merchantAccountId)}/stores`,
      {
        method: 'POST',
        body: payload,
      }
    );
  },

  appointOrReplaceStoreManager(
    merchantAccountId: string,
    storeId: string,
    payload: AppointStoreManagerPayload
  ): Promise<CompanyStoreManagerDto> {
    return apiRequest<CompanyStoreManagerDto>(
      `/api/merchant-accounts/${encodeURIComponent(merchantAccountId)}/stores/${encodeURIComponent(storeId)}/store-manager`,
      {
        method: 'POST',
        body: payload,
      }
    );
  },
};
