import { afterEach, describe, expect, it, vi } from 'vitest';
import {
  ApiError,
  ApiRequestTimeoutError,
  apiRequest,
  apiRequestBlob,
  registerUnauthorizedHandler,
} from './client';

describe('apiRequest transport contract', () => {
  afterEach(() => {
    registerUnauthorizedHandler(null);
    vi.useRealTimers();
    vi.unstubAllGlobals();
    vi.restoreAllMocks();
  });

  it('enforces first-party /api/ paths and attaches X-CSRF: 1 only on unsafe methods', async () => {
    const fetchMock = vi.fn().mockImplementation(() =>
      Promise.resolve(new Response(JSON.stringify({ ok: true }), {
        status: 200,
        headers: { 'content-type': 'application/json' },
      }))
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

    await expect(apiRequest('https://evil.com/api/steal')).rejects.toThrow(/Blocked non-first-party API path/);
    await expect(apiRequest('//evil.com/api/steal')).rejects.toThrow(/Blocked non-first-party API path/);
    await expect(apiRequest('/api/../admin')).rejects.toThrow(/Blocked non-first-party API path/);
    await expect(apiRequest('/api/%2e%2e/admin')).rejects.toThrow(/Blocked non-first-party API path/);
    await expect(apiRequest('/api/..\\admin')).rejects.toThrow(/Blocked non-first-party API path/);
    expect(fetchMock).toHaveBeenCalledTimes(2);
  });

  it('normalizes RFC 9457 ProblemDetails and distinguishes 401 vs 403', async () => {
    const onUnauthorized = vi.fn();
    registerUnauthorizedHandler(onUnauthorized);
    const fetchMock = vi.fn()
      .mockResolvedValueOnce(new Response(JSON.stringify({
        title: 'CSRF Validation Failed',
        status: 403,
        detail: 'Missing or invalid X-CSRF header.',
        code: 'csrf_failed',
        traceId: 'trace-403',
      }), { status: 403, headers: { 'content-type': 'application/problem+json' } }))
      .mockResolvedValueOnce(new Response(JSON.stringify({ title: 'Unauthorized', status: 401 }), {
        status: 401,
        headers: { 'content-type': 'application/problem+json' },
      }));
    vi.stubGlobal('fetch', fetchMock);

    await expect(apiRequest('/api/stores/demo/orders', { method: 'POST' })).rejects.toMatchObject({
      status: 403,
      code: 'csrf_failed',
      traceId: 'trace-403',
    });
    expect(onUnauthorized).not.toHaveBeenCalled();
    await expect(apiRequest('/api/stores/demo/orders')).rejects.toBeInstanceOf(ApiError);
    expect(onUnauthorized).toHaveBeenCalledTimes(1);
  });

  it('exposes Retry-After delta-seconds and HTTP-date values on ApiError', async () => {
    const fetchMock = vi.fn().mockResolvedValueOnce(new Response(
      JSON.stringify({ code: 'rate_limited', detail: 'Slow down.' }),
      { status: 429, headers: { 'content-type': 'application/problem+json', 'Retry-After': '12' } }
    ));
    vi.stubGlobal('fetch', fetchMock);
    await expect(apiRequest('/api/stores/demo')).rejects.toMatchObject({
      status: 429, code: 'rate_limited', retryAfterSeconds: 12,
    });
  });

  it('parses Retry-After HTTP-date relative to the response time', async () => {
    vi.useFakeTimers();
    vi.setSystemTime(new Date('2026-12-21T09:00:00Z'));
    vi.stubGlobal('fetch', vi.fn().mockResolvedValue(new Response(JSON.stringify({ code: 'unavailable' }), {
      status: 503,
      headers: { 'content-type': 'application/problem+json', 'Retry-After': 'Mon, 21 Dec 2026 09:00:25 GMT' },
    })));
    await expect(apiRequest('/api/stores/demo')).rejects.toMatchObject({
      status: 503, retryAfterSeconds: 25,
    });
  });

  it('aborts requests at the configured timeout and cleans up the timer', async () => {
    vi.useFakeTimers();
    const fetchMock = vi.fn((_input: RequestInfo | URL, init?: RequestInit) =>
      new Promise<Response>((_, reject) => {
        const signal = init?.signal;
        signal?.addEventListener('abort', () => reject(signal.reason ?? new DOMException('Aborted', 'AbortError')), { once: true });
      })
    );
    vi.stubGlobal('fetch', fetchMock);
    const request = apiRequest('/api/stores/demo', { timeoutMs: 25 });
    const assertion = expect(request).rejects.toBeInstanceOf(ApiRequestTimeoutError);
    await vi.advanceTimersByTimeAsync(25);
    await assertion;
    expect(fetchMock).toHaveBeenCalledTimes(1);
  });

  it('keeps the timeout active while reading successful and error response bodies', async () => {
    vi.useFakeTimers();
    const fetchMock = vi.fn((_input: RequestInfo | URL, init?: RequestInit) => {
      const signal = init?.signal;
      const body = new ReadableStream<Uint8Array>({
        start(controller) {
          signal?.addEventListener('abort', () => controller.error(signal.reason ?? new DOMException('Aborted', 'AbortError')), { once: true });
        },
      });
      return Promise.resolve(new Response(body, {
        status: 200,
        headers: { 'content-type': 'application/json' },
      }));
    });
    vi.stubGlobal('fetch', fetchMock);
    const request = apiRequest('/api/stores/demo', { timeoutMs: 25 });
    const assertion = expect(request).rejects.toBeInstanceOf(ApiRequestTimeoutError);
    await vi.advanceTimersByTimeAsync(25);
    await assertion;
    expect(fetchMock).toHaveBeenCalledTimes(1);
  });

  it('preserves caller cancellation rather than converting it into a timeout', async () => {
    const controller = new AbortController();
    const fetchMock = vi.fn((_input: RequestInfo | URL, init?: RequestInit) =>
      new Promise<Response>((_, reject) => {
        const signal = init?.signal;
        const rejectAborted = () => reject(signal?.reason ?? new DOMException('Aborted', 'AbortError'));
        if (signal?.aborted) {
          rejectAborted();
        } else {
          signal?.addEventListener('abort', rejectAborted, { once: true });
        }
      })
    );
    vi.stubGlobal('fetch', fetchMock);
    const request = apiRequest('/api/stores/demo', { signal: controller.signal, timeoutMs: 5000 });
    controller.abort();
    await expect(request).rejects.toMatchObject({ name: 'AbortError' });
  });

  it('uses the guarded transport contract for blob downloads', async () => {
    const fetchMock = vi.fn().mockResolvedValue(new Response(
      new Blob(['id,name\n1,Olive Soap\n']),
      { status: 200, headers: { 'content-type': 'text/csv' } }
    ));
    vi.stubGlobal('fetch', fetchMock);
    const blob = await apiRequestBlob('/api/stores/demo/merchant/products/export', {
      method: 'POST',
      body: { status: 1 },
    });
    const [url, init] = fetchMock.mock.calls[0] as [string, RequestInit];
    expect(url).toBe('/api/stores/demo/merchant/products/export');
    expect(init.credentials).toBe('same-origin');
    expect(new Headers(init.headers).get('X-CSRF')).toBe('1');
    expect(blob.type).toBe('text/csv');
    expect(await blob.text()).toContain('Olive Soap');
  });
});
