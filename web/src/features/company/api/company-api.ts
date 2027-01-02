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

export interface CompanyInvitationDto {
  id: string;
  scope: number | string | null;
  targetMerchantAccountId: string | null;
  storeId: string | null;
  merchantAccountRole: number | string | null;
  storeMembershipRole: number | string | null;
  intendedEmail: string;
  invitedByUserId: string;
  status: number | string;
  createdAtUtc: string;
  expiresAtUtc: string;
  acceptedAtUtc: string | null;
  acceptedUserId: string | null;
  revokedAtUtc: string | null;
}

export interface CreateAccountInvitationPayload {
  email: string;
  scope: 1 | 2;
  merchantAccountRole: 1 | 2 | 3;
  twoFactorCode: string;
  storeId?: string | null;
  storeMembershipRole?: 1 | 2 | null;
}

export interface AssignStoreStaffPayload {
  merchantAccountMembershipId: string;
  twoFactorCode: string;
  reason?: string;
}

export interface CompanyStoreMembershipDto {
  id: string;
  merchantAccountId: string;
  storeId: string;
  merchantAccountMembershipId: string;
  role: number | string;
  status: number | string;
  createdAtUtc: string;
}

export interface AccountStepUpPayload {
  twoFactorCode: string;
  reason?: string;
}

const enc = encodeURIComponent;

export const companyApi = {
  getOverview(merchantAccountId: string, signal?: AbortSignal): Promise<CompanyOverviewDto> {
    return apiRequest<CompanyOverviewDto>(
      `/api/merchant-accounts/${enc(merchantAccountId)}/overview`,
      { signal }
    );
  },

  renameCompany(merchantAccountId: string, name: string): Promise<CompanyAccountDto> {
    return apiRequest<CompanyAccountDto>(
      `/api/merchant-accounts/${enc(merchantAccountId)}`,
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
      `/api/merchant-accounts/${enc(merchantAccountId)}/stores`,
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
      `/api/merchant-accounts/${enc(merchantAccountId)}/stores/${enc(storeId)}/store-manager`,
      {
        method: 'POST',
        body: payload,
      }
    );
  },

  listInvitations(merchantAccountId: string, signal?: AbortSignal): Promise<CompanyInvitationDto[]> {
    return apiRequest<CompanyInvitationDto[]>(
      `/api/merchant-accounts/${enc(merchantAccountId)}/invitations`,
      { signal }
    );
  },

  createAccountInvitation(
    merchantAccountId: string,
    payload: CreateAccountInvitationPayload
  ): Promise<CompanyInvitationDto> {
    return apiRequest<CompanyInvitationDto>(
      `/api/merchant-accounts/${enc(merchantAccountId)}/invitations`,
      {
        method: 'POST',
        body: payload,
      }
    );
  },

  resendAccountInvitation(
    merchantAccountId: string,
    invitationId: string,
    payload: AccountStepUpPayload
  ): Promise<CompanyInvitationDto> {
    return apiRequest<CompanyInvitationDto>(
      `/api/merchant-accounts/${enc(merchantAccountId)}/invitations/${enc(invitationId)}/resend`,
      {
        method: 'POST',
        body: payload,
      }
    );
  },

  revokeAccountInvitation(merchantAccountId: string, invitationId: string): Promise<void> {
    return apiRequest<void>(
      `/api/merchant-accounts/${enc(merchantAccountId)}/invitations/${enc(invitationId)}/revoke`,
      { method: 'POST' }
    );
  },

  revokeMembership(
    merchantAccountId: string,
    membershipId: string,
    payload: AccountStepUpPayload
  ): Promise<void> {
    return apiRequest<void>(
      `/api/merchant-accounts/${enc(merchantAccountId)}/memberships/${enc(membershipId)}/revoke`,
      {
        method: 'POST',
        body: payload,
      }
    );
  },

  reactivateMembership(
    merchantAccountId: string,
    membershipId: string,
    payload: AccountStepUpPayload
  ): Promise<void> {
    return apiRequest<void>(
      `/api/merchant-accounts/${enc(merchantAccountId)}/memberships/${enc(membershipId)}/reactivate`,
      {
        method: 'POST',
        body: payload,
      }
    );
  },

  /** A-008: delegated StoreStaff grant (role is always StoreStaff = 2; fresh MFA required). */
  assignStoreStaff(
    merchantAccountId: string,
    storeId: string,
    payload: AssignStoreStaffPayload
  ): Promise<CompanyStoreMembershipDto> {
    return apiRequest<CompanyStoreMembershipDto>(
      `/api/merchant-accounts/${enc(merchantAccountId)}/stores/${enc(storeId)}/memberships`,
      {
        method: 'POST',
        body: { ...payload, role: 2 },
      }
    );
  },

  inviteStoreManager(
    merchantAccountId: string,
    storeId: string,
    email: string
  ): Promise<CompanyInvitationDto> {
    return apiRequest<CompanyInvitationDto>(
      `/api/merchant-accounts/${enc(merchantAccountId)}/stores/${enc(storeId)}/manager-invitations`,
      {
        method: 'POST',
        body: { email },
      }
    );
  },

  resendStoreManagerInvitation(
    merchantAccountId: string,
    storeId: string,
    invitationId: string
  ): Promise<CompanyInvitationDto> {
    return apiRequest<CompanyInvitationDto>(
      `/api/merchant-accounts/${enc(merchantAccountId)}/stores/${enc(storeId)}/manager-invitations/${enc(invitationId)}/resend`,
      { method: 'POST' }
    );
  },

  revokeStoreManagerInvitation(
    merchantAccountId: string,
    storeId: string,
    invitationId: string
  ): Promise<void> {
    return apiRequest<void>(
      `/api/merchant-accounts/${enc(merchantAccountId)}/stores/${enc(storeId)}/manager-invitations/${enc(invitationId)}/revoke`,
      { method: 'POST' }
    );
  },
};
