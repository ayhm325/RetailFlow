import { ApiError } from '@/api/client';
import { FulfillmentMode } from '@/api/contracts';

/**
 * Conservative client-side safety window kept strictly below the backend's
 * 24-hour CheckoutRequest.DefaultRetentionDuration.
 *
 * IMPORTANT: A client elapsed-time threshold is NOT authoritative proof of
 * server-side deletion, expiration, or non-creation. It is used solely to
 * stop automatic silent retries and prompt manual order verification.
 */
export const MAX_PENDING_CHECKOUT_AGE_MS = 23 * 60 * 60 * 1000;
const MAX_IDEMPOTENCY_KEY_LENGTH = 128;

export interface CheckoutPayload {
  fulfillmentMode: FulfillmentMode;
  deliveryZoneId?: string | null;
  deliveryAddress?: string | null;
  customerPhone?: string | null;
}

export interface PendingCheckoutOperation {
  readonly idempotencyKey: string;
  readonly payload: CheckoutPayload;
  readonly createdAtUtc: string;
}

export type PendingCheckoutLoadResult =
  | { readonly status: 'none' }
  | { readonly status: 'pending'; readonly operation: PendingCheckoutOperation }
  | { readonly status: 'corrupted' }
  | { readonly status: 'storage_unavailable' };

export type PersistPendingCheckoutResult =
  | { readonly ok: true; readonly operation: PendingCheckoutOperation; readonly reused: boolean }
  | {
      readonly ok: false;
      readonly reason: 'storage_unavailable' | 'corrupted' | 'persistence_verification_failed';
    };

export const checkoutStorageKey = (scopeKey: string): string =>
  `retailflow.checkout-operation.v1:${scopeKey}`;

function getDefaultStorage(): Storage | null {
  try {
    return typeof window !== 'undefined' ? window.sessionStorage : null;
  } catch {
    return null;
  }
}

function isValidFulfillmentMode(value: unknown): value is FulfillmentMode {
  return value === FulfillmentMode.Delivery || value === FulfillmentMode.Pickup;
}

function isOptionalNullableString(value: unknown): value is string | null | undefined {
  return value === undefined || value === null || typeof value === 'string';
}

function parsePendingCheckoutOperation(raw: string): PendingCheckoutOperation | null {
  let parsed: unknown;
  try {
    parsed = JSON.parse(raw);
  } catch {
    return null;
  }

  if (!parsed || typeof parsed !== 'object') return null;
  const candidate = parsed as Partial<PendingCheckoutOperation>;

  if (
    typeof candidate.idempotencyKey !== 'string' ||
    candidate.idempotencyKey.trim().length === 0 ||
    candidate.idempotencyKey.trim().length > MAX_IDEMPOTENCY_KEY_LENGTH
  ) {
    return null;
  }

  if (!candidate.payload || typeof candidate.payload !== 'object') return null;
  const payload = candidate.payload as unknown as Record<string, unknown>;
  if (!isValidFulfillmentMode(payload.fulfillmentMode)) return null;
  if (
    !isOptionalNullableString(payload.deliveryZoneId) ||
    !isOptionalNullableString(payload.deliveryAddress) ||
    !isOptionalNullableString(payload.customerPhone)
  ) {
    return null;
  }

  if (typeof candidate.createdAtUtc !== 'string' || Number.isNaN(Date.parse(candidate.createdAtUtc))) {
    return null;
  }

  return {
    idempotencyKey: candidate.idempotencyKey.trim(),
    payload: {
      fulfillmentMode: payload.fulfillmentMode,
      deliveryZoneId: (payload.deliveryZoneId as string | null | undefined) ?? null,
      deliveryAddress: (payload.deliveryAddress as string | null | undefined) ?? null,
      customerPhone: (payload.customerPhone as string | null | undefined) ?? null,
    },
    createdAtUtc: candidate.createdAtUtc,
  };
}

function payloadsEqual(a: CheckoutPayload, b: CheckoutPayload): boolean {
  return (
    a.fulfillmentMode === b.fulfillmentMode &&
    (a.deliveryZoneId ?? null) === (b.deliveryZoneId ?? null) &&
    (a.deliveryAddress ?? null) === (b.deliveryAddress ?? null) &&
    (a.customerPhone ?? null) === (b.customerPhone ?? null)
  );
}

/**
 * Loads and classifies the pending checkout operation directly from durable
 * browser storage (sessionStorage). No module-level Map is used as recovery
 * authority.
 */
export function loadPendingCheckoutOperation(
  scopeKey: string,
  storageOverride?: Storage | null
): PendingCheckoutLoadResult {
  const storage = storageOverride !== undefined ? storageOverride : getDefaultStorage();
  if (!storage) {
    return { status: 'storage_unavailable' };
  }

  let raw: string | null;
  try {
    raw = storage.getItem(checkoutStorageKey(scopeKey));
  } catch {
    return { status: 'storage_unavailable' };
  }

  if (raw === null) {
    return { status: 'none' };
  }

  const parsed = parsePendingCheckoutOperation(raw);
  if (!parsed) {
    // Do NOT silently erase corrupted records; block new checkouts for explicit resolution.
    return { status: 'corrupted' };
  }

  return { status: 'pending', operation: parsed };
}

/**
 * Durably persists a new pending checkout operation (with read-back
 * verification) or returns the existing unresolved operation unchanged.
 * Returns ok: false if storage is unavailable, corrupted, or fails read-back
 * verification so Checkout HTTP requests are never dispatched unprotected.
 */
export function persistOrReusePendingCheckoutOperation(
  scopeKey: string,
  payload: CheckoutPayload,
  storageOverride?: Storage | null
): PersistPendingCheckoutResult {
  const storage = storageOverride !== undefined ? storageOverride : getDefaultStorage();
  if (!storage) {
    return { ok: false, reason: 'storage_unavailable' };
  }

  const existing = loadPendingCheckoutOperation(scopeKey, storage);
  if (existing.status === 'pending') {
    return { ok: true, operation: existing.operation, reused: true };
  }
  if (existing.status === 'storage_unavailable') {
    return { ok: false, reason: 'storage_unavailable' };
  }
  if (existing.status === 'corrupted') {
    return { ok: false, reason: 'corrupted' };
  }

  const normalizedPayload: CheckoutPayload = {
    fulfillmentMode: payload.fulfillmentMode,
    deliveryZoneId: payload.deliveryZoneId ?? null,
    deliveryAddress: payload.deliveryAddress ?? null,
    customerPhone: payload.customerPhone ?? null,
  };

  const operation: PendingCheckoutOperation = {
    idempotencyKey: crypto.randomUUID(),
    payload: normalizedPayload,
    createdAtUtc: new Date().toISOString(),
  };

  const key = checkoutStorageKey(scopeKey);
  try {
    storage.setItem(key, JSON.stringify(operation));
  } catch {
    return { ok: false, reason: 'storage_unavailable' };
  }

  // Read-back verification: ensure storage actually retained the exact operation.
  let readBackRaw: string | null;
  try {
    readBackRaw = storage.getItem(key);
  } catch {
    return { ok: false, reason: 'storage_unavailable' };
  }

  if (readBackRaw === null) {
    return { ok: false, reason: 'persistence_verification_failed' };
  }

  const readBack = parsePendingCheckoutOperation(readBackRaw);
  if (
    !readBack ||
    readBack.idempotencyKey !== operation.idempotencyKey ||
    readBack.createdAtUtc !== operation.createdAtUtc ||
    !payloadsEqual(readBack.payload, operation.payload)
  ) {
    return { ok: false, reason: 'persistence_verification_failed' };
  }

  return { ok: true, operation: readBack, reused: false };
}

export function isPendingCheckoutExpired(
  operation: PendingCheckoutOperation,
  nowMs: number = Date.now()
): boolean {
  const createdMs = Date.parse(operation.createdAtUtc);
  if (Number.isNaN(createdMs)) return true;
  return nowMs - createdMs >= MAX_PENDING_CHECKOUT_AGE_MS;
}

export function completeCheckoutOperation(
  scopeKey: string,
  storageOverride?: Storage | null
): boolean {
  const storage = storageOverride !== undefined ? storageOverride : getDefaultStorage();
  if (!storage) {
    return false;
  }

  const key = checkoutStorageKey(scopeKey);
  try {
    storage.removeItem(key);
    return storage.getItem(key) === null;
  } catch {
    return false;
  }
}

/**
 * Classifies checkout errors against RetailFlow's actual server execution
 * pipeline (CSRF middleware, RequireAuthorization("Customer"),
 * StoreResolutionEndpointFilter, TenantClaimMatchEndpointFilter, and
 * CheckoutService).
 *
 * Returns true when the previous logical operation's outcome cannot safely be
 * cleared: network/abort/timeout, 0, 401, 403 (re-auth/authz restoration may
 * be needed to replay an earlier committed request), 408, 429, >=500, and
 * 409 checkout_concurrent_in_flight.
 */
export function isAmbiguousCheckoutError(error: unknown): boolean {
  if (!(error instanceof ApiError)) {
    return true;
  }
  if (error.code === 'checkout_concurrent_in_flight') {
    return true;
  }
  return (
    error.status === 0 ||
    error.status === 401 ||
    error.status === 403 ||
    error.status === 408 ||
    error.status === 429 ||
    error.status >= 500
  );
}

export function releaseRejectedCheckoutOperation(
  scopeKey: string,
  error: unknown,
  storageOverride?: Storage | null
): boolean {
  if (isAmbiguousCheckoutError(error)) {
    return false;
  }
  return completeCheckoutOperation(scopeKey, storageOverride);
}
