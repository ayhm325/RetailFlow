import { apiRequest } from '@/api/client';

export interface PlatformFoundingOwnerSummaryDto {
  membershipId: string;
  userId: string;
  email: string | null;
  displayName: string | null;
  status: number | string;
}

export interface PlatformMerchantAccountStoreDto {
  id: string;
  name: string;
  slug: string;
  storeType: number | string;
  status: number | string;
  suspensionKind: number | string;
  createdAtUtc: string;
}

export interface PlatformMerchantAccountSummaryDto {
  id: string;
  name: string;
  slug?: string;
  logoUrl?: string | null;
  status: number | string;
  foundingOwnerMembershipId: string | null;
  foundingOwner: PlatformFoundingOwnerSummaryDto | null;
  storeCount: number;
  activeStoreCount: number;
  pendingStoreCount: number;
  suspendedStoreCount: number;
  createdAtUtc: string;
}

export interface PlatformMerchantAccountDetailDto {
  id: string;
  name: string;
  slug?: string;
  logoUrl?: string | null;
  status: number | string;
  foundingOwnerMembershipId: string | null;
  foundingOwner: PlatformFoundingOwnerSummaryDto | null;
  stores: PlatformMerchantAccountStoreDto[];
  createdAtUtc: string;
  pendingFoundingOwnerInvitationId?: string | null;
}

export interface CreatePlatformCompanyPayload {
  name?: string | null;
  slug?: string | null;
  logoUrl?: string | null;
  foundingOwnerEmail?: string | null;
  reason?: string | null;
}

export const platformCompaniesApi = {
  async list(): Promise<PlatformMerchantAccountSummaryDto[]> {
    const data = await apiRequest<PlatformMerchantAccountSummaryDto[]>(
      '/api/platform/merchant-accounts'
    );
    return Array.isArray(data) ? data : [];
  },

  getById(merchantAccountId: string): Promise<PlatformMerchantAccountDetailDto> {
    return apiRequest<PlatformMerchantAccountDetailDto>(
      `/api/platform/merchant-accounts/${encodeURIComponent(merchantAccountId)}`
    );
  },

  create(payload: CreatePlatformCompanyPayload): Promise<PlatformMerchantAccountDetailDto> {
    return apiRequest<PlatformMerchantAccountDetailDto>('/api/platform/merchant-accounts', {
      method: 'POST',
      body: payload,
    });
  },

  suspend(merchantAccountId: string, reason: string): Promise<PlatformMerchantAccountDetailDto> {
    return apiRequest<PlatformMerchantAccountDetailDto>(
      `/api/platform/merchant-accounts/${encodeURIComponent(merchantAccountId)}/suspend`,
      { method: 'POST', body: { reason } }
    );
  },

  reactivate(merchantAccountId: string, reason: string): Promise<PlatformMerchantAccountDetailDto> {
    return apiRequest<PlatformMerchantAccountDetailDto>(
      `/api/platform/merchant-accounts/${encodeURIComponent(merchantAccountId)}/reactivate`,
      { method: 'POST', body: { reason } }
    );
  },
};
