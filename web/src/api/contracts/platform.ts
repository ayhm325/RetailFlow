import type { StoreType } from './common';

export interface CreateStoreCommand {
  name: string;
  slug: string;
  storeType: StoreType;
  currencyCode: string;
  timeZoneId: string;
  deliveryEnabled: boolean;
  pickupEnabled: boolean;
  publicAddress?: string | null;
  fulfillmentAddress?: string | null;
}

export interface PlatformStoreDto {
  id: string;
  name: string;
  slug: string;
  storeType: StoreType;
  status: number;
  currencyCode: string;
  createdAtUtc: string;
}

export interface PlatformOverviewDto {
  totalStores: number;
  activeStores: number;
  pendingApprovalStores: number;
  suspendedStores: number;
  rejectedStores: number;
  totalProducts: number;
  storesWithoutActiveMerchantOwner: number;
  pendingInvitations: number;
}

export interface PlatformStoreListQuery {
  page?: number;
  pageSize?: number;
  search?: string;
  status?: number | null;
  storeType?: StoreType | null;
  sort?: 'created_desc' | 'created_asc' | 'name_asc' | 'name_desc' | 'status_asc';
}

export type StoreSuspensionKind = 0 | 1 | 2 | 3; // 0=None, 1=Temporary, 2=Security, 3=LegacyUnknown

export interface PlatformStoreListItemDto {
  id: string;
  name: string;
  slug: string;
  storeType: StoreType;
  status: number;
  currencyCode: string;
  productCount: number;
  categoryCount: number;
  primaryMerchantEmail?: string | null;
  activeMerchantCount: number;
  pendingInvitationCount: number;
  createdAtUtc: string;
  statusReason?: string | null;
  statusChangedAtUtc?: string | null;
  suspensionKind?: StoreSuspensionKind;
}

export interface PagedPlatformStoresDto {
  items: PlatformStoreListItemDto[];
  totalCount: number;
  page: number;
  pageSize: number;
}

export interface PlatformMerchantAccountDto {
  userId: string;
  displayName: string;
  email: string;
  role: string;
  isActive: boolean;
  emailConfirmed: boolean;
  mfaEnrollmentStatus: string;
  createdAtUtc: string;
}

export interface PlatformMerchantInvitationDto {
  id: string;
  storeId: string;
  intendedEmail: string;
  role: string;
  status: 'Pending' | 'Accepted' | 'Expired' | 'Revoked' | string;
  invitedByUserId: string;
  createdAtUtc: string;
  expiresAtUtc: string;
  acceptedAtUtc?: string | null;
  revokedAtUtc?: string | null;
}

export interface PlatformStoreDetailsDto {
  id: string;
  name: string;
  slug: string;
  storeType: StoreType;
  status: number;
  currencyCode: string;
  timeZoneId: string;
  deliveryEnabled: boolean;
  pickupEnabled: boolean;
  publicAddress?: string | null;
  fulfillmentAddress?: string | null;
  logoUrl?: string | null;
  primaryColor?: string | null;
  contactEmail?: string | null;
  contactPhone?: string | null;
  categoryCount: number;
  productCount: number;
  createdAtUtc: string;
  merchants: PlatformMerchantAccountDto[];
  invitations: PlatformMerchantInvitationDto[];
  statusReason?: string | null;
  statusChangedAtUtc?: string | null;
  suspensionKind?: StoreSuspensionKind;
}

export interface CreateMerchantInvitationCommand {
  email: string;
}

export interface UpdatePlatformStoreCommand {
  storeType: StoreType;
  deliveryEnabled?: boolean;
  pickupEnabled?: boolean;
}

export interface AcceptMerchantInvitationCommand {
  token: string;
  displayName: string;
  password: string;
}

export interface PlatformAuditLogDto {
  id: string;
  actorUserId: string | null;
  actorEmail: string | null;
  action: string;
  targetStoreId: string | null;
  targetStoreSlug: string | null;
  summary: string;
  metadataJson: string | null;
  createdAtUtc: string;
  reason?: string | null;
  correlationId?: string | null;
  ipAddress?: string | null;
  targetType?: string | null;
  targetId?: string | null;
  outcome?: string;
}

export interface PlatformAuditLogQuery {
  action?: string;
  targetStoreId?: string;
  actorEmail?: string;
  targetType?: string;
  targetId?: string;
  outcome?: string;
  search?: string;
  fromUtc?: string;
  toUtc?: string;
  page?: number;
  pageSize?: number;
}

export interface PagedPlatformAuditLogsDto {
  items: PlatformAuditLogDto[];
  totalCount: number;
  page: number;
  pageSize: number;
}

export interface PlatformHealthComponentDto {
  name: string;
  status: 'Healthy' | 'Degraded' | 'Unhealthy' | string;
  durationMs: number;
  description?: string | null;
}

export interface PlatformEmailOutboxSummaryDto {
  pendingCount: number;
  failedCount: number;
  oldestPendingAtUtc?: string | null;
}

export interface PlatformOperationsHealthDto {
  status: 'Healthy' | 'Degraded' | 'Unhealthy' | string;
  checkedAtUtc: string;
  environmentName: string;
  apiVersion: string;
  components: PlatformHealthComponentDto[];
  emailOutbox: PlatformEmailOutboxSummaryDto;
}

export interface PlatformAdminAccountDto {
  id: string;
  email: string;
  fullName: string;
  roles: string[];
  isActive: boolean;
  mfaEnabled: boolean;
  createdAtUtc: string;
}

export interface UpdatePlatformAdminRolesCommand {
  roles: string[];
}

export interface PlatformUserSessionDto {
  sessionId: string;
  storeId: string | null;
  createdAtUtc: string;
  lastSeenAtUtc: string;
  expiresAtUtc: string;
}

export interface PlatformRevokeSessionsResultDto {
  revokedCount: number;
}

export interface PlatformTwoFactorSetupDto {
  sharedKey: string;
  authenticatorUri: string;
  expiresAtUtc: string;
}

export interface PlatformTwoFactorRecoveryCodesDto {
  recoveryCodes: string[];
}
