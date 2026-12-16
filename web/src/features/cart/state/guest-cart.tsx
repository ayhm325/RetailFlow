import { useCallback, useEffect, useMemo, useState } from 'react';
import type { CartDto, CartItemDto, CatalogProductSummaryDto } from '@/api/contracts';
import { readStoredJson, writeStoredJson } from '@/lib/browser-storage';

export const GUEST_CART_UPDATED_EVENT = 'retailflow:guest-cart-updated';
const STORAGE_PREFIX = 'retailflow.guest-cart.v1';
const storageKey = (slug: string) => `${STORAGE_PREFIX}:${slug}`;

function createEmptyCart(slug: string, currencyCode = 'JOD'): CartDto {
  return {
    storeId: `guest:${slug}`,
    customerId: 'guest',
    currencyCode,
    subtotal: 0,
    items: [],
  };
}

function normalizeCart(value: unknown, slug: string, currencyCode = 'JOD'): CartDto {
  const fallbackCurrency = /^[A-Z]{3}$/.test(currencyCode) ? currencyCode : 'JOD';
  const empty = createEmptyCart(slug, fallbackCurrency);
  if (!value || typeof value !== 'object') return empty;
  const candidate = value as Partial<CartDto>;
  const candidateCurrency = typeof candidate.currencyCode === 'string' && /^[A-Z]{3}$/.test(candidate.currencyCode)
    ? candidate.currencyCode
    : fallbackCurrency;
  const items = Array.isArray(candidate.items)
    ? candidate.items.filter((item): item is CartItemDto => Boolean(
      item && typeof item.productId === 'string' && item.productId.trim().length > 0
      && typeof item.productName === 'string' && item.productName.trim().length > 0
      && typeof item.unitPrice === 'number' && Number.isFinite(item.unitPrice) && item.unitPrice >= 0
      && typeof item.quantity === 'number' && Number.isInteger(item.quantity)
      && item.quantity > 0 && item.quantity <= 99
      && typeof item.isAvailable === 'boolean'
    )).slice(0, 100).map(item => ({ ...item, lineTotal: item.unitPrice * item.quantity }))
    : [];
  return {
    ...empty,
    currencyCode: candidateCurrency,
    items,
    subtotal: items.reduce((sum, item) => sum + item.lineTotal, 0),
  };
}

export function readGuestCart(slug: string, currencyCode = 'JOD'): CartDto {
  return normalizeCart(readStoredJson(storageKey(slug)), slug, currencyCode);
}

export function ensureGuestCartMergeOperationIds(slug: string, cart: CartDto): CartDto {
  const items = cart.items.map(item => ({
    ...item,
    mergeOperationId: item.mergeOperationId || crypto.randomUUID(),
  }));
  const prepared = { ...cart, items };
  if (items.some((item, index) => item.mergeOperationId !== cart.items[index]?.mergeOperationId)) {
    writeGuestCart(slug, prepared);
  }
  return prepared;
}

function writeGuestCart(slug: string, cart: CartDto) {
  // Guest cart persistence is best-effort when browser storage is restricted.
  writeStoredJson(storageKey(slug), normalizeCart(cart, slug, cart.currencyCode));
  window.dispatchEvent(new CustomEvent(GUEST_CART_UPDATED_EVENT, { detail: { slug } }));
}

export function addGuestCartItem(slug: string, product: CatalogProductSummaryDto, quantity = 1, variant?: { id: string; sku: string | null; optionSummary: string; price: number; inStock: boolean }) {
  if (product.hasVariants && !variant) return;
  const cart = readGuestCart(slug, product.currencyCode);
  const existing = cart.items.find(item => item.productId === product.id && (item.variantId ?? null) === (variant?.id ?? null));
  const nextQuantity = Math.min(99, Math.max(1, (existing?.quantity ?? 0) + quantity));
  const unitPrice = variant?.price ?? product.price;
  const nextItem: CartItemDto = {
    productId: product.id,
    productName: product.name,
    sku: variant?.sku ?? null,
    unitPrice,
    quantity: nextQuantity,
    lineTotal: unitPrice * nextQuantity,
    isAvailable: variant?.inStock ?? product.isAvailable,
    variantId: variant?.id ?? null,
    variantSummary: variant?.optionSummary ?? null,
  };
  const items = [nextItem, ...cart.items.filter(item => !(item.productId === product.id && (item.variantId ?? null) === (variant?.id ?? null)))];
  writeGuestCart(slug, { ...cart, currencyCode: product.currencyCode, items, subtotal: items.reduce((sum, item) => sum + item.lineTotal, 0) });
}

export function updateGuestCartQuantity(slug: string, productId: string, quantity: number, variantId?: string | null) {
  if (!Number.isInteger(quantity) || quantity < 1 || quantity > 99) return;
  const cart = readGuestCart(slug);
  const items = cart.items.map(item => item.productId === productId && (item.variantId ?? null) === (variantId ?? null)
    ? { ...item, quantity, lineTotal: item.unitPrice * quantity, mergeOperationId: undefined }
    : item);
  writeGuestCart(slug, { ...cart, items, subtotal: items.reduce((sum, item) => sum + item.lineTotal, 0) });
}

export function removeGuestCartItem(slug: string, productId: string, variantId?: string | null) {
  const cart = readGuestCart(slug);
  const items = cart.items.filter(item => !(item.productId === productId && (item.variantId ?? null) === (variantId ?? null)));
  writeGuestCart(slug, { ...cart, items, subtotal: items.reduce((sum, item) => sum + item.lineTotal, 0) });
}

export function clearGuestCart(slug: string) {
  writeGuestCart(slug, createEmptyCart(slug));
}

export function useGuestCart(slug: string, currencyCode = 'JOD') {
  const [cartState, setCartState] = useState(() => ({ slug, currencyCode, cart: readGuestCart(slug, currencyCode) }));
  const cart = useMemo(
    () => cartState.slug === slug && cartState.currencyCode === currencyCode
      ? cartState.cart
      : readGuestCart(slug, currencyCode),
    [cartState, slug, currencyCode],
  );
  useEffect(() => {
    const refresh = (event: Event) => {
      if (event instanceof StorageEvent) {
        if (event.key && event.key !== storageKey(slug)) return;
      } else {
        const detail = (event as CustomEvent<{ slug?: string }>).detail;
        if (detail?.slug !== slug) return;
      }
      setCartState({ slug, currencyCode, cart: readGuestCart(slug, currencyCode) });
    };
    window.addEventListener('storage', refresh);
    window.addEventListener(GUEST_CART_UPDATED_EVENT, refresh);
    return () => {
      window.removeEventListener('storage', refresh);
      window.removeEventListener(GUEST_CART_UPDATED_EVENT, refresh);
    };
  }, [slug, currencyCode]);
  const add = useCallback((product: CatalogProductSummaryDto, quantity = 1) => addGuestCartItem(slug, product, quantity), [slug]);
  const update = useCallback((productId: string, quantity: number, variantId?: string | null) => updateGuestCartQuantity(slug, productId, quantity, variantId), [slug]);
  const remove = useCallback((productId: string, variantId?: string | null) => removeGuestCartItem(slug, productId, variantId), [slug]);
  const clear = useCallback(() => clearGuestCart(slug), [slug]);
  return { cart, add, update, remove, clear };
}
