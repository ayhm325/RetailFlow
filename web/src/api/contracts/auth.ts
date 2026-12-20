import type { AppRole } from './common';

export interface AuthMessageResponse {
  message: string;
}

export type RegisterCustomerResponse = AuthMessageResponse;

export interface ConfirmEmailCommand {
  userId: string;
  token: string;
}

export interface ResetPasswordCommand {
  email: string;
  token: string;
  newPassword: string;
}

export interface AuthenticatedUserDto {
  userId: string;
  storeId: string | null;
  email: string;
  displayName: string;
  role: AppRole;
  mfaRequiredForPlatformAccess?: boolean;
}

export type MfaChallengeType = 'enrollment' | 'verification';

export interface MfaChallengeStatusDto {
  active: boolean;
  mfaChallengeType: MfaChallengeType | null;
  expiresAtUtc: string | null;
}

export interface TwoFactorSetupDto {
  sharedKey: string;
  authenticatorUri: string;
  expiresAtUtc: string;
}

export interface MfaEnrollmentCompletionDto {
  user: AuthenticatedUserDto;
  recoveryCodes: string[];
}

export type StoreLoginResult =
  | { kind: 'authenticated'; user: AuthenticatedUserDto }
  | { kind: 'mfa-challenge'; challengeType: MfaChallengeType; expiresAtUtc: string };
