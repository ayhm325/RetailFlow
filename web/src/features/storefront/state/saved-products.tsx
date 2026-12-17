import { useCallback, useEffect, useMemo, useState } from 'react';
import { AppRole, type AuthenticatedUserDto, type CatalogProductSummaryDto } from '@/api/contracts';
import { customerApi } from '@/api/endpoints';
import { isCatalogProductSummary } from '@/features/catalog';
import { subscribeToStoreScopedUpdates } from '@/lib/store-scoped-updates';
import { readStoredJson, writeStoredJson } from '@/lib/browser-storage';
import { rememberProductImage } from '@/features/catalog';


const STORAGE_PREFIX = 'retailflow.saved-products.v1';
const UPDATED_EVENT = 'retailflow:saved-products-updated';
const serverSavedCache = new Map<string, CatalogProductSummaryDto[]>();

function storageKey(slug: string) {
  return `${STORAGE_PREFIX}:${slug}`;
}

function serverCacheKey(slug: string, userId: string) {
  return `${slug}:${userId}`;
}

export function readSavedProducts(slug: string, user?: AuthenticatedUserDto | null): CatalogProductSummaryDto[] {
  if (user && user.role === AppRole.Customer) {
    return serverSavedCache.get(serverCacheKey(slug, user.userId)) ?? [];
  }
  const parsed = readStoredJson(storageKey(slug));
  return Array.isArray(parsed) ? parsed.filter(isCatalogProductSummary).slice(0, 100) : [];
}

function writeSavedProducts(slug: string, products: CatalogProductSummaryDto[]) {
  if (writeStoredJson(storageKey(slug), products.slice(0, 100))) {
    window.dispatchEvent(new CustomEvent(UPDATED_EVENT, { detail: { slug } }));
  }
}

function writeCustomerSavedProducts(slug: string, userId: string, products: CatalogProductSummaryDto[]) {
  const normalized = products.slice(0, 100);
  serverSavedCache.set(serverCacheKey(slug, userId), normalized);
  window.dispatchEvent(new CustomEvent(UPDATED_EVENT, { detail: { slug, userId } }));
}

export function useSavedProducts(slug: string, user?: AuthenticatedUserDto | null) {
  const isCustomer = Boolean(user && user.role === AppRole.Customer);
  const customerId = isCustomer ? user!.userId : null;
  const scopeKey = customerId ? serverCacheKey(slug, customerId) : slug;

  const [productsState, setProductsState] = useState(() => ({
    scopeKey,
    products: readSavedProducts(slug, user),
  }));
  const products = useMemo(
    () => (productsState.scopeKey === scopeKey ? productsState.products : readSavedProducts(slug, user)),
    [productsState, scopeKey, slug, user],
  );

  useEffect(() => subscribeToStoreScopedUpdates({
    slug,
    storageKey: storageKey(slug),
    updatedEventName: UPDATED_EVENT,
    onUpdate: () => setProductsState({ scopeKey, products: readSavedProducts(slug, user) }),
  }), [slug, scopeKey, user]);

  useEffect(() => {
    if (!slug || !customerId) return;
    const controller = new AbortController();
    const guestItems = readSavedProducts(slug);

    const sync = guestItems.length > 0
      ? customerApi.mergeSavedProducts(slug, guestItems.map(item => item.id)).then(items => {
          writeStoredJson(storageKey(slug), []);
          return items;
        })
      : customerApi.getSavedProducts(slug, controller.signal);

    sync
      .then(items => {
        if (controller.signal.aborted) return;
        writeCustomerSavedProducts(slug, customerId, items);
        setProductsState({ scopeKey, products: items });
      })
      .catch(() => {
        // Keep existing cached items if background sync fails.
      });

    return () => controller.abort();
  }, [slug, customerId, scopeKey]);

  const savedIds = useMemo(() => new Set(products.map(item => item.id)), [products]);
  const isSaved = useCallback((productId: string) => savedIds.has(productId), [savedIds]);

  const toggle = useCallback((product: CatalogProductSummaryDto) => {
    rememberProductImage(slug, product);
    const exists = products.some(item => item.id === product.id);
    const next = exists
      ? products.filter(item => item.id !== product.id)
      : [product, ...products].slice(0, 100);

    if (customerId) {
      writeCustomerSavedProducts(slug, customerId, next);
      setProductsState({ scopeKey, products: next });
      const request = exists
        ? customerApi.removeSavedProduct(slug, product.id).then(() => next)
        : customerApi.saveProduct(slug, product.id);
      void request
        .then(serverItems => {
          writeCustomerSavedProducts(slug, customerId, serverItems);
          setProductsState({ scopeKey, products: serverItems });
        })
        .catch(() => {});
      return;
    }

    writeSavedProducts(slug, next);
    setProductsState({ scopeKey, products: next });
  }, [products, slug, customerId, scopeKey]);

  const remove = useCallback((productId: string) => {
    const next = products.filter(item => item.id !== productId);
    if (customerId) {
      writeCustomerSavedProducts(slug, customerId, next);
      setProductsState({ scopeKey, products: next });
      void customerApi.removeSavedProduct(slug, productId).catch(() => {});
      return;
    }

    writeSavedProducts(slug, next);
    setProductsState({ scopeKey, products: next });
  }, [products, slug, customerId, scopeKey]);

  const clear = useCallback(() => {
    if (customerId) {
      writeCustomerSavedProducts(slug, customerId, []);
      setProductsState({ scopeKey, products: [] });
      void customerApi.clearSavedProducts(slug).catch(() => {});
      return;
    }

    setProductsState({ scopeKey, products: [] });
    writeSavedProducts(slug, []);
  }, [slug, customerId, scopeKey]);

  return { products, count: products.length, isSaved, toggle, remove, clear };
}

function readRecentProducts(slug: string): CatalogProductSummaryDto[] {
  try {
    const value = readStoredJson(`retailflow.recent-products.v1:${slug}`) ?? [];
    return Array.isArray(value) ? value.filter(isCatalogProductSummary).slice(0, 6) : [];
  } catch {
    return [];
  }
}

export function useRecentProducts(slug: string) {
  const key = `retailflow.recent-products.v1:${slug}`;
  const [productsState, setProductsState] = useState(() => ({
    slug,
    products: readRecentProducts(slug),
  }));
  const products = useMemo(
    () => productsState.slug === slug ? productsState.products : readRecentProducts(slug),
    [productsState, slug],
  );

  useEffect(() => {
    // Recently viewed history is best-effort and never blocks browsing.
    writeStoredJson(key, products);
  }, [key, products]);

  const add = useCallback((product: CatalogProductSummaryDto) => {
    rememberProductImage(slug, product);
    setProductsState(current => {
      const currentProducts = current.slug === slug ? current.products : readRecentProducts(slug);
      return {
        slug,
        products: [product, ...currentProducts.filter(item => item.id !== product.id)].slice(0, 6),
      };
    });
  }, [slug]);

  return { products, add };
}
