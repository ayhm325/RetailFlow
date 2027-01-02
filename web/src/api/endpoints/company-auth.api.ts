import { apiRequest } from '../client';
import { enc } from './shared';

export interface CompanyAuthenticatedActor {
  userId: string;
  merchantAccountId: string;
  email: string;
  displayName: string;
  role: string;
  mfaEnrolled: string | null;
}

export interface CompanySessionSummary {
  sessionId: string;
  storeId: string | null;
  createdAtUtc: string;
  lastSeenAtUtc: string;
  expiresAtUtc: string;
}

export const companyAuthApi = {
  me: (companySlug: string, signal?: AbortSignal) =>
    apiRequest<CompanyAuthenticatedActor>(`/api/companies/${enc(companySlug)}/auth/me`, {
      signal,
      notifyOn401: false,
    }),

  logout: (companySlug: string) =>
    apiRequest<void>(`/api/companies/${enc(companySlug)}/auth/logout`, { method: 'POST' }),

  changePassword: (companySlug: string, payload: { currentPassword: string; newPassword: string }) =>
    apiRequest<void>(`/api/companies/${enc(companySlug)}/auth/change-password`, {
      method: 'POST',
      body: payload,
    }),

  getSessions: (companySlug: string, signal?: AbortSignal) =>
    apiRequest<CompanySessionSummary[]>(`/api/companies/${enc(companySlug)}/auth/sessions`, { signal }),

  revokeAllSessions: (companySlug: string) =>
    apiRequest<{ revokedCount: number }>(`/api/companies/${enc(companySlug)}/auth/sessions/revoke-all`, {
      method: 'POST',
    }),
};
