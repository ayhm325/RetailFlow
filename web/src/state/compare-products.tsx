import { useCallback, useEffect, useMemo, useState } from 'react';
import type { CatalogProductSummaryDto } from '@/api/contracts';
import { isCatalogProductSummary, subscribeToStoreScopedUpdates } from './store-scoped-storage';

export const COMPARE_PRODUCTS_UPDATED_EVENT = 'retailflow:compare-products-updated';
const keyFor = (slug: string) => `retailflow.compare-products.v1:${slug}`;

export function readComparedProducts(slug: string): CatalogProductSummaryDto[] {
  try {
    const value: unknown = JSON.parse(window.localStorage.getItem(keyFor(slug)) ?? '[]');
    return Array.isArray(value) ? value.filter(isCatalogProductSummary).slice(0, 4) : [];
  } catch {
    return [];
  }
}

function writeComparedProducts(slug: string, products: CatalogProductSummaryDto[]) {
  try {
    window.localStorage.setItem(keyFor(slug), JSON.stringify(products.slice(0, 4)));
    window.dispatchEvent(new CustomEvent(COMPARE_PRODUCTS_UPDATED_EVENT, { detail: { slug } }));
  } catch {
    // Comparison is an enhancement; storage failures must not block shopping.
  }
}

export function useCompareProducts(slug: string) {
  const [productsState, setProductsState] = useState(() => ({ slug, products: readComparedProducts(slug) }));
  const products = useMemo(
    () => productsState.slug === slug ? productsState.products : readComparedProducts(slug),
    [productsState, slug],
  );

  useEffect(() => subscribeToStoreScopedUpdates({
    slug,
    storageKey: keyFor(slug),
    updatedEventName: COMPARE_PRODUCTS_UPDATED_EVENT,
    onUpdate: () => setProductsState({ slug, products: readComparedProducts(slug) }),
  }), [slug]);

  const ids = useMemo(() => new Set(products.map(item => item.id)), [products]);
  const isCompared = useCallback((id: string) => ids.has(id), [ids]);

  const toggle = useCallback((product: CatalogProductSummaryDto) => {
    const next = products.some(item => item.id === product.id)
      ? products.filter(item => item.id !== product.id)
      : [...products, product].slice(0, 4);
    writeComparedProducts(slug, next);
    setProductsState({ slug, products: next });
  }, [products, slug]);

  const remove = useCallback((id: string) => {
    const next = products.filter(item => item.id !== id);
    writeComparedProducts(slug, next);
    setProductsState({ slug, products: next });
  }, [products, slug]);

  const clear = useCallback(() => {
    setProductsState({ slug, products: [] });
    writeComparedProducts(slug, []);
  }, [slug]);

  return { products, count: products.length, isCompared, toggle, remove, clear };
}
