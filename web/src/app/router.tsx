import { useCallback, useEffect, useState, type MouseEvent as ReactMouseEvent } from 'react';

export type ParsedRoute =
  | { kind: 'portal' }
  | { kind: 'storefront'; slug: string }
  | { kind: 'store-auth'; slug: string }
  | { kind: 'store-accept-invitation'; slug: string }
  | { kind: 'store-confirm-email'; slug: string }
  | { kind: 'store-reset-password'; slug: string }
  | { kind: 'cart'; slug: string }
  | { kind: 'orders'; slug: string }
  | { kind: 'order-detail'; slug: string; orderId: string }
  | { kind: 'merchant'; slug: string; section: string }
  | { kind: 'platform' }
  | { kind: 'platform-confirm-email' }
  | { kind: 'platform-reset-password' }
  | { kind: 'not-found'; path: string };

export function parseRoute(pathname: string): ParsedRoute {
  const clean = pathname.replace(/\/+$/, '') || '/';
  if (clean === '/') return { kind: 'portal' };
  if (clean === '/platform' || clean === '/platform/auth') return { kind: 'platform' };
  if (clean === '/platform/confirm-email') return { kind: 'platform-confirm-email' };
  if (clean === '/platform/reset-password') return { kind: 'platform-reset-password' };

  const segments = clean.split('/').filter(Boolean);
  if (segments[0] === 'stores' && segments[1]) {
    const slug = decodeURIComponent(segments[1]);
    if (segments[2] === 'confirm-email') return { kind: 'store-confirm-email', slug };
    if (segments[2] === 'reset-password') return { kind: 'store-reset-password', slug };
  }

  if (segments[0] === 's' && segments[1]) {
    const slug = decodeURIComponent(segments[1]);
    if (segments.length === 2) return { kind: 'storefront', slug };
    if (segments[2] === 'auth') return { kind: 'store-auth', slug };
    if (segments[2] === 'accept-invitation') return { kind: 'store-accept-invitation', slug };
    if (segments[2] === 'confirm-email') return { kind: 'store-confirm-email', slug };
    if (segments[2] === 'reset-password') return { kind: 'store-reset-password', slug };
    if (segments[2] === 'cart' || segments[2] === 'checkout') return { kind: 'cart', slug };
    if (segments[2] === 'orders') {
      if (segments[3]) return { kind: 'order-detail', slug, orderId: decodeURIComponent(segments[3]) };
      return { kind: 'orders', slug };
    }
    if (segments[2] === 'merchant') {
      return { kind: 'merchant', slug, section: segments[3] || 'overview' };
    }
  }

  return { kind: 'not-found', path: clean };
}

export function isSafeLocalPath(target: string): boolean {
  return target.startsWith('/') && !target.startsWith('//');
}

export function shouldHandleSpaNavigation(event: ReactMouseEvent<HTMLElement>): boolean {
  if (
    event.defaultPrevented ||
    event.button !== 0 ||
    event.metaKey ||
    event.ctrlKey ||
    event.shiftKey ||
    event.altKey
  ) {
    return false;
  }
  const anchor =
    event.currentTarget instanceof HTMLAnchorElement
      ? event.currentTarget
      : event.currentTarget.closest('a');
  if (anchor) {
    const target = anchor.getAttribute('target');
    if (target && target.toLowerCase() !== '_self') {
      return false;
    }
    if (anchor.hasAttribute('download')) {
      return false;
    }
  }
  return true;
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
    const current = window.location.pathname + window.location.search;
    if (current === to) return;
    window.history.pushState(null, '', to);
    setPathname(window.location.pathname);
  }, []);

  return {
    pathname,
    route: parseRoute(pathname),
    navigate,
  };
}
