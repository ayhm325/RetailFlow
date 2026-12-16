import { useEffect, useState } from 'react';
import { AppRole, type AuthenticatedUserDto } from '@/api/contracts';
import { customerApi } from '@/api/endpoints';
import { readComparedProducts, COMPARE_PRODUCTS_UPDATED_EVENT, readSavedProducts } from '@/features/storefront';
import { readGuestCart, GUEST_CART_UPDATED_EVENT } from '@/features/cart';
import { CART_UPDATED_EVENT } from '@/state/store-events';

export interface HeaderCommerceSummary {
  savedCount: number;
  compareCount: number;
  cartCount: number;
  cartSubtotal: number;
  cartCurrencyCode: string;
}

export function useHeaderCommerceSummary(input: {
  slug?: string;
  user?: AuthenticatedUserDto | null;
  isMerchant: boolean;
  currencyCode?: string | null;
}): HeaderCommerceSummary {
  const { slug, user, isMerchant, currencyCode } = input;
  const fallbackCurrency = currencyCode ?? 'JOD';

  const [savedCount, setSavedCount] = useState(() => slug && !isMerchant ? readSavedProducts(slug, user).length : 0);
  const [compareCount, setCompareCount] = useState(() => slug && !isMerchant ? readComparedProducts(slug).length : 0);
  const [cartCount, setCartCount] = useState(() =>
    slug && !user && !isMerchant
      ? readGuestCart(slug, fallbackCurrency).items.reduce((total, item) => total + item.quantity, 0)
      : 0,
  );
  const [cartSubtotal, setCartSubtotal] = useState(() =>
    slug && !user && !isMerchant ? readGuestCart(slug, fallbackCurrency).subtotal : 0,
  );
  const [cartCurrencyCode, setCartCurrencyCode] = useState(fallbackCurrency);

  useEffect(() => {
    if (!slug || isMerchant) {
      return;
    }

    const update = () => setSavedCount(readSavedProducts(slug, user).length);
    update();
    window.addEventListener('storage', update);
    window.addEventListener('retailflow:saved-products-updated', update);

    let controller: AbortController | null = null;
    if (user?.role === AppRole.Customer) {
      controller = new AbortController();
      customerApi.getSavedProducts(slug, controller.signal)
        .then(items => {
          if (!controller?.signal.aborted) {
            setSavedCount(items.length);
          }
        })
        .catch(() => {});
    }

    return () => {
      controller?.abort();
      window.removeEventListener('storage', update);
      window.removeEventListener('retailflow:saved-products-updated', update);
    };
  }, [slug, isMerchant, user]);

  useEffect(() => {
    if (!slug || isMerchant) {
      return;
    }

    const update = () => setCompareCount(readComparedProducts(slug).length);
    update();
    window.addEventListener('storage', update);
    window.addEventListener(COMPARE_PRODUCTS_UPDATED_EVENT, update);
    return () => {
      window.removeEventListener('storage', update);
      window.removeEventListener(COMPARE_PRODUCTS_UPDATED_EVENT, update);
    };
  }, [slug, isMerchant]);

  useEffect(() => {
    if (!slug || !user || isMerchant) {
      return;
    }

    const controller = new AbortController();
    const refresh = () => {
      customerApi.getCart(slug, controller.signal)
        .then(cart => {
          if (controller.signal.aborted) return;
          setCartCount(cart.items.reduce((total, item) => total + item.quantity, 0));
          setCartSubtotal(cart.subtotal);
          setCartCurrencyCode(cart.currencyCode);
        })
        .catch(() => {
          if (controller.signal.aborted) return;
          setCartCount(0);
          setCartSubtotal(0);
          setCartCurrencyCode(fallbackCurrency);
        });
    };

    refresh();
    const onCartUpdated = (event: Event) => {
      const customEvent = event as CustomEvent<{ slug?: string }>;
      if (customEvent.detail?.slug === slug) refresh();
    };
    window.addEventListener(CART_UPDATED_EVENT, onCartUpdated);
    return () => {
      controller.abort();
      window.removeEventListener(CART_UPDATED_EVENT, onCartUpdated);
    };
  }, [slug, user, isMerchant, fallbackCurrency]);

  useEffect(() => {
    if (!slug || user || isMerchant) {
      return;
    }

    const refresh = () => {
      const cart = readGuestCart(slug, fallbackCurrency);
      setCartCount(cart.items.reduce((total, item) => total + item.quantity, 0));
      setCartSubtotal(cart.subtotal);
      setCartCurrencyCode(cart.currencyCode);
    };

    refresh();
    window.addEventListener(GUEST_CART_UPDATED_EVENT, refresh);
    window.addEventListener('storage', refresh);
    return () => {
      window.removeEventListener(GUEST_CART_UPDATED_EVENT, refresh);
      window.removeEventListener('storage', refresh);
    };
  }, [slug, user, isMerchant, fallbackCurrency]);

  if (!slug || isMerchant) {
    return {
      savedCount: 0,
      compareCount: 0,
      cartCount: 0,
      cartSubtotal: 0,
      cartCurrencyCode: fallbackCurrency,
    };
  }

  return { savedCount, compareCount, cartCount, cartSubtotal, cartCurrencyCode };
}
