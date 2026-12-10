import { useCallback, useEffect, useState, type MouseEvent as ReactMouseEvent } from 'react';

export type StoreCommerceView = 'shop' | 'categories' | 'category' | 'brands' | 'brand' | 'deals' | 'new-arrivals' | 'compare' | 'track' | 'account' | 'about' | 'return-policy' | 'privacy-policy' | 'terms';

export type ParsedRoute =
  | { kind: 'portal' }
  | { kind: 'storefront'; slug: string }
  | { kind: 'product-detail'; slug: string; productId: string }
  | { kind: 'store-auth'; slug: string }
  | { kind: 'store-accept-invitation'; slug: string }
  | { kind: 'store-confirm-email'; slug: string }
  | { kind: 'store-reset-password'; slug: string }
  | { kind: 'cart'; slug: string }
  | { kind: 'checkout'; slug: string }
  | { kind: 'store-commerce'; slug: string; view: StoreCommerceView; entitySlug?: string }
  | { kind: 'saved-items'; slug: string }
  | { kind: 'orders'; slug: string }
  | { kind: 'order-detail'; slug: string; orderId: string }
  | { kind: 'merchant'; slug: string; section: string }
  | { kind: 'platform' }
  | { kind: 'platform-confirm-email' }
  | { kind: 'platform-reset-password' }
  | { kind: 'not-found'; path: string };

function decodeRouteSegment(value: string): string | null {
  try {
    return decodeURIComponent(value);
  } catch {
    return null;
  }
}

export function parseRoute(pathname: string): ParsedRoute {
  const clean = pathname.replace(/\/+$/, '') || '/';
  if (clean === '/') return { kind: 'portal' };
  if (clean === '/platform' || clean === '/platform/auth') return { kind: 'platform' };
  if (clean === '/platform/confirm-email') return { kind: 'platform-confirm-email' };
  if (clean === '/platform/reset-password') return { kind: 'platform-reset-password' };

  const segments = clean.split('/').filter(Boolean);
  if (segments[0] === 'stores' && segments[1]) {
    const slug = decodeRouteSegment(segments[1]);
    if (slug === null) return { kind: 'not-found', path: clean };
    if (segments[2] === 'confirm-email') return { kind: 'store-confirm-email', slug };
    if (segments[2] === 'reset-password') return { kind: 'store-reset-password', slug };
  }

  if (segments[0] === 's' && segments[1]) {
    const slug = decodeRouteSegment(segments[1]);
    if (slug === null) return { kind: 'not-found', path: clean };
    if (segments.length === 2) return { kind: 'storefront', slug };
    if (segments[2] === 'auth') return { kind: 'store-auth', slug };
    if (segments[2] === 'products' && segments[3]) {
      const productId = decodeRouteSegment(segments[3]);
      if (productId === null) return { kind: 'not-found', path: clean };
      return { kind: 'product-detail', slug, productId };
    }
    if (segments[2] === 'accept-invitation') return { kind: 'store-accept-invitation', slug };
    if (segments[2] === 'confirm-email') return { kind: 'store-confirm-email', slug };
    if (segments[2] === 'reset-password') return { kind: 'store-reset-password', slug };
    if (segments[2] === 'cart') return { kind: 'cart', slug };
    if (segments[2] === 'checkout') return { kind: 'checkout', slug };
    if (segments[2] === 'shop') return { kind: 'store-commerce', slug, view: 'shop' };
    if (segments[2] === 'categories') return { kind: 'store-commerce', slug, view: 'categories' };
    if (segments[2] === 'category' && segments[3]) {
      const entitySlug = decodeRouteSegment(segments[3]);
      if (entitySlug === null) return { kind: 'not-found', path: clean };
      return { kind: 'store-commerce', slug, view: 'category', entitySlug };
    }
    if (segments[2] === 'brands') return { kind: 'store-commerce', slug, view: 'brands' };
    if (segments[2] === 'brand' && segments[3]) {
      const entitySlug = decodeRouteSegment(segments[3]);
      if (entitySlug === null) return { kind: 'not-found', path: clean };
      return { kind: 'store-commerce', slug, view: 'brand', entitySlug };
    }
    if (segments[2] === 'deals') return { kind: 'store-commerce', slug, view: 'deals' };
    if (segments[2] === 'new-arrivals') return { kind: 'store-commerce', slug, view: 'new-arrivals' };
    if (segments[2] === 'compare') return { kind: 'store-commerce', slug, view: 'compare' };
    if (segments[2] === 'track') return { kind: 'store-commerce', slug, view: 'track' };
    if (segments[2] === 'account') return { kind: 'store-commerce', slug, view: 'account' };
    if (segments[2] === 'about') return { kind: 'store-commerce', slug, view: 'about' };
    if (segments[2] === 'return-policy') return { kind: 'store-commerce', slug, view: 'return-policy' };
    if (segments[2] === 'privacy-policy') return { kind: 'store-commerce', slug, view: 'privacy-policy' };
    if (segments[2] === 'terms') return { kind: 'store-commerce', slug, view: 'terms' };
    if (segments[2] === 'saved') return { kind: 'saved-items', slug };
    if (segments[2] === 'orders') {
      if (segments[3]) {
        const orderId = decodeRouteSegment(segments[3]);
        if (orderId === null) return { kind: 'not-found', path: clean };
        return { kind: 'order-detail', slug, orderId };
      }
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
  const [location, setLocation] = useState(() => ({
    pathname: window.location.pathname,
    search: window.location.search,
  }));

  useEffect(() => {
    const onPopState = () =>
      setLocation({ pathname: window.location.pathname, search: window.location.search });
    window.addEventListener('popstate', onPopState);
    return () => window.removeEventListener('popstate', onPopState);
  }, []);

  const navigate = useCallback((to: string) => {
    if (!isSafeLocalPath(to)) return;
    const current = window.location.pathname + window.location.search;
    if (current === to) return;
    window.history.pushState(null, '', to);
    setLocation({ pathname: window.location.pathname, search: window.location.search });
  }, []);

  return {
    pathname: location.pathname,
    search: location.search,
    route: parseRoute(location.pathname),
    navigate,
  };
}
