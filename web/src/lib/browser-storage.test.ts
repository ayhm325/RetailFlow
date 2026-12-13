import { afterEach, describe, expect, it, vi } from 'vitest';
import { readStoredJson, writeStoredJson } from './browser-storage';

describe('browser storage boundary', () => {
  afterEach(() => vi.restoreAllMocks());

  it('returns parsed JSON without assuming its shape', () => {
    window.localStorage.setItem('retailflow.test', JSON.stringify({ value: 7 }));
    expect(readStoredJson('retailflow.test')).toEqual({ value: 7 });
  });

  it('returns undefined for missing or malformed values', () => {
    expect(readStoredJson('retailflow.missing')).toBeUndefined();
    window.localStorage.setItem('retailflow.invalid', '{');
    expect(readStoredJson('retailflow.invalid')).toBeUndefined();
  });

  it('does not throw when browser storage is unavailable', () => {
    vi.spyOn(Storage.prototype, 'getItem').mockImplementation(() => {
      throw new DOMException('Blocked', 'SecurityError');
    });
    vi.spyOn(Storage.prototype, 'setItem').mockImplementation(() => {
      throw new DOMException('Blocked', 'SecurityError');
    });

    expect(readStoredJson('retailflow.blocked')).toBeUndefined();
    expect(writeStoredJson('retailflow.blocked', { value: 1 })).toBe(false);
  });

  it('writes JSON and reports success', () => {
    expect(writeStoredJson('retailflow.write', [1, 2])).toBe(true);
    expect(window.localStorage.getItem('retailflow.write')).toBe('[1,2]');
  });
});
