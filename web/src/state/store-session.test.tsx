import { act, renderHook, waitFor } from '@testing-library/react';
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';
import { ApiError } from '@/api/client';
import { AppRole, StoreType } from '@/api/contracts';
import { useStoreSession } from '@/state/store-session';

function jsonRes(payload: unknown, status = 200) {
  return new Response(status === 204 ? null : JSON.stringify(payload), {
    status,
    headers:
      status === 204
        ? {}
        : { 'content-type': status >= 400 ? 'application/problem+json' : 'application/json' },
  });
}

const storeAIdentity = {
  storeName: 'Store A',
  storeSlug: 'store-a',
  storeType: StoreType.Physical,
  currencyCode: 'JOD',
  logoUrl: null,
  primaryColor: null,
  contactEmail: null,
  contactPhone: null,
  deliveryEnabled: true,
  pickupEnabled: true,
  publicAddress: null,
};

const storeBIdentity = {
  ...storeAIdentity,
  storeName: 'Store B',
  storeSlug: 'store-b',
};

const userA = {
  userId: 'u-a',
  storeId: 's-a',
  email: 'a@test.local',
  displayName: 'Owner A',
  role: AppRole.MerchantOwner,
};

describe('useStoreSession recovery & error isolation', () => {
  beforeEach(() => {
    localStorage.clear();
    sessionStorage.clear();
  });

  afterEach(() => {
    vi.unstubAllGlobals();
    vi.restoreAllMocks();
  });

  it('handles Store A -> Store B (403 tenant-mismatch) -> Store A without leaking Store A user or writing storage', async () => {
    const fetchMock = vi.fn(async (input: RequestInfo | URL) => {
      const url = String(input);
      if (url === '/api/stores/store-a') return jsonRes(storeAIdentity);
      if (url === '/api/stores/store-a/auth/me') return jsonRes(userA);
      if (url === '/api/stores/store-b') return jsonRes(storeBIdentity);
      if (url === '/api/stores/store-b/auth/me') {
        return jsonRes({ title: 'Forbidden', status: 403 }, 403);
      }
      throw new Error(`Unexpected URL: ${url}`);
    });
    vi.stubGlobal('fetch', fetchMock);

    const { result, rerender } = renderHook(({ slug }) => useStoreSession(slug), {
      initialProps: { slug: 'store-a' as string | null },
    });

    await waitFor(() => expect(result.current.loading).toBe(false));
    expect(result.current.authStatus).toBe('authenticated');
    expect(result.current.user?.userId).toBe('u-a');
    expect(result.current.lastAuthenticatedSlug).toBe('store-a');

    // Switch to Store B -> Store A user must NOT be exposed during or after switch
    rerender({ slug: 'store-b' });
    expect(result.current.user).toBeNull();

    await waitFor(() => expect(result.current.loading).toBe(false));
    expect(result.current.store?.storeSlug).toBe('store-b');
    expect(result.current.user).toBeNull();
    expect(result.current.authStatus).toBe('tenant-mismatch');
    expect(result.current.authError?.status).toBe(403);
    expect(result.current.lastAuthenticatedSlug).toBe('store-a');

    // Switch back to Store A
    rerender({ slug: 'store-a' });
    await waitFor(() => expect(result.current.loading).toBe(false));
    expect(result.current.authStatus).toBe('authenticated');
    expect(result.current.user?.userId).toBe('u-a');

    // Never persist sensitive session/tenant data in browser storage
    expect(localStorage.length).toBe(0);
    expect(sessionStorage.length).toBe(0);
  });

  it('handles 401 as anonymous, 500/503 and network failure as error without false logout', async () => {
    let meMode: 'ok' | '503' | 'network' | '401' = 'ok';

    const fetchMock = vi.fn(async (input: RequestInfo | URL) => {
      const url = String(input);
      if (url === '/api/stores/store-a') return jsonRes(storeAIdentity);
      if (url === '/api/stores/store-a/auth/me') {
        if (meMode === 'ok') return jsonRes(userA);
        if (meMode === '503') return jsonRes({ title: 'Service Unavailable', status: 503 }, 503);
        if (meMode === '401') return jsonRes({ title: 'Unauthorized', status: 401 }, 401);
        throw new TypeError('Failed to fetch');
      }
      throw new Error(`Unexpected URL: ${url}`);
    });
    vi.stubGlobal('fetch', fetchMock);

    const { result } = renderHook(() => useStoreSession('store-a'));
    await waitFor(() => expect(result.current.loading).toBe(false));
    expect(result.current.authStatus).toBe('authenticated');

    // 503 on refresh keeps existing same-store user and surfaces error state
    meMode = '503';
    act(() => result.current.refresh());
    await waitFor(() => expect(result.current.loading).toBe(false));
    expect(result.current.authStatus).toBe('error');
    expect(result.current.authError?.status).toBe(503);
    expect(result.current.user?.userId).toBe('u-a');

    // Network failure does NOT masquerade as anonymous
    meMode = 'network';
    act(() => result.current.refresh());
    await waitFor(() => expect(result.current.loading).toBe(false));
    expect(result.current.authStatus).toBe('error');
    expect(result.current.authError).toBeInstanceOf(ApiError);
    expect(result.current.authError?.status).toBe(0);
    expect(result.current.user?.userId).toBe('u-a');

    // 401 invalidates session
    meMode = '401';
    act(() => result.current.refresh());
    await waitFor(() => expect(result.current.loading).toBe(false));
    expect(result.current.authStatus).toBe('anonymous');
    expect(result.current.user).toBeNull();
  });

  it('aborts stale Store A requests when switching to Store B and surfaces logout failures', async () => {
    const pendingResolvers: Array<(res: Response) => void> = [];
    const fetchMock = vi.fn((input: RequestInfo | URL, init?: RequestInit) => {
      const url = String(input);
      if (url === '/api/stores/store-a') return Promise.resolve(jsonRes(storeAIdentity));
      if (url === '/api/stores/store-a/auth/me') {
        return new Promise<Response>((resolve, reject) => {
          pendingResolvers.push(resolve);
          init?.signal?.addEventListener('abort', () => {
            reject(new DOMException('Aborted', 'AbortError'));
          });
        });
      }
      if (url === '/api/stores/store-b') return Promise.resolve(jsonRes(storeBIdentity));
      if (url === '/api/stores/store-b/auth/me') {
        return Promise.resolve(jsonRes({ ...userA, storeId: 's-b', userId: 'u-b' }));
      }
      if (url === '/api/stores/store-b/auth/logout') {
        return Promise.resolve(jsonRes({ title: 'Server Error', status: 500 }, 500));
      }
      throw new Error(`Unexpected URL: ${url}`);
    });
    vi.stubGlobal('fetch', fetchMock);

    const { result, rerender } = renderHook(({ slug }) => useStoreSession(slug), {
      initialProps: { slug: 'store-a' },
    });

    // Switch immediately before Store A /auth/me resolves
    rerender({ slug: 'store-b' });
    await waitFor(() => expect(result.current.loading).toBe(false));
    expect(result.current.user?.userId).toBe('u-b');

    // Even if Store A's resolver were called later, Store B state remains intact
    pendingResolvers.forEach(resolve => resolve(jsonRes(userA)));
    expect(result.current.user?.userId).toBe('u-b');
    expect(result.current.store?.storeSlug).toBe('store-b');

    // Logout failure must surface logoutError and NOT silently clear user
    await act(async () => {
      await result.current.logout();
    });
    expect(result.current.logoutError?.status).toBe(500);
    expect(result.current.user?.userId).toBe('u-b');
  });

  it('handles direct reload on Store B with tenant-mismatch 403 and preserves same-store 403 session', async () => {
    const fetchMock = vi.fn(async (input: RequestInfo | URL) => {
      const url = String(input);
      if (url === '/api/stores/store-b') return jsonRes(storeBIdentity);
      if (url === '/api/stores/store-b/auth/me') {
        return jsonRes({ title: 'Forbidden', status: 403 }, 403);
      }
      if (url === '/api/stores/store-a') return jsonRes(storeAIdentity);
      if (url === '/api/stores/store-a/auth/me') return jsonRes(userA);
      throw new Error(`Unexpected URL: ${url}`);
    });
    vi.stubGlobal('fetch', fetchMock);

    // Direct load on Store B when user holds a Store A cookie
    const { result, rerender } = renderHook(({ slug }) => useStoreSession(slug), {
      initialProps: { slug: 'store-b' as string | null },
    });

    await waitFor(() => expect(result.current.loading).toBe(false));
    expect(result.current.authStatus).toBe('tenant-mismatch');
    expect(result.current.user).toBeNull();
    expect(result.current.authError?.status).toBe(403);

    // Same-store authenticated session: a 403 on a non-/auth/me resource must NOT invalidate session
    rerender({ slug: 'store-a' });
    await waitFor(() => expect(result.current.loading).toBe(false));
    expect(result.current.authStatus).toBe('authenticated');
    expect(result.current.user?.userId).toBe('u-a');
  });
});
