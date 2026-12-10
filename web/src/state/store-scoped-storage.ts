import type { CatalogProductSummaryDto } from '@/api/contracts';

/**
 * Runtime guard shared by store-scoped catalog caches. Browser storage is an
 * untrusted persistence boundary: old app versions or manually edited values
 * must not be treated as catalog DTOs without validating their required shape.
 */
export function isCatalogProductSummary(
  value: unknown,
): value is CatalogProductSummaryDto {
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

interface StoreScopedUpdateOptions {
  slug: string;
  storageKey: string;
  updatedEventName: string;
  onUpdate: () => void;
}

/**
 * Subscribe to same-tab and cross-tab changes for one store-scoped cache.
 * Storage events are accepted only for the exact key; custom events are
 * accepted only for the matching tenant slug.
 */
export function subscribeToStoreScopedUpdates({
  slug,
  storageKey,
  updatedEventName,
  onUpdate,
}: StoreScopedUpdateOptions): () => void {
  const handleStorage = (event: StorageEvent) => {
    if (event.key === storageKey) onUpdate();
  };

  const handleStoreUpdate = (event: Event) => {
    const detail = (event as CustomEvent<{ slug?: string }>).detail;
    if (detail?.slug === slug) onUpdate();
  };

  window.addEventListener('storage', handleStorage);
  window.addEventListener(updatedEventName, handleStoreUpdate);

  return () => {
    window.removeEventListener('storage', handleStorage);
    window.removeEventListener(updatedEventName, handleStoreUpdate);
  };
}
