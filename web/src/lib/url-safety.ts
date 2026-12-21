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

/**
 * Accept only HTTPS image URLs or root-relative paths that resolve to this
 * application. Reject script/data/blob schemes, protocol-relative URLs,
 * credentials, control characters, and backslashes before binding to img.src.
 */
export function getSafeImageUrl(target: string | null | undefined): string | null {
  if (typeof target !== 'string') return null;

  const candidate = target.trim();
  if (!candidate || candidate.length > 2048) {
    return null;
  }

  const containsUnsafeCharacters = [...candidate].some(character => {
    const code = character.charCodeAt(0);
    return code <= 0x1f || code === 0x7f || character === '\\';
  });
  if (containsUnsafeCharacters) {
    return null;
  }

  if (candidate.startsWith('//')) return null;
  if (candidate.startsWith('/')) {
    return isSameOriginPath(candidate) ? candidate : null;
  }
  if (!/^https:\/\//i.test(candidate)) return null;

  const url = parseValidatedUrl(candidate);
  if (
    !url ||
    url.protocol !== 'https:' ||
    !url.hostname ||
    url.username.length > 0 ||
    url.password.length > 0
  ) {
    return null;
  }

  return url.href;
}
