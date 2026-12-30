import { apiRequest } from '@/api/client';
import { enc } from '../shared';

export interface StoreTeamMemberDto {
  storeMembershipId: string;
  merchantAccountMembershipId: string;
  userId: string;
  displayName: string;
  email: string;
  role: string;
  status: string;
  createdAtUtc: string;
}

export interface AvailableAccountMemberDto {
  merchantAccountMembershipId: string;
  userId: string;
  displayName: string;
  email: string;
  accountRole: string;
}

export interface StoreTeamDto {
  manager: StoreTeamMemberDto | null;
  staff: StoreTeamMemberDto[];
  canManageStaff: boolean;
  availableAccountMembers: AvailableAccountMemberDto[];
}

export interface AddStoreStaffPayload {
  merchantAccountMembershipId?: string;
  email?: string;
  reason?: string;
}

export const merchantTeamApi = {
  getTeam: (slug: string, signal?: AbortSignal) =>
    apiRequest<StoreTeamDto>(`/api/stores/${enc(slug)}/merchant/team`, { signal }),

  addStaff: (slug: string, payload: AddStoreStaffPayload) =>
    apiRequest<StoreTeamMemberDto>(`/api/stores/${enc(slug)}/merchant/team/staff`, {
      method: 'POST',
      body: payload,
    }),

  removeStaff: (slug: string, storeMembershipId: string, reason?: string) =>
    apiRequest<void>(
      `/api/stores/${enc(slug)}/merchant/team/staff/${enc(storeMembershipId)}/remove`,
      { method: 'POST', body: { reason: reason ?? null } },
    ),

  suspendStaff: (slug: string, storeMembershipId: string, reason?: string) =>
    apiRequest<void>(
      `/api/stores/${enc(slug)}/merchant/team/staff/${enc(storeMembershipId)}/suspend`,
      { method: 'POST', body: { reason: reason ?? null } },
    ),

  reactivateStaff: (slug: string, storeMembershipId: string, reason?: string) =>
    apiRequest<void>(
      `/api/stores/${enc(slug)}/merchant/team/staff/${enc(storeMembershipId)}/reactivate`,
      { method: 'POST', body: { reason: reason ?? null } },
    ),
};
