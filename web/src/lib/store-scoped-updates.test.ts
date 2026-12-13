import { beforeEach, describe, expect, it, vi } from 'vitest';
import { subscribeToStoreScopedUpdates } from './store-scoped-updates';

describe('store-scoped update subscriptions', () => {
  beforeEach(() => window.localStorage.clear());

  it('filters same-tab updates by store and cross-tab updates by exact storage key', () => {
    const onUpdate = vi.fn();
    const unsubscribe = subscribeToStoreScopedUpdates({
      slug: 'store-a',
      storageKey: 'retailflow.saved-products.v1:store-a',
      updatedEventName: 'retailflow:saved-products-updated:test',
      onUpdate,
    });

    window.dispatchEvent(new CustomEvent('retailflow:saved-products-updated:test', {
      detail: { slug: 'store-b' },
    }));
    expect(onUpdate).not.toHaveBeenCalled();

    window.dispatchEvent(new CustomEvent('retailflow:saved-products-updated:test', {
      detail: { slug: 'store-a' },
    }));
    expect(onUpdate).toHaveBeenCalledTimes(1);

    window.dispatchEvent(new StorageEvent('storage', {
      key: 'retailflow.saved-products.v1:store-b',
    }));
    expect(onUpdate).toHaveBeenCalledTimes(1);

    window.dispatchEvent(new StorageEvent('storage', {
      key: 'retailflow.saved-products.v1:store-a',
    }));
    expect(onUpdate).toHaveBeenCalledTimes(2);

    unsubscribe();
    window.dispatchEvent(new CustomEvent('retailflow:saved-products-updated:test', {
      detail: { slug: 'store-a' },
    }));
    expect(onUpdate).toHaveBeenCalledTimes(2);
  });
});
