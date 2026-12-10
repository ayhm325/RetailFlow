import type { PublicStoreIdentityDto } from '@/api/contracts';

/** NexaCore is a tenant-level storefront identity; other tenants remain white-label. */
export function isNexaCoreStore(store?: PublicStoreIdentityDto | null, slug?: string): boolean {
  const identity = `${store?.storeName ?? ''} ${store?.storeSlug ?? ''} ${slug ?? ''}`.toLocaleLowerCase();
  return identity.includes('nexacore') || identity.includes('nexa-core') || identity.includes('nexa_core');
}
