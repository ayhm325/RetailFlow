import { ApiError } from '@/api/client';
import { FulfillmentMode } from '@/api/contracts';

/**
 * Conservative client-side safety window kept strictly below the backend's
 * 24-hour CheckoutRequest.DefaultRetentionDuration so an expired key is never
 * silently replayed in a way that could create a duplicate order.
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

const pendingCheckoutOperations = new Map<string, PendingCheckoutOperation>();
const storageKey = (scopeKey: string) => `retailflow.checkout-operation.v1:${scopeKey}`;

function isValidFulfillmentMode(value: unknown): value is FulfillmentMode {
  return value === FulfillmentMode.Delivery || value === FulfillmentMode.Pickup;
}

function isOptionalNullableString(value: unknown): value is string | null | undefined {
  return value === undefined || value === null || typeof value === 'string';
}

function isValidPendingCheckoutOperation(value: unknown): value is PendingCheckoutOperation {
  if (!value || typeof value !== 'object') return false;
  const candidate = value as Partial<PendingCheckoutOperation>;
  if (
    typeof candidate.idempotencyKey !== 'string' ||
    candidate.idempotencyKey.trim().length === 0 ||
    candidate.idempotencyKey.trim().length > MAX_IDEMPOTENCY_KEY_LENGTH
  ) {
    return false;
  }
  if (!candidate.payload || typeof candidate.payload !== 'object') return false;
  const payload = candidate.payload as unknown as Record<string, unknown>;
  if (!isValidFulfillmentMode(payload.fulfillmentMode)) return false;
  if (
    !isOptionalNullableString(payload.deliveryZoneId) ||
    !isOptionalNullableString(payload.deliveryAddress) ||
    !isOptionalNullableString(payload.customerPhone)
  ) {
    return false;
  }
  if (typeof candidate.createdAtUtc !== 'string' || Number.isNaN(Date.parse(candidate.createdAtUtc))) {
    return false;
  }
  return true;
}

export function isPendingCheckoutExpired(
  operation: PendingCheckoutOperation,
  nowMs: number = Date.now()
): boolean {
  const createdMs = Date.parse(operation.createdAtUtc);
  if (Number.isNaN(createdMs)) return true;
  return nowMs - createdMs >= MAX_PENDING_CHECKOUT_AGE_MS;
}

export function getPendingCheckoutOperation(scopeKey: string): PendingCheckoutOperation | null {
  const cached = pendingCheckoutOperations.get(scopeKey);
  if (cached) return cached;

  try {
    const raw = sessionStorage.getItem(storageKey(scopeKey));
    if (!raw) return null;
    const parsed: unknown = JSON.parse(raw);
    if (isValidPendingCheckoutOperation(parsed)) {
      const normalized: PendingCheckoutOperation = {
        idempotencyKey: parsed.idempotencyKey.trim(),
        payload: {
          fulfillmentMode: parsed.payload.fulfillmentMode,
          deliveryZoneId: parsed.payload.deliveryZoneId ?? null,
          deliveryAddress: parsed.payload.deliveryAddress ?? null,
          customerPhone: parsed.payload.customerPhone ?? null,
        },
        createdAtUtc: parsed.createdAtUtc,
      };
      pendingCheckoutOperations.set(scopeKey, normalized);
      return normalized;
    }
    sessionStorage.removeItem(storageKey(scopeKey));
  } catch {
    /* sessionStorage may be unavailable or corrupted */
  }

  return null;
}

export function getOrCreatePendingCheckoutOperation(
  scopeKey: string,
  payload: CheckoutPayload
): PendingCheckoutOperation {
  const existing = getPendingCheckoutOperation(scopeKey);
  if (existing) {
    return existing;
  }

  const operation: PendingCheckoutOperation = {
    idempotencyKey: crypto.randomUUID(),
    payload: { ...payload },
    createdAtUtc: new Date().toISOString(),
  };
  pendingCheckoutOperations.set(scopeKey, operation);
  try {
    sessionStorage.setItem(storageKey(scopeKey), JSON.stringify(operation));
  } catch {
    /* sessionStorage may be restricted */
  }
  return operation;
}

export function completeCheckoutOperation(scopeKey: string): void {
  pendingCheckoutOperations.delete(scopeKey);
  try {
    sessionStorage.removeItem(storageKey(scopeKey));
  } catch {
    /* sessionStorage may be restricted */
  }
}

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

export function releaseRejectedCheckoutOperation(scopeKey: string, error: unknown): boolean {
  if (isAmbiguousCheckoutError(error)) {
    return false;
  }
  completeCheckoutOperation(scopeKey);
  return true;
}
