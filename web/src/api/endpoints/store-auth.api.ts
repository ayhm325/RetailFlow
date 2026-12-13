import { apiRequest } from '../client';
import type {
  AcceptMerchantInvitationCommand,
  AuthMessageResponse,
  ConfirmEmailCommand,
  ResetPasswordCommand,
} from '../contracts';
import { enc, normalizeAuthenticatedUser, type RawAuthenticatedUser } from './shared';

export const storeAuthApi = {
  me: (slug: string, signal?: AbortSignal) =>
    apiRequest<RawAuthenticatedUser>(`/api/stores/${enc(slug)}/auth/me`, {
      signal,
      notifyOn401: false,
    }).then(normalizeAuthenticatedUser),

  login: (
    slug: string,
    payload: { email: string; password: string; twoFactorCode?: string; recoveryCode?: string }
  ) =>
    apiRequest<RawAuthenticatedUser>(`/api/stores/${enc(slug)}/auth/login`, {
      method: 'POST',
      body: payload,
    }).then(normalizeAuthenticatedUser),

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
};
