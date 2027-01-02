import { apiRequest } from '../client';
import type { AcceptMerchantInvitationCommand, AuthenticatedUserDto, MfaChallengeType, StoreLoginResult } from '../contracts';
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
};
