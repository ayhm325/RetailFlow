import { describe, expect, it } from 'vitest';
import { isGenericStorefront } from '@/lib/store-brand';

describe('Generic storefront policy', () => {
  it('applies the generic storefront experience unconditionally', () => {
    expect(isGenericStorefront()).toBe(true);
  });
});
