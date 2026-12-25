import type { ProblemDetails } from './contracts';
import { isFirstPartyApiPath } from '../lib/url-safety';

const UNSAFE_METHODS = new Set(['POST', 'PUT', 'PATCH', 'DELETE']);

export const DEFAULT_API_TIMEOUT_MS = 30_000;

export class ApiRequestTimeoutError extends Error {
  readonly timeoutMs: number;

  constructor(timeoutMs: number) {
    super(`The API request timed out after ${timeoutMs} ms.`);
    this.name = 'ApiRequestTimeoutError';
    this.timeoutMs = timeoutMs;
  }
}

export class ApiError extends Error {
  readonly status: number;
  readonly code?: string;
  readonly traceId?: string;
  readonly title?: string;
  readonly detail?: string;
  readonly errors?: Record<string, string[]>;
  readonly retryAfterSeconds?: number;

  constructor(
    status: number,
    problem?: ProblemDetails,
    fallbackMessage?: string,
    retryAfterSeconds?: number
  ) {
    super(problem?.detail || problem?.title || fallbackMessage || `HTTP ${status}`);
    this.name = 'ApiError';
    this.status = status;
    this.code = problem?.code;
    this.traceId = problem?.traceId;
    this.title = problem?.title;
    this.detail = problem?.detail;
    this.errors = problem?.errors;
    this.retryAfterSeconds = retryAfterSeconds;
  }
}

let unauthorizedHandler: (() => void) | null = null;

export function registerUnauthorizedHandler(handler: (() => void) | null): void {
  unauthorizedHandler = handler;
}

function assertFirstPartyApiPath(path: string): void {
  if (!isFirstPartyApiPath(path)) {
    throw new Error(`Blocked non-first-party API path: ${path}`);
  }
}

export interface RequestOptions {
  method?: 'GET' | 'POST' | 'PUT' | 'PATCH' | 'DELETE';
  body?: unknown;
  signal?: AbortSignal;
  headers?: Record<string, string>;
  notifyOn401?: boolean;
  /** Per-request timeout in milliseconds. Defaults to 30 seconds. */
  timeoutMs?: number;
}

function parseRetryAfter(value: string | null): number | undefined {
  if (!value) return undefined;

  const trimmed = value.trim();
  if (/^\d+$/.test(trimmed)) {
    const seconds = Number(trimmed);
    return Number.isSafeInteger(seconds) ? seconds : undefined;
  }

  const retryAt = Date.parse(trimmed);
  if (!Number.isFinite(retryAt)) return undefined;

  return Math.max(0, Math.ceil((retryAt - Date.now()) / 1000));
}

async function createApiError(response: Response): Promise<ApiError> {
  const contentType = response.headers.get('content-type') ?? '';
  const isJson = contentType.includes('application/json') || contentType.includes('application/problem+json');
  let problem: ProblemDetails | undefined;

  if (isJson) {
    try {
      problem = (await response.json()) as ProblemDetails;
    } catch (error) {
      // Malformed JSON is a valid fallback case; abort/network body-read errors are not.
      if (!(error instanceof SyntaxError)) {
        throw error;
      }
    }
  }

  return new ApiError(
    response.status,
    problem,
    response.statusText,
    parseRetryAfter(response.headers.get('Retry-After'))
  );
}

async function executeApiRequest<T>(
  path: string,
  options: RequestOptions,
  readResponse: (response: Response) => Promise<T>
): Promise<T> {
  assertFirstPartyApiPath(path);

  const method = options.method ?? 'GET';
  const headers = new Headers(options.headers);

  if (UNSAFE_METHODS.has(method)) headers.set('X-CSRF', '1');
  if (options.body !== undefined && !headers.has('Content-Type')) {
    headers.set('Content-Type', 'application/json');
  }

  const timeoutMs = options.timeoutMs ?? DEFAULT_API_TIMEOUT_MS;
  if (!Number.isFinite(timeoutMs) || timeoutMs < 1 || timeoutMs > 300_000) {
    throw new RangeError('timeoutMs must be between 1 and 300000 milliseconds.');
  }

  const controller = new AbortController();
  let timeoutTriggered = false;
  const timeoutId = setTimeout(() => {
    timeoutTriggered = true;
    controller.abort(new DOMException('The API request timed out.', 'TimeoutError'));
  }, timeoutMs);

  const forwardExternalAbort = () => controller.abort(options.signal?.reason);

  try {
    if (options.signal?.aborted) {
      forwardExternalAbort();
    } else {
      options.signal?.addEventListener('abort', forwardExternalAbort, { once: true });
    }

    const response = await fetch(path, {
      method,
      credentials: 'same-origin',
      headers,
      signal: controller.signal,
      body: options.body !== undefined ? JSON.stringify(options.body) : undefined,
    });

    if (response.status === 401 && options.notifyOn401 !== false) {
      unauthorizedHandler?.();
    }

    if (!response.ok) throw await createApiError(response);
    return await readResponse(response);
  } catch (error) {
    if (timeoutTriggered) throw new ApiRequestTimeoutError(timeoutMs);
    throw error;
  } finally {
    clearTimeout(timeoutId);
    options.signal?.removeEventListener('abort', forwardExternalAbort);
  }
}

export function apiRequest<T>(path: string, options: RequestOptions = {}): Promise<T> {
  return executeApiRequest(path, options, async (response) => {
    const contentType = response.headers.get('content-type') ?? '';
    const isJson = contentType.includes('application/json') || contentType.includes('application/problem+json');

    if (response.status === 204 || !isJson) return undefined as T;
    return (await response.json()) as T;
  });
}

/** Uses the same guarded transport contract as apiRequest but returns a binary response body. */
export function apiRequestBlob(path: string, options: RequestOptions = {}): Promise<Blob> {
  return executeApiRequest(
    path,
    options,
    (response) => response.status === 204 ? Promise.resolve(new Blob()) : response.blob()
  );
}
