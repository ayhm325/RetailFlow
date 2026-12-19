import { afterEach, describe, expect, it, vi } from 'vitest';
import { storePublicApi } from './store-public.api';

function jsonResponse(payload: unknown): Response {
  return new Response(JSON.stringify(payload), {
    status: 200,
    headers: { 'content-type': 'application/json' },
  });
}

function deferred<T>() {
  let resolve!: (value: T) => void;
  let reject!: (reason?: unknown) => void;
  const promise = new Promise<T>((resolvePromise, rejectPromise) => {
    resolve = resolvePromise;
    reject = rejectPromise;
  });
  return { promise, resolve, reject };
}

describe('storePublicApi.getCategories in-flight request coalescing', () => {
  afterEach(() => {
    vi.unstubAllGlobals();
    vi.restoreAllMocks();
  });

  it('shares an active request per store while allowing one consumer to abort independently', async () => {
    const pending = deferred<Response>();
    let callCount = 0;
    const fetchMock = vi.fn((input: RequestInfo | URL, init?: RequestInit) => {
      expect(String(input)).toContain('/api/stores/cedar/catalog/categories');
      expect(init?.signal).toBeInstanceOf(AbortSignal);
      callCount += 1;
      return callCount === 1
        ? pending.promise
        : Promise.resolve(jsonResponse({ categories: [] }));
    });
    vi.stubGlobal('fetch', fetchMock);

    const firstController = new AbortController();
    const secondController = new AbortController();
    const firstRequest = storePublicApi.getCategories('cedar', firstController.signal);
    const secondRequest = storePublicApi.getCategories('cedar', secondController.signal);

    expect(fetchMock).toHaveBeenCalledTimes(1);
    const transportSignal = fetchMock.mock.calls[0]?.[1]?.signal;
    firstController.abort();

    await expect(firstRequest).rejects.toMatchObject({ name: 'AbortError' });
    expect(transportSignal?.aborted).toBe(false);

    pending.resolve(jsonResponse({
      categories: [{ id: 'cat-1', name: 'Coffee', slug: 'coffee', sortOrder: 1 }],
    }));
    await expect(secondRequest).resolves.toMatchObject({
      categories: [{ id: 'cat-1', name: 'Coffee', slug: 'coffee', sortOrder: 1 }],
    });

    // Only the in-flight request is shared. A later call fetches fresh data.
    await expect(storePublicApi.getCategories('cedar')).resolves.toEqual({ categories: [] });
    expect(fetchMock).toHaveBeenCalledTimes(2);
  });

  it('does not let a cancelled older request evict a newer request for the same store', async () => {
    const older = deferred<Response>();
    const newer = deferred<Response>();
    let callCount = 0;
    const fetchMock = vi.fn((input: RequestInfo | URL, init?: RequestInit) => {
      expect(String(input)).toContain('/api/stores/cedar/catalog/categories');
      expect(init?.signal).toBeInstanceOf(AbortSignal);
      callCount += 1;
      return callCount === 1 ? older.promise : newer.promise;
    });
    vi.stubGlobal('fetch', fetchMock);

    const oldController = new AbortController();
    const oldRequest = storePublicApi.getCategories('cedar', oldController.signal);
    oldController.abort();

    await expect(oldRequest).rejects.toMatchObject({ name: 'AbortError' });
    expect(fetchMock).toHaveBeenCalledTimes(1);

    const newRequest = storePublicApi.getCategories('cedar');
    older.resolve(jsonResponse({ categories: [] }));
    await new Promise(resolve => setTimeout(resolve, 0));

    // The stale request's finally handler must not delete the newer entry.
    const joinedNewRequest = storePublicApi.getCategories('cedar');
    expect(fetchMock).toHaveBeenCalledTimes(2);

    newer.resolve(jsonResponse({ categories: [] }));
    await expect(Promise.all([newRequest, joinedNewRequest])).resolves.toEqual([
      { categories: [] },
      { categories: [] },
    ]);
  });

  it('coalesces concurrent brand reads without retaining a fulfilled response', async () => {
    const pending = deferred<Response>();
    let callCount = 0;
    const fetchMock = vi.fn((input: RequestInfo | URL, init?: RequestInit) => {
      expect(String(input)).toContain('/api/stores/cedar/catalog/brands');
      expect(init?.signal).toBeInstanceOf(AbortSignal);
      callCount += 1;
      return callCount === 1
        ? pending.promise
        : Promise.resolve(jsonResponse([]));
    });
    vi.stubGlobal('fetch', fetchMock);

    const firstRequest = storePublicApi.getBrands('cedar');
    const secondRequest = storePublicApi.getBrands('CEDAR');

    expect(fetchMock).toHaveBeenCalledTimes(1);
    pending.resolve(jsonResponse([
      { id: 'brand-1', slug: 'acme', name: 'Acme', logoUrl: null, productCount: 2 },
    ]));

    await expect(Promise.all([firstRequest, secondRequest])).resolves.toEqual([
      [{ id: 'brand-1', slug: 'acme', name: 'Acme', logoUrl: null, productCount: 2 }],
      [{ id: 'brand-1', slug: 'acme', name: 'Acme', logoUrl: null, productCount: 2 }],
    ]);

    await expect(storePublicApi.getBrands('cedar')).resolves.toEqual([]);
    expect(fetchMock).toHaveBeenCalledTimes(2);
  });

  it('keeps different store slugs isolated and does not coalesce their requests', async () => {
    const fetchMock = vi.fn(async (input: RequestInfo | URL) => {
      const path = String(input);
      const slug = path.includes('/stores/cedar/') ? 'cedar' : 'dune';
      return jsonResponse({
        categories: [{ id: `${slug}-category`, name: slug, slug, sortOrder: 1 }],
      });
    });
    vi.stubGlobal('fetch', fetchMock);

    const [cedar, dune] = await Promise.all([
      storePublicApi.getCategories('cedar'),
      storePublicApi.getCategories('dune'),
    ]);

    expect(fetchMock).toHaveBeenCalledTimes(2);
    expect(cedar.categories[0]?.slug).toBe('cedar');
    expect(dune.categories[0]?.slug).toBe('dune');
  });

  it('aborts the shared transport when its only consumer unsubscribes', async () => {
    const pending = deferred<Response>();
    const fetchMock = vi.fn((input: RequestInfo | URL, init?: RequestInit) => {
      expect(String(input)).toContain('/api/stores/cedar/catalog/categories');
      expect(init?.signal).toBeInstanceOf(AbortSignal);
      return pending.promise;
    });
    vi.stubGlobal('fetch', fetchMock);

    const controller = new AbortController();
    const request = storePublicApi.getCategories('cedar', controller.signal);
    const transportSignal = fetchMock.mock.calls[0]?.[1]?.signal;

    controller.abort();

    await expect(request).rejects.toMatchObject({ name: 'AbortError' });
    expect(transportSignal?.aborted).toBe(true);
  });
});

describe('storePublicApi.getProducts in-flight request coalescing', () => {
  afterEach(() => {
    vi.unstubAllGlobals();
    vi.restoreAllMocks();
  });

  const params = {
    page: 1,
    pageSize: 15,
    categorySlug: 'storage',
    sort: 'random' as const,
    seed: 42,
  };

  const emptyProducts = {
    page: 1,
    pageSize: 15,
    totalCount: 0,
    totalPages: 0,
    items: [],
  };

  it('shares an identical product query and keeps the transport alive while one consumer remains', async () => {
    const pending = deferred<Response>();
    let callCount = 0;
    const fetchMock = vi.fn((input: RequestInfo | URL, init?: RequestInit) => {
      expect(String(input)).toBe(
        '/api/stores/cedar/catalog/products?page=1&pageSize=15&categorySlug=storage&sort=random&seed=42'
      );
      expect(init?.signal).toBeInstanceOf(AbortSignal);
      callCount += 1;
      return callCount === 1
        ? pending.promise
        : Promise.resolve(jsonResponse(emptyProducts));
    });
    vi.stubGlobal('fetch', fetchMock);

    const firstController = new AbortController();
    const secondController = new AbortController();
    const firstRequest = storePublicApi.getProducts('cedar', params, firstController.signal);
    const secondRequest = storePublicApi.getProducts('CEDAR', params, secondController.signal);

    expect(fetchMock).toHaveBeenCalledTimes(1);
    const transportSignal = fetchMock.mock.calls[0]?.[1]?.signal;

    firstController.abort();
    await expect(firstRequest).rejects.toMatchObject({ name: 'AbortError' });
    expect(transportSignal?.aborted).toBe(false);

    pending.resolve(jsonResponse(emptyProducts));
    await expect(secondRequest).resolves.toEqual(emptyProducts);

    // Coalescing is in-flight only; a later call must be able to observe fresh data.
    await expect(storePublicApi.getProducts('cedar', params)).resolves.toEqual(emptyProducts);
    expect(fetchMock).toHaveBeenCalledTimes(2);
  });

  it('allows the replacement StrictMode effect to rejoin before deferred transport cancellation', async () => {
    const pending = deferred<Response>();
    const fetchMock = vi.fn((input: RequestInfo | URL, init?: RequestInit) => {
      expect(String(input)).toContain('/api/stores/cedar/catalog/products?');
      expect(init?.signal).toBeInstanceOf(AbortSignal);
      return pending.promise;
    });
    vi.stubGlobal('fetch', fetchMock);

    const firstController = new AbortController();
    const firstRequest = storePublicApi.getProducts('cedar', params, firstController.signal);
    const firstRejected = expect(firstRequest).rejects.toMatchObject({ name: 'AbortError' });
    const transportSignal = fetchMock.mock.calls[0]?.[1]?.signal;

    // React StrictMode performs cleanup and replacement setup in the same effect
    // replay. The shared transport must not be cancelled between those subscribers.
    firstController.abort();
    const replacementController = new AbortController();
    const replacementRequest = storePublicApi.getProducts('cedar', params, replacementController.signal);

    await firstRejected;
    await Promise.resolve();

    expect(fetchMock).toHaveBeenCalledTimes(1);
    expect(transportSignal?.aborted).toBe(false);

    pending.resolve(jsonResponse(emptyProducts));
    await expect(replacementRequest).resolves.toEqual(emptyProducts);
  });

  it('does not coalesce product requests with different query parameters', async () => {
    const pending = deferred<Response>();
    const fetchMock = vi.fn(() => pending.promise);
    vi.stubGlobal('fetch', fetchMock);

    const firstRequest = storePublicApi.getProducts('cedar', params);
    const secondRequest = storePublicApi.getProducts('cedar', {
      ...params,
      categorySlug: 'graphics-cards',
    });

    expect(fetchMock).toHaveBeenCalledTimes(2);
    pending.resolve(jsonResponse(emptyProducts));
    await expect(Promise.all([firstRequest, secondRequest])).resolves.toEqual([
      emptyProducts,
      emptyProducts,
    ]);
  });
});
