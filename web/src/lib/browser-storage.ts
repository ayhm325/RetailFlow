/**
 * Browser storage is a best-effort, untrusted persistence boundary.
 * Never let unavailable storage or malformed JSON break shopping workflows.
 */
export function readStoredJson(key: string): unknown | undefined {
  try {
    const raw = window.localStorage.getItem(key);
    return raw === null ? undefined : (JSON.parse(raw) as unknown);
  } catch {
    return undefined;
  }
}

export function writeStoredJson(key: string, value: unknown): boolean {
  try {
    window.localStorage.setItem(key, JSON.stringify(value));
    return true;
  } catch {
    return false;
  }
}
