import { afterEach, describe, expect, it, vi } from 'vitest';
import { ApiError, apiRequest, registerUnauthorizedHandler } from './client';

describe('apiRequest transport contract', () => {
  afterEach(() => {
    registerUnauthorizedHandler(null);
    vi.unstubAllGlobals();
    vi.restoreAllMocks();
  });

  it('enforces first-party /api/ paths and attaches X-CSRF: 1 only on unsafe methods', async () => {
    const fetchMock = vi.fn().mockImplementation(() =>
      Promise.resolve(
        new Response(JSON.stringify({ ok: true }), {
          status: 200,
          headers: { 'content-type': 'application/json' },
        })
      )
    );
    vi.stubGlobal('fetch', fetchMock);

    await apiRequest('/api/stores/demo');
    const getInit = fetchMock.mock.calls[0][1] as RequestInit;
    expect(getInit.credentials).toBe('same-origin');
    expect(new Headers(getInit.headers).get('X-CSRF')).toBeNull();

    await apiRequest('/api/stores/demo/cart/items', {
      method: 'PUT',
      body: { productId: '1', quantity: 2 },
    });
    const putInit = fetchMock.mock.calls[1][1] as RequestInit;
    expect(putInit.credentials).toBe('same-origin');
    expect(new Headers(putInit.headers).get('X-CSRF')).toBe('1');

    await expect(apiRequest('https://evil.com/api/steal')).rejects.toThrow(
      /Blocked non-first-party API path/
    );
    await expect(apiRequest('//evil.com/api/steal')).rejects.toThrow(
      /Blocked non-first-party API path/
    );
    await expect(apiRequest('/api/../admin')).rejects.toThrow(
      /Blocked non-first-party API path/
    );
    await expect(apiRequest('/api/%2e%2e/admin')).rejects.toThrow(
      /Blocked non-first-party API path/
    );
    await expect(apiRequest('/api\\..\\admin')).rejects.toThrow(
      /Blocked non-first-party API path/
    );
    expect(fetchMock).toHaveBeenCalledTimes(2);
  });

  it('normalizes RFC 9457 ProblemDetails and distinguishes 401 vs 403', async () => {
    const onUnauthorized = vi.fn();
    registerUnauthorizedHandler(onUnauthorized);

    const fetchMock = vi
      .fn()
      .mockResolvedValueOnce(
        new Response(
          JSON.stringify({
            title: 'CSRF Validation Failed',
            status: 403,
            detail: 'Missing or invalid X-CSRF header.',
            code: 'csrf_failed',
            traceId: 'trace-403',
          }),
          { status: 403, headers: { 'content-type': 'application/problem+json' } }
        )
      )
      .mockResolvedValueOnce(
        new Response(JSON.stringify({ title: 'Unauthorized', status: 401 }), {
          status: 401,
          headers: { 'content-type': 'application/problem+json' },
        })
      );
    vi.stubGlobal('fetch', fetchMock);

    try {
      await apiRequest('/api/stores/demo/orders', { method: 'POST' });
    } catch (err) {
      expect(err).toBeInstanceOf(ApiError);
      const apiErr = err as ApiError;
      expect(apiErr.status).toBe(403);
      expect(apiErr.code).toBe('csrf_failed');
      expect(apiErr.traceId).toBe('trace-403');
    }
    expect(onUnauthorized).not.toHaveBeenCalled();

    await expect(apiRequest('/api/stores/demo/orders')).rejects.toBeInstanceOf(ApiError);
    expect(onUnauthorized).toHaveBeenCalledTimes(1);
  });
});
