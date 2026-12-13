import { AppRole, type AuthenticatedUserDto } from '../contracts';

export const enc = (value: string) => encodeURIComponent(value.trim());

export type RawAuthenticatedUser = Omit<AuthenticatedUserDto, 'role' | 'storeId'> & {
  role: AppRole | string;
  storeId?: string | null;
};

function normalizeAppRole(raw: AppRole | string): AppRole {
  if (typeof raw === 'number') return raw;
  const cleaned = raw.trim().toLowerCase();
  if (cleaned === 'merchantowner' || cleaned === '2') return AppRole.MerchantOwner;
  if (cleaned === 'platformadmin' || cleaned === '3') return AppRole.PlatformAdmin;
  return AppRole.Customer;
}

export function normalizeAuthenticatedUser(raw: RawAuthenticatedUser): AuthenticatedUserDto {
  return {
    userId: raw.userId,
    storeId: raw.storeId ?? null,
    email: raw.email,
    displayName: raw.displayName,
    role: normalizeAppRole(raw.role),
    ...(raw.mfaRequiredForPlatformAccess !== undefined
      ? { mfaRequiredForPlatformAccess: raw.mfaRequiredForPlatformAccess }
      : {}),
  };
}
