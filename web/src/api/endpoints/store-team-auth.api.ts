import { apiRequest } from '../client';
import type {
  AcceptMerchantInvitationCommand,
  AuthenticatedUserDto,
  MfaChallengeStatusDto,
  MfaChallengeType,
  MfaEnrollmentCompletionDto,
  StoreLoginResult,
  TwoFactorSetupDto,
} from '../contracts';
import { enc, normalizeAuthenticatedUser, type RawAuthenticatedUser } from './shared';

interface RawStoreTeamLoginChallengeResponse {
  mfaChallengeRequired: true;
  mfaChallengeType: MfaChallengeType;
  expiresAtUtc: string;
}

function isMfaChallengeResponse(
  raw: RawAuthenticatedUser | RawStoreTeamLoginChallengeResponse
): raw is RawStoreTeamLoginChallengeResponse {
  return 'mfaChallengeRequired' in raw && raw.mfaChallengeRequired === true;
}

/**
 * Dedicated Store Team authentication endpoint (ADR-024):
 * strictly for StoreManager and StoreStaff identities.
 * MFA enrollment/verification endpoints remain shared via storeAuthApi / MerchantMfaFlow.
 */
export const storeTeamAuthApi = {
  login: (
    slug: string,
    payload: { email: string; password: string; twoFactorCode?: string; recoveryCode?: string }
  ): Promise<StoreLoginResult> =>
    apiRequest<RawAuthenticatedUser | RawStoreTeamLoginChallengeResponse>(
      `/api/stores/${enc(slug)}/merchant/auth/login`,
      {
        method: 'POST',
        body: payload,
      }
    ).then(raw =>
      isMfaChallengeResponse(raw)
        ? {
            kind: 'mfa-challenge',
            challengeType: raw.mfaChallengeType,
            expiresAtUtc: raw.expiresAtUtc,
          }
        : {
            kind: 'authenticated',
            user: normalizeAuthenticatedUser(raw),
          }
    ),

  acceptInvitation: (slug: string, payload: AcceptMerchantInvitationCommand): Promise<AuthenticatedUserDto> =>
    apiRequest<RawAuthenticatedUser>(
      `/api/stores/${enc(slug)}/merchant/auth/accept-invitation`,
      {
        method: 'POST',
        body: payload,
      }
    ).then(normalizeAuthenticatedUser),

  me: (slug: string, signal?: AbortSignal) =>
    apiRequest<RawAuthenticatedUser>(`/api/stores/${enc(slug)}/merchant/auth/me`, {
      signal,
      notifyOn401: false,
    }).then(normalizeAuthenticatedUser),

  logout: (slug: string) =>
    apiRequest<void>(`/api/stores/${enc(slug)}/merchant/auth/logout`, { method: 'POST' }),

  changePassword: (slug: string, payload: { currentPassword: string; newPassword: string }) =>
    apiRequest<void>(`/api/stores/${enc(slug)}/merchant/auth/change-password`, {
      method: 'POST',
      body: payload,
    }),

  getSessions: (slug: string, signal?: AbortSignal) =>
    apiRequest<Array<{
      sessionId: string;
      storeId: string | null;
      createdAtUtc: string;
      lastSeenAtUtc: string;
      expiresAtUtc: string;
    }>>(`/api/stores/${enc(slug)}/merchant/auth/sessions`, { signal }),

  revokeAllSessions: (slug: string) =>
    apiRequest<{ revokedCount: number }>(`/api/stores/${enc(slug)}/merchant/auth/sessions/revoke-all`, {
      method: 'POST',
    }),

  getMfaChallenge: (slug: string, signal?: AbortSignal) =>
    apiRequest<MfaChallengeStatusDto>(`/api/stores/${enc(slug)}/merchant/auth/mfa/challenge`, {
      signal,
      notifyOn401: false,
    }),

  beginMfaEnrollmentSetup: (slug: string) =>
    apiRequest<TwoFactorSetupDto>(`/api/stores/${enc(slug)}/merchant/auth/mfa/enroll/setup`, {
      method: 'POST',
    }),

  completeMfaEnrollment: (slug: string, code: string): Promise<MfaEnrollmentCompletionDto> =>
    apiRequest<{ user: RawAuthenticatedUser; recoveryCodes: string[] }>(
      `/api/stores/${enc(slug)}/merchant/auth/mfa/enroll/verify`,
      { method: 'POST', body: { code } }
    ).then(raw => ({
      user: normalizeAuthenticatedUser(raw.user),
      recoveryCodes: raw.recoveryCodes,
    })),

  verifyMfaChallenge: (
    slug: string,
    payload: { twoFactorCode?: string; recoveryCode?: string }
  ): Promise<AuthenticatedUserDto> =>
    apiRequest<RawAuthenticatedUser>(`/api/stores/${enc(slug)}/merchant/auth/mfa/verify`, {
      method: 'POST',
      body: payload,
    }).then(normalizeAuthenticatedUser),

  cancelMfaChallenge: (slug: string) =>
    apiRequest<void>(`/api/stores/${enc(slug)}/merchant/auth/mfa/cancel`, { method: 'POST' }),
};
