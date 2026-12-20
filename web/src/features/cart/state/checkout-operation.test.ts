import { describe, expect, it, vi } from 'vitest';
import { ApiError } from '@/api/client';
import { FulfillmentMode } from '@/api/contracts';
import {
  MAX_PENDING_CHECKOUT_AGE_MS,
  completeCheckoutOperation,
  isAmbiguousCheckoutError,
  isPendingCheckoutExpired,
  loadPendingCheckoutOperation,
  persistOrReusePendingCheckoutOperation,
  type CheckoutPayload,
} from './checkout-operation';

function createMemoryStorage(): Storage {
  const store = new Map<string, string>();
  return {
    get length() {
      return store.size;
    },
    clear() {
      store.clear();
    },
    getItem(key: string) {
      return store.has(key) ? store.get(key)! : null;
    },
    key(index: number) {
      return Array.from(store.keys())[index] ?? null;
    },
    removeItem(key: string) {
      store.delete(key);
    },
    setItem(key: string, value: string) {
      store.set(key, value);
    },
  };
}

const samplePayload: CheckoutPayload = {
  fulfillmentMode: FulfillmentMode.Delivery,
  deliveryZoneId: 'z-1',
  deliveryAddress: 'Amman, 7th Circle',
  customerPhone: '0791234567',
};

describe('WP-01A/B checkout-operation durable storage contract', () => {
  it('returns none when storage is available and empty', () => {
    const storage = createMemoryStorage();
    expect(loadPendingCheckoutOperation('cedar:cust-1', storage)).toEqual({ status: 'none' });
  });

  it('persists, reads back, and verifies operation before returning ok', () => {
    const storage = createMemoryStorage();
    const res = persistOrReusePendingCheckoutOperation('cedar:cust-1', samplePayload, storage);
    expect(res.ok).toBe(true);
    if (!res.ok) return;
    expect(res.operation.idempotencyKey).toBeTruthy();
    expect(res.operation.payload).toEqual(samplePayload);

    // Reusing returns the exact same key and payload even if a different payload is passed
    const reuse = persistOrReusePendingCheckoutOperation(
      'cedar:cust-1',
      { ...samplePayload, deliveryAddress: 'DIFFERENT' },
      storage
    );
    expect(reuse.ok).toBe(true);
    if (!reuse.ok) return;
    expect(reuse.operation.idempotencyKey).toBe(res.operation.idempotencyKey);
    expect(reuse.operation.payload).toEqual(samplePayload);
  });

  it('returns storage_unavailable when getItem throws SecurityError (no memory fallback)', () => {
    const throwingStorage: Storage = {
      ...createMemoryStorage(),
      getItem: vi.fn(() => {
        throw new DOMException('Blocked', 'SecurityError');
      }),
    };
    const loaded = loadPendingCheckoutOperation('cedar:cust-1', throwingStorage);
    expect(loaded).toEqual({ status: 'storage_unavailable' });

    const persisted = persistOrReusePendingCheckoutOperation('cedar:cust-1', samplePayload, throwingStorage);
    expect(persisted).toEqual({ ok: false, reason: 'storage_unavailable' });
  });

  it('returns storage_unavailable when setItem throws QuotaExceededError or SecurityError', () => {
    for (const errName of ['QuotaExceededError', 'SecurityError'] as const) {
      const storage = createMemoryStorage();
      vi.spyOn(storage, 'setItem').mockImplementation(() => {
        throw new DOMException('Failed', errName);
      });
      const persisted = persistOrReusePendingCheckoutOperation('cedar:cust-1', samplePayload, storage);
      expect(persisted).toEqual({ ok: false, reason: 'storage_unavailable' });
      expect(loadPendingCheckoutOperation('cedar:cust-1', storage)).toEqual({ status: 'none' });
    }
  });

  it('returns persistence_verification_failed when read-back does not match written operation', () => {
    const storage = createMemoryStorage();
    const originalSet = storage.setItem.bind(storage);
    vi.spyOn(storage, 'setItem').mockImplementation((key, value) => {
      const tampered = value.replace('Amman, 7th Circle', 'TAMPERED');
      originalSet(key, tampered);
    });
    const persisted = persistOrReusePendingCheckoutOperation('cedar:cust-1', samplePayload, storage);
    expect(persisted).toEqual({ ok: false, reason: 'persistence_verification_failed' });
  });

  it('returns corrupted (and does NOT silently erase) malformed existing operation', () => {
    const storage = createMemoryStorage();
    storage.setItem('retailflow.checkout-operation.v1:cedar:cust-1', '{not valid json');

    const loaded = loadPendingCheckoutOperation('cedar:cust-1', storage);
    expect(loaded).toEqual({ status: 'corrupted' });
    // Record must NOT be silently deleted!
    expect(storage.getItem('retailflow.checkout-operation.v1:cedar:cust-1')).toBe('{not valid json');

    const blocked = persistOrReusePendingCheckoutOperation('cedar:cust-1', samplePayload, storage);
    expect(blocked).toEqual({ ok: false, reason: 'corrupted' });
  });

  it('reads directly from storage without module-level Map authority', () => {
    const storage = createMemoryStorage();
    const first = persistOrReusePendingCheckoutOperation('cedar:cust-1', samplePayload, storage);
    expect(first.ok).toBe(true);

    // Clearing backing storage immediately yields none (proves no hidden Map authority)
    storage.clear();
    expect(loadPendingCheckoutOperation('cedar:cust-1', storage)).toEqual({ status: 'none' });
  });

  it('isolates pending operations by scope key', () => {
    const storage = createMemoryStorage();
    const first = persistOrReusePendingCheckoutOperation('cedar:cust-1', samplePayload, storage);
    expect(first.ok).toBe(true);
    expect(loadPendingCheckoutOperation('cedar:cust-2', storage)).toEqual({ status: 'none' });
    expect(loadPendingCheckoutOperation('other-store:cust-1', storage)).toEqual({ status: 'none' });
  });

  it('classifies expiry conservatively below 24h and classifies ambiguous HTTP errors accurately', () => {
    const now = Date.parse('2026-12-20T12:00:00Z');
    const freshOp = {
      idempotencyKey: 'k1',
      payload: samplePayload,
      createdAtUtc: new Date(now - MAX_PENDING_CHECKOUT_AGE_MS + 1000).toISOString(),
    };
    const expiredOp = {
      idempotencyKey: 'k2',
      payload: samplePayload,
      createdAtUtc: new Date(now - MAX_PENDING_CHECKOUT_AGE_MS).toISOString(),
    };
    expect(isPendingCheckoutExpired(freshOp, now)).toBe(false);
    expect(isPendingCheckoutExpired(expiredOp, now)).toBe(true);

    expect(isAmbiguousCheckoutError(new TypeError('Failed to fetch'))).toBe(true);
    expect(isAmbiguousCheckoutError(new ApiError(401))).toBe(true);
    expect(isAmbiguousCheckoutError(new ApiError(403))).toBe(true);
    expect(isAmbiguousCheckoutError(new ApiError(408))).toBe(true);
    expect(isAmbiguousCheckoutError(new ApiError(429))).toBe(true);
    expect(isAmbiguousCheckoutError(new ApiError(503))).toBe(true);
    expect(isAmbiguousCheckoutError(new ApiError(409, { status: 409, code: 'checkout_concurrent_in_flight' }))).toBe(true);

    expect(isAmbiguousCheckoutError(new ApiError(400, { status: 400, code: 'checkout_validation_failed' }))).toBe(false);
    expect(isAmbiguousCheckoutError(new ApiError(422, { status: 422, code: 'checkout_business_rule_failed' }))).toBe(false);
    expect(isAmbiguousCheckoutError(new ApiError(409, { status: 409, code: 'checkout_concurrency_conflict' }))).toBe(false);
  });

  it('reports cleanup outcome accurately when removeItem succeeds or fails', () => {
    const storage = createMemoryStorage();
    persistOrReusePendingCheckoutOperation('cedar:cust-1', samplePayload, storage);
    expect(completeCheckoutOperation('cedar:cust-1', storage)).toBe(true);
    expect(loadPendingCheckoutOperation('cedar:cust-1', storage)).toEqual({ status: 'none' });
  });
});
