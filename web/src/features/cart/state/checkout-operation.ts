import { ApiError } from '@/api/client';
import type { FulfillmentMode } from '@/api/contracts';

export interface CheckoutPayload {
  fulfillmentMode: FulfillmentMode;
  deliveryZoneId?: string | null;
  deliveryAddress?: string | null;
  customerPhone?: string | null;
}

export interface PendingCheckoutOperation {
  readonly idempotencyKey: string;
  readonly payload: CheckoutPayload;
}

const pendingCheckoutOperations = new Map<string, PendingCheckoutOperation>();
const storageKey = (scopeKey: string) => `retailflow.checkout-operation.v1:${scopeKey}`;

export function getPendingCheckoutOperation(scopeKey: string): PendingCheckoutOperation | null {
  const cached = pendingCheckoutOperations.get(scopeKey);
  if (cached) return cached;

  try {
    const raw = sessionStorage.getItem(storageKey(scopeKey));
    if (!raw) return null;
    const parsed = JSON.parse(raw) as PendingCheckoutOperation;
    if (
      parsed &&
      typeof parsed.idempotencyKey === 'string' &&
      parsed.idempotencyKey.trim().length > 0 &&
      parsed.payload &&
      typeof parsed.payload === 'object'
    ) {
      pendingCheckoutOperations.set(scopeKey, parsed);
      return parsed;
    }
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
  return error.status === 0 || error.status === 408 || error.status === 429 || error.status >= 500;
}

export function releaseRejectedCheckoutOperation(scopeKey: string, error: unknown): boolean {
  if (isAmbiguousCheckoutError(error)) {
    return false;
  }
  completeCheckoutOperation(scopeKey);
  return true;
}
