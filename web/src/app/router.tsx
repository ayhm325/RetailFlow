import { useCallback, useEffect, useState } from 'react';

export type ParsedRoute =
  | { kind: 'portal' }
  | { kind: 'storefront'; slug: string }
  | { kind: 'store-auth'; slug: string }
  | { kind: 'cart'; slug: string }
  | { kind: 'orders'; slug: string }
  | { kind: 'merchant'; slug: string; section: string }
  | { kind: 'platform' }
  | { kind: 'not-found'; path: string };

export function parseRoute(pathname: string): ParsedRoute {
  const clean = pathname.replace(/\/+$/, '') || '/';
  if (clean === '/') return { kind: 'portal' };
  if (clean === '/platform' || clean === '/platform/auth') return { kind: 'platform' };

  const segments = clean.split('/').filter(Boolean);
  if (segments[0] === 's' && segments[1]) {
    const slug = decodeURIComponent(segments[1]);
    if (segments.length === 2) return { kind: 'storefront', slug };
    if (segments[2] === 'auth') return { kind: 'store-auth', slug };
    if (segments[2] === 'cart' || segments[2] === 'checkout') return { kind: 'cart', slug };
    if (segments[2] === 'orders') return { kind: 'orders', slug };
    if (segments[2] === 'merchant') {
      return { kind: 'merchant', slug, section: segments[3] || 'overview' };
    }
  }

  return { kind: 'not-found', path: clean };
}

export function isSafeLocalPath(target: string): boolean {
  return target.startsWith('/') && !target.startsWith('//');
}

export function useSpaRouter() {
  const [pathname, setPathname] = useState(() => window.location.pathname);

  useEffect(() => {
    const onPopState = () => setPathname(window.location.pathname);
    window.addEventListener('popstate', onPopState);
    return () => window.removeEventListener('popstate', onPopState);
  }, []);

  const navigate = useCallback((to: string) => {
    if (!isSafeLocalPath(to)) return;
    if (window.location.pathname === to) return;
    window.history.pushState(null, '', to);
    setPathname(to);
  }, []);

  return {
    pathname,
    route: parseRoute(pathname),
    navigate,
  };
}
