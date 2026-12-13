import type { CatalogProductSummaryDto } from '@/api/contracts';
import { isCatalogProductSummary } from '../validation';
import { readStoredJson, writeStoredJson } from '@/lib/browser-storage';

const IMAGE_CACHE_PREFIX = 'retailflow.product-image-cache.v1';
const SAVED_PRODUCTS_PREFIX = 'retailflow.saved-products.v1';
const RECENT_PRODUCTS_PREFIX = 'retailflow.recent-products.v1';
const MAX_CACHED_PRODUCTS = 100;

function imageCacheKey(slug: string) {
  return `${IMAGE_CACHE_PREFIX}:${slug}`;
}

/**
 * Cart and order DTOs currently omit product images. Keep a bounded, store-scoped
 * cache of public catalog summaries so those surfaces can reuse images already
 * viewed by the customer without issuing one request per cart/order line.
 */
export function readProductImageCache(slug: string): Record<string, string> {
  const parsed = readStoredJson(imageCacheKey(slug)) ?? [];
  const cachedItems = (Array.isArray(parsed) ? parsed : []).filter(isCatalogProductSummary);
  const cachedIds = new Set(cachedItems.map(item => item.id));
  const images = cachedItems.reduce<Record<string, string>>((result, item) => {
    if (typeof item.primaryImageUrl === 'string' && item.primaryImageUrl.trim()) {
      result[item.id] = item.primaryImageUrl;
    }
    return result;
  }, {});

  // Upgrade locally saved/recent entries created before the dedicated image cache.
  const savedValue = readStoredJson(`${SAVED_PRODUCTS_PREFIX}:${slug}`) ?? [];
  const recentValue = readStoredJson(`${RECENT_PRODUCTS_PREFIX}:${slug}`) ?? [];
  const saved = Array.isArray(savedValue) ? savedValue.filter(isCatalogProductSummary).slice(0, MAX_CACHED_PRODUCTS) : [];
  const recent = Array.isArray(recentValue) ? recentValue.filter(isCatalogProductSummary) : [];

  for (const item of [...saved, ...recent]) {
    if (!cachedIds.has(item.id) && !images[item.id] && item.primaryImageUrl?.trim()) {
      images[item.id] = item.primaryImageUrl;
    }
  }

  return images;
}

export function rememberProductImage(slug: string, product: CatalogProductSummaryDto): void {
  const parsed = readStoredJson(imageCacheKey(slug)) ?? [];
  const current = Array.isArray(parsed) ? parsed.filter(isCatalogProductSummary) : [];
  const next = [product, ...current.filter(item => item.id !== product.id)].slice(0, MAX_CACHED_PRODUCTS);
  writeStoredJson(imageCacheKey(slug), next);
}
