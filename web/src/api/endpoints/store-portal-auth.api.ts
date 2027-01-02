import { storeAuthApi } from './store-auth.api';
import { storeTeamAuthApi } from './store-team-auth.api';

export type StorePortalKind = 'storefront' | 'merchant';

/**
 * Resolve the session API from the exact portal DNS label.
 * The API still validates the persisted IdentityCategory and Host on every request;
 * this helper is only frontend routing, never an authorization decision.
 */
export function resolveStorePortalKind(hostname: string): StorePortalKind | null {
  const normalized = hostname.trim().toLowerCase().replace(/\.$/, '');
  const firstLabel = normalized.split('.', 1)[0];

  if (firstLabel === 'merchant') return 'merchant';
  if (firstLabel === 'storefront') return 'storefront';
  return null;
}

export function getStorePortalAuthApi(hostname = window.location.hostname) {
  return resolveStorePortalKind(hostname) === 'merchant' ? storeTeamAuthApi : storeAuthApi;
}
