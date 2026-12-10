import { describe, expect, it } from 'vitest';
import { isNexaCoreStore } from '@/lib/store-brand';
import { StoreType, type PublicStoreIdentityDto } from '@/api/contracts';

const nexacoreStore: PublicStoreIdentityDto = {
  storeName: 'NexaCore',
  storeSlug: 'nexacore',
  storeType: StoreType.OnlineOnly,
  currencyCode: 'JOD',
  logoUrl: null,
  primaryColor: null,
  contactEmail: null,
  contactPhone: null,
  deliveryEnabled: false,
  pickupEnabled: false,
  publicAddress: null,
};

describe('NexaCore tenant branding', () => {
  it('recognizes the NexaCore store identity', () => {
    expect(isNexaCoreStore(nexacoreStore)).toBe(true);
    expect(isNexaCoreStore(null, 'nexa-core')).toBe(true);
  });

  it('does not apply NexaCore branding to other tenants', () => {
    expect(isNexaCoreStore({ ...nexacoreStore, storeName: 'Other Store', storeSlug: 'other-store' })).toBe(false);
  });
});
