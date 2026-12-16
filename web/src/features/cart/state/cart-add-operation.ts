import { ApiError } from '@/api/client';

const pendingOperations = new Map<string, string>();
const storageKey = (lineKey: string) => `retailflow.cart-add-operation.v1:${lineKey}`;

export function getCartAddOperationId(lineKey: string): string {
  const cached = pendingOperations.get(lineKey);
  if (cached) return cached;
  let operationId: string | null = null;
  try { operationId = sessionStorage.getItem(storageKey(lineKey)); } catch { /* storage can be restricted */ }
  operationId ||= crypto.randomUUID();
  pendingOperations.set(lineKey, operationId);
  try { sessionStorage.setItem(storageKey(lineKey), operationId); } catch { /* storage can be restricted */ }
  return operationId;
}

export function completeCartAddOperation(lineKey: string): void {
  pendingOperations.delete(lineKey);
  try { sessionStorage.removeItem(storageKey(lineKey)); } catch { /* storage can be restricted */ }
}

export function releaseRejectedCartAddOperation(lineKey: string, error: unknown): void {
  if (error instanceof ApiError && error.status < 500) completeCartAddOperation(lineKey);
}
