import { apiRequest } from '../client';
import type {
  AcceptMerchantInvitationCommand,
  AuthMessageResponse,
  AuthenticatedUserDto,
  ConfirmEmailCommand,
  MfaChallengeStatusDto,
  MfaChallengeType,
  MfaEnrollmentCompletionDto,
  ResetPasswordCommand,
  StoreLoginResult,
  TwoFactorSetupDto,
} from '../contracts';
import { enc, normalizeAuthenticatedUser, type RawAuthenticatedUser } from './shared';

interface RawStoreLoginChallengeResponse {
  mfaChallengeRequired: true;
  mfaChallengeType: MfaChallengeType;
  expiresAtUtc: string;
}

interface RawMfaEnrollmentCompletionResponse {
  user: RawAuthenticatedUser;
  recoveryCodes: string[];
}

function isMfaChallengeResponse(
  raw: RawAuthenticatedUser | RawStoreLoginChallengeResponse
): raw is RawStoreLoginChallengeResponse {
  return 'mfaChallengeRequired' in raw && raw.mfaChallengeRequired === true;
}

export const storeAuthApi = {
  me: (slug: string, signal?: AbortSignal) =>
    apiRequest<RawAuthenticatedUser>(`/api/stores/${enc(slug)}/auth/me`, {
      signal,
      notifyOn401: false,
    }).then(normalizeAuthenticatedUser),

  login: (
    slug: string,
    payload: { email: string; password: string; twoFactorCode?: string; recoveryCode?: string }
  ): Promise<StoreLoginResult> =>
    apiRequest<RawAuthenticatedUser | RawStoreLoginChallengeResponse>(`/api/stores/${enc(slug)}/auth/login`, {
      method: 'POST',
      body: payload,
    }).then(raw =>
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

  getMfaChallenge: (slug: string, signal?: AbortSignal) =>
    apiRequest<MfaChallengeStatusDto>(`/api/stores/${enc(slug)}/auth/mfa/challenge`, {
      signal,
      notifyOn401: false,
    }),

  beginMfaEnrollmentSetup: (slug: string) =>
    apiRequest<TwoFactorSetupDto>(`/api/stores/${enc(slug)}/auth/mfa/enroll/setup`, {
      method: 'POST',
    }),

  completeMfaEnrollment: (slug: string, code: string): Promise<MfaEnrollmentCompletionDto> =>
    apiRequest<RawMfaEnrollmentCompletionResponse>(`/api/stores/${enc(slug)}/auth/mfa/enroll/verify`, {
      method: 'POST',
      body: { code },
    }).then(raw => ({
      user: normalizeAuthenticatedUser(raw.user),
      recoveryCodes: raw.recoveryCodes,
    })),

  verifyMfaChallenge: (
    slug: string,
    payload: { twoFactorCode?: string; recoveryCode?: string }
  ): Promise<AuthenticatedUserDto> =>
    apiRequest<RawAuthenticatedUser>(`/api/stores/${enc(slug)}/auth/mfa/verify`, {
      method: 'POST',
      body: payload,
    }).then(normalizeAuthenticatedUser),

  cancelMfaChallenge: (slug: string) =>
    apiRequest<void>(`/api/stores/${enc(slug)}/auth/mfa/cancel`, {
      method: 'POST',
    }),

  register: (
    slug: string,
    payload: { email: string; displayName: string; password: string }
  ) =>
    apiRequest<AuthMessageResponse>(`/api/stores/${enc(slug)}/auth/register`, {
      method: 'POST',
      body: payload,
    }),

  logout: (slug: string) =>
    apiRequest<void>(`/api/stores/${enc(slug)}/auth/logout`, { method: 'POST' }),

  forgotPassword: (slug: string, payload: { email: string }) =>
    apiRequest<AuthMessageResponse>(`/api/stores/${enc(slug)}/auth/forgot-password`, {
      method: 'POST',
      body: payload,
    }),

  confirmEmail: (slug: string, payload: ConfirmEmailCommand) =>
    apiRequest<void>(`/api/stores/${enc(slug)}/auth/confirm-email`, {
      method: 'POST',
      body: payload,
    }),

  resendConfirmation: (slug: string, payload: { email: string }) =>
    apiRequest<AuthMessageResponse>(`/api/stores/${enc(slug)}/auth/resend-confirmation`, {
      method: 'POST',
      body: payload,
    }),

  acceptInvitation: (slug: string, payload: AcceptMerchantInvitationCommand) =>
    apiRequest<RawAuthenticatedUser>(`/api/stores/${enc(slug)}/auth/accept-invitation`, {
      method: 'POST',
      body: payload,
    }).then(normalizeAuthenticatedUser),

  resetPassword: (slug: string, payload: ResetPasswordCommand) =>
    apiRequest<void>(`/api/stores/${enc(slug)}/auth/reset-password`, {
      method: 'POST',
      body: payload,
    }),

  changePassword: (slug: string, payload: { currentPassword: string; newPassword: string }) =>
    apiRequest<void>(`/api/stores/${enc(slug)}/auth/change-password`, {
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
    }>>(`/api/stores/${enc(slug)}/auth/sessions`, { signal }),

  revokeAllSessions: (slug: string) =>
    apiRequest<{ revokedCount: number }>(`/api/stores/${enc(slug)}/auth/sessions/revoke-all`, {
      method: 'POST',
    }),
};
