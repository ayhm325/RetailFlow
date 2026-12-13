import { useCallback, useEffect, useMemo, useState } from 'react';
import type { CatalogProductSummaryDto } from '@/api/contracts';
import { isCatalogProductSummary } from '@/features/catalog';
import { subscribeToStoreScopedUpdates } from '@/lib/store-scoped-updates';
import { readStoredJson, writeStoredJson } from '@/lib/browser-storage';
import { rememberProductImage } from '@/features/catalog';


const STORAGE_PREFIX = 'retailflow.saved-products.v1';
const UPDATED_EVENT = 'retailflow:saved-products-updated';

function storageKey(slug: string) {
  return `${STORAGE_PREFIX}:${slug}`;
}

export function readSavedProducts(slug: string): CatalogProductSummaryDto[] {
  const parsed = readStoredJson(storageKey(slug));
  return Array.isArray(parsed) ? parsed.filter(isCatalogProductSummary).slice(0, 100) : [];
}

function writeSavedProducts(slug: string, products: CatalogProductSummaryDto[]) {
  if (writeStoredJson(storageKey(slug), products.slice(0, 100))) {
    window.dispatchEvent(new CustomEvent(UPDATED_EVENT, { detail: { slug } }));
  }
}

export function useSavedProducts(slug: string) {
  const [productsState, setProductsState] = useState(() => ({
    slug,
    products: readSavedProducts(slug),
  }));
  const products = useMemo(
    () => productsState.slug === slug ? productsState.products : readSavedProducts(slug),
    [productsState, slug],
  );

  useEffect(() => subscribeToStoreScopedUpdates({
    slug,
    storageKey: storageKey(slug),
    updatedEventName: UPDATED_EVENT,
    onUpdate: () => setProductsState({ slug, products: readSavedProducts(slug) }),
  }), [slug]);

  const savedIds = useMemo(() => new Set(products.map(item => item.id)), [products]);
  const isSaved = useCallback((productId: string) => savedIds.has(productId), [savedIds]);

  const toggle = useCallback((product: CatalogProductSummaryDto) => {
    rememberProductImage(slug, product);
    const exists = products.some(item => item.id === product.id);
    const next = exists
      ? products.filter(item => item.id !== product.id)
      : [product, ...products].slice(0, 100);
    writeSavedProducts(slug, next);
    setProductsState({ slug, products: next });
  }, [products, slug]);

  const remove = useCallback((productId: string) => {
    const next = products.filter(item => item.id !== productId);
    writeSavedProducts(slug, next);
    setProductsState({ slug, products: next });
  }, [products, slug]);

  const clear = useCallback(() => {
    setProductsState({ slug, products: [] });
    writeSavedProducts(slug, []);
  }, [slug]);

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
