import { useCallback, useEffect, useMemo, useState } from 'react';
import type { CatalogProductSummaryDto } from '@/api/contracts';

const STORAGE_PREFIX = 'retailflow.saved-products.v1';
const UPDATED_EVENT = 'retailflow:saved-products-updated';
const IMAGE_CACHE_PREFIX = 'retailflow.product-image-cache.v1';

function storageKey(slug: string) {
  return `${STORAGE_PREFIX}:${slug}`;
}

function imageCacheKey(slug: string) {
  return `${IMAGE_CACHE_PREFIX}:${slug}`;
}

function isCatalogProduct(value: unknown): value is CatalogProductSummaryDto {
  if (!value || typeof value !== 'object') return false;
  const item = value as Partial<CatalogProductSummaryDto>;
  return (
    typeof item.id === 'string' &&
    typeof item.name === 'string' &&
    typeof item.price === 'number' &&
    typeof item.currencyCode === 'string' &&
    typeof item.categoryName === 'string' &&
    typeof item.categorySlug === 'string' &&
    typeof item.isAvailable === 'boolean'
  );
}


/**
 * Cart and order DTOs currently omit product images. Keep a small, store-scoped
 * browser cache of public catalog summaries so those surfaces can reuse images
 * already seen by the customer without issuing one request per cart line.
 */
export function readProductImageCache(slug: string): Record<string, string> {
  try {
    const raw = window.localStorage.getItem(imageCacheKey(slug));
    let parsed: unknown = [];
    try {
      parsed = raw ? JSON.parse(raw) : [];
    } catch {
      parsed = [];
    }
    const cachedItems = (Array.isArray(parsed) ? parsed : []).filter(isCatalogProduct);
    const cachedIds = new Set(cachedItems.map(item => item.id));
    const images = cachedItems.reduce<Record<string, string>>((result, item) => {
      if (typeof item.primaryImageUrl === 'string' && item.primaryImageUrl.trim()) {
        result[item.id] = item.primaryImageUrl;
      }
      return result;
    }, {});
    // Upgrade older locally saved/recent entries into the image lookup without a network call.
    const saved = readSavedProducts(slug);
    let recent: unknown = [];
    try {
      recent = JSON.parse(window.localStorage.getItem(`retailflow.recent-products.v1:${slug}`) ?? '[]');
    } catch {
      recent = [];
    }
    const legacyProducts = [...saved, ...(Array.isArray(recent) ? recent.filter(isCatalogProduct) : [])];
    for (const item of legacyProducts) {
      if (!cachedIds.has(item.id) && !images[item.id] && item.primaryImageUrl?.trim()) images[item.id] = item.primaryImageUrl;
    }
    return images;
  } catch {
    return {};
  }
}

export function rememberProductImage(slug: string, product: CatalogProductSummaryDto) {
  try {
    const raw = window.localStorage.getItem(imageCacheKey(slug));
    const parsed: unknown = raw ? JSON.parse(raw) : [];
    const current = Array.isArray(parsed) ? parsed.filter(isCatalogProduct) : [];
    const next = [product, ...current.filter(item => item.id !== product.id)].slice(0, 100);
    window.localStorage.setItem(imageCacheKey(slug), JSON.stringify(next));
  } catch {
    // This visual cache is best-effort and must never block cart or checkout.
  }
}

export function readSavedProducts(slug: string): CatalogProductSummaryDto[] {
  try {
    const raw = window.localStorage.getItem(storageKey(slug));
    if (!raw) return [];
    const parsed: unknown = JSON.parse(raw);
    return Array.isArray(parsed) ? parsed.filter(isCatalogProduct).slice(0, 100) : [];
  } catch {
    return [];
  }
}

function writeSavedProducts(slug: string, products: CatalogProductSummaryDto[]) {
  try {
    window.localStorage.setItem(storageKey(slug), JSON.stringify(products.slice(0, 100)));
    window.dispatchEvent(new CustomEvent(UPDATED_EVENT, { detail: { slug } }));
  } catch {
    // Saving products is an enhancement; private browsing/storage restrictions must not break shopping.
  }
}

export function useSavedProducts(slug: string) {
  const [products, setProducts] = useState<CatalogProductSummaryDto[]>(() => readSavedProducts(slug));


  useEffect(() => {
    const refresh = (event: Event) => {
      if (event instanceof StorageEvent) {
        if (event.key === storageKey(slug)) setProducts(readSavedProducts(slug));
        return;
      }
      const customEvent = event as CustomEvent<{ slug?: string }>;
      if (customEvent.detail?.slug === slug) setProducts(readSavedProducts(slug));
    };
    window.addEventListener(UPDATED_EVENT, refresh);
    window.addEventListener('storage', refresh);
    return () => {
      window.removeEventListener(UPDATED_EVENT, refresh);
      window.removeEventListener('storage', refresh);
    };
  }, [slug]);

  const savedIds = useMemo(() => new Set(products.map(item => item.id)), [products]);
  const isSaved = useCallback((productId: string) => savedIds.has(productId), [savedIds]);

  const toggle = useCallback((product: CatalogProductSummaryDto) => {
    rememberProductImage(slug, product);
    const exists = products.some(item => item.id === product.id);
    const next = exists
      ? products.filter(item => item.id !== product.id)
      : [product, ...products].slice(0, 100);
    writeSavedProducts(slug, next);
    setProducts(next);
  }, [products, slug]);

  const remove = useCallback((productId: string) => {
    const next = products.filter(item => item.id !== productId);
    writeSavedProducts(slug, next);
    setProducts(next);
  }, [products, slug]);

  const clear = useCallback(() => {
    setProducts([]);
    writeSavedProducts(slug, []);
  }, [slug]);

  return { products, count: products.length, isSaved, toggle, remove, clear };
}

export function useRecentProducts(slug: string) {
  const key = `retailflow.recent-products.v1:${slug}`;
  const [products, setProducts] = useState<CatalogProductSummaryDto[]>(() => {
    try {
      const value: unknown = JSON.parse(window.localStorage.getItem(key) ?? '[]');
      return Array.isArray(value) ? value.filter(isCatalogProduct).slice(0, 6) : [];
    } catch {
      return [];
    }
  });

  useEffect(() => {
    try {
      window.localStorage.setItem(key, JSON.stringify(products));
    } catch {
      // Recently viewed history is best-effort and never blocks browsing.
    }
  }, [key, products]);

  const add = useCallback((product: CatalogProductSummaryDto) => {
    rememberProductImage(slug, product);
    setProducts(current => [product, ...current.filter(item => item.id !== product.id)].slice(0, 6));
  }, [slug]);

  return { products, add };
}
