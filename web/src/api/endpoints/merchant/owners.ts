import { apiRequest } from '@/api/client';
import type {
  PlatformMerchantAccountDto,
  PlatformMerchantInvitationDto,
} from '@/api/contracts';
import { enc } from '../shared';

export const merchantOwnersApi = {
  getOwners: (slug: string, signal?: AbortSignal) =>
    apiRequest<PlatformMerchantAccountDto[]>(`/api/stores/${enc(slug)}/merchant/owners`, {
      signal,
    }),

  getOwnerInvitations: (slug: string, signal?: AbortSignal) =>
    apiRequest<PlatformMerchantInvitationDto[]>(
      `/api/stores/${enc(slug)}/merchant/owner-invitations`,
      { signal },
    ),

  inviteOwner: (slug: string, email: string, twoFactorCode: string) =>
    apiRequest<PlatformMerchantInvitationDto>(
      `/api/stores/${enc(slug)}/merchant/owner-invitations`,
      { method: 'POST', body: { email, twoFactorCode } },
    ),

  resendOwnerInvitation: (slug: string, invitationId: string, twoFactorCode: string) =>
    apiRequest<PlatformMerchantInvitationDto>(
      `/api/stores/${enc(slug)}/merchant/owner-invitations/${enc(invitationId)}/resend`,
      { method: 'POST', body: { twoFactorCode } },
    ),

  revokeOwnerInvitation: (slug: string, invitationId: string) =>
    apiRequest<void>(
      `/api/stores/${enc(slug)}/merchant/owner-invitations/${enc(invitationId)}/revoke`,
      { method: 'POST' },
    ),

  deactivateOwner: (slug: string, userId: string, twoFactorCode: string, reason?: string) =>
    apiRequest<void>(`/api/stores/${enc(slug)}/merchant/owners/${enc(userId)}/deactivate`, {
      method: 'POST',
      body: { twoFactorCode, reason: reason ?? null },
    }),

  reactivateOwner: (slug: string, userId: string, twoFactorCode: string, reason?: string) =>
    apiRequest<void>(`/api/stores/${enc(slug)}/merchant/owners/${enc(userId)}/reactivate`, {
      method: 'POST',
      body: { twoFactorCode, reason: reason ?? null },
    }),
};
