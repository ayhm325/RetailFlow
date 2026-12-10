import { useCallback, useEffect, useMemo, useState } from 'react';
import type { CatalogProductSummaryDto } from '@/api/contracts';

export const COMPARE_PRODUCTS_UPDATED_EVENT = 'retailflow:compare-products-updated';
const keyFor = (slug: string) => `retailflow.compare-products.v1:${slug}`;

function isProduct(value: unknown): value is CatalogProductSummaryDto {
  if (!value || typeof value !== 'object') return false;
  const item = value as Partial<CatalogProductSummaryDto>;
  return typeof item.id === 'string' && typeof item.name === 'string'
    && typeof item.price === 'number' && typeof item.currencyCode === 'string'
    && typeof item.categoryName === 'string' && typeof item.categorySlug === 'string'
    && typeof item.isAvailable === 'boolean';
}

export function readComparedProducts(slug: string): CatalogProductSummaryDto[] {
  try {
    const value: unknown = JSON.parse(window.localStorage.getItem(keyFor(slug)) ?? '[]');
    return Array.isArray(value) ? value.filter(isProduct).slice(0, 4) : [];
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

  useEffect(() => {
    const refresh = (event: Event) => {
      if (event instanceof StorageEvent) {
        if (event.key === keyFor(slug)) setProductsState({ slug, products: readComparedProducts(slug) });
        return;
      }
      const customEvent = event as CustomEvent<{ slug?: string }>;
      if (customEvent.detail?.slug === slug) setProductsState({ slug, products: readComparedProducts(slug) });
    };
    window.addEventListener(COMPARE_PRODUCTS_UPDATED_EVENT, refresh);
    window.addEventListener('storage', refresh);
    return () => {
      window.removeEventListener(COMPARE_PRODUCTS_UPDATED_EVENT, refresh);
      window.removeEventListener('storage', refresh);
    };
  }, [slug]);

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
