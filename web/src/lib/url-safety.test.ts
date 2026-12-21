import { describe, expect, it } from 'vitest';
import { getSafeImageUrl } from './url-safety';

describe('getSafeImageUrl', () => {
  it('accepts same-origin absolute paths', () => {
    expect(getSafeImageUrl('/images/store-logo.svg')).toBe('/images/store-logo.svg');
    expect(getSafeImageUrl('/images/product.webp?width=640')).toBe('/images/product.webp?width=640');
  });

  it('accepts absolute HTTPS image URLs', () => {
    expect(getSafeImageUrl('https://cdn.example.com/catalog/item.webp')).toBe(
      'https://cdn.example.com/catalog/item.webp'
    );
  });

  it.each([
    'javascript:alert(1)',
    'data:image/svg+xml,<svg></svg>',
    'blob:https://retailflow.invalid/1234',
    'http://cdn.example.com/item.png',
    '//cdn.example.com/item.png',
    '///cdn.example.com/item.png',
    'https:logo.png',
    'https://user:password@cdn.example.com/item.png',
    '../images/item.png',
    '/\\cdn.example.com/item.png',
    '/images/unsafe\nitem.png',
  ])('rejects unsafe or ambiguous image URL %s', url => {
    expect(getSafeImageUrl(url)).toBeNull();
  });

  it('rejects empty and oversized values', () => {
    expect(getSafeImageUrl(null)).toBeNull();
    expect(getSafeImageUrl('   ')).toBeNull();
    expect(getSafeImageUrl('https://cdn.example.com/' + 'a'.repeat(2049))).toBeNull();
  });
});
