import { describe, expect, it } from 'vitest';
import { formatProductSpecifications, isValidBrandSlug, parseProductSpecifications } from './merchant-product-form.utils';

describe('merchant product form helpers', () => {
  it('round-trips specification rows without changing their order', () => {
    const parsed = parseProductSpecifications('Processor | Model | Ryzen 7\nMemory | Type | DDR5');
    expect(parsed).toEqual({
      ok: true,
      value: [
        { groupName: 'Processor', name: 'Model', value: 'Ryzen 7', sortOrder: 0 },
        { groupName: 'Memory', name: 'Type', value: 'DDR5', sortOrder: 1 },
      ],
    });
    if (parsed.ok) expect(formatProductSpecifications(parsed.value)).toBe('Processor | Model | Ryzen 7\nMemory | Type | DDR5');
  });

  it('reports the one-based source line for malformed specifications', () => {
    expect(parseProductSpecifications('Processor | Model | i7\nmissing separators')).toEqual({
      ok: false,
      line: 2,
      reason: 'invalid-line',
    });
  });

  it('rejects more than 100 specifications', () => {
    const lines = Array.from({ length: 101 }, (_, index) => `Group | Name ${index} | Value`);
    expect(parseProductSpecifications(lines.join('\n'))).toEqual({
      ok: false,
      line: 101,
      reason: 'too-many',
    });
  });

  it('accepts only lowercase URL-safe brand slugs', () => {
    expect(isValidBrandSlug('nexa-core')).toBe(true);
    expect(isValidBrandSlug('Nexa-Core')).toBe(false);
    expect(isValidBrandSlug('nexa_core')).toBe(false);
    expect(isValidBrandSlug('-nexa')).toBe(false);
  });
});
