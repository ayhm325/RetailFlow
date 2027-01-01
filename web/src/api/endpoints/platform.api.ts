import { apiRequest, apiRequestBlob } from '../client';
import type {
  AuthMessageResponse,
  ConfirmEmailCommand,
  CreateMerchantInvitationCommand,
  CreateStoreCommand,
  PagedPlatformAuditLogsDto,
  PagedPlatformStoresDto,
  PlatformAdminAccountDto,
  PlatformAuditLogQuery,
  PlatformMerchantAccountDto,
  PlatformMerchantInvitationDto,
  PlatformOperationsHealthDto,
  PlatformOverviewDto,
  PlatformRevokeSessionsResultDto,
  PlatformStoreDetailsDto,
  PlatformStoreDto,
  PlatformStoreListQuery,
  PlatformTwoFactorRecoveryCodesDto,
  PlatformTwoFactorSetupDto,
  PlatformUserSessionDto,
  ResetPasswordCommand,
  UpdatePlatformAdminRolesCommand,
  UpdatePlatformStoreCommand,
} from '../contracts';
import { enc, normalizeAuthenticatedUser, type RawAuthenticatedUser } from './shared';

export const platformApi = {
  me: (signal?: AbortSignal) =>
    apiRequest<RawAuthenticatedUser>('/api/platform/auth/me', {
      signal,
      notifyOn401: false,
    }).then(normalizeAuthenticatedUser),

  login: (payload: { email: string; password: string; twoFactorCode?: string; recoveryCode?: string }) =>
    apiRequest<RawAuthenticatedUser>('/api/platform/auth/login', {
      method: 'POST',
      body: payload,
    }).then(normalizeAuthenticatedUser),

  logout: () => apiRequest<void>('/api/platform/auth/logout', { method: 'POST' }),

  forgotPassword: (payload: { email: string }) =>
    apiRequest<AuthMessageResponse>('/api/platform/auth/forgot-password', {
      method: 'POST',
      body: payload,
    }),

  setupTwoFactor: (payload: { currentPassword: string }) =>
    apiRequest<{ sharedKey: string; authenticatorUri: string; expiresAtUtc: string }>(
      '/api/platform/auth/2fa/setup',
      { method: 'POST', body: payload },
    ),

  enableTwoFactor: (payload: { code: string }) =>
    apiRequest<{ recoveryCodes: string[] }>('/api/platform/auth/2fa/enable', {
      method: 'POST',
      body: payload,
    }),

  confirmEmail: (payload: ConfirmEmailCommand) =>
    apiRequest<void>('/api/platform/auth/confirm-email', {
      method: 'POST',
      body: payload,
    }),

  resetPassword: (payload: ResetPasswordCommand) =>
    apiRequest<void>('/api/platform/auth/reset-password', {
      method: 'POST',
      body: payload,
    }),

  changePassword: (payload: { currentPassword: string; newPassword: string }) =>
    apiRequest<void>('/api/platform/auth/change-password', {
      method: 'POST',
      body: payload,
    }),

  listSessions: (signal?: AbortSignal) =>
    apiRequest<PlatformUserSessionDto[]>('/api/platform/auth/sessions', { signal }),

  revokeAllSessions: () =>
    apiRequest<PlatformRevokeSessionsResultDto>('/api/platform/auth/sessions/revoke-all', {
      method: 'POST',
    }),

  beginTwoFactorReplacement: (payload: {
    currentPassword: string;
    currentTwoFactorCode?: string;
    recoveryCode?: string;
  }) =>
    apiRequest<PlatformTwoFactorSetupDto>('/api/platform/auth/2fa/replace/setup', {
      method: 'POST',
      body: payload,
    }),

  confirmTwoFactorReplacement: (payload: { newCode: string }) =>
    apiRequest<PlatformTwoFactorRecoveryCodesDto>('/api/platform/auth/2fa/replace/confirm', {
      method: 'POST',
      body: payload,
    }),

  disableTwoFactor: (payload: {
    currentPassword: string;
    twoFactorCode?: string;
    recoveryCode?: string;
  }) =>
    apiRequest<void>('/api/platform/auth/2fa/disable', {
      method: 'POST',
      body: payload,
    }),

  regenerateRecoveryCodes: (payload: { twoFactorCode: string }) =>
    apiRequest<PlatformTwoFactorRecoveryCodesDto>('/api/platform/auth/2fa/recovery-codes', {
      method: 'POST',
      body: payload,
    }),

  getOverview: (signal?: AbortSignal) =>
    apiRequest<PlatformOverviewDto>('/api/platform/overview', { signal }),

  getOperationsHealth: (signal?: AbortSignal) =>
    apiRequest<PlatformOperationsHealthDto>('/api/platform/operations/health', { signal }),

  listPlatformAdmins: (signal?: AbortSignal) =>
    apiRequest<PlatformAdminAccountDto[]>('/api/platform/admins', { signal }),

  updatePlatformAdminRoles: (userId: string, payload: UpdatePlatformAdminRolesCommand) =>
    apiRequest<void>(`/api/platform/admins/${enc(userId)}/roles`, {
      method: 'POST',
      body: payload,
    }),

  listStores: (params: PlatformStoreListQuery = {}, signal?: AbortSignal) => {
    const query = new URLSearchParams();
    if (params.page) query.set('page', String(params.page));
    if (params.pageSize) query.set('pageSize', String(params.pageSize));
    if (params.search?.trim()) query.set('search', params.search.trim());
    if (params.status != null) query.set('status', String(params.status));
    if (params.storeType != null) query.set('storeType', String(params.storeType));
    if (params.sort) query.set('sort', params.sort);
    const qs = query.toString();
    return apiRequest<PagedPlatformStoresDto>(`/api/platform/stores${qs ? `?${qs}` : ''}`, {
      signal,
    });
  },

  getStoreDetails: (storeId: string, signal?: AbortSignal) =>
    apiRequest<PlatformStoreDetailsDto>(`/api/platform/stores/${enc(storeId)}`, { signal }),

  listStoreMerchants: (storeId: string, signal?: AbortSignal) =>
    apiRequest<PlatformMerchantAccountDto[]>(
      `/api/platform/stores/${enc(storeId)}/merchants`,
      { signal },
    ),

  listStoreInvitations: (storeId: string, signal?: AbortSignal) =>
    apiRequest<PlatformMerchantInvitationDto[]>(
      `/api/platform/stores/${enc(storeId)}/invitations`,
      { signal },
    ),

  createStore: (payload: CreateStoreCommand) =>
    apiRequest<PlatformStoreDto>('/api/platform/stores', { method: 'POST', body: payload }),

  updateStore: (storeId: string, payload: UpdatePlatformStoreCommand) =>
    apiRequest<PlatformStoreDetailsDto>(`/api/platform/stores/${enc(storeId)}`, {
      method: 'PUT',
      body: payload,
    }),

  approveStore: (storeId: string) =>
    apiRequest<void>(`/api/platform/stores/${enc(storeId)}/approve`, { method: 'POST' }),

  reactivateStore: (storeId: string, reason?: string) =>
    apiRequest<void>(`/api/platform/stores/${enc(storeId)}/reactivate`, {
      method: 'POST',
      body: { reason: reason ?? null },
    }),

  rejectStore: (storeId: string, reason: string) =>
    apiRequest<void>(`/api/platform/stores/${enc(storeId)}/reject`, {
      method: 'POST',
      body: { reason },
    }),

  suspendStore: (storeId: string, reason: string, suspensionKind: 1 | 2 = 1) =>
    apiRequest<void>(`/api/platform/stores/${enc(storeId)}/suspend`, {
      method: 'POST',
      body: { reason, suspensionKind },
    }),

  deactivateMerchantOwner: (storeId: string, userId: string, reason: string) =>
    apiRequest<void>(
      `/api/platform/stores/${enc(storeId)}/merchants/${enc(userId)}/deactivate`,
      { method: 'POST', body: { reason } },
    ),

  reactivateMerchantOwner: (storeId: string, userId: string) =>
    apiRequest<void>(
      `/api/platform/stores/${enc(storeId)}/merchants/${enc(userId)}/reactivate`,
      { method: 'POST' },
    ),

  inviteMerchantOwner: (storeId: string, payload: CreateMerchantInvitationCommand) =>
    apiRequest<PlatformMerchantInvitationDto>(
      `/api/platform/stores/${enc(storeId)}/invitations`,
      { method: 'POST', body: payload },
    ),

  resendMerchantInvitation: (storeId: string, invitationId: string) =>
    apiRequest<PlatformMerchantInvitationDto>(
      `/api/platform/stores/${enc(storeId)}/invitations/${enc(invitationId)}/resend`,
      { method: 'POST' },
    ),

  revokeMerchantInvitation: (storeId: string, invitationId: string) =>
    apiRequest<void>(
      `/api/platform/stores/${enc(storeId)}/invitations/${enc(invitationId)}/revoke`,
      { method: 'POST' },
    ),

  deactivateUser: (userId: string) =>
    apiRequest<void>(`/api/platform/users/${enc(userId)}/deactivate`, { method: 'POST' }),

  listAuditLogs: (params: PlatformAuditLogQuery = {}, signal?: AbortSignal) => {
    const query = new URLSearchParams();
    if (params.action?.trim()) query.set('action', params.action.trim());
    if (params.targetStoreId?.trim()) query.set('targetStoreId', params.targetStoreId.trim());
    if (params.actorEmail?.trim()) query.set('actorEmail', params.actorEmail.trim());
    if (params.targetType?.trim()) query.set('targetType', params.targetType.trim());
    if (params.targetId?.trim()) query.set('targetId', params.targetId.trim());
    if (params.outcome?.trim()) query.set('outcome', params.outcome.trim());
    if (params.search?.trim()) query.set('search', params.search.trim());
    if (params.fromUtc?.trim()) query.set('fromUtc', params.fromUtc.trim());
    if (params.toUtc?.trim()) query.set('toUtc', params.toUtc.trim());
    if (params.page) query.set('page', String(params.page));
    if (params.pageSize) query.set('pageSize', String(params.pageSize));
    const qs = query.toString();
    return apiRequest<PagedPlatformAuditLogsDto>(`/api/platform/audit-logs${qs ? `?${qs}` : ''}`, {
      signal,
    });
  },

  exportAuditLogsCsv: (params: PlatformAuditLogQuery = {}) => {
    const query = new URLSearchParams();
    if (params.action?.trim()) query.set('action', params.action.trim());
    if (params.targetStoreId?.trim()) query.set('targetStoreId', params.targetStoreId.trim());
    if (params.actorEmail?.trim()) query.set('actorEmail', params.actorEmail.trim());
    if (params.targetType?.trim()) query.set('targetType', params.targetType.trim());
    if (params.targetId?.trim()) query.set('targetId', params.targetId.trim());
    if (params.outcome?.trim()) query.set('outcome', params.outcome.trim());
    if (params.search?.trim()) query.set('search', params.search.trim());
    if (params.fromUtc?.trim()) query.set('fromUtc', params.fromUtc.trim());
    if (params.toUtc?.trim()) query.set('toUtc', params.toUtc.trim());
    const qs = query.toString();
    return apiRequestBlob(`/api/platform/audit-logs/export${qs ? `?${qs}` : ''}`);
  },
};
