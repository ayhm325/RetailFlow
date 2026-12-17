/**
 * Validate browser-facing paths with the WHATWG URL parser before using them
 * in fetch() or SPA history APIs. A synthetic origin keeps the check stable in
 * tests and does not depend on the current deployment hostname.
 */
const VALIDATION_ORIGIN = 'https://retailflow.invalid';

function parseValidatedUrl(target: string): URL | null {
  try {
    return new URL(target, VALIDATION_ORIGIN);
  } catch {
    return null;
  }
}

/** Accepts absolute-path references that resolve to the application origin. */
export function isSameOriginPath(target: string): boolean {
  if (!target.startsWith('/')) return false;

  const url = parseValidatedUrl(target);
  return Boolean(url && url.origin === VALIDATION_ORIGIN);
}

/**
 * Accepts only paths whose browser-normalized origin and pathname remain inside
 * the first-party /api/ namespace. Raw prefix checks alone do not account for
 * URL dot-segment and backslash normalization.
 */
export function isFirstPartyApiPath(target: string): boolean {
  if (!target.startsWith('/api/')) return false;

  const url = parseValidatedUrl(target);
  return Boolean(
    url &&
    url.origin === VALIDATION_ORIGIN &&
    url.pathname.startsWith('/api/')
  );
}
