import type { ProblemDetails } from './contracts';
import { isFirstPartyApiPath } from '../lib/url-safety';

const UNSAFE_METHODS = new Set(['POST', 'PUT', 'PATCH', 'DELETE']);

export class ApiError extends Error {
  readonly status: number;
  readonly code?: string;
  readonly traceId?: string;
  readonly detail?: string;
  readonly errors?: Record<string, string[]>;

  constructor(status: number, problem?: ProblemDetails, fallbackMessage?: string) {
    super(problem?.detail || problem?.title || fallbackMessage || `HTTP ${status}`);
    this.name = 'ApiError';
    this.status = status;
    this.code = problem?.code;
    this.traceId = problem?.traceId;
    this.detail = problem?.detail;
    this.errors = problem?.errors;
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
}

export async function apiRequest<T>(path: string, options: RequestOptions = {}): Promise<T> {
  assertFirstPartyApiPath(path);
  const method = options.method ?? 'GET';
  const headers = new Headers(options.headers);

  if (UNSAFE_METHODS.has(method)) {
    headers.set('X-CSRF', '1');
  }
  if (options.body !== undefined && !headers.has('Content-Type')) {
    headers.set('Content-Type', 'application/json');
  }

  const response = await fetch(path, {
    method,
    credentials: 'same-origin',
    headers,
    signal: options.signal,
    body: options.body !== undefined ? JSON.stringify(options.body) : undefined,
  });

  if (response.status === 401 && options.notifyOn401 !== false) {
    unauthorizedHandler?.();
  }

  const contentType = response.headers.get('content-type') ?? '';
  const isJson = contentType.includes('application/json') || contentType.includes('application/problem+json');

  if (!response.ok) {
    let problem: ProblemDetails | undefined;
    if (isJson) {
      try {
        problem = (await response.json()) as ProblemDetails;
      } catch {
        problem = undefined;
      }
    }
    throw new ApiError(response.status, problem, response.statusText);
  }

  if (response.status === 204 || !isJson) {
    return undefined as T;
  }

  return (await response.json()) as T;
}
